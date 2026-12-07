using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using BilibiliDM_PluginFramework;
using LoginCenter.API;
using LoginCenter.UI;

namespace LoginCenter.Services
{
    internal sealed class AuthManager
    {
        private readonly AccountStore _store;
        private readonly ConcurrentDictionary<string, byte> _inFlightAuth =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        public static AuthManager Instance { get; } = new AuthManager(AccountStore.Instance);

        public AuthManager(AccountStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public string ResolveCallerAssemblyName()
        {
            var selfAsm = typeof(AuthManager).Assembly;
            var trace = new StackTrace(skipFrames: 1, fNeedFileInfo: false);
            for (int i = 0; i < trace.FrameCount; i++)
            {
                var method = trace.GetFrame(i)?.GetMethod();
                var declType = method?.DeclaringType;
                if (declType == null) continue;

                var asm = declType.Assembly;
                if (asm == selfAsm) continue;

                string asmName = asm.GetName().Name;
                if (IsFrameworkAssembly(asmName)) continue;

                return asmName;
            }
            return null;
        }

        private static bool IsFrameworkAssembly(string asmName)
        {
            if (string.IsNullOrEmpty(asmName)) return true;
            return asmName.Equals("mscorlib", StringComparison.OrdinalIgnoreCase)
                || asmName.Equals("System", StringComparison.OrdinalIgnoreCase)
                || asmName.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
                || asmName.Equals("WindowsBase", StringComparison.OrdinalIgnoreCase)
                || asmName.Equals("PresentationCore", StringComparison.OrdinalIgnoreCase)
                || asmName.Equals("PresentationFramework", StringComparison.OrdinalIgnoreCase)
                || asmName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
                || asmName.Equals("BilibiliDM_PluginFramework", StringComparison.OrdinalIgnoreCase);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool IsCallerAuthorized()
        {
            string caller = ResolveCallerAssemblyName();
            return IsAssemblyAuthorized(caller);
        }

        public bool IsAssemblyAuthorized(string assemblyName)
        {
            if (string.IsNullOrWhiteSpace(assemblyName)) return false;
            var rec = _store.GetAuthRecord(assemblyName);
            return rec != null && rec.Allowed && !rec.Disabled;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EnsureCallerAuthorized()
        {
            string caller = ResolveCallerAssemblyName();
            if (!IsAssemblyAuthorized(caller))
            {
                throw new PluginNotAuthorizedException(
                    $"插件 ({caller ?? "未知"}) 未被授权使用登录中心账号。请先调用 doAuthorization 并在弹窗中确认授权。");
            }
        }

        public AuthorizationResult CheckPluginAuthorization(DMPlugin plugin)
        {
            if (plugin == null) return AuthorizationResult.Illegal;
            string asmName = plugin.GetType().Assembly.GetName().Name;
            var rec = _store.GetAuthRecord(asmName);
            if (rec == null) return AuthorizationResult.Failure;
            if (rec.Disabled) return AuthorizationResult.Disabled;
            return rec.Allowed ? AuthorizationResult.Success : AuthorizationResult.Failure;
        }

        public async Task<AuthorizationResult> RequestAuthorizationAsync(DMPlugin plugin)
        {
            if (plugin == null) return AuthorizationResult.Illegal;

            string asmName = plugin.GetType().Assembly.GetName().Name;
            var existing = _store.GetAuthRecord(asmName);
            if (existing != null)
            {
                if (existing.Disabled) return AuthorizationResult.Disabled;
                if (existing.Allowed) return AuthorizationResult.Success;
            }

            if (!_inFlightAuth.TryAdd(asmName, 0))
                return AuthorizationResult.Duplicate;

            try
            {
                AuthorizationResult result = await ShowPromptOnUiThreadAsync(plugin).ConfigureAwait(false);
                if (result == AuthorizationResult.Success || result == AuthorizationResult.Disabled)
                {
                    _store.UpsertAuthRecord(new PluginAuthRecord
                    {
                        AssemblyName = asmName,
                        PluginName = string.IsNullOrWhiteSpace(plugin.PluginName) ? asmName : plugin.PluginName,
                        PluginAuthor = plugin.PluginAuth ?? string.Empty,
                        PluginVersion = plugin.PluginVer ?? string.Empty,
                        Allowed = result == AuthorizationResult.Success,
                        Disabled = result == AuthorizationResult.Disabled
                    });
                }
                return result;
            }
            finally
            {
                _inFlightAuth.TryRemove(asmName, out _);
            }
        }

        public static List<DMPlugin> GetLoadedHostPlugins()
        {
            var list = new List<DMPlugin>();
            try
            {
                var app = Application.Current;
                if (app == null) return list;

                var field = app.GetType().GetField("Plugins", BindingFlags.Public | BindingFlags.Static);
                if (field?.GetValue(null) is IEnumerable<DMPlugin> plugins)
                {
                    foreach (var p in plugins)
                    {
                        if (p == null) continue;
                        if (p.GetType().Assembly == typeof(AuthManager).Assembly) continue;
                        list.Add(p);
                    }
                }
            }
            catch
            {
                // Ignore if running outside Bililive_dm host.
            }
            return list;
        }

        private static Task<AuthorizationResult> ShowPromptOnUiThreadAsync(DMPlugin plugin)
        {
            var app = Application.Current;
            if (app == null || app.Dispatcher == null)
                return Task.FromResult(AuthorizationResult.Failure);

            var tcs = new TaskCompletionSource<AuthorizationResult>();
            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var dialog = new AuthPromptWindow(plugin);
                    if (app.MainWindow != null && app.MainWindow.IsVisible)
                        dialog.Owner = app.MainWindow;
                    dialog.ShowDialog();
                    tcs.TrySetResult(dialog.Result);
                }
                catch
                {
                    tcs.TrySetResult(AuthorizationResult.Failure);
                }
            }));
            return tcs.Task;
        }
    }
}
