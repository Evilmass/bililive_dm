using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using BilibiliDM_PluginFramework;
using LoginCenter.API;
using Newtonsoft.Json.Linq;

namespace SendDanmaku
{
    internal sealed class SafeAPI
    {
        public SafeAPI()
        {
            LoginCenterAPI.checkAuthorization();
        }

        public Task<AuthorizationResult> doAuth(DMPlugin plugin)
        {
            return LoginCenterAPI.doAuthorization(plugin);
        }

        public Task<string> send(int roomid, string msg, int color = 16777215, int mode = 1, int rnd = -1, int fontsize = 25)
        {
            return LoginCenterAPI.trySendMessage(roomid, msg, color, mode, rnd, fontsize);
        }
    }

    public class SendDanmakuMain : DMPlugin
    {
        internal static SendDanmakuMain self;
        internal static SafeAPI api;
        private static SendToolbar bar;

        public SendDanmakuMain()
        {
            if (self != null)
                throw new InvalidOperationException("SendDanmakuMain cannot be instantiated twice.");

            self = this;
            PluginName = "弹幕发送";
            PluginDesc = "在弹幕姬中快速发送弹幕（兼容修复版）";
            PluginAuth = "宅急送队长 (兼容修复版)";
            PluginCont = "本地修复版";
            PluginVer = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        }

        public override void Inited()
        {
            try
            {
                api = new SafeAPI();
            }
            catch
            {
                Log("需要安装“登录中心”才能使用");
                return;
            }

            try
            {
                hackGUI();
            }
            catch (Exception ex)
            {
                Log("初始化发送栏界面失败：" + ex.Message);
            }
        }

        public override void Start()
        {
            MessageBox.Show("此插件不需要启用就可以运行", "弹幕发送", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        public override void Admin()
        {
            MessageBox.Show("请在弹幕姬界面操作", "弹幕发送", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void hackGUI()
        {
            var mainWindow = Application.Current?.MainWindow;
            if (mainWindow == null) return;

            var logControl = mainWindow.FindName("Log") as ItemsControl;
            if (logControl == null) return;

            var tabItem = logControl.Parent as TabItem;
            if (tabItem == null) return;

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            bar = new SendToolbar();
            Grid.SetRow(bar, 1);

            tabItem.Content = grid;
            grid.Children.Add(logControl);
            grid.Children.Add(bar);
        }

        internal static void log(string text)
        {
            self?.Log(text);
        }
    }

    internal sealed class SendToolbar : UserControl
    {
        private int _historyIndex;
        private readonly List<string> _history = new List<string> { string.Empty };
        private readonly TextBox _input;
        private readonly Run _countRun;

        public SendToolbar()
        {
            var outerBorder = new Border
            {
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Black
            };

            var grid = new Grid { Margin = new Thickness(2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBlock
            {
                Text = "发送弹幕：",
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 0);
            grid.Children.Add(label);

            _input = new TextBox
            {
                AcceptsReturn = true,
                Height = 22,
                VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _input.TextChanged += Input_TextChanged;
            _input.KeyUp += Input_KeyUp;
            Grid.SetColumn(_input, 1);
            grid.Children.Add(_input);

            _countRun = new Run("0");
            var countBlock = new TextBlock
            {
                Margin = new Thickness(5, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            countBlock.Inlines.Add(new Run("( "));
            countBlock.Inlines.Add(_countRun);
            countBlock.Inlines.Add(new Run(" )"));
            Grid.SetColumn(countBlock, 2);
            grid.Children.Add(countBlock);

            var authButton = new Button
            {
                Content = "申请授权",
                Width = 70,
                Margin = new Thickness(5, 1, 5, 1)
            };
            authButton.Click += AuthButton_Click;
            Grid.SetColumn(authButton, 3);
            grid.Children.Add(authButton);

            var credit = new TextBlock
            {
                Text = "此功能由“弹幕发送”插件提供",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(credit, 4);
            grid.Children.Add(credit);

            outerBorder.Child = grid;
            Content = outerBorder;
        }

        private async void AuthButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (SendDanmakuMain.api == null)
                {
                    SendDanmakuMain.log("需要安装“登录中心”才能使用");
                    return;
                }

                var result = await SendDanmakuMain.api.doAuth(SendDanmakuMain.self);
                switch (result)
                {
                    case AuthorizationResult.Success:
                        SendDanmakuMain.log("插件已经被允许使用B站账号！");
                        break;
                    case AuthorizationResult.Failure:
                        SendDanmakuMain.log("授权失败，用户拒绝");
                        break;
                    case AuthorizationResult.Disabled:
                        SendDanmakuMain.log("权限被禁用，请到“登录中心”插件启用授权");
                        break;
                    case AuthorizationResult.Timeout:
                        SendDanmakuMain.log("授权失败，用户未操作超时");
                        break;
                }
            }
            catch (Exception ex)
            {
                SendDanmakuMain.log("授权请求异常：" + ex.Message);
            }
        }

        private void Input_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Up)
            {
                _historyIndex++;
                if (_historyIndex > _history.Count) _historyIndex = _history.Count;
                _input.Text = _history[_history.Count - _historyIndex];
                _input.CaretIndex = _input.Text.Length;
            }
            else if (e.Key == Key.Down)
            {
                _historyIndex--;
                if (_historyIndex < 0) _historyIndex = 0;
                _input.Text = _historyIndex == 0 ? string.Empty : _history[_history.Count - _historyIndex];
                _input.CaretIndex = _input.Text.Length;
            }
        }

        private void AddToHistory(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            while (_history.Count >= 10)
                _history.RemoveAt(0);
            _history.Add(text);
        }

        private async void Input_TextChanged(object sender, TextChangedEventArgs e)
        {
            try
            {
                if (_input.Text.Contains("\n"))
                {
                    string text = _input.Text.Replace("\r", string.Empty).Replace("\n", string.Empty);
                    _input.Text = string.Empty;
                    _historyIndex = 0;
                    if (string.IsNullOrWhiteSpace(text))
                        return;

                    AddToHistory(text);

                    var roomId = SendDanmakuMain.self?.RoomId;
                    if (!roomId.HasValue)
                    {
                        SendDanmakuMain.log("还未连接直播间！");
                        return;
                    }

                    string response;
                    try
                    {
                        response = await SendDanmakuMain.api.send(roomId.Value, text);
                    }
                    catch (PluginNotAuthorizedException)
                    {
                        SendDanmakuMain.log("插件未被授权使用B站账号");
                        return;
                    }

                    if (string.IsNullOrWhiteSpace(response))
                    {
                        SendDanmakuMain.log("网络错误，请重试");
                        return;
                    }

                    try
                    {
                        var json = JObject.Parse(response);
                        string msg = (json["msg"] ?? json["message"])?.ToString() ?? string.Empty;
                        int code = json["code"]?.Value<int>() ?? 0;
                        if (code != 0 || (!string.IsNullOrEmpty(msg) && !string.Equals(msg, "ok", StringComparison.OrdinalIgnoreCase)))
                        {
                            SendDanmakuMain.log("服务器返回：" + (string.IsNullOrEmpty(msg) ? $"code={code}" : msg));
                        }
                    }
                    catch
                    {
                        SendDanmakuMain.log("服务器返回异常响应");
                    }
                }
            }
            catch (Exception ex)
            {
                SendDanmakuMain.log("发送弹幕出错：" + ex.Message);
            }
            finally
            {
                _countRun.Text = _input.Text.Length.ToString();
            }
        }
    }
}
