using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using BilibiliDM_PluginFramework;
using LoginCenter.Services;
using LoginCenter.UI;

namespace LoginCenter
{
    public class LoginCenterMain : DMPlugin
    {
        public const string tip = "登录中心兼容修复版 - 已更新为B站新版Web扫码登录接口";

        internal static LoginCenterMain Instance { get; private set; }

        private AdminWindow _adminWindow;

        public LoginCenterMain()
        {
            Instance = this;
            PluginName = "登录中心";
            PluginDesc = "为其他弹幕姬插件提供B站账号登录与统一授权管理（已修复新版扫码登录闪退问题）";
            PluginAuth = "宅急送队长 (兼容修复版)";
            PluginCont = "本地修复版";
            PluginVer = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

            BilibiliClient.EnsureTls12();
            AccountStore.Instance.Load();

            // LoginCenter stays enabled by default so other plugins can use it immediately.
            base.Start();
        }

        public override void Inited()
        {
            base.Inited();

            // Quietly validate existing login status in background without blocking startup.
            Task.Run(async () =>
            {
                try
                {
                    if (!AccountStore.Instance.HasLoginCookies())
                    {
                        Log("当前尚未登录B站账号，请右键本插件点击“管理”进行扫码登录。");
                        return;
                    }

                    await BilibiliClient.Instance.EnsureBuvidCookiesAsync().ConfigureAwait(false);
                    var nav = await BilibiliClient.Instance.GetNavUserInfoAsync().ConfigureAwait(false);
                    if (nav.IsLoggedIn)
                    {
                        AccountStore.Instance.UpdateUserProfile(nav.Uid, nav.UserName);
                        Log($"已登录账号：{nav.UserName} (UID: {nav.Uid})");
                    }
                    else
                    {
                        Log("登录状态已失效，请右键本插件点击“管理”重新扫码登录。");
                    }
                }
                catch
                {
                    // Never crash host during background startup check.
                }
            });
        }

        public override void Admin()
        {
            try
            {
                var dispatcher = Application.Current?.Dispatcher ?? Dispatcher;
                if (dispatcher == null) return;

                dispatcher.Invoke(() =>
                {
                    if (_adminWindow != null && _adminWindow.IsLoaded)
                    {
                        if (_adminWindow.WindowState == WindowState.Minimized)
                            _adminWindow.WindowState = WindowState.Normal;
                        _adminWindow.Activate();
                        return;
                    }

                    _adminWindow = new AdminWindow();
                    if (Application.Current?.MainWindow != null && Application.Current.MainWindow.IsVisible)
                        _adminWindow.Owner = Application.Current.MainWindow;
                    _adminWindow.Closed += (s, e) => _adminWindow = null;
                    _adminWindow.Show();
                });
            }
            catch (Exception ex)
            {
                Log("打开管理界面失败：" + ex.Message);
            }
        }

        public override void Start()
        {
            base.Start();
            MessageBox.Show("登录中心始终处于启用状态，如需登录或管理插件授权请右键点击“管理”。",
                "登录中心", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        public override void Stop()
        {
            // Keep Status=true just like the original LoginCenter plugin.
            base.Start();
            MessageBox.Show("登录中心不需要禁用；如需管理或退出账号，请右键点击“管理”。",
                "登录中心", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        public override void DeInit()
        {
            try
            {
                AccountStore.Instance.Save();
                if (_adminWindow != null && _adminWindow.IsLoaded)
                {
                    _adminWindow.Close();
                }
            }
            catch
            {
                // Ignore shutdown errors.
            }
            base.DeInit();
        }
    }
}
