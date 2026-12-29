using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;
using System.Windows.Markup;

namespace HFUTCampusNet;

/// <summary>
/// 1:1 Windows Port of MenubarQuoteCardView.swift (CampusQuotaCardView).
/// Displays Daily Free Quota (30GB) and Monthly Total Quota (200GB/400GB) progress bars
/// inside the top of the System Tray menu or History Stats window.
/// </summary>
public class CampusQuotaCardControl : Border
{
    private readonly TextBlock _dailyValueLabel;
    private readonly Border _dailyBarTrack;
    private readonly Border _dailyBarFill;

    private readonly TextBlock _monthlyTitleLabel;
    private readonly TextBlock _monthlyValueLabel;
    private readonly Border _monthlyBarTrack;
    private readonly Border _monthlyBarFill;

    private readonly TextBlock _footerLeftLabel;
    private readonly TextBlock _footerRightLabel;

    private double _dailyRatio;
    private double _monthlyRatio;

    public CampusQuotaCardControl(bool compact = false)
    {
        CornerRadius = new CornerRadius(10);
        Padding = compact ? new Thickness(12, 10, 12, 10) : new Thickness(14, 12, 14, 12);
        Margin = compact ? new Thickness(6, 4, 6, 4) : new Thickness(0);
        MinWidth = compact ? 290 : 300;
        Background = ThemeManager.Shared.IsDarkTheme
            ? new SolidColorBrush(MediaColor.FromArgb(245, 34, 36, 44))
            : new SolidColorBrush(MediaColor.FromArgb(250, 255, 255, 255));
        BorderBrush = ThemeManager.Shared.CardBorderBrush;
        BorderThickness = new Thickness(1);

        var root = new StackPanel { Orientation = Orientation.Vertical };

        // Daily section header
        var dailyHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var dailyTitle = new TextBlock
        {
            Text = "今日免费额度 (30 GB)",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        };
        _dailyValueLabel = new TextBlock
        {
            Text = "-- / 30 GB",
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(dailyTitle, Dock.Left);
        DockPanel.SetDock(_dailyValueLabel, Dock.Right);
        dailyHeader.Children.Add(dailyTitle);
        dailyHeader.Children.Add(_dailyValueLabel);
        root.Children.Add(dailyHeader);

        // Daily bar
        _dailyBarTrack = new Border
        {
            Height = 7,
            CornerRadius = new CornerRadius(3.5),
            Background = ThemeManager.Shared.IsDarkTheme
                ? new SolidColorBrush(MediaColor.FromArgb(45, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(35, 0, 0, 0)),
            Margin = new Thickness(0, 0, 0, 10),
            ClipToBounds = true
        };
        _dailyBarFill = new Border
        {
            Height = 7,
            CornerRadius = new CornerRadius(3.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0,
            Background = new SolidColorBrush(MediaColor.FromRgb(52, 199, 89))
        };
        _dailyBarTrack.Child = _dailyBarFill;
        _dailyBarTrack.SizeChanged += (_, _) => UpdateBarWidths();
        root.Children.Add(_dailyBarTrack);

        // Monthly section header
        var monthlyHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        _monthlyTitleLabel = new TextBlock
        {
            Text = "本月累计流量 (200 GB)",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        };
        _monthlyValueLabel = new TextBlock
        {
            Text = "-- / 200 GB",
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(_monthlyTitleLabel, Dock.Left);
        DockPanel.SetDock(_monthlyValueLabel, Dock.Right);
        monthlyHeader.Children.Add(_monthlyTitleLabel);
        monthlyHeader.Children.Add(_monthlyValueLabel);
        root.Children.Add(monthlyHeader);

        // Monthly bar
        _monthlyBarTrack = new Border
        {
            Height = 7,
            CornerRadius = new CornerRadius(3.5),
            Background = ThemeManager.Shared.IsDarkTheme
                ? new SolidColorBrush(MediaColor.FromArgb(45, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(35, 0, 0, 0)),
            Margin = new Thickness(0, 0, 0, 8),
            ClipToBounds = true
        };
        _monthlyBarFill = new Border
        {
            Height = 7,
            CornerRadius = new CornerRadius(3.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0,
            Background = ThemeManager.Shared.Accent
        };
        _monthlyBarTrack.Child = _monthlyBarFill;
        _monthlyBarTrack.SizeChanged += (_, _) => UpdateBarWidths();
        root.Children.Add(_monthlyBarTrack);

        // Footer row
        var footerRow = new DockPanel();
        _footerLeftLabel = new TextBlock
        {
            Text = "今日剩余 30.0 GB",
            FontSize = 10.5,
            Foreground = ThemeManager.Shared.TextMuted
        };
        _footerRightLabel = new TextBlock
        {
            Text = "点击查看详细报表 ›",
            FontSize = 10.5,
            Foreground = ThemeManager.Shared.Accent,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(_footerLeftLabel, Dock.Left);
        DockPanel.SetDock(_footerRightLabel, Dock.Right);
        footerRow.Children.Add(_footerLeftLabel);
        footerRow.Children.Add(_footerRightLabel);
        root.Children.Add(footerRow);

        Child = root;
    }

    public void UpdateQuota(double todayUsedMB, double monthUsedMB, string? balanceStr)
    {
        double todayUsedGB = Math.Max(0, todayUsedMB / 1024.0);
        const double dailyLimitGB = 30.0;
        _dailyRatio = Math.Clamp(todayUsedGB / dailyLimitGB, 0.0, 1.0);
        double todayRemainGB = Math.Max(0.0, dailyLimitGB - todayUsedGB);

        _dailyValueLabel.Text = $"{todayUsedGB:F2} / 30 GB ({_dailyRatio * 100.0:F0}%)";
        if (_dailyRatio >= 0.90)
            _dailyBarFill.Background = new SolidColorBrush(MediaColor.FromRgb(255, 69, 58));
        else if (_dailyRatio >= 0.70)
            _dailyBarFill.Background = new SolidColorBrush(MediaColor.FromRgb(255, 159, 10));
        else
            _dailyBarFill.Background = new SolidColorBrush(MediaColor.FromRgb(52, 199, 89));

        double monthUsedGB = Math.Max(0, monthUsedMB / 1024.0);
        double monthLimitGB = monthUsedGB > 200.0 ? 400.0 : 200.0;
        _monthlyRatio = Math.Clamp(monthUsedGB / monthLimitGB, 0.0, 1.0);

        _monthlyTitleLabel.Text = $"本月累计流量 ({monthLimitGB:F0} GB)";
        _monthlyValueLabel.Text = $"{monthUsedGB:F1} / {monthLimitGB:F0} GB ({_monthlyRatio * 100.0:F0}%)";
        if (_monthlyRatio >= 0.90)
            _monthlyBarFill.Background = new SolidColorBrush(MediaColor.FromRgb(255, 69, 58));
        else if (_monthlyRatio >= 0.75)
            _monthlyBarFill.Background = new SolidColorBrush(MediaColor.FromRgb(255, 159, 10));
        else
            _monthlyBarFill.Background = new SolidColorBrush(MediaColor.FromRgb(10, 132, 255));

        string balDisplay = string.IsNullOrWhiteSpace(balanceStr) || balanceStr == "--" ? "--" : $"¥{balanceStr}";
        _footerLeftLabel.Text = $"今日剩余 {todayRemainGB:F1} GB · 网费余额 {balDisplay}";

        UpdateBarWidths();
    }

    private void UpdateBarWidths()
    {
        if (_dailyBarTrack.ActualWidth > 0)
            _dailyBarFill.Width = Math.Max(4, _dailyBarTrack.ActualWidth * _dailyRatio);
        if (_monthlyBarTrack.ActualWidth > 0)
            _monthlyBarFill.Width = Math.Max(4, _monthlyBarTrack.ActualWidth * _monthlyRatio);
    }
}

/// <summary>
/// 1:1 Windows Port of MenubarController.swift.
/// Provides the Windows System Tray NotifyIcon, rotating tooltip/status summary,
/// native balloon notifications, and rich dark-mode ContextMenu with all submenus.
/// </summary>
public sealed class TrayMenuController : IDisposable
{
    public static TrayMenuController Shared { get; } = new TrayMenuController();

    private const int WhMouseLl = 14;
    private const int WmLButtonDown = 0x0201;
    private const int WmRButtonDown = 0x0204;
    private const int WmMButtonDown = 0x0207;
    private const int WmXButtonDown = 0x020B;
    private const int WmNcLButtonDown = 0x00A1;
    private const int WmNcRButtonDown = 0x00A4;
    private const int WmNcMButtonDown = 0x00A7;
    private const uint GaRoot = 2;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LowLevelMouseData
    {
        public NativePoint Point;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc callback, IntPtr moduleHandle, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hookHandle);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hookHandle, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr windowHandle, uint flags);

    [DllImport("user32.dll")]
    private static extern bool IsChild(IntPtr parentHandle, IntPtr childHandle);

    private WinForms.NotifyIcon? _notifyIcon;
    private ContextMenu? _contextMenu;
    private readonly LowLevelMouseProc _outsideClickHookProc;
    private ContextMenu? _outsideClickMonitoredMenu;
    private readonly HashSet<IntPtr> _outsideClickPopupWindows = new();
    private readonly List<MenuItem> _outsideClickTrackedMenuItems = new();
    private IntPtr _outsideClickHook;

    private readonly DispatcherTimer _carouselTimer;
    private int _carouselSlotIndex;
    private bool _disposed;
    private string _currentDownloadSpeed = "0 B/s";
    private string _currentUploadSpeed = "0 B/s";

    // Alert state flags (matching MenubarController.swift)
    private bool _hasShownDaily25GWarning;
    private bool _hasShownDaily29GWarning;
    private int _lastAlertDayOfYear = -1;
    private bool _hasShownLowElectricityAlert;
    private bool _hasShownLowCampusCardAlert;

    private TrayMenuController()
    {
        _outsideClickHookProc = HandleOutsideMouseClick;
        _carouselTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Math.Max(2.0, SettingsManager.Shared.CarouselInterval))
        };
        _carouselTimer.Tick += (_, _) =>
        {
            _carouselSlotIndex = (_carouselSlotIndex + 1) % 6;
            UpdateTrayTooltip();
        };
    }

    public void Initialize()
    {
        if (_notifyIcon != null) return;

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = CreateCampusTrayIcon(isOnline: true),
            Visible = true,
            Text = "合工大校园助手 - 正在监测"
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Right || e.Button == WinForms.MouseButtons.Left)
            {
                Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(ShowTrayContextMenu));
            }
        };

        _notifyIcon.DoubleClick += (_, _) =>
        {
            Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                CampusMainWindow.Shared.ShowSection(CampusMainSection.Dashboard);
            }));
        };

        // Subscribe to AppEvents
        AppEvents.NetworkDataUpdated += () => AppEvents.InvokeOnUI(OnDataUpdated);
        AppEvents.DormElectricityUpdated += () => AppEvents.InvokeOnUI(OnDataUpdated);
        AppEvents.CampusCardUpdated += () => AppEvents.InvokeOnUI(OnDataUpdated);
        AppEvents.CourseScheduleUpdated += () => AppEvents.InvokeOnUI(OnDataUpdated);
        AppEvents.AcademicDataUpdated += () => AppEvents.InvokeOnUI(OnDataUpdated);
        AppEvents.EmptyClassroomUpdated += () => AppEvents.InvokeOnUI(OnDataUpdated);
        AppEvents.SpeedUpdated += (down, up, _) => AppEvents.InvokeOnUI(() =>
        {
            _currentDownloadSpeed = down;
            _currentUploadSpeed = up;
            UpdateTrayTooltip();
        });
        AppEvents.PowerModeConfigChanged += () => AppEvents.InvokeOnUI(ApplyDisplaySettingsChanged);
        AppEvents.PowerSourceChanged += () => AppEvents.InvokeOnUI(ApplyDisplaySettingsChanged);
        AppEvents.UpdateCheckFinished += () => AppEvents.InvokeOnUI(UpdateTrayTooltip);

        ApplyDisplaySettingsChanged();
    }

    public void ApplyDisplaySettingsChanged()
    {
        if (SettingsManager.Shared.ShouldHideSpeedNow
            || SettingsManager.Shared.ShouldPauseCarouselNow
            || SettingsManager.Shared.MenubarStyle != 0)
        {
            _carouselTimer.Stop();
        }
        else if (!_carouselTimer.IsEnabled)
        {
            _carouselTimer.Start();
        }

        NetworkSpeedMonitor.Shared.EvaluateState();
        UpdateTrayTooltip();
    }

    public void UpdateCarouselInterval(double seconds)
    {
        _carouselTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(seconds, 2.0, 30.0));
    }

    public void ShowNotification(string title, string message, WinForms.ToolTipIcon icon = WinForms.ToolTipIcon.Info)
    {
        try
        {
            _notifyIcon?.ShowBalloonTip(4000, title, message, icon);
        }
        catch
        {
            // Ignore balloon tip errors if explorer is restarting
        }
    }

    private void OnDataUpdated()
    {
        CheckThresholdAlerts();
        UpdateTrayIconState();
        UpdateTrayTooltip();
    }

    private void CheckThresholdAlerts()
    {
        int dayOfYear = CourseCalendarHelper.BeijingNow.DayOfYear;
        if (_lastAlertDayOfYear != dayOfYear)
        {
            _lastAlertDayOfYear = dayOfYear;
            _hasShownDaily25GWarning = false;
            _hasShownDaily29GWarning = false;
        }

        double todayMB = SafeGetTodayUsedMB();
        double todayGB = todayMB / 1024.0;
        if (todayGB >= 29.0 && !_hasShownDaily29GWarning)
        {
            _hasShownDaily29GWarning = true;
            _hasShownDaily25GWarning = true;
            ShowNotification("今日免费流量即将耗尽", $"今日已用 {todayGB:F2} GB / 30 GB，超出部分将按流量计费。", WinForms.ToolTipIcon.Warning);
        }
        else if (todayGB >= 25.0 && !_hasShownDaily25GWarning)
        {
            _hasShownDaily25GWarning = true;
            ShowNotification("今日流量提醒", $"今日已使用 {todayGB:F1} GB，接近 30 GB 每日免费额度。", WinForms.ToolTipIcon.Info);
        }

        var elec = ElectricityService.Shared.LatestData;
        if (elec != null && elec.IsSuccess && elec.BalanceRMB.HasValue)
        {
            double bal = elec.BalanceRMB.Value;
            double threshold = SettingsManager.Shared.ElectricityLowWarningThreshold;
            if (threshold > 0 && bal <= threshold)
            {
                if (!_hasShownLowElectricityAlert)
                {
                    _hasShownLowElectricityAlert = true;
                    ShowNotification("宿舍电费低预警", $"{elec.FormattedRoom} 剩余电费仅 {elec.DisplayBalance}，低于预警阈值 ¥{threshold:F0}。", WinForms.ToolTipIcon.Warning);
                }
            }
            else if (bal > threshold + 2.0)
            {
                _hasShownLowElectricityAlert = false;
            }
        }

        var card = CampusCardService.Shared.LatestData;
        if (card != null && card.IsSuccess)
        {
            double threshold = SettingsManager.Shared.CampusCardLowWarningThreshold;
            if (threshold > 0 && card.BalanceYuan <= threshold)
            {
                if (!_hasShownLowCampusCardAlert)
                {
                    _hasShownLowCampusCardAlert = true;
                    ShowNotification("校园一卡通余额不足", $"当前卡余额 ¥{card.BalanceYuan:F2}，低于预警阈值 ¥{threshold:F0}。", WinForms.ToolTipIcon.Warning);
                }
            }
            else if (card.BalanceYuan > threshold + 5.0)
            {
                _hasShownLowCampusCardAlert = false;
            }
        }
    }

    private void UpdateTrayIconState()
    {
        if (_notifyIcon == null) return;
        var net = CampusNetworkClient.Shared.LatestData;
        bool online = net == null || net.IsSuccess || net.Status == NetworkStatus.Idle || net.Status == NetworkStatus.Loading;

        var oldIcon = _notifyIcon.Icon;
        _notifyIcon.Icon = CreateCampusTrayIcon(online);
        if (oldIcon != null)
        {
            try
            {
                DestroyIcon(oldIcon.Handle);
                oldIcon.Dispose();
            }
            catch { }
        }
    }

    private void UpdateTrayTooltip()
    {
        if (_notifyIcon == null) return;

        var net = CampusNetworkClient.Shared.LatestData;
        double todayGB = SafeGetTodayUsedMB() / 1024.0;
        double monthMB = ParseFlowToMB(net?.UsedFlow);
        string flowText = monthMB > 0 ? FormatTrafficMB(monthMB) : "--";
        string balText = !string.IsNullOrWhiteSpace(net?.Balance) && net!.Balance != "--" ? $"¥{net.Balance}" : "--";

        var elec = ElectricityService.Shared.LatestData;
        string elecText = elec != null && elec.IsSuccess && elec.RemainingKWh.HasValue
            ? $"{elec.RemainingKWh.Value:F1}度"
            : "--";

        var card = CampusCardService.Shared.LatestData;
        string cardText = card != null && card.IsSuccess ? $"¥{card.BalanceYuan:F1}" : "--";

        // 与 macOS 一致：摘要按「超免费 / 今日余量 / 本月余量 / 本月已用%」自适应
        string adaptive = AdaptiveTrafficSummary();

        // NotifyIcon.Text on Windows is limited to 127 characters (63 on older shells, 127 on Win10/11)
        string tooltip = $"合工大校园助手\n{adaptive} | 今日 {todayGB:F1}G\n网费: {balText} | 电费: {elecText} | 饭卡: {cardText}";
        if (tooltip.Length > 63)
        {
            tooltip = $"工大助手 {adaptive}\n电:{elecText} 卡:{cardText}";
        }
        if (tooltip.Length > 63)
        {
            tooltip = tooltip.Substring(0, 63);
        }

        try
        {
            _notifyIcon.Text = tooltip;
        }
        catch { }
    }

    private const double DailyFreeLimitMB = 30.0 * 1024.0;
    private const double MonthlyFreeLimitMB = 200.0 * 1024.0;

    /// <summary>
    /// 流量摘要按余量自适应（与 macOS MenubarController.adaptiveTrafficSummary 等价）：
    /// 超免费额度优先提示超出量并附网费余额；接近限额时提示剩余；否则显示本月已用百分比。
    /// </summary>
    private string AdaptiveTrafficSummary()
    {
        var net = CampusNetworkClient.Shared.LatestData;
        var history = CampusHistoryManager.Shared;

        var candidates = new List<double>();
        var currentMB = ParseFlowToMB(net?.UsedFlow);
        if (currentMB > 0) candidates.Add(currentMB);
        var monthHistoryMB = history.CurrentMonthUsedFlowMB;
        if (monthHistoryMB > 0) candidates.Add(monthHistoryMB);

        if (candidates.Count == 0)
        {
            return $"已用 {net?.UsedFlow ?? "--"}";
        }

        var monthlyUsedMB = candidates.Max();
        var dailyUsedMB = Math.Max(0, history.TodayFlowDeltaMB);
        var dailyProgress = Math.Min(1.0, dailyUsedMB / DailyFreeLimitMB);
        var monthlyProgress = Math.Min(1.0, monthlyUsedMB / MonthlyFreeLimitMB);

        if (monthlyUsedMB > MonthlyFreeLimitMB)
        {
            var overFreeGB = (monthlyUsedMB - MonthlyFreeLimitMB) / 1024.0;
            var summary = $"本月超免费 {overFreeGB:F2}G";
            var balance = (net?.Balance ?? string.Empty).Trim();
            if (balance.Length > 0 && balance != "--" && balance != "-- 元")
            {
                summary += $" | {balance}";
            }
            return summary;
        }

        var dailyNearLimit = dailyProgress >= 0.8;
        var monthlyNearLimit = monthlyProgress >= 0.8;

        if (dailyNearLimit && (!monthlyNearLimit || dailyProgress >= monthlyProgress))
        {
            return $"今日余 {Math.Max(0, DailyFreeLimitMB - dailyUsedMB) / 1024.0:F1}G";
        }
        if (monthlyNearLimit)
        {
            return $"本月余 {Math.Max(0, MonthlyFreeLimitMB - monthlyUsedMB) / 1024.0:F1}G";
        }
        return $"本月已用 {monthlyProgress * 100.0:F1}%";
    }

    private void ShowTrayContextMenu()
    {
        _contextMenu = BuildTrayContextMenu();
        _contextMenu.Placement = PlacementMode.MousePoint;
        _contextMenu.IsOpen = true;
    }

    private void StartOutsideClickMonitor(ContextMenu menu)
    {
        StopOutsideClickMonitor();
        _outsideClickMonitoredMenu = menu;
        AttachSubmenuStateHandlers(menu);
        RefreshOpenMenuPopupWindows();
        _outsideClickHook = SetWindowsHookEx(WhMouseLl, _outsideClickHookProc, GetModuleHandle(null), 0);

        if (_outsideClickHook == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            Debug.WriteLine($"[Tray Menu] Could not install outside-click hook: {error}");
            StopOutsideClickMonitor(menu);
        }
    }

    private void StopOutsideClickMonitor(ContextMenu? menu = null)
    {
        if (menu != null && !ReferenceEquals(_outsideClickMonitoredMenu, menu))
        {
            return;
        }

        if (_outsideClickHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_outsideClickHook);
            _outsideClickHook = IntPtr.Zero;
        }

        foreach (var menuItem in _outsideClickTrackedMenuItems)
        {
            menuItem.SubmenuOpened -= OnSubmenuStateChanged;
            menuItem.SubmenuClosed -= OnSubmenuStateChanged;
        }

        _outsideClickTrackedMenuItems.Clear();
        _outsideClickPopupWindows.Clear();
        _outsideClickMonitoredMenu = null;
    }

    private IntPtr HandleOutsideMouseClick(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0 && IsMouseButtonDownMessage(wParam.ToInt32()) &&
                _outsideClickMonitoredMenu is { IsOpen: true } menu)
            {
                var mouseData = Marshal.PtrToStructure<LowLevelMouseData>(lParam);
                if (!IsPointInsideOpenMenu(mouseData.Point))
                {
                    menu.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() =>
                    {
                        if (ReferenceEquals(_outsideClickMonitoredMenu, menu) && menu.IsOpen)
                        {
                            menu.IsOpen = false;
                        }
                    }));
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Tray Menu] Outside-click handling failed: {ex.Message}");
        }

        return CallNextHookEx(_outsideClickHook, code, wParam, lParam);
    }

    private static bool IsMouseButtonDownMessage(int message) => message is
        WmLButtonDown or WmRButtonDown or WmMButtonDown or WmXButtonDown or
        WmNcLButtonDown or WmNcRButtonDown or WmNcMButtonDown;

    private bool IsPointInsideOpenMenu(NativePoint point)
    {
        if (_outsideClickPopupWindows.Count == 0)
        {
            return false;
        }

        var clickedWindow = WindowFromPoint(point);
        if (clickedWindow == IntPtr.Zero)
        {
            return false;
        }

        var clickedRoot = GetAncestor(clickedWindow, GaRoot);
        return _outsideClickPopupWindows.Any(popupWindow =>
            clickedWindow == popupWindow || clickedRoot == popupWindow || IsChild(popupWindow, clickedWindow));
    }

    private void RefreshOpenMenuPopupWindows()
    {
        var menu = _outsideClickMonitoredMenu;
        if (menu == null)
        {
            return;
        }

        _outsideClickPopupWindows.Clear();
        if (PresentationSource.FromVisual(menu) is HwndSource menuSource && menuSource.Handle != IntPtr.Zero)
        {
            _outsideClickPopupWindows.Add(menuSource.Handle);
        }

        CollectOpenSubmenuPopupWindows(menu, _outsideClickPopupWindows);
    }

    private void AttachSubmenuStateHandlers(ItemsControl parent)
    {
        foreach (var item in parent.Items)
        {
            if (item is not MenuItem menuItem)
            {
                continue;
            }

            menuItem.SubmenuOpened += OnSubmenuStateChanged;
            menuItem.SubmenuClosed += OnSubmenuStateChanged;
            _outsideClickTrackedMenuItems.Add(menuItem);
            AttachSubmenuStateHandlers(menuItem);
        }
    }

    private void OnSubmenuStateChanged(object? sender, RoutedEventArgs e)
    {
        var menu = _outsideClickMonitoredMenu;
        if (menu == null)
        {
            return;
        }

        menu.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            if (ReferenceEquals(_outsideClickMonitoredMenu, menu) && menu.IsOpen)
            {
                RefreshOpenMenuPopupWindows();
            }
        }));
    }

    private static void CollectOpenSubmenuPopupWindows(ItemsControl parent, HashSet<IntPtr> popupWindows)
    {
        foreach (var item in parent.Items)
        {
            if (item is not MenuItem menuItem)
            {
                continue;
            }

            if (menuItem.IsSubmenuOpen &&
                menuItem.Template?.FindName("PART_Popup", menuItem) is Popup { IsOpen: true, Child: Visual popupVisual } popup &&
                PresentationSource.FromVisual(popupVisual) is HwndSource popupSource &&
                popupSource.Handle != IntPtr.Zero)
            {
                popupWindows.Add(popupSource.Handle);
            }

            CollectOpenSubmenuPopupWindows(menuItem, popupWindows);
        }
    }

    private ContextMenu BuildTrayContextMenu()
    {
        var menu = new ContextMenu
        {
            Background = ThemeManager.Shared.WindowBackground,
            Foreground = ThemeManager.Shared.TextPrimary,
            BorderBrush = ThemeManager.Shared.CardBorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 6, 4, 6),
            MinWidth = 260,
            HasDropShadow = true,
            StaysOpen = false
        };
        menu.Opened += (_, _) => StartOutsideClickMonitor(menu);
        menu.Closed += (_, _) =>
        {
            StopOutsideClickMonitor(menu);
            CloseOpenSubmenus(menu);
        };
        ApplyThemeToContextMenu(menu);

        var net = CampusNetworkClient.Shared.LatestData;
        bool online = net?.IsLoggedIn == true;
        string statusPrefix = online ? "已在线" : "未认证";
        bool speedSleeping = SettingsManager.Shared.ShouldHideSpeedNow || !NetworkSpeedMonitor.Shared.IsStarted;
        string statusLine = speedSleeping
            ? $"{(online ? "🟢" : "🟠")}  {statusPrefix}  ·  🔋 省电模式 (网速休眠)"
            : $"{(online ? "🟢" : "🟠")}  {statusPrefix}  ·  ↓ {_currentDownloadSpeed}   ↑ {_currentUploadSpeed}";

        // 1. 顶部实时状态（单行：在线状态 + 网速 / 省电休眠）
        menu.Items.Add(CreateInfoMenuItem(statusLine));
        menu.Items.Add(CreateSeparator());

        // 2. 主控制台直达
        var openMainItem = CreateStyledMenuItem("打开主控制台...", "Ctrl+0");
        openMainItem.Click += (_, _) => CampusMainWindow.Shared.ShowSection(CampusMainSection.Dashboard);
        menu.Items.Add(openMainItem);
        menu.Items.Add(CreateSeparator());

        // 3. 三行紧凑速览（零子菜单，点击直达主控制台对应模块）
        double monthUsedMB = Math.Max(ParseFlowToMB(net?.UsedFlow), SafeGetMonthUsedMB());
        string flowText = monthUsedMB > 0 ? FormatTrafficMB(monthUsedMB) : (net?.UsedFlow ?? "--");
        string balText = !string.IsNullOrWhiteSpace(net?.Balance) && net!.Balance != "--" ? net.Balance : "--";
        var netItem = CreateStyledMenuItem($"校园网：{flowText} · 余额 {balText}", null);
        netItem.Click += (_, _) => CampusMainWindow.Shared.ShowHistoryStats(0);
        menu.Items.Add(netItem);

        var elec = ElectricityService.Shared.LatestData;
        string elecPart;
        if (!SettingsManager.Shared.IsDormConfigured)
            elecPart = "电费 未配置";
        else if (elec != null && elec.IsSuccess)
            elecPart = $"电费 {elec.DisplayBalance}";
        else if (CampusHistoryManager.Shared.LatestElectricityRecord is ElectricityDailyRecord lastElec)
            elecPart = $"电费 {lastElec.BalanceRMB:F2} 元";
        else
            elecPart = "电费 --";

        var card = CampusCardService.Shared.LatestData;
        string cardPart = card != null && card.IsSuccess ? $"一卡通 {card.DisplayBalance}" : "一卡通 --";
        var financeItem = CreateStyledMenuItem($"{elecPart} · {cardPart}", null);
        financeItem.Click += (_, _) => CampusMainWindow.Shared.ShowHistoryStats(1);
        menu.Items.Add(financeItem);

        string coursePart;
        if (!SettingsManager.Shared.CourseTableEnabled)
        {
            coursePart = "课表未启用";
        }
        else if (CourseScheduleService.Shared.CurrentSchedule is CourseScheduleData sched && sched.Lessons.Count > 0)
        {
            if (sched.CurrentLesson() is CourseLesson cur)
                coursePart = $"正在上课：{cur.CourseName}";
            else
            {
                int count = sched.TodayLessons().Count;
                coursePart = count > 0 ? $"今日 {count} 节课" : "今日无课";
            }
        }
        else
        {
            coursePart = "课表待同步";
        }
        string studyPart = SettingsManager.Shared.CurrentStudyRoom is StudyRoomSelectionRecord roomRec
            ? $" · 自习 {roomRec.RoomName}"
            : string.Empty;
        var courseItem = CreateStyledMenuItem($"{coursePart}{studyPart}", null);
        courseItem.Click += (_, _) => CampusMainWindow.Shared.ShowCourseSchedule();
        menu.Items.Add(courseItem);
        menu.Items.Add(CreateSeparator());

        // 4. 核心操作与退出（全部配置集中于主控制台「偏好设置」）
        var refreshItem = CreateStyledMenuItem("立即刷新数据", "Ctrl+R");
        refreshItem.Click += (_, _) => RefreshAllDataNow();
        menu.Items.Add(refreshItem);

        var settingsItem = CreateStyledMenuItem("偏好设置...", "Ctrl+,");
        settingsItem.Click += (_, _) => CampusMainWindow.Shared.ShowSettings();
        menu.Items.Add(settingsItem);
        menu.Items.Add(CreateSeparator());

        var quitItem = CreateStyledMenuItem("退出 HFUTCampusNet", "Ctrl+Q");
        quitItem.Foreground = ThemeManager.Shared.Danger;
        quitItem.Click += (_, _) =>
        {
            CampusMainWindow.Shared.AllowRealClose();
            Dispose();
            Application.Current?.Shutdown();
        };
        menu.Items.Add(quitItem);

        return menu;
    }

    private static void CloseOpenSubmenus(ItemsControl parent)
    {
        foreach (var item in parent.Items)
        {
            if (item is not MenuItem menuItem)
            {
                continue;
            }

            if (menuItem.IsSubmenuOpen)
            {
                menuItem.IsSubmenuOpen = false;
            }

            CloseOpenSubmenus(menuItem);
        }
    }

    public void RefreshAllDataNow()
    {
        CampusAppStore.Shared.RefreshAll();
    }

    private static MenuItem CreateStyledMenuItem(string header, string? gestureText)
    {
        var item = new MenuItem
        {
            Header = header,
            Foreground = ThemeManager.Shared.TextPrimary,
            Background = MediaBrushes.Transparent,
            FontSize = 12.5,
            Padding = new Thickness(8, 5, 10, 5)
        };
        if (!string.IsNullOrWhiteSpace(gestureText))
        {
            item.InputGestureText = gestureText;
        }
        return item;
    }

    private static MenuItem CreateInfoMenuItem(string text)
    {
        return new MenuItem
        {
            Header = text,
            IsEnabled = false,
            Foreground = ThemeManager.Shared.TextSecondary,
            FontSize = 11.5,
            Padding = new Thickness(8, 3, 10, 3)
        };
    }

    private static Separator CreateSeparator()
    {
        return new Separator
        {
            Background = ThemeManager.Shared.IsDarkTheme
                ? new SolidColorBrush(MediaColor.FromArgb(35, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(25, 0, 0, 0)),
            Margin = new Thickness(6, 4, 6, 4)
        };
    }

    private static void ApplyThemeToContextMenu(ContextMenu menu)
    {
        const string Xaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

    <!-- 极简现代深色 ScrollBar 样式（消除系统浅色/反色大白条） -->
    <Style TargetType=""ScrollBar"">
        <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
        <Setter Property=""OverridesDefaultStyle"" Value=""True""/>
        <Style.Triggers>
            <Trigger Property=""Orientation"" Value=""Vertical"">
                <Setter Property=""Width"" Value=""6""/>
                <Setter Property=""Template"">
                    <Setter.Value>
                        <ControlTemplate TargetType=""ScrollBar"">
                            <Grid Background=""Transparent"" SnapsToDevicePixels=""True"">
                                <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
                                    <Track.Thumb>
                                        <Thumb>
                                            <Thumb.Template>
                                                <ControlTemplate TargetType=""Thumb"">
                                                    <Border x:Name=""ThumbBorder"" Background=""#586074"" CornerRadius=""3""/>
                                                    <ControlTemplate.Triggers>
                                                        <Trigger Property=""IsMouseOver"" Value=""True"">
                                                            <Setter TargetName=""ThumbBorder"" Property=""Background"" Value=""#828EA8""/>
                                                        </Trigger>
                                                        <Trigger Property=""IsDragging"" Value=""True"">
                                                            <Setter TargetName=""ThumbBorder"" Property=""Background"" Value=""#A6B4D4""/>
                                                        </Trigger>
                                                    </ControlTemplate.Triggers>
                                                </ControlTemplate>
                                            </Thumb.Template>
                                        </Thumb>
                                    </Track.Thumb>
                                </Track>
                            </Grid>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Trigger>
            <Trigger Property=""Orientation"" Value=""Horizontal"">
                <Setter Property=""Height"" Value=""0""/>
                <Setter Property=""Visibility"" Value=""Collapsed""/>
            </Trigger>
        </Style.Triggers>
    </Style>

    <!-- 深色 ScrollViewer 样式 -->
    <Style TargetType=""ScrollViewer"">
        <Setter Property=""OverridesDefaultStyle"" Value=""True""/>
        <Setter Property=""HorizontalScrollBarVisibility"" Value=""Disabled""/>
        <Setter Property=""VerticalScrollBarVisibility"" Value=""Auto""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ScrollViewer"">
                    <Grid Background=""Transparent"">
                        <Grid.ColumnDefinitions>
                            <ColumnDefinition Width=""*""/>
                            <ColumnDefinition Width=""Auto""/>
                        </Grid.ColumnDefinitions>
                        <ScrollContentPresenter Grid.Column=""0"" CanContentScroll=""{TemplateBinding CanContentScroll}""/>
                        <ScrollBar x:Name=""PART_VerticalScrollBar""
                                   Grid.Column=""1""
                                   Orientation=""Vertical""
                                   Margin=""1,2,1,2""
                                   Value=""{TemplateBinding VerticalOffset}""
                                   Maximum=""{TemplateBinding ScrollableHeight}""
                                   ViewportSize=""{TemplateBinding ViewportHeight}""
                                   Visibility=""{TemplateBinding ComputedVerticalScrollBarVisibility}""/>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ContextMenu"">
        <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
        <Setter Property=""OverridesDefaultStyle"" Value=""True""/>
        <Setter Property=""Grid.IsSharedSizeScope"" Value=""True""/>
        <Setter Property=""HasDropShadow"" Value=""True""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ContextMenu"">
                    <Border Background=""#F61C1E26""
                            BorderBrush=""#38FFFFFF""
                            BorderThickness=""1""
                            CornerRadius=""10""
                            Padding=""4,6,4,6"">
                        <Border.Effect>
                            <DropShadowEffect BlurRadius=""16"" ShadowDepth=""4"" Direction=""270"" Opacity=""0.45"" Color=""Black""/>
                        </Border.Effect>
                        <ScrollViewer CanContentScroll=""True""
                                      VerticalScrollBarVisibility=""Auto""
                                      HorizontalScrollBarVisibility=""Disabled""
                                      MaxHeight=""640"">
                            <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Cycle""/>
                        </ScrollViewer>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""MenuItem"">
        <Setter Property=""FontSize"" Value=""12.5""/>
        <Setter Property=""Foreground"" Value=""#EBEEF5""/>
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Padding"" Value=""8,5,10,5""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""MenuItem"">
                    <Grid SnapsToDevicePixels=""True"">
                        <Border x:Name=""BgBorder""
                                Background=""{TemplateBinding Background}""
                                CornerRadius=""6""
                                Padding=""{TemplateBinding Padding}""
                                Margin=""1,1,1,1"">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width=""Auto"" SharedSizeGroup=""Icon""/>
                                    <ColumnDefinition Width=""*""/>
                                    <ColumnDefinition Width=""Auto"" SharedSizeGroup=""Shortcut""/>
                                    <ColumnDefinition Width=""Auto""/>
                                </Grid.ColumnDefinitions>

                                <ContentPresenter x:Name=""IconPresenter""
                                                  Grid.Column=""0""
                                                  Content=""{TemplateBinding Icon}""
                                                  Margin=""0,0,8,0""
                                                  VerticalAlignment=""Center""/>

                                <ContentPresenter x:Name=""HeaderPresenter""
                                                  Grid.Column=""1""
                                                  Content=""{TemplateBinding Header}""
                                                  ContentTemplate=""{TemplateBinding HeaderTemplate}""
                                                  RecognizesAccessKey=""True""
                                                  VerticalAlignment=""Center""/>

                                <TextBlock x:Name=""GestureText""
                                           Grid.Column=""2""
                                           Text=""{TemplateBinding InputGestureText}""
                                           Margin=""16,0,0,0""
                                           Foreground=""#8E98B0""
                                           FontSize=""11""
                                           VerticalAlignment=""Center""/>

                                <TextBlock x:Name=""SubmenuArrow""
                                           Grid.Column=""3""
                                           Text=""›""
                                           FontWeight=""Bold""
                                           FontSize=""13""
                                           Margin=""10,0,2,0""
                                           Foreground=""#7E88A6""
                                           VerticalAlignment=""Center""
                                           Visibility=""Collapsed""/>
                            </Grid>
                        </Border>

                        <Popup x:Name=""PART_Popup""
                               AllowsTransparency=""True""
                               Placement=""Right""
                               VerticalOffset=""-5""
                               HorizontalOffset=""2""
                               IsOpen=""{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}""
                               Focusable=""False""
                               PopupAnimation=""Fade"">
                            <Border Background=""#F61C1E26""
                                    BorderBrush=""#38FFFFFF""
                                    BorderThickness=""1""
                                    CornerRadius=""10""
                                    Padding=""4,6,4,6""
                                    SnapsToDevicePixels=""True"">
                                <Border.Effect>
                                    <DropShadowEffect BlurRadius=""16"" ShadowDepth=""4"" Direction=""270"" Opacity=""0.45"" Color=""Black""/>
                                </Border.Effect>
                                <ScrollViewer CanContentScroll=""True""
                                              VerticalScrollBarVisibility=""Auto""
                                              HorizontalScrollBarVisibility=""Disabled""
                                              MaxHeight=""600"">
                                    <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Cycle""/>
                                </ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>

                    <ControlTemplate.Triggers>
                        <!-- 有子菜单时显示展开箭头 -->
                        <Trigger Property=""HasItems"" Value=""True"">
                            <Setter TargetName=""SubmenuArrow"" Property=""Visibility"" Value=""Visible""/>
                        </Trigger>
                        <!-- 鼠标悬停高亮状态 -->
                        <Trigger Property=""IsHighlighted"" Value=""True"">
                            <Setter TargetName=""BgBorder"" Property=""Background"" Value=""#323646""/>
                            <Setter Property=""Foreground"" Value=""#FFFFFF""/>
                            <Setter TargetName=""SubmenuArrow"" Property=""Foreground"" Value=""#CAD4F0""/>
                        </Trigger>
                        <!-- 子菜单已展开状态保持深色高亮 -->
                        <Trigger Property=""IsSubmenuOpen"" Value=""True"">
                            <Setter TargetName=""BgBorder"" Property=""Background"" Value=""#282B38""/>
                        </Trigger>
                        <!-- 禁用态保持高对比度颜色，避免对比度过低看不清 -->
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Foreground"" Value=""#8E98B0""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""Separator"">
        <Setter Property=""Background"" Value=""#22FFFFFF""/>
        <Setter Property=""Margin"" Value=""6,4,6,4""/>
        <Setter Property=""Height"" Value=""1""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Separator"">
                    <Border Background=""{TemplateBinding Background}""
                            Height=""{TemplateBinding Height}""
                            Margin=""{TemplateBinding Margin}""/>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";

        string themedXaml = Xaml;
        if (!ThemeManager.Shared.IsDarkTheme)
        {
            themedXaml = themedXaml
                .Replace("#586074", "#A6ADB8")
                .Replace("#828EA8", "#7A8492")
                .Replace("#A6B4D4", "#596270")
                .Replace("#F61C1E26", "#FAFFFFFF")
                .Replace("#38FFFFFF", "#26000000")
                .Replace("#282B38", "#E8EEF6")
                .Replace("#323646", "#E6F1FF")
                .Replace("#EBEEF5", "#1D1D1F")
                .Replace("#FFFFFF", "#1D1D1F")
                .Replace("#CAD4F0", "#3D526B")
                .Replace("#7E88A6", "#6E6E73")
                .Replace("#8E98B0", "#8E8E93")
                .Replace("#22FFFFFF", "#1F000000");
        }

        try
        {
            var dict = (ResourceDictionary)XamlReader.Parse(themedXaml);
            menu.Resources.MergedDictionaries.Add(dict);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MenuTheme Error]: {ex.Message}");
        }
    }

    private static Icon CreateCampusTrayIcon(bool isOnline)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);

            var bgColor = isOnline
                ? System.Drawing.Color.FromArgb(255, 10, 132, 255)
                : System.Drawing.Color.FromArgb(255, 255, 149, 0);

            using var brush = new SolidBrush(bgColor);
            g.FillEllipse(brush, 2, 2, 28, 28);

            using var pen = new System.Drawing.Pen(System.Drawing.Color.White, 2.4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            // Draw stylized Wi-Fi / Campus signal arcs
            g.DrawArc(pen, 7, 9, 18, 16, 205, 130);
            g.DrawArc(pen, 10, 13, 12, 12, 210, 120);
            using var dotBrush = new SolidBrush(System.Drawing.Color.White);
            g.FillEllipse(dotBrush, 14, 20, 4, 4);
        }

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    private static double SafeGetTodayUsedMB()
    {
        try
        {
            return Math.Max(0, CampusHistoryManager.Shared.TodayFlowDeltaMB);
        }
        catch
        {
            return 0;
        }
    }

    private static double SafeGetMonthUsedMB()
    {
        try
        {
            return CampusNetworkClient.Shared.LatestData.UsedMB ?? 0.0;
        }
        catch
        {
            return 0;
        }
    }

    private static double ParseFlowToMB(string? flowStr)
    {
        if (string.IsNullOrWhiteSpace(flowStr) || flowStr == "--") return 0;
        string s = flowStr.Trim().ToUpperInvariant();
        double multiplier = 1.0;
        if (s.EndsWith("GB") || s.EndsWith("G"))
        {
            multiplier = 1024.0;
            s = s.Replace("GB", "").Replace("G", "").Trim();
        }
        else if (s.EndsWith("MB") || s.EndsWith("M"))
        {
            multiplier = 1.0;
            s = s.Replace("MB", "").Replace("M", "").Trim();
        }
        else if (s.EndsWith("KB") || s.EndsWith("K"))
        {
            multiplier = 1.0 / 1024.0;
            s = s.Replace("KB", "").Replace("K", "").Trim();
        }

        return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double val)
            ? val * multiplier
            : 0;
    }

    private static string FormatTrafficMB(double mb)
    {
        if (mb >= 1024.0)
            return $"{mb / 1024.0:F2} GB";
        return $"{mb:F0} MB";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _carouselTimer.Stop();
        StopOutsideClickMonitor();

        if (_contextMenu?.IsOpen == true)
        {
            _contextMenu.IsOpen = false;
        }

        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            var icon = _notifyIcon.Icon;
            _notifyIcon.Dispose();
            _notifyIcon = null;
            if (icon != null)
            {
                try
                {
                    DestroyIcon(icon.Handle);
                    icon.Dispose();
                }
                catch { }
            }
        }
    }
}
