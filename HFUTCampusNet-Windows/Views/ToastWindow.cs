using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace HFUTCampusNet;

/// <summary>
/// 右下角轻量提示浮窗：无边框、不抢焦点、约 4 秒后自动淡出，点击可立即关闭。
///
/// 为什么不直接用托盘气球提示（NotifyIcon.ShowBalloonTip）：
/// 气球提示会被系统静默吞掉——关闭“通知和操作”、开启专注助手、资源管理器重启、
/// 或通知设置里禁用了本应用，用户就什么都看不到，而且程序拿不到任何失败信号。
/// “校园网已自动重连”属于必须让用户知道的状态变化，所以走自绘浮窗。
/// </summary>
public sealed class ToastWindow
{
    private const double EdgeMargin = 16;
    private static ToastWindow? _instance;

    /// <summary>
    /// 诊断钩子：由 CampusNetworkClient 注入（写 network.log），
    /// 便于区分“根本没发通知”和“发了但系统把它吞了”。
    /// </summary>
    public static Action<string>? Log { get; set; }

    private readonly Window _window;
    private readonly Border _card;
    private readonly TextBlock _titleText;
    private readonly TextBlock _bodyText;
    private readonly DispatcherTimer _timer;

    private ToastWindow()
    {
        _titleText = new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };

        _bodyText = new TextBlock
        {
            FontSize = 12,
            LineHeight = 18,
            Margin = new Thickness(0, 5, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };

        var stack = new StackPanel();
        stack.Children.Add(_titleText);
        stack.Children.Add(_bodyText);

        _card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 13, 16, 14),
            Effect = new DropShadowEffect
            {
                BlurRadius = 18,
                ShadowDepth = 3,
                Direction = 270,
                Opacity = 0.22,
                Color = Colors.Black
            },
            Child = stack
        };

        _window = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = true,
            ResizeMode = ResizeMode.NoResize,
            // 关键：不激活窗口，用户正在打字/玩游戏时不会被打断，也不会抢走焦点
            ShowActivated = false,
            Focusable = false,
            Width = 360,
            SizeToContent = SizeToContent.Height,
            Content = _card
        };
        _window.MouseLeftButtonUp += (_, _) => Dismiss();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        _timer.Tick += (_, _) => Dismiss();
    }

    /// <summary>在 UI 线程弹出提示；连续调用时复用同一个浮窗并刷新内容与计时。</summary>
    public static void Show(string title, string body)
    {
        AppEvents.InvokeOnUI(() =>
        {
            try
            {
                _instance ??= new ToastWindow();
                _instance.ShowCore(title, body);
            }
            catch
            {
                // 浮窗自身失败不应影响主流程（例如桌面会话异常）
            }
        });
    }

    private void ShowCore(string title, string body)
    {
        try
        {
            // 主题可能被用户临时切换过，每次弹出都按当前主题刷新配色
            _card.Background = ThemeManager.Shared.CardBackground;
            _card.BorderBrush = ThemeManager.Shared.CardBorderBrush;
            _titleText.Foreground = ThemeManager.Shared.TextPrimary;
            _bodyText.Foreground = ThemeManager.Shared.TextSecondary;

            _titleText.Text = title ?? string.Empty;
            _bodyText.Text = body ?? string.Empty;
            _bodyText.Visibility = string.IsNullOrWhiteSpace(body) ? Visibility.Collapsed : Visibility.Visible;

            _timer.Stop();
            var gen = ++_animGen;

            // 先以透明显示并完成布局，量出真实高度后再定位，避免先闪在屏幕左上角
            _window.Opacity = 0;
            if (!_window.IsVisible) _window.Show();
            _window.UpdateLayout();

            var area = SystemParameters.WorkArea;
            var height = Math.Max(_window.ActualHeight, 60);
            _window.Left = area.Right - _window.Width - EdgeMargin;
            _window.Top = area.Bottom - height - EdgeMargin;

            _window.BeginAnimation(Window.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            _window.Topmost = true;   // 其他全屏/置顶窗口可能把它压下去，重新置顶
            _timer.Start();

            Log?.Invoke($"浮窗已显示：{title} @({_window.Left:F0},{_window.Top:F0}) {_window.Width:F0}x{_window.ActualHeight:F0}");
        }
        catch (Exception ex)
        {
            Log?.Invoke($"浮窗显示失败：{ex.Message}");
            throw;
        }
    }

    private int _animGen;

    private void Dismiss()
    {
        if (!_window.IsVisible) return;
        _timer.Stop();
        var gen = ++_animGen;

        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(320));
        fade.Completed += (_, _) =>
        {
            if (gen != _animGen) return;
            try { _window.Hide(); } catch { }
        };
        _window.BeginAnimation(Window.OpacityProperty, fade);
    }
}
