using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using Newtonsoft.Json.Linq;

namespace LoginCenter.Services
{
    internal sealed class QrGenerateResult
    {
        public bool Success { get; set; }
        public string Url { get; set; }
        public string QrCodeKey { get; set; }
        public string ErrorMessage { get; set; }
    }

    internal enum QrPollState
    {
        WaitingScan,
        ScannedWaitingConfirm,
        Success,
        Expired,
        Error
    }

    internal sealed class QrPollResult
    {
        public QrPollState State { get; set; }
        public int Code { get; set; }
        public string Message { get; set; }
        public string RefreshToken { get; set; }
        public List<StoredCookie> Cookies { get; set; } = new List<StoredCookie>();
    }

    internal sealed class NavUserInfo
    {
        public bool IsLoggedIn { get; set; }
        public long Uid { get; set; }
        public string UserName { get; set; }
        public string RawJson { get; set; }
        public string ErrorMessage { get; set; }
    }

    internal sealed class BilibiliClient
    {
        public const string DefaultUserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";

        private const string QrGenerateUrl = "https://passport.bilibili.com/x/passport-login/web/qrcode/generate";
        private const string QrPollUrlTemplate = "https://passport.bilibili.com/x/passport-login/web/qrcode/poll?qrcode_key={0}";
        private const string FingerSpiUrl = "https://api.bilibili.com/x/frontend/finger/spi";
        private const string WebNavUrl = "https://api.bilibili.com/x/web-interface/nav";
        private const string LiveUserInfoUrl = "https://api.live.bilibili.com/xlive/web-ucenter/user/get_user_info";
        private const string LiveRoomInfoUrlTemplate = "https://api.live.bilibili.com/room/v1/Room/get_info?room_id={0}";
        private const string LiveSendMsgUrl = "https://api.live.bilibili.com/msg/send";

        private readonly AccountStore _store;

        public static BilibiliClient Instance { get; } = new BilibiliClient(AccountStore.Instance);

        static BilibiliClient()
        {
            EnsureTls12();
        }

        public BilibiliClient(AccountStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            EnsureTls12();
        }

        public static void EnsureTls12()
        {
            try
            {
                // TLS 1.2 (3072) + TLS 1.3 (12288 where supported by OS)
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
                // Ignore on older OS stacks.
            }
        }

        public async Task<QrGenerateResult> GenerateQrCodeAsync()
        {
            try
            {
                using (var handler = CreateHandler(new CookieContainer()))
                using (var client = CreateHttpClient(handler))
                {
                    string body = await client.GetStringAsync(QrGenerateUrl).ConfigureAwait(false);
                    var json = JObject.Parse(body);
                    int code = json["code"]?.Value<int>() ?? -1;
                    string url = json["data"]?["url"]?.Value<string>();
                    string key = json["data"]?["qrcode_key"]?.Value<string>();

                    if (code != 0 || string.IsNullOrEmpty(url) || string.IsNullOrEmpty(key))
                    {
                        string msg = json["message"]?.Value<string>() ?? $"返回异常 (code={code})";
                        return new QrGenerateResult { Success = false, ErrorMessage = msg };
                    }

                    return new QrGenerateResult
                    {
                        Success = true,
                        Url = url,
                        QrCodeKey = key
                    };
                }
            }
            catch (Exception ex)
            {
                return new QrGenerateResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        public async Task<QrPollResult> PollQrCodeAsync(string qrCodeKey)
        {
            if (string.IsNullOrWhiteSpace(qrCodeKey))
            {
                return new QrPollResult
                {
                    State = QrPollState.Error,
                    Code = -1,
                    Message = "二维码参数为空"
                };
            }

            try
            {
                var cookieContainer = new CookieContainer();
                using (var handler = CreateHandler(cookieContainer))
                using (var client = CreateHttpClient(handler))
                {
                    string url = string.Format(QrPollUrlTemplate, Uri.EscapeDataString(qrCodeKey));
                    using (var resp = await client.GetAsync(url).ConfigureAwait(false))
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return ParsePollResponse(body, cookieContainer, resp);
                    }
                }
            }
            catch (Exception ex)
            {
                return new QrPollResult
                {
                    State = QrPollState.Error,
                    Code = -1,
                    Message = "轮询网络异常：" + ex.Message
                };
            }
        }

        internal static QrPollResult ParsePollResponse(string jsonBody, CookieContainer cookieContainer, HttpResponseMessage response)
        {
            if (string.IsNullOrWhiteSpace(jsonBody))
            {
                return new QrPollResult
                {
                    State = QrPollState.Error,
                    Code = -1,
                    Message = "服务器返回空响应"
                };
            }

            JObject json;
            try
            {
                json = JObject.Parse(jsonBody);
            }
            catch (Exception ex)
            {
                return new QrPollResult
                {
                    State = QrPollState.Error,
                    Code = -1,
                    Message = "解析服务器响应失败：" + ex.Message
                };
            }

            int outerCode = json["code"]?.Value<int>() ?? -1;
            var data = json["data"] as JObject;
            if (outerCode != 0 || data == null)
            {
                string outerMsg = json["message"]?.Value<string>() ?? $"接口异常 (code={outerCode})";
                return new QrPollResult
                {
                    State = QrPollState.Error,
                    Code = outerCode,
                    Message = outerMsg
                };
            }

            int innerCode = data["code"]?.Value<int>() ?? -1;
            string innerMsg = data["message"]?.Value<string>() ?? string.Empty;

            switch (innerCode)
            {
                case 86101:
                    return new QrPollResult
                    {
                        State = QrPollState.WaitingScan,
                        Code = innerCode,
                        Message = "请使用哔哩哔哩手机客户端扫描二维码"
                    };

                case 86090:
                    return new QrPollResult
                    {
                        State = QrPollState.ScannedWaitingConfirm,
                        Code = innerCode,
                        Message = "已扫描二维码，请在手机端确认登录"
                    };

                case 86038:
                    return new QrPollResult
                    {
                        State = QrPollState.Expired,
                        Code = innerCode,
                        Message = "二维码已失效，请点击刷新二维码"
                    };

                case 0:
                    {
                        var cookieMap = new Dictionary<string, StoredCookie>(StringComparer.OrdinalIgnoreCase);

                        // 1. Collect cookies from HttpClientHandler's CookieContainer
                        if (cookieContainer != null)
                        {
                            foreach (var uriStr in new[]
                            {
                                "https://passport.bilibili.com/",
                                "https://www.bilibili.com/",
                                "https://live.bilibili.com/"
                            })
                            {
                                try
                                {
                                    foreach (Cookie c in cookieContainer.GetCookies(new Uri(uriStr)))
                                    {
                                        if (string.IsNullOrWhiteSpace(c.Name) || string.IsNullOrEmpty(c.Value)) continue;
                                        cookieMap[c.Name] = new StoredCookie
                                        {
                                            Name = c.Name,
                                            Value = c.Value,
                                            Domain = ".bilibili.com",
                                            Path = "/",
                                            ExpiresUtc = c.Expires > DateTime.MinValue ? c.Expires.ToUniversalTime() : (DateTime?)null
                                        };
                                    }
                                }
                                catch
                                {
                                    // Ignore individual URI extraction issues.
                                }
                            }
                        }

                        // 2. Also inspect raw Set-Cookie headers in case any cookie had domain/secure quirks
                        if (response != null && response.Headers.TryGetValues("Set-Cookie", out var setCookies))
                        {
                            foreach (string header in setCookies)
                            {
                                ParseSingleSetCookieHeader(header, cookieMap);
                            }
                        }

                        // 3. Also extract fallback credential params from data.url crossDomain query string
                        string crossUrl = data["url"]?.Value<string>();
                        if (!string.IsNullOrWhiteSpace(crossUrl))
                        {
                            ExtractCookiesFromCrossDomainUrl(crossUrl, cookieMap);
                        }

                        string refreshToken = data["refresh_token"]?.Value<string>();
                        return new QrPollResult
                        {
                            State = QrPollState.Success,
                            Code = 0,
                            Message = "登录成功",
                            RefreshToken = refreshToken,
                            Cookies = cookieMap.Values.ToList()
                        };
                    }

                default:
                    return new QrPollResult
                    {
                        State = QrPollState.Error,
                        Code = innerCode,
                        Message = string.IsNullOrEmpty(innerMsg) ? $"未知状态码：{innerCode}" : $"{innerMsg} ({innerCode})"
                    };
            }
        }

        public async Task CompleteQrLoginAsync(QrPollResult pollResult)
        {
            if (pollResult == null || pollResult.State != QrPollState.Success)
                throw new InvalidOperationException("二维码登录尚未成功");

            _store.SetLoginResult(pollResult.Cookies, pollResult.RefreshToken);

            // Best-effort fetch buvid3/buvid4 so live APIs are less likely to trigger risk control
            await EnsureBuvidCookiesAsync().ConfigureAwait(false);

            // Best-effort fetch user profile for display
            var nav = await GetNavUserInfoAsync().ConfigureAwait(false);
            if (nav.IsLoggedIn)
            {
                _store.UpdateUserProfile(nav.Uid, nav.UserName);
            }
        }

        public async Task EnsureBuvidCookiesAsync()
        {
            try
            {
                if (!string.IsNullOrEmpty(_store.GetCookieValue("buvid3")))
                    return;

                using (var handler = CreateHandler(_store.BuildCookieContainer()))
                using (var client = CreateHttpClient(handler))
                {
                    string body = await client.GetStringAsync(FingerSpiUrl).ConfigureAwait(false);
                    var json = JObject.Parse(body);
                    string b3 = json["data"]?["b_3"]?.Value<string>();
                    string b4 = json["data"]?["b_4"]?.Value<string>();
                    var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (!string.IsNullOrWhiteSpace(b3)) pairs["buvid3"] = b3;
                    if (!string.IsNullOrWhiteSpace(b4)) pairs["buvid4"] = b4;
                    if (pairs.Count > 0)
                        _store.MergeCookiePairs(pairs);
                }
            }
            catch
            {
                // Best-effort only.
            }
        }

        public async Task<NavUserInfo> GetNavUserInfoAsync()
        {
            try
            {
                string raw = await HttpGetAsync(WebNavUrl).ConfigureAwait(false);
                var json = JObject.Parse(raw);
                int code = json["code"]?.Value<int>() ?? -1;
                bool isLogin = json["data"]?["isLogin"]?.Value<bool>() ?? false;
                if (code == 0 && isLogin)
                {
                    long mid = json["data"]?["mid"]?.Value<long>() ?? 0;
                    string uname = json["data"]?["uname"]?.Value<string>() ?? string.Empty;
                    return new NavUserInfo
                    {
                        IsLoggedIn = true,
                        Uid = mid,
                        UserName = uname,
                        RawJson = raw
                    };
                }

                return new NavUserInfo
                {
                    IsLoggedIn = false,
                    RawJson = raw,
                    ErrorMessage = json["message"]?.Value<string>() ?? "未登录"
                };
            }
            catch (Exception ex)
            {
                return new NavUserInfo
                {
                    IsLoggedIn = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        public Task<string> GetLiveUserInfoRawAsync()
        {
            return HttpGetAsync(LiveUserInfoUrl);
        }

        public Task<string> GetLiveRoomInfoRawAsync(int roomId)
        {
            return HttpGetAsync(string.Format(LiveRoomInfoUrlTemplate, roomId));
        }

        public Task<string> SendLiveMessageRawAsync(int roomId, string msg, int color, int mode, int rnd, int fontsize)
        {
            if (rnd == -1)
            {
                rnd = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }

            string csrf = _store.GetCookieValue("bili_jct") ?? string.Empty;
            var form = new List<string>
            {
                "bubble=0",
                "color=" + color,
                "fontsize=" + fontsize,
                "mode=" + mode,
                "msg=" + WebUtility.UrlEncode(msg ?? string.Empty),
                "rnd=" + rnd,
                "roomid=" + roomId,
                "csrf=" + WebUtility.UrlEncode(csrf),
                "csrf_token=" + WebUtility.UrlEncode(csrf)
            };

            var extraHeaders = new Dictionary<string, string>
            {
                ["Origin"] = "https://live.bilibili.com",
                ["Referer"] = "https://live.bilibili.com/" + roomId
            };

            return HttpPostAsync(LiveSendMsgUrl, string.Join("&", form), extraHeaders);
        }

        public async Task<string> HttpGetAsync(string url, IDictionary<string, string> extraHeaders = null)
        {
            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentNullException(nameof(url));

            var cookies = _store.BuildCookieContainer();
            using (var handler = CreateHandler(cookies))
            using (var client = CreateHttpClient(handler))
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                ApplyExtraHeaders(req, extraHeaders);
                using (var resp = await client.SendAsync(req).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    PersistResponseCookies(url, cookies);
                    return body;
                }
            }
        }

        public async Task<string> HttpPostAsync(string url, string data, IDictionary<string, string> extraHeaders = null)
        {
            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentNullException(nameof(url));

            var cookies = _store.BuildCookieContainer();
            using (var handler = CreateHandler(cookies))
            using (var client = CreateHttpClient(handler))
            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                ApplyExtraHeaders(req, extraHeaders);
                req.Content = new StringContent(data ?? string.Empty, Encoding.UTF8, "application/x-www-form-urlencoded");
                using (var resp = await client.SendAsync(req).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    PersistResponseCookies(url, cookies);
                    return body;
                }
            }
        }

        private void PersistResponseCookies(string url, CookieContainer cookies)
        {
            try
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                {
                    var col = cookies.GetCookies(uri);
                    if (col != null && col.Count > 0)
                        _store.MergeCookies(col);
                }
            }
            catch
            {
                // Ignore merge errors.
            }
        }

        private static void ApplyExtraHeaders(HttpRequestMessage req, IDictionary<string, string> extraHeaders)
        {
            if (extraHeaders == null) return;
            foreach (var kv in extraHeaders)
            {
                if (string.IsNullOrWhiteSpace(kv.Key)) continue;
                req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
            }
        }

        private static HttpClientHandler CreateHandler(CookieContainer cookies)
        {
            return new HttpClientHandler
            {
                CookieContainer = cookies,
                UseCookies = true,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                AllowAutoRedirect = true
            };
        }

        private static HttpClient CreateHttpClient(HttpClientHandler handler)
        {
            var client = new HttpClient(handler, disposeHandler: false)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", DefaultUserAgent);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
            return client;
        }

        private static void ParseSingleSetCookieHeader(string header, IDictionary<string, StoredCookie> target)
        {
            if (string.IsNullOrWhiteSpace(header)) return;
            string[] parts = header.Split(';');
            if (parts.Length == 0) return;

            int eq = parts[0].IndexOf('=');
            if (eq <= 0) return;

            string name = parts[0].Substring(0, eq).Trim();
            string value = parts[0].Substring(eq + 1).Trim();
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(value)) return;

            DateTime? expires = null;
            for (int i = 1; i < parts.Length; i++)
            {
                string attr = parts[i].Trim();
                if (attr.StartsWith("Expires=", StringComparison.OrdinalIgnoreCase))
                {
                    if (DateTime.TryParse(attr.Substring("Expires=".Length).Trim(), out var dt))
                        expires = dt.ToUniversalTime();
                }
            }

            target[name] = new StoredCookie
            {
                Name = name,
                Value = value,
                Domain = ".bilibili.com",
                Path = "/",
                ExpiresUtc = expires
            };
        }

        private static void ExtractCookiesFromCrossDomainUrl(string crossUrl, IDictionary<string, StoredCookie> target)
        {
            if (!Uri.TryCreate(crossUrl, UriKind.Absolute, out var uri)) return;
            NameValueCollection qs = HttpUtility.ParseQueryString(uri.Query);
            string[] keys = { "SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5", "sid" };
            foreach (string key in keys)
            {
                string val = qs[key];
                if (!string.IsNullOrWhiteSpace(val) && !target.ContainsKey(key))
                {
                    target[key] = new StoredCookie
                    {
                        Name = key,
                        Value = val,
                        Domain = ".bilibili.com",
                        Path = "/"
                    };
                }
            }
        }
    }
}
