using System;
using System.Net;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using BilibiliDM_PluginFramework;
using LoginCenter.Services;

namespace LoginCenter.API
{
    public static class LoginCenterAPI
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool checkAuthorization()
        {
            return AuthManager.Instance.IsCallerAuthorized();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static AuthorizationResult checkAuthorization(DMPlugin plugin)
        {
            return AuthManager.Instance.CheckPluginAuthorization(plugin);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<AuthorizationResult> doAuthorization(DMPlugin plugin)
        {
            return AuthManager.Instance.RequestAuthorizationAsync(plugin);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static CookieContainer getCookies()
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return AccountStore.Instance.BuildCookieContainer();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void addCookiesBack(CookieCollection cookies)
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            AccountStore.Instance.MergeCookies(cookies);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> httpGet(string url)
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return BilibiliClient.Instance.HttpGetAsync(url);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> httpPost(string url, string data)
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return BilibiliClient.Instance.HttpPostAsync(url, data);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> tryGetUserInfo()
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return TryExecuteAsync(() => BilibiliClient.Instance.GetLiveUserInfoRawAsync());
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> getUserInfo()
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return BilibiliClient.Instance.GetLiveUserInfoRawAsync();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> tryGetLiveInfo(int roomid)
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return TryExecuteAsync(() => BilibiliClient.Instance.GetLiveRoomInfoRawAsync(roomid));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> getLiveInfo(int roomid)
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return BilibiliClient.Instance.GetLiveRoomInfoRawAsync(roomid);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> trySendMessage(
            int roomid,
            string msg,
            int color = 16777215,
            int mode = 1,
            int rnd = -1,
            int fontsize = 25)
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return TryExecuteAsync(() => BilibiliClient.Instance.SendLiveMessageRawAsync(roomid, msg, color, mode, rnd, fontsize));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Task<string> sendMessage(
            int roomid,
            string msg,
            int color = 16777215,
            int mode = 1,
            int rnd = -1,
            int fontsize = 25)
        {
            AuthManager.Instance.EnsureCallerAuthorized();
            return BilibiliClient.Instance.SendLiveMessageRawAsync(roomid, msg, color, mode, rnd, fontsize);
        }

        private static async Task<string> TryExecuteAsync(Func<Task<string>> action)
        {
            try
            {
                return await action().ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }
    }
}
