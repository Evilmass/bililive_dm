using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using LoginCenter.Services;

namespace LoginCenter.UI
{
    internal sealed class PluginAuthDisplayItem
    {
        public string AssemblyName { get; set; }
        public string PluginName { get; set; }
        public string PluginAuthor { get; set; }
        public string PluginVersion { get; set; }
        public string StatusText { get; set; }
    }

    internal sealed class AdminWindow : Window
    {
        private readonly TextBlock _accountStatusText;
        private readonly TextBlock _accountDetailText;
        private readonly Button _qrLoginBtn;
        private readonly Button _cookieImportBtn;
        private readonly Button _refreshBtn;
        private readonly Button _logoutBtn;
        private readonly DataGrid _pluginGrid;
        private readonly ObservableCollection<PluginAuthDisplayItem> _pluginItems =
            new ObservableCollection<PluginAuthDisplayItem>();

        private bool _isClosed;

        public AdminWindow()
        {
            Title = "登录中心 管理 (兼容修复版 v1.2.4)";
            Width = 600;
            Height = 470;
            MinWidth = 540;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF8, 0xFA));

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // --- Account Card ---
            var accountCard = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xE4, 0xEC)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var accountStack = new StackPanel();
            accountStack.Children.Add(new TextBlock
            {
                Text = "B站账号状态",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });

            _accountStatusText = new TextBlock
            {
                Text = "正在检测登录状态...",
                FontSize = 14,
                Margin = new Thickness(0, 0, 0, 4)
            };
            accountStack.Children.Add(_accountStatusText);

            _accountDetailText = new TextBlock
            {
                Text = string.Empty,
                FontSize = 12,
                Foreground = Brushes.Gray,
                Margin = new Thickness(0, 0, 0, 12)
            };
            accountStack.Children.Add(_accountDetailText);

            var actionPanel = new WrapPanel();

            _qrLoginBtn = CreateActionButton("扫码登录", isPrimary: true);
            _qrLoginBtn.Click += QrLoginBtn_Click;
            actionPanel.Children.Add(_qrLoginBtn);

            _cookieImportBtn = CreateActionButton("手动导入 Cookie", isPrimary: false);
            _cookieImportBtn.Click += CookieImportBtn_Click;
            actionPanel.Children.Add(_cookieImportBtn);

            _refreshBtn = CreateActionButton("刷新状态", isPrimary: false);
            _refreshBtn.Click += async (s, e) => await RefreshAccountStatusAsync();
            actionPanel.Children.Add(_refreshBtn);

            _logoutBtn = CreateActionButton("退出登录", isPrimary: false);
            _logoutBtn.Click += LogoutBtn_Click;
            actionPanel.Children.Add(_logoutBtn);

            accountStack.Children.Add(actionPanel);
            accountCard.Child = accountStack;
            Grid.SetRow(accountCard, 0);
            root.Children.Add(accountCard);

            // --- Plugin Authorization Card ---
            var authCard = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xE4, 0xEC)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14)
            };

            var authGrid = new Grid();
            authGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            authGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            authGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            authGrid.Children.Add(new TextBlock
            {
                Text = "插件授权管理（选中下方插件可一键允许或禁止其使用B站账号）",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            });

            _pluginGrid = new DataGrid
            {
                ItemsSource = _pluginItems,
                AutoGenerateColumns = false,
                IsReadOnly = true,
                SelectionMode = DataGridSelectionMode.Single,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xDC, 0xDF, 0xE6))
            };
            _pluginGrid.Columns.Add(new DataGridTextColumn { Header = "插件名称", Binding = new Binding("PluginName"), Width = 140 });
            _pluginGrid.Columns.Add(new DataGridTextColumn { Header = "程序集", Binding = new Binding("AssemblyName"), Width = 140 });
            _pluginGrid.Columns.Add(new DataGridTextColumn { Header = "作者", Binding = new Binding("PluginAuthor"), Width = 120 });
            _pluginGrid.Columns.Add(new DataGridTextColumn { Header = "授权状态", Binding = new Binding("StatusText"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            Grid.SetRow(_pluginGrid, 1);
            authGrid.Children.Add(_pluginGrid);

            var authBtnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };

            var allowBtn = CreateActionButton("允许授权", isPrimary: false);
            allowBtn.Click += (s, e) => UpdateSelectedPluginAuth(allowed: true, disabled: false);
            authBtnPanel.Children.Add(allowBtn);

            var disableBtn = CreateActionButton("禁止访问", isPrimary: false);
            disableBtn.Click += (s, e) => UpdateSelectedPluginAuth(allowed: false, disabled: true);
            authBtnPanel.Children.Add(disableBtn);

            var clearBtn = CreateActionButton("重置授权", isPrimary: false);
            clearBtn.Click += (s, e) => RemoveSelectedPluginAuth();
            authBtnPanel.Children.Add(clearBtn);

            Grid.SetRow(authBtnPanel, 2);
            authGrid.Children.Add(authBtnPanel);

            authCard.Child = authGrid;
            Grid.SetRow(authCard, 1);
            root.Children.Add(authCard);

            // --- Footer ---
            var footer = new TextBlock
            {
                Text = "已升级至 B站新版 Web 扫码登录接口（x/passport-login/web/qrcode），完整兼容原版 LoginCenter.API。",
                FontSize = 11,
                Foreground = Brushes.Gray,
                Margin = new Thickness(2, 10, 0, 0)
            };
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Content = root;

            AccountStore.Instance.AccountChanged += OnStoreChanged;
            AccountStore.Instance.AuthChanged += OnStoreChanged;

            Loaded += async (s, e) =>
            {
                ReloadPluginList();
                await RefreshAccountStatusAsync();
            };

            Closed += (s, e) =>
            {
                _isClosed = true;
                AccountStore.Instance.AccountChanged -= OnStoreChanged;
                AccountStore.Instance.AuthChanged -= OnStoreChanged;
            };
        }

        private static Button CreateActionButton(string text, bool isPrimary)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(14, 5, 14, 5),
                Margin = new Thickness(0, 0, 8, 4),
                MinWidth = 86,
                Height = 30
            };
            if (isPrimary)
            {
                btn.Background = new SolidColorBrush(Color.FromRgb(0x00, 0xA1, 0xD6));
                btn.Foreground = Brushes.White;
                btn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x91, 0xC2));
                btn.FontWeight = FontWeights.SemiBold;
            }
            return btn;
        }

        private void OnStoreChanged()
        {
            if (_isClosed) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosed) return;
                ReloadPluginList();
                RenderLocalAccountSnapshot();
            }));
        }

        private void RenderLocalAccountSnapshot()
        {
            var snap = AccountStore.Instance.GetAccountSnapshot();
            if (!AccountStore.Instance.HasLoginCookies())
            {
                _accountStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
                _accountStatusText.Text = "未登录";
                _accountDetailText.Text = "点击“扫码登录”使用哔哩哔哩手机客户端扫码即可登录。";
            }
            else if (!string.IsNullOrEmpty(snap.UserName))
            {
                _accountStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
                _accountStatusText.Text = $"已登录：{snap.UserName} (UID: {snap.Uid})";
                _accountDetailText.Text = $"已保存 {snap.Cookies.Count} 项 Cookie，更新时间：{snap.UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
            }
            else
            {
                _accountStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0));
                _accountStatusText.Text = "已保存登录凭据（正在获取用户信息...）";
                _accountDetailText.Text = $"已保存 {snap.Cookies.Count} 项 Cookie";
            }
        }

        private async Task RefreshAccountStatusAsync()
        {
            if (_isClosed) return;
            _refreshBtn.IsEnabled = false;
            RenderLocalAccountSnapshot();

            try
            {
                if (!AccountStore.Instance.HasLoginCookies())
                    return;

                await BilibiliClient.Instance.EnsureBuvidCookiesAsync();
                var nav = await BilibiliClient.Instance.GetNavUserInfoAsync();
                if (_isClosed) return;

                if (nav.IsLoggedIn)
                {
                    AccountStore.Instance.UpdateUserProfile(nav.Uid, nav.UserName);
                    RenderLocalAccountSnapshot();
                }
                else
                {
                    _accountStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0x51, 0x00));
                    _accountStatusText.Text = "登录凭据已失效或未登录";
                    _accountDetailText.Text = $"服务器返回：{nav.ErrorMessage}（请点击“扫码登录”重新登录）";
                }
            }
            catch (Exception ex)
            {
                if (!_isClosed)
                    _accountDetailText.Text = "检测状态出错：" + ex.Message;
            }
            finally
            {
                if (!_isClosed)
                    _refreshBtn.IsEnabled = true;
            }
        }

        private async void QrLoginBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var win = new QrLoginWindow { Owner = this };
                bool? ok = win.ShowDialog();
                if (ok == true)
                {
                    await RefreshAccountStatusAsync();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开扫码登录窗口失败：" + ex.Message, "登录中心", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void CookieImportBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var win = new CookieImportWindow { Owner = this };
                bool? ok = win.ShowDialog();
                if (ok == true)
                {
                    await RefreshAccountStatusAsync();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开导入窗口失败：" + ex.Message, "登录中心", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LogoutBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!AccountStore.Instance.HasLoginCookies())
            {
                MessageBox.Show(this, "当前尚未登录账号。", "登录中心", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(this, "确定要清除本地保存的 B站 登录信息吗？", "退出登录",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                AccountStore.Instance.ClearAccount();
                RenderLocalAccountSnapshot();
                LoginCenterMain.Instance?.Log("已退出当前 B站 账号。");
            }
        }

        private void ReloadPluginList()
        {
            var merged = new Dictionary<string, PluginAuthDisplayItem>(StringComparer.OrdinalIgnoreCase);

            foreach (var rec in AccountStore.Instance.GetAllAuthRecords())
            {
                merged[rec.AssemblyName] = new PluginAuthDisplayItem
                {
                    AssemblyName = rec.AssemblyName,
                    PluginName = string.IsNullOrWhiteSpace(rec.PluginName) ? rec.AssemblyName : rec.PluginName,
                    PluginAuthor = rec.PluginAuthor ?? "",
                    PluginVersion = rec.PluginVersion ?? "",
                    StatusText = rec.Disabled ? "已禁止" : (rec.Allowed ? "已授权" : "未授权")
                };
            }

            foreach (var plugin in AuthManager.GetLoadedHostPlugins())
            {
                string asmName = plugin.GetType().Assembly.GetName().Name;
                if (!merged.ContainsKey(asmName))
                {
                    merged[asmName] = new PluginAuthDisplayItem
                    {
                        AssemblyName = asmName,
                        PluginName = string.IsNullOrWhiteSpace(plugin.PluginName) ? asmName : plugin.PluginName,
                        PluginAuthor = plugin.PluginAuth ?? "",
                        PluginVersion = plugin.PluginVer ?? "",
                        StatusText = "未授权"
                    };
                }
            }

            _pluginItems.Clear();
            foreach (var item in merged.Values.OrderBy(i => i.PluginName, StringComparer.OrdinalIgnoreCase))
            {
                _pluginItems.Add(item);
            }
        }

        private void UpdateSelectedPluginAuth(bool allowed, bool disabled)
        {
            var selected = _pluginGrid.SelectedItem as PluginAuthDisplayItem;
            if (selected == null)
            {
                MessageBox.Show(this, "请先在列表中选择一个插件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            AccountStore.Instance.UpsertAuthRecord(new PluginAuthRecord
            {
                AssemblyName = selected.AssemblyName,
                PluginName = selected.PluginName,
                PluginAuthor = selected.PluginAuthor,
                PluginVersion = selected.PluginVersion,
                Allowed = allowed,
                Disabled = disabled
            });
            ReloadPluginList();
        }

        private void RemoveSelectedPluginAuth()
        {
            var selected = _pluginGrid.SelectedItem as PluginAuthDisplayItem;
            if (selected == null)
            {
                MessageBox.Show(this, "请先在列表中选择一个插件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            AccountStore.Instance.RemoveAuthRecord(selected.AssemblyName);
            ReloadPluginList();
        }
    }
}
