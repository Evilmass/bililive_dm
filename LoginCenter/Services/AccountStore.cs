using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace LoginCenter.Services
{
    internal sealed class StoredCookie
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public string Domain { get; set; }
        public string Path { get; set; }
        public DateTime? ExpiresUtc { get; set; }
    }

    internal sealed class AccountData
    {
        public List<StoredCookie> Cookies { get; set; } = new List<StoredCookie>();
        public string RefreshToken { get; set; }
        public long Uid { get; set; }
        public string UserName { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    internal sealed class PluginAuthRecord
    {
        public string AssemblyName { get; set; }
        public string PluginName { get; set; }
        public string PluginAuthor { get; set; }
        public string PluginVersion { get; set; }
        public bool Allowed { get; set; }
        public bool Disabled { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    internal sealed class AccountStore
    {
        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("LoginCenter.Bilibili.AccountV2");

        private readonly object _lock = new object();
        private readonly string _baseDir;
        private readonly string _accountDir;
        private readonly string _accountFile;
        private readonly string _authFile;

        private AccountData _account = new AccountData();
        private Dictionary<string, PluginAuthRecord> _authRecords =
            new Dictionary<string, PluginAuthRecord>(StringComparer.OrdinalIgnoreCase);

        public static AccountStore Instance { get; } = new AccountStore();

        public AccountStore(string customBaseDir = null)
        {
            if (string.IsNullOrWhiteSpace(customBaseDir))
            {
                string asmLoc = typeof(AccountStore).Assembly.Location;
                string asmDir = !string.IsNullOrWhiteSpace(asmLoc) ? Path.GetDirectoryName(asmLoc) : null;
                if (!string.IsNullOrWhiteSpace(asmDir))
                {
                    _baseDir = Path.Combine(asmDir, "登录中心");
                }
                else
                {
                    string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    _baseDir = Path.Combine(docs, "弹幕姬", "Plugins", "登录中心");
                }
            }
            else
            {
                _baseDir = customBaseDir;
            }

            _accountDir = Path.Combine(_baseDir, "账号数据");
            _accountFile = Path.Combine(_accountDir, "AccountV2.dat");
            _authFile = Path.Combine(_baseDir, "PluginAuthV2.json");

            Load();
        }

        public event Action AccountChanged;
        public event Action AuthChanged;

        public void Load()
        {
            lock (_lock)
            {
                LoadAccountInternal();
                LoadAuthInternal();
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                SaveAccountInternal();
                SaveAuthInternal();
            }
        }

        public bool HasLoginCookies()
        {
            lock (_lock)
            {
                bool hasSess = _account.Cookies.Any(c =>
                    string.Equals(c.Name, "SESSDATA", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(c.Value));
                bool hasJct = _account.Cookies.Any(c =>
                    string.Equals(c.Name, "bili_jct", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(c.Value));
                return hasSess && hasJct;
            }
        }

        public AccountData GetAccountSnapshot()
        {
            lock (_lock)
            {
                return new AccountData
                {
                    RefreshToken = _account.RefreshToken,
                    Uid = _account.Uid,
                    UserName = _account.UserName,
                    UpdatedAtUtc = _account.UpdatedAtUtc,
                    Cookies = _account.Cookies.Select(c => new StoredCookie
                    {
                        Name = c.Name,
                        Value = c.Value,
                        Domain = c.Domain,
                        Path = c.Path,
                        ExpiresUtc = c.ExpiresUtc
                    }).ToList()
                };
            }
        }

        public string GetCookieValue(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            lock (_lock)
            {
                var found = _account.Cookies.FirstOrDefault(c =>
                    string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
                return found?.Value;
            }
        }

        public CookieContainer BuildCookieContainer()
        {
            var container = new CookieContainer();
            lock (_lock)
            {
                foreach (var item in _account.Cookies)
                {
                    if (string.IsNullOrWhiteSpace(item.Name) || item.Value == null) continue;
                    string domain = NormalizeBiliDomain(item.Domain);
                    string path = string.IsNullOrEmpty(item.Path) ? "/" : item.Path;

                    try
                    {
                        var cookie = new Cookie(item.Name.Trim(), item.Value.Trim(), path, domain)
                        {
                            // Keep Secure=false so legacy plugins like SendDanmaku.dll calling
                            // cookie.GetCookies(new Uri("http://live.bilibili.com/")) still find bili_jct.
                            Secure = false,
                            HttpOnly = false
                        };
                        if (item.ExpiresUtc.HasValue && item.ExpiresUtc.Value > DateTime.UtcNow)
                        {
                            cookie.Expires = item.ExpiresUtc.Value.ToLocalTime();
                        }
                        container.Add(cookie);
                    }
                    catch
                    {
                        // Ignore malformed individual cookies rather than crashing callers.
                    }
                }
            }
            return container;
        }

        public void SetLoginResult(IEnumerable<StoredCookie> cookies, string refreshToken = null, long uid = 0, string userName = null)
        {
            lock (_lock)
            {
                var map = new Dictionary<string, StoredCookie>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in cookies ?? Enumerable.Empty<StoredCookie>())
                {
                    if (c == null || string.IsNullOrWhiteSpace(c.Name)) continue;
                    map[c.Name.Trim()] = new StoredCookie
                    {
                        Name = c.Name.Trim(),
                        Value = (c.Value ?? string.Empty).Trim(),
                        Domain = NormalizeBiliDomain(c.Domain),
                        Path = string.IsNullOrEmpty(c.Path) ? "/" : c.Path,
                        ExpiresUtc = c.ExpiresUtc
                    };
                }

                _account = new AccountData
                {
                    Cookies = map.Values.ToList(),
                    RefreshToken = refreshToken,
                    Uid = uid,
                    UserName = userName,
                    UpdatedAtUtc = DateTime.UtcNow
                };

                SaveAccountInternal();
            }

            AccountChanged?.Invoke();
        }

        public void UpdateUserProfile(long uid, string userName)
        {
            lock (_lock)
            {
                _account.Uid = uid;
                _account.UserName = userName;
                _account.UpdatedAtUtc = DateTime.UtcNow;
                SaveAccountInternal();
            }

            AccountChanged?.Invoke();
        }

        public void MergeCookies(CookieCollection cookies)
        {
            if (cookies == null || cookies.Count == 0) return;

            bool changed = false;
            lock (_lock)
            {
                var map = _account.Cookies.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
                foreach (Cookie c in cookies)
                {
                    if (c == null || string.IsNullOrWhiteSpace(c.Name)) continue;
                    if (c.Expired || string.IsNullOrEmpty(c.Value)) continue;

                    map[c.Name.Trim()] = new StoredCookie
                    {
                        Name = c.Name.Trim(),
                        Value = c.Value.Trim(),
                        Domain = NormalizeBiliDomain(c.Domain),
                        Path = string.IsNullOrEmpty(c.Path) ? "/" : c.Path,
                        ExpiresUtc = c.Expires > DateTime.MinValue ? c.Expires.ToUniversalTime() : (DateTime?)null
                    };
                    changed = true;
                }

                if (changed)
                {
                    _account.Cookies = map.Values.ToList();
                    _account.UpdatedAtUtc = DateTime.UtcNow;
                    SaveAccountInternal();
                }
            }

            if (changed)
                AccountChanged?.Invoke();
        }

        public void MergeCookiePairs(IDictionary<string, string> pairs)
        {
            if (pairs == null || pairs.Count == 0) return;
            bool changed = false;
            lock (_lock)
            {
                var map = _account.Cookies.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
                foreach (var kv in pairs)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value)) continue;
                    map[kv.Key.Trim()] = new StoredCookie
                    {
                        Name = kv.Key.Trim(),
                        Value = kv.Value.Trim(),
                        Domain = ".bilibili.com",
                        Path = "/"
                    };
                    changed = true;
                }

                if (changed)
                {
                    _account.Cookies = map.Values.ToList();
                    _account.UpdatedAtUtc = DateTime.UtcNow;
                    SaveAccountInternal();
                }
            }

            if (changed)
                AccountChanged?.Invoke();
        }

        public bool ImportRawCookieHeader(string rawHeader)
        {
            if (string.IsNullOrWhiteSpace(rawHeader)) return false;

            string cleaned = rawHeader.Trim();
            if (cleaned.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned.Substring("Cookie:".Length).Trim();

            var list = new List<StoredCookie>();
            foreach (string part in cleaned.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string name = part.Substring(0, eq).Trim();
                string value = part.Substring(eq + 1).Trim();
                if (string.IsNullOrEmpty(name)) continue;

                list.Add(new StoredCookie
                {
                    Name = name,
                    Value = value,
                    Domain = ".bilibili.com",
                    Path = "/"
                });
            }

            if (list.Count == 0) return false;
            SetLoginResult(list);
            return true;
        }

        public void ClearAccount()
        {
            lock (_lock)
            {
                _account = new AccountData();
                try
                {
                    if (File.Exists(_accountFile))
                        File.Delete(_accountFile);
                }
                catch
                {
                    // Ignore file delete errors.
                }
            }

            AccountChanged?.Invoke();
        }

        public PluginAuthRecord GetAuthRecord(string assemblyName)
        {
            if (string.IsNullOrWhiteSpace(assemblyName)) return null;
            lock (_lock)
            {
                return _authRecords.TryGetValue(assemblyName, out var rec)
                    ? new PluginAuthRecord
                    {
                        AssemblyName = rec.AssemblyName,
                        PluginName = rec.PluginName,
                        PluginAuthor = rec.PluginAuthor,
                        PluginVersion = rec.PluginVersion,
                        Allowed = rec.Allowed,
                        Disabled = rec.Disabled,
                        UpdatedAtUtc = rec.UpdatedAtUtc
                    }
                    : null;
            }
        }

        public List<PluginAuthRecord> GetAllAuthRecords()
        {
            lock (_lock)
            {
                return _authRecords.Values
                    .Select(rec => new PluginAuthRecord
                    {
                        AssemblyName = rec.AssemblyName,
                        PluginName = rec.PluginName,
                        PluginAuthor = rec.PluginAuthor,
                        PluginVersion = rec.PluginVersion,
                        Allowed = rec.Allowed,
                        Disabled = rec.Disabled,
                        UpdatedAtUtc = rec.UpdatedAtUtc
                    })
                    .OrderBy(r => r.PluginName ?? r.AssemblyName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        public void UpsertAuthRecord(PluginAuthRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.AssemblyName)) return;
            lock (_lock)
            {
                record.UpdatedAtUtc = DateTime.UtcNow;
                _authRecords[record.AssemblyName] = record;
                SaveAuthInternal();
            }

            AuthChanged?.Invoke();
        }

        public void RemoveAuthRecord(string assemblyName)
        {
            if (string.IsNullOrWhiteSpace(assemblyName)) return;
            bool removed;
            lock (_lock)
            {
                removed = _authRecords.Remove(assemblyName);
                if (removed) SaveAuthInternal();
            }

            if (removed)
                AuthChanged?.Invoke();
        }

        private static string NormalizeBiliDomain(string domain)
        {
            if (string.IsNullOrWhiteSpace(domain)) return ".bilibili.com";
            string d = domain.Trim().ToLowerInvariant();
            if (d.EndsWith("bilibili.com")) return ".bilibili.com";
            return d;
        }

        private void LoadAccountInternal()
        {
            try
            {
                if (!File.Exists(_accountFile))
                {
                    _account = new AccountData();
                    return;
                }

                byte[] protectedBytes = File.ReadAllBytes(_accountFile);
                byte[] plainBytes = ProtectedData.Unprotect(protectedBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
                string json = Encoding.UTF8.GetString(plainBytes);
                _account = JsonConvert.DeserializeObject<AccountData>(json) ?? new AccountData();
                if (_account.Cookies == null) _account.Cookies = new List<StoredCookie>();
            }
            catch
            {
                _account = new AccountData();
            }
        }

        private void SaveAccountInternal()
        {
            try
            {
                Directory.CreateDirectory(_accountDir);
                string json = JsonConvert.SerializeObject(_account, Formatting.None);
                byte[] plainBytes = Encoding.UTF8.GetBytes(json);
                byte[] protectedBytes = ProtectedData.Protect(plainBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(_accountFile, protectedBytes);
            }
            catch
            {
                // Avoid crashing host app if disk write fails.
            }
        }

        private void LoadAuthInternal()
        {
            try
            {
                if (!File.Exists(_authFile))
                {
                    _authRecords = new Dictionary<string, PluginAuthRecord>(StringComparer.OrdinalIgnoreCase);
                    return;
                }

                string json = File.ReadAllText(_authFile, Encoding.UTF8);
                var list = JsonConvert.DeserializeObject<List<PluginAuthRecord>>(json) ?? new List<PluginAuthRecord>();
                _authRecords = new Dictionary<string, PluginAuthRecord>(StringComparer.OrdinalIgnoreCase);
                foreach (var rec in list)
                {
                    if (!string.IsNullOrWhiteSpace(rec?.AssemblyName))
                        _authRecords[rec.AssemblyName] = rec;
                }
            }
            catch
            {
                _authRecords = new Dictionary<string, PluginAuthRecord>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private void SaveAuthInternal()
        {
            try
            {
                Directory.CreateDirectory(_baseDir);
                string json = JsonConvert.SerializeObject(_authRecords.Values.ToList(), Formatting.Indented);
                File.WriteAllText(_authFile, json, Encoding.UTF8);
            }
            catch
            {
                // Avoid crashing host app if disk write fails.
            }
        }
    }
}
