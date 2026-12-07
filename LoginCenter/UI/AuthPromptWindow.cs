using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BilibiliDM_PluginFramework;
using LoginCenter.API;

namespace LoginCenter.UI
{
    internal sealed class AuthPromptWindow : Window
    {
        private readonly DispatcherTimer _timer;
        private readonly TextBlock _countdownText;
        private int _secondsLeft = 30;

        public AuthorizationResult Result { get; private set; } = AuthorizationResult.Failure;

        public AuthPromptWindow(DMPlugin plugin)
        {
            Title = "插件账号授权请求 - 登录中心";
            Width = 420;
            Height = 240;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = Brushes.White;

            string pluginName = plugin?.PluginName ?? "未知插件";
            string pluginVer = plugin?.PluginVer ?? "";
            string pluginAuth = plugin?.PluginAuth ?? "未知作者";
            string asmName = plugin?.GetType().Assembly.GetName().Name ?? "";

            var root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new TextBlock
            {
                Text = "有插件请求使用您的 B站 账号",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var detail = new TextBlock
            {
                Text = $"插件名称：{pluginName}\n插件版本：{pluginVer}\n插件作者：{pluginAuth}\n程序集：{asmName}\n\n是否允许该插件使用登录中心保存的 B站 登录凭据？",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                LineHeight = 20
            };
            Grid.SetRow(detail, 1);
            root.Children.Add(detail);

            _countdownText = new TextBlock
            {
                Text = $"请在 {_secondsLeft} 秒内选择...",
                FontSize = 12,
                Foreground = Brushes.Gray,
                Margin = new Thickness(0, 6, 0, 10)
            };
            Grid.SetRow(_countdownText, 2);
            root.Children.Add(_countdownText);

            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var allowBtn = new Button
            {
                Content = "允许",
                Width = 84,
                Height = 30,
                Margin = new Thickness(0, 0, 8, 0),
                IsDefault = true
            };
            allowBtn.Click += (s, e) =>
            {
                Result = AuthorizationResult.Success;
                Close();
            };
            btnPanel.Children.Add(allowBtn);

            var denyBtn = new Button
            {
                Content = "拒绝",
                Width = 84,
                Height = 30,
                Margin = new Thickness(0, 0, 8, 0),
                IsCancel = true
            };
            denyBtn.Click += (s, e) =>
            {
                Result = AuthorizationResult.Failure;
                Close();
            };
            btnPanel.Children.Add(denyBtn);

            var disableBtn = new Button
            {
                Content = "永久禁止",
                Width = 88,
                Height = 30
            };
            disableBtn.Click += (s, e) =>
            {
                Result = AuthorizationResult.Disabled;
                Close();
            };
            btnPanel.Children.Add(disableBtn);

            Grid.SetRow(btnPanel, 3);
            root.Children.Add(btnPanel);

            Content = root;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (s, e) =>
            {
                _secondsLeft--;
                if (_secondsLeft <= 0)
                {
                    _timer.Stop();
                    Result = AuthorizationResult.Timeout;
                    Close();
                }
                else
                {
                    _countdownText.Text = $"请在 {_secondsLeft} 秒内选择...";
                }
            };
            _timer.Start();

            Closed += (s, e) => _timer.Stop();
        }
    }
}
