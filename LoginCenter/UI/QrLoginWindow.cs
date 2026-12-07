using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using LoginCenter.Services;
using LoginCenter.Utils;

namespace LoginCenter.UI
{
    internal sealed class QrLoginWindow : Window
    {
        private readonly Image _qrImage;
        private readonly TextBlock _statusText;
        private readonly Button _refreshButton;
        private readonly DispatcherTimer _pollTimer;

        private string _currentQrCodeKey;
        private bool _isBusy;
        private bool _isPolling;
        private bool _isClosed;

        public QrLoginWindow()
        {
            Title = "B站扫码登录 - 登录中心";
            Width = 360;
            Height = 450;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.White;

            var root = new Grid { Margin = new Thickness(20) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var titleBlock = new TextBlock
            {
                Text = "请使用哔哩哔哩手机客户端扫码登录",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12),
                Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22))
            };
            Grid.SetRow(titleBlock, 0);
            root.Children.Add(titleBlock);

            var border = new Border
            {
                Width = 260,
                Height = 260,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xDC, 0xDF, 0xE6)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Background = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6)
            };

            _qrImage = new Image
            {
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(_qrImage, BitmapScalingMode.NearestNeighbor);
            border.Child = _qrImage;
            Grid.SetRow(border, 1);
            root.Children.Add(border);

            _statusText = new TextBlock
            {
                Text = "正在获取登录二维码...",
                FontSize = 13,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 12),
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55))
            };
            Grid.SetRow(_statusText, 2);
            root.Children.Add(_statusText);

            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _refreshButton = new Button
            {
                Content = "刷新二维码",
                Width = 110,
                Height = 32,
                Margin = new Thickness(0, 0, 12, 0)
            };
            _refreshButton.Click += async (s, e) => await LoadQrCodeAsync();
            buttonPanel.Children.Add(_refreshButton);

            var cancelButton = new Button
            {
                Content = "取消",
                Width = 80,
                Height = 32
            };
            cancelButton.Click += (s, e) => Close();
            buttonPanel.Children.Add(cancelButton);

            Grid.SetRow(buttonPanel, 3);
            root.Children.Add(buttonPanel);

            Content = root;

            _pollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            _pollTimer.Tick += PollTimer_Tick;

            Loaded += async (s, e) => await LoadQrCodeAsync();
            Closed += (s, e) =>
            {
                _isClosed = true;
                _pollTimer.Stop();
            };
        }

        private async Task LoadQrCodeAsync()
        {
            if (_isBusy || _isClosed) return;
            _isBusy = true;
            _pollTimer.Stop();
            _currentQrCodeKey = null;
            _refreshButton.IsEnabled = false;
            _qrImage.Source = null;
            SetStatus("正在获取登录二维码...", isError: false);

            try
            {
                var result = await BilibiliClient.Instance.GenerateQrCodeAsync();
                if (_isClosed) return;

                if (!result.Success)
                {
                    SetStatus("获取二维码失败：" + result.ErrorMessage, isError: true);
                    return;
                }

                var qr = QrCode.EncodeText(result.Url, QrCode.Ecc.Medium);
                var bmp = qr.ToBitmapSource(pixelsPerModule: 8, borderModules: 4);

                _currentQrCodeKey = result.QrCodeKey;
                _qrImage.Source = bmp;
                SetStatus("请使用哔哩哔哩手机客户端扫描二维码", isError: false);
                _pollTimer.Start();
            }
            catch (Exception ex)
            {
                if (!_isClosed)
                    SetStatus("生成二维码失败：" + ex.Message, isError: true);
            }
            finally
            {
                _isBusy = false;
                if (!_isClosed)
                    _refreshButton.IsEnabled = true;
            }
        }

        private async void PollTimer_Tick(object sender, EventArgs e)
        {
            if (_isClosed || _isPolling || string.IsNullOrEmpty(_currentQrCodeKey))
                return;

            _isPolling = true;
            try
            {
                string key = _currentQrCodeKey;
                var result = await BilibiliClient.Instance.PollQrCodeAsync(key);
                if (_isClosed || key != _currentQrCodeKey)
                    return;

                switch (result.State)
                {
                    case QrPollState.WaitingScan:
                        SetStatus("请使用哔哩哔哩手机客户端扫描二维码", isError: false);
                        break;

                    case QrPollState.ScannedWaitingConfirm:
                        SetStatus("已扫码，请在手机端点击“确认登录”", isError: false, highlight: true);
                        break;

                    case QrPollState.Expired:
                        _pollTimer.Stop();
                        SetStatus("二维码已失效，请点击“刷新二维码”重试", isError: true);
                        break;

                    case QrPollState.Success:
                        _pollTimer.Stop();
                        _refreshButton.IsEnabled = false;
                        SetStatus("登录成功，正在保存账号信息...", isError: false, highlight: true);
                        await BilibiliClient.Instance.CompleteQrLoginAsync(result);
                        if (_isClosed) return;

                        LoginCenterMain.Instance?.Log("扫码登录成功！");
                        DialogResult = true;
                        Close();
                        break;

                    default:
                        // Keep UI responsive and do not crash on transient network/API errors
                        SetStatus(result.Message ?? "状态查询失败，将自动重试", isError: true);
                        break;
                }
            }
            catch (Exception ex)
            {
                if (!_isClosed)
                    SetStatus("轮询异常（已拦截防闪退）：" + ex.Message, isError: true);
            }
            finally
            {
                _isPolling = false;
            }
        }

        private void SetStatus(string text, bool isError, bool highlight = false)
        {
            _statusText.Text = text;
            if (isError)
                _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x30, 0x25));
            else if (highlight)
                _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0x89, 0x7B));
            else
                _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55));
        }
    }
}
