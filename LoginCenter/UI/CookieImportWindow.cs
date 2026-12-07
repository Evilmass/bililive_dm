using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LoginCenter.Services;

namespace LoginCenter.UI
{
    internal sealed class CookieImportWindow : Window
    {
        private readonly TextBox _cookieBox;
        private readonly TextBlock _statusText;
        private readonly Button _importButton;

        public CookieImportWindow()
        {
            Title = "手动导入 Cookie - 登录中心";
            Width = 520;
            Height = 320;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.White;

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var hint = new TextBlock
            {
                Text = "请粘贴从浏览器复制的 B站 Cookie（至少需包含 SESSDATA 和 bili_jct）：",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                FontSize = 13
            };
            Grid.SetRow(hint, 0);
            root.Children.Add(hint);

            _cookieBox = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(6)
            };
            Grid.SetRow(_cookieBox, 1);
            root.Children.Add(_cookieBox);

            _statusText = new TextBlock
            {
                Text = string.Empty,
                Margin = new Thickness(0, 8, 0, 8),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66))
            };
            Grid.SetRow(_statusText, 2);
            root.Children.Add(_statusText);

            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            _importButton = new Button
            {
                Content = "验证并导入",
                Width = 100,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0)
            };
            _importButton.Click += ImportButton_Click;
            btnPanel.Children.Add(_importButton);

            var cancelBtn = new Button
            {
                Content = "取消",
                Width = 76,
                Height = 30
            };
            cancelBtn.Click += (s, e) => Close();
            btnPanel.Children.Add(cancelBtn);

            Grid.SetRow(btnPanel, 3);
            root.Children.Add(btnPanel);

            Content = root;
        }

        private async void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            string raw = _cookieBox.Text;
            if (string.IsNullOrWhiteSpace(raw))
            {
                _statusText.Foreground = Brushes.Crimson;
                _statusText.Text = "请输入 Cookie 内容。";
                return;
            }

            _importButton.IsEnabled = false;
            _statusText.Foreground = Brushes.DimGray;
            _statusText.Text = "正在解析并验证登录状态...";

            var previous = AccountStore.Instance.GetAccountSnapshot();
            try
            {
                if (!AccountStore.Instance.ImportRawCookieHeader(raw) || !AccountStore.Instance.HasLoginCookies())
                {
                    RestoreSnapshot(previous);
                    _statusText.Foreground = Brushes.Crimson;
                    _statusText.Text = "未检测到有效的 SESSDATA 和 bili_jct，请检查粘贴内容。";
                    return;
                }

                await BilibiliClient.Instance.EnsureBuvidCookiesAsync();
                var nav = await BilibiliClient.Instance.GetNavUserInfoAsync();
                if (!nav.IsLoggedIn)
                {
                    RestoreSnapshot(previous);
                    _statusText.Foreground = Brushes.Crimson;
                    _statusText.Text = "Cookie 验证失败（未登录或已失效）：" + nav.ErrorMessage;
                    return;
                }

                AccountStore.Instance.UpdateUserProfile(nav.Uid, nav.UserName);
                LoginCenterMain.Instance?.Log($"Cookie 导入成功：{nav.UserName} (UID: {nav.Uid})");
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                RestoreSnapshot(previous);
                _statusText.Foreground = Brushes.Crimson;
                _statusText.Text = "导入失败：" + ex.Message;
            }
            finally
            {
                _importButton.IsEnabled = true;
            }
        }

        private static void RestoreSnapshot(AccountData previous)
        {
            if (previous != null && previous.Cookies != null && previous.Cookies.Count > 0)
                AccountStore.Instance.SetLoginResult(previous.Cookies, previous.RefreshToken, previous.Uid, previous.UserName);
            else
                AccountStore.Instance.ClearAccount();
        }
    }
}
