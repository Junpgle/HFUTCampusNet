using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace HFUTCampusNet;

public sealed class BarChartItem
{
    public string Label { get; init; } = string.Empty;
    public double Value { get; init; }
    public string DisplayValue { get; init; } = string.Empty;
}

/// <summary>
/// 套餐限额进度条卡片（单日限额 30GB + 每月限额 200GB免费/400GB上限 + 3终端同时在线 / 电费充裕度 / 校园一卡通充裕度）
/// </summary>
public sealed class HistoryStatsQuotaCardControl : Border
{
    private readonly TextBlock _headerLabel;
    private readonly TextBlock _row1Title;
    private readonly TextBlock _row1SubLeft;
    private readonly TextBlock _row1SubRight;
    private readonly Border _row1Fill;
    private readonly Border _row1Track;

    private readonly TextBlock _row2Title;
    private readonly TextBlock _row2SubLeft;
    private readonly TextBlock _row2SubRight;
    private readonly Border _row2Fill;
    private readonly Border _row2Track;

    private double _row1Ratio = 1.0;
    private double _row2Ratio = 1.0;

    public HistoryStatsQuotaCardControl()
    {
        CornerRadius = new CornerRadius(10);
        Background = ThemeManager.Shared.CardBackground;
        BorderBrush = ThemeManager.Shared.CardBorderBrush;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(18, 12, 18, 12);

        var rootStack = new StackPanel { Orientation = Orientation.Vertical };

        _headerLabel = new TextBlock
        {
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 10),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        rootStack.Children.Add(_headerLabel);

        rootStack.Children.Add(BuildQuotaRow(
            out _row1Title, out _row1SubLeft, out _row1SubRight, out _row1Track, out _row1Fill,
            new Thickness(0, 0, 0, 10)));

        rootStack.Children.Add(BuildQuotaRow(
            out _row2Title, out _row2SubLeft, out _row2SubRight, out _row2Track, out _row2Fill,
            new Thickness(0)));

        Child = rootStack;
        SizeChanged += (_, _) => UpdateBarWidths();
        ApplyTheme();
    }

    private static UIElement BuildQuotaRow(
        out TextBlock titleLabel,
        out TextBlock subLeftLabel,
        out TextBlock subRightLabel,
        out Border trackBorder,
        out Border fillBorder,
        Thickness margin)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = margin };

        titleLabel = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            Margin = new Thickness(0, 0, 0, 3)
        };
        panel.Children.Add(titleLabel);

        var subGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        subGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        subGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        subLeftLabel = new TextBlock
        {
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(subLeftLabel, 0);
        subGrid.Children.Add(subLeftLabel);

        subRightLabel = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(8, 0, 0, 0)
        };
        Grid.SetColumn(subRightLabel, 1);
        subGrid.Children.Add(subRightLabel);

        panel.Children.Add(subGrid);

        trackBorder = new Border
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = ThemeManager.Shared.IsDarkTheme
                ? new SolidColorBrush(Color.FromArgb(45, 255, 255, 255))
                : new SolidColorBrush(Color.FromArgb(30, 0, 0, 0)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        fillBorder = new Border
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        trackBorder.Child = fillBorder;
        panel.Children.Add(trackBorder);

        return panel;
    }

    public void Refresh(int mode)
    {
        if (mode == 0)
        {
            _headerLabel.Text = "套餐限额  ·  访问校内资源免费；校外资源日限 30GB、月限 400GB（每月前 200GB 免费，超出 0.5元/GB）；最多 3 个终端同时在线";

            double dailyLimitMB = 30.0 * 1024.0;
            double dailyUsedMB = Math.Max(0.0, CampusHistoryManager.Shared.TodayFlowDeltaMB);
            double dailyRemainRatio = Math.Clamp((dailyLimitMB - dailyUsedMB) / dailyLimitMB, 0.0, 1.0);
            int dailyRemainPct = (int)Math.Round(dailyRemainRatio * 100.0);
            string dailyUsedGBStr = $"{dailyUsedMB / 1024.0:F2} GB";

            _row1Title.Text = "单日限额 (30 GB)";
            _row1SubLeft.Text = $"{CampusHistoryManager.Shared.DailyResetCountdownString}  ·  已用 {dailyUsedGBStr} / 30 GB";
            _row1SubRight.Text = $"剩余 {dailyRemainPct}%";
            _row1Ratio = dailyRemainRatio;

            var netData = CampusNetworkClient.Shared.LatestData;
            double fallbackUsedMB = CampusHistoryManager.Shared.CurrentMonthUsedFlowMB;
            double monthlyUsedMB = Math.Max(0.0, Math.Max(netData.UsedMB ?? 0.0, fallbackUsedMB));
            double freeLimitMB = 200.0 * 1024.0;
            double maxLimitMB = 400.0 * 1024.0;

            int onlineCount = netData.OnlineDevices?.Count ?? 0;
            string onlineBadge = $"  (当前在线 {onlineCount}/3 台终端)";

            if (monthlyUsedMB <= freeLimitMB)
            {
                double remainRatio = Math.Clamp((freeLimitMB - monthlyUsedMB) / freeLimitMB, 0.0, 1.0);
                int pct = (int)Math.Round(remainRatio * 100.0);
                string usedGB = $"{monthlyUsedMB / 1024.0:F2} GB";
                _row2Title.Text = $"每月免费限额 (200 GB 免费 / 月上限 400 GB){onlineBadge}";
                _row2SubLeft.Text = $"{CampusHistoryManager.Shared.MonthlyResetCountdownString}  ·  已用 {usedGB} / 200 GB 免费额度";
                _row2SubRight.Text = $"剩余 {pct}%";
                _row2Ratio = remainRatio;
            }
            else
            {
                double remainRatio = Math.Clamp((maxLimitMB - monthlyUsedMB) / maxLimitMB, 0.0, 1.0);
                int pct = (int)Math.Round(remainRatio * 100.0);
                double usedGB = monthlyUsedMB / 1024.0;
                double extraGB = Math.Max(0.0, usedGB - 200.0);
                double extraFee = extraGB * 0.5;
                _row2Title.Text = $"每月总限额 (400 GB 上限 · 超出 0.5元/GB){onlineBadge}";
                _row2SubLeft.Text = $"{CampusHistoryManager.Shared.MonthlyResetCountdownString}  ·  已用 {usedGB:F2} GB (超免费 {extraGB:F1} GB ≈ ¥{extraFee:F2})";
                _row2SubRight.Text = $"剩余 {pct}%";
                _row2Ratio = remainRatio;
            }
        }
        else if (mode == 1)
        {
            _headerLabel.Text = "宿舍用电限额与续航预估  ·  基于近期日均用电量动态测算剩余电费可用比例";

            var elec = ElectricityService.Shared.LatestData;
            var fallbackElec = CampusHistoryManager.Shared.LatestElectricityRecord;
            double bal = elec?.BalanceRMB ?? fallbackElec?.BalanceRMB ?? 0.0;
            double? kwh = elec?.RemainingKWh ?? fallbackElec?.RemainingKWh;
            string balDisplay = elec?.DisplayBalance ?? (fallbackElec != null ? $"{fallbackElec.BalanceRMB:F2} 元" : "--");
            string pwrDisplay = elec?.DisplayPower ?? (kwh.HasValue ? $"剩余 {kwh.Value:F1} 度" : "--");
            double ratio = Math.Clamp(bal / 200.0, 0.0, 1.0);
            int pct = (int)Math.Round(ratio * 100.0);
            int daysLeft = CampusHistoryManager.Shared.EstimatedElectricityDaysRemaining ?? 0;

            _row1Title.Text = "宿舍电费余额充裕度 (按 200 元满额基准)";
            _row1SubLeft.Text = $"当前余额 {balDisplay}  ·  {pwrDisplay}";
            _row1SubRight.Text = $"充裕度 {pct}%";
            _row1Ratio = ratio;

            double dayRatio = Math.Clamp(daysLeft / 60.0, 0.0, 1.0);
            _row2Title.Text = "预计续航周期 (按 60 天满周期基准)";
            _row2SubLeft.Text = $"近 7 天日均消费 {CampusHistoryManager.Shared.Past7DaysElectricityDailyAverageRMB:F2} 元/天";
            _row2SubRight.Text = daysLeft > 0 ? $"约余 {daysLeft} 天" : "测算中";
            _row2Ratio = dayRatio;
        }
        else
        {
            double budget = Math.Max(1.0, SettingsManager.Shared.CampusCardDailyBudget);
            double warnThresh = SettingsManager.Shared.CampusCardLowWarningThreshold;
            _headerLabel.Text = $"校园一卡通充裕度与消费预算  ·  单日参考基准 {budget:F0} 元 · 低于预警阈值 ({warnThresh:F0}元) 自动提醒充值（点击右上角「一卡通预算...」可自定义）";

            var card = CampusCardService.Shared.LatestData;
            double bal = card?.BalanceRMB ?? 0.0;
            string balDisplay = card?.DisplayBalance ?? "--";
            double ratio = Math.Clamp(bal / 200.0, 0.0, 1.0);
            int pct = (int)Math.Round(ratio * 100.0);

            _row1Title.Text = "校园卡余额充裕度 (按 200 元常备基准)";
            _row1SubLeft.Text = $"当前卡内余额 {balDisplay}  ·  预警红线 {warnThresh:F0} 元";
            _row1SubRight.Text = $"充裕度 {pct}%";
            _row1Ratio = ratio;

            double todaySpent = card?.TodaySpentRMB() ?? 0.0;
            int todayCount = card?.TodayExpenseCount() ?? 0;
            double budgetRemainRatio = Math.Clamp((budget - todaySpent) / budget, 0.0, 1.0);
            _row2Title.Text = $"今日消费参考 (按单日 {budget:F0} 元餐饮/日常基准)";
            _row2SubLeft.Text = $"今日已消费 {todaySpent:F2} 元 (共 {todayCount} 笔交易)";
            _row2SubRight.Text = $"今日已用 {Math.Min(100.0, (todaySpent / budget) * 100.0):F0}%";
            _row2Ratio = budgetRemainRatio;
        }

        UpdateBarWidths();
    }

    public void ApplyTheme()
    {
        Background = ThemeManager.Shared.CardBackground;
        BorderBrush = ThemeManager.Shared.CardBorderBrush;
        _headerLabel.Foreground = ThemeManager.Shared.TextSecondary;
        _row1Title.Foreground = ThemeManager.Shared.TextPrimary;
        _row1SubLeft.Foreground = ThemeManager.Shared.TextSecondary;
        _row1SubRight.Foreground = ThemeManager.Shared.TextSecondary;
        _row2Title.Foreground = ThemeManager.Shared.TextPrimary;
        _row2SubLeft.Foreground = ThemeManager.Shared.TextSecondary;
        _row2SubRight.Foreground = ThemeManager.Shared.TextSecondary;
        _row1Track.Background = ThemeManager.Shared.IsDarkTheme
            ? new SolidColorBrush(Color.FromArgb(45, 255, 255, 255))
            : new SolidColorBrush(Color.FromArgb(30, 0, 0, 0));
        _row2Track.Background = _row1Track.Background;
        UpdateBarWidths();
    }

    private void UpdateBarWidths()
    {
        ApplyBarVisual(_row1Track, _row1Fill, _row1Ratio);
        ApplyBarVisual(_row2Track, _row2Fill, _row2Ratio);
    }

    private static void ApplyBarVisual(Border track, Border fill, double ratio)
    {
        double clamped = Math.Clamp(ratio, 0.0, 1.0);
        double trackW = track.ActualWidth > 0 ? track.ActualWidth : 780;
        fill.Width = Math.Max(6.0, trackW * clamped);

        if (clamped < 0.15)
            fill.Background = new SolidColorBrush(Color.FromRgb(220, 53, 69));
        else if (clamped < 0.30)
            fill.Background = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        else
            fill.Background = ThemeManager.Shared.IsDarkTheme
                ? new SolidColorBrush(Color.FromArgb(220, 215, 220, 232))
                : new SolidColorBrush(Color.FromArgb(200, 35, 42, 52));
    }
}

/// <summary>
/// 7 日历史柱状图控件（1:1 复刻 macOS HistoryBarChartView）
/// </summary>
public sealed class HistoryBarChartControl : FrameworkElement
{
    private List<BarChartItem> _items = new();
    private Color _barColor = Color.FromRgb(0, 122, 255);
    private string _unit = string.Empty;

    public HistoryBarChartControl()
    {
        Height = 184;
        ClipToBounds = true;
    }

    public void SetData(IEnumerable<BarChartItem> items, Color barColor, string unit)
    {
        _items = items?.ToList() ?? new List<BarChartItem>();
        _barColor = barColor;
        _unit = unit;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 20 || h <= 20) return;

        var bgRect = new Rect(0.5, 0.5, w - 1, h - 1);
        bool isDark = ThemeManager.Shared.IsDarkTheme;
        var bgBrush = new SolidColorBrush(isDark
            ? Color.FromRgb(28, 30, 38)
            : Color.FromArgb(230, 250, 251, 253));
        var borderPen = new Pen(new SolidColorBrush(isDark
            ? Color.FromArgb(38, 255, 255, 255)
            : Color.FromArgb(30, 0, 0, 0)), 1.0);
        dc.DrawRoundedRectangle(bgBrush, borderPen, bgRect, 10, 10);

        var typeface = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        if (_items.Count == 0)
        {
            var emptyFt = new FormattedText(
                "暂无充足历史统计数据，系统将随日常使用自动积累",
                CultureInfo.CurrentUICulture,
                System.Windows.FlowDirection.LeftToRight,
                typeface,
                12,
                new SolidColorBrush(isDark ? Color.FromRgb(150, 156, 171) : Color.FromRgb(120, 128, 140)),
                dpi);
            dc.DrawText(emptyFt, new Point((w - emptyFt.Width) / 2.0, (h - emptyFt.Height) / 2.0));
            return;
        }

        double maxVal = Math.Max(_items.Select(i => i.Value).Where(v => double.IsFinite(v) && v >= 0).DefaultIfEmpty(0.05).Max(), 0.05);
        double chartTop = 28;
        double chartBottom = h - 28;
        double chartHeight = Math.Max(10.0, chartBottom - chartTop);
        int count = Math.Max(1, _items.Count);
        double barWidth = Math.Min(42.0, Math.Max(10.0, (w - 60.0) / (count * 2.0)));
        double slotWidth = (w - 40.0) / count;

        var dashPen = new Pen(new SolidColorBrush(isDark
            ? Color.FromArgb(30, 255, 255, 255)
            : Color.FromArgb(26, 0, 0, 0)), 1.0)
        {
            DashStyle = new DashStyle(new double[] { 4, 4 }, 0)
        };
        for (int step = 1; step <= 3; step++)
        {
            double y = chartBottom - chartHeight * step / 3.0;
            dc.DrawLine(dashPen, new Point(20, y), new Point(w - 20, y));
        }

        var topBrush = new SolidColorBrush(_barColor);
        var bottomBrush = new SolidColorBrush(Color.FromArgb(190, _barColor.R, _barColor.G, _barColor.B));
        var barGrad = new LinearGradientBrush(topBrush.Color, bottomBrush.Color, new Point(0, 0), new Point(0, 1));
        var valTextBrush = new SolidColorBrush(isDark ? Color.FromRgb(205, 210, 220) : Color.FromRgb(90, 98, 112));
        var dateTextBrush = new SolidColorBrush(isDark ? Color.FromRgb(150, 156, 171) : Color.FromRgb(135, 142, 155));

        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            double centerX = 20.0 + slotWidth * i + slotWidth / 2.0;
            double barX = centerX - barWidth / 2.0;
            double safeVal = double.IsFinite(item.Value) && item.Value >= 0 ? item.Value : 0.0;
            double ratio = Math.Clamp(safeVal / maxVal, 0.0, 1.0);
            double barH = Math.Max(4.0, chartHeight * ratio);
            double barY = chartBottom - barH;

            var barRect = new Rect(barX, barY, barWidth, barH);
            dc.DrawRoundedRectangle(barGrad, null, barRect, 4, 4);

            var valFt = new FormattedText(
                item.DisplayValue,
                CultureInfo.CurrentUICulture,
                System.Windows.FlowDirection.LeftToRight,
                typeface,
                10,
                valTextBrush,
                dpi);
            dc.DrawText(valFt, new Point(centerX - valFt.Width / 2.0, Math.Max(4, barY - valFt.Height - 3)));

            var dateFt = new FormattedText(
                item.Label,
                CultureInfo.CurrentUICulture,
                System.Windows.FlowDirection.LeftToRight,
                typeface,
                10,
                dateTextBrush,
                dpi);
            dc.DrawText(dateFt, new Point(centerX - dateFt.Width / 2.0, chartBottom + 6));
        }
    }
}

public sealed class HistoryTableRow
{
    public string Col1 { get; init; } = string.Empty;
    public string Col2 { get; init; } = string.Empty;
    public string Col3 { get; init; } = string.Empty;
    public string Col4 { get; init; } = string.Empty;
    public string Col5 { get; init; } = string.Empty;
    public string Col6 { get; init; } = string.Empty;
    public Brush Col3Foreground { get; init; } = new SolidColorBrush(Color.FromRgb(30, 34, 40));
    public Brush Col4Foreground { get; init; } = new SolidColorBrush(Color.FromRgb(30, 34, 40));
    public Brush Col5Foreground { get; init; } = new SolidColorBrush(Color.FromRgb(30, 34, 40));
    public FontWeight Col4FontWeight { get; init; } = FontWeights.Normal;
}

/// <summary>
/// 校园用量统计与历史分析窗口 (1:1 移植自 HistoryStatsWindowController.swift)
/// </summary>
public sealed class HistoryStatsWindow : Window
{
    public static HistoryStatsWindow Shared { get; } = new HistoryStatsWindow();

    private readonly Button[] _tabButtons = new Button[4];
    private readonly Button _settingsBtn;
    private readonly Button _exportBtn;
    private readonly Button _ssoBtn;
    private readonly Button _ehallAuthBtn;
    private readonly Button _refreshBtn;
    private readonly ComboBox _ehallSubModeCombo;
    private int _currentEhallSubMode = 0;

    private readonly TextBlock[] _cardTitleLabels = new TextBlock[4];
    private readonly TextBlock[] _cardValueLabels = new TextBlock[4];
    private readonly TextBlock[] _cardSubLabels = new TextBlock[4];

    private readonly HistoryStatsQuotaCardControl _quotaCardView;
    private readonly HistoryBarChartControl _chartView;
    private readonly TextBlock _tableTitleLabel;
    private readonly DataGrid _tableView;
    private Border _topBar = null!;
    private Border _segBorder = null!;
    private readonly Border[] _cardBorders = new Border[4];
    private Border _tableBorder = null!;

    private int _currentMode; // 0: 校园网流量, 1: 宿舍电费, 2: 校园一卡通账单, 3: EHALL综合学生画像
    private List<DailyFlowRecord> _currentFlowRecords = new();
    private List<DailyElectricityRecord> _currentElectricityRecords = new();
    private List<CampusCardTransaction> _currentCardTransactions = new();

    private HistoryStatsWindow()
    {
        Title = "校园用量统计与历史分析 - 合肥工业大学";
        Width = 920;
        Height = 820;
        MinWidth = 860;
        MinHeight = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(244, 245, 248));

        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // 1. 顶部控制条
        _topBar = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(25, 0, 0, 0)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 0, 16, 0)
        };
        var topBarGrid = new Grid();
        topBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _segBorder = new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromRgb(236, 238, 242)),
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center
        };
        var segPanel = new UniformGrid { Rows = 1, Columns = 4, Width = 480, Height = 28 };
        string[] tabNames = { "校园网流量", "宿舍电费", "一卡通账单", "EHALL学生画像" };
        for (int i = 0; i < 4; i++)
        {
            int modeIdx = i;
            var btn = new Button
            {
                Content = tabNames[i],
                FontSize = 11.5,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Padding = new Thickness(6, 2, 6, 2)
            };
            btn.Click += (_, _) => OnSegmentChanged(modeIdx);
            _tabButtons[i] = btn;
            segPanel.Children.Add(btn);
        }
        _segBorder.Child = segPanel;
        Grid.SetColumn(_segBorder, 0);
        topBarGrid.Children.Add(_segBorder);

        var rightBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        _settingsBtn = CreateToolbarButton("宿舍配置...", 98, OnOpenSettings);
        _settingsBtn.Margin = new Thickness(0, 0, 6, 0);
        rightBtns.Children.Add(_settingsBtn);

        // 一卡通账单导出（仅在一卡通标签页显示）
        _exportBtn = CreateToolbarButton("导出账单", 88, OnExportBillClicked);
        _exportBtn.Margin = new Thickness(0, 0, 6, 0);
        _exportBtn.Visibility = Visibility.Collapsed;
        _exportBtn.ToolTip = "按日期、商户、场景与收支方向筛选后导出 CSV / JSON";
        rightBtns.Children.Add(_exportBtn);

        _ssoBtn = CreateToolbarButton("统一认证", 88, OnOpenUnifiedLogin);
        _ssoBtn.Margin = new Thickness(0, 0, 6, 0);
        rightBtns.Children.Add(_ssoBtn);

        _ehallAuthBtn = CreateToolbarButton("EHALL授权", 96, OnEhallAuthClicked);
        _ehallAuthBtn.Margin = new Thickness(0, 0, 6, 0);
        rightBtns.Children.Add(_ehallAuthBtn);

        _refreshBtn = CreateToolbarButton("立即刷新", 80, OnRefreshClicked, isPrimary: true);
        rightBtns.Children.Add(_refreshBtn);

        Grid.SetColumn(rightBtns, 2);
        topBarGrid.Children.Add(rightBtns);
        _topBar.Child = topBarGrid;
        Grid.SetRow(_topBar, 0);
        rootGrid.Children.Add(_topBar);

        // 2. 4 个指标统计卡片
        var cardsGrid = new UniformGrid
        {
            Rows = 1,
            Columns = 4,
            Margin = new Thickness(20, 12, 20, 10),
            Height = 76
        };
        for (int i = 0; i < 4; i++)
        {
            var cardBorder = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(26, 0, 0, 0)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(i == 0 ? 0 : 6, 0, i == 3 ? 0 : 6, 0),
                Padding = new Thickness(14, 8, 14, 6)
            };

            var stack = new DockPanel();

            var titleLbl = new TextBlock
            {
                Text = "指标",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(110, 116, 128)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            DockPanel.SetDock(titleLbl, Dock.Top);
            stack.Children.Add(titleLbl);

            var subLbl = new TextBlock
            {
                Text = "--",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(140, 146, 158)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            DockPanel.SetDock(subLbl, Dock.Bottom);
            stack.Children.Add(subLbl);

            var valLbl = new TextBlock
            {
                Text = "--",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(valLbl);

            cardBorder.Child = stack;
            cardsGrid.Children.Add(cardBorder);

            _cardBorders[i] = cardBorder;
            _cardTitleLabels[i] = titleLbl;
            _cardValueLabels[i] = valLbl;
            _cardSubLabels[i] = subLbl;
        }
        Grid.SetRow(cardsGrid, 1);
        rootGrid.Children.Add(cardsGrid);

        // 3. 套餐限额进度条卡片
        _quotaCardView = new HistoryStatsQuotaCardControl
        {
            Margin = new Thickness(20, 0, 20, 10)
        };
        Grid.SetRow(_quotaCardView, 2);
        rootGrid.Children.Add(_quotaCardView);

        // 4. 7日柱状图
        _chartView = new HistoryBarChartControl
        {
            Margin = new Thickness(20, 0, 20, 10),
            Height = 184
        };
        Grid.SetRow(_chartView, 3);
        rootGrid.Children.Add(_chartView);

        // 5. 表格标题与 EHALL 子模式选择
        var tableHeaderGrid = new Grid { Margin = new Thickness(20, 0, 20, 6) };
        tableHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tableHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _tableTitleLabel = new TextBlock
        {
            Text = "历史详细记录",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(95, 102, 114)),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_tableTitleLabel, 0);
        tableHeaderGrid.Children.Add(_tableTitleLabel);

        _ehallSubModeCombo = new ComboBox
        {
            Width = 220,
            Height = 26,
            FontSize = 11.5,
            Visibility = Visibility.Collapsed
        };
        _ehallSubModeCombo.Items.Add("1. 餐饮档口消费排行 (Top 10)");
        _ehallSubModeCombo.Items.Add("2. 就餐消费频次分布");
        _ehallSubModeCombo.Items.Add("3. 各学年月度与日度均值");
        _ehallSubModeCombo.Items.Add("4. 历年学分与 GPA 趋势图");
        _ehallSubModeCombo.Items.Add("5. 课程成绩极值与类别对比");
        _ehallSubModeCombo.Items.Add("6. 第二课堂八角星成绩单");
        _ehallSubModeCombo.Items.Add("7. 学年总消费与全校均值对比");
        _ehallSubModeCombo.Items.Add("8. 荣誉表彰与奖学金统计");
        _ehallSubModeCombo.Items.Add("9. 志愿公益工时与德育分");
        _ehallSubModeCombo.Items.Add("10. 历年学生体质健康测试");
        _ehallSubModeCombo.Items.Add("11. 图书入馆学习与借阅分布");
        _ehallSubModeCombo.SelectedIndex = 0;
        _ehallSubModeCombo.SelectionChanged += (_, _) =>
        {
            if (_ehallSubModeCombo.SelectedIndex >= 0)
            {
                _currentEhallSubMode = _ehallSubModeCombo.SelectedIndex;
                ReloadData();
            }
        };
        Grid.SetColumn(_ehallSubModeCombo, 1);
        tableHeaderGrid.Children.Add(_ehallSubModeCombo);

        Grid.SetRow(tableHeaderGrid, 4);
        rootGrid.Children.Add(tableHeaderGrid);

        // 6. 底部明细表格
        _tableBorder = new Border
        {
            Margin = new Thickness(20, 0, 20, 18),
            CornerRadius = new CornerRadius(8),
            BorderBrush = new SolidColorBrush(Color.FromArgb(32, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
            ClipToBounds = true
        };

        _tableView = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserReorderColumns = false,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = new SolidColorBrush(Color.FromArgb(16, 0, 0, 0)),
            HeadersVisibility = DataGridHeadersVisibility.Column,
            RowHeight = 27,
            AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(249, 250, 252)),
            Background = Brushes.White,
            BorderThickness = new Thickness(0),
            SelectionMode = DataGridSelectionMode.Single,
            FontSize = 11.5
        };
        _tableBorder.Child = _tableView;
        Grid.SetRow(_tableBorder, 5);
        rootGrid.Children.Add(_tableBorder);

        Content = rootGrid;

        ThemeManager.Shared.ApplyWindowTheme(this);
        ApplyTheme();
        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(() =>
        {
            ApplyTheme();
            ReloadData();
        });

        Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };

        AppEvents.HistoryStatsUpdated += () => AppEvents.InvokeOnUI(ReloadData);
        AppEvents.DormElectricityUpdated += () => AppEvents.InvokeOnUI(ReloadData);
        AppEvents.CampusCardUpdated += () => AppEvents.InvokeOnUI(ReloadData);
        AppEvents.NetworkDataUpdated += () => AppEvents.InvokeOnUI(ReloadData);
        AppEvents.StudentPortraitUpdated += () => AppEvents.InvokeOnUI(ReloadData);

        UpdateSegmentButtonStyles();
        ThemeManager.Shared.ApplyComboBoxTheme(_ehallSubModeCombo);
        ApplyToolbarButtonTheme(_settingsBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_exportBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_ssoBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_ehallAuthBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_refreshBtn, isPrimary: true);
        ReloadData();
    }

    private void ApplyTheme()
    {
        ThemeManager.Shared.ApplyWindowTheme(this);
        Background = ThemeManager.Shared.WindowBackground;
        Foreground = ThemeManager.Shared.TextPrimary;

        if (_topBar != null)
        {
            _topBar.Background = ThemeManager.Shared.TopBarBackground;
            _topBar.BorderBrush = ThemeManager.Shared.CardBorderBrush;
        }

        if (_segBorder != null)
        {
            _segBorder.Background = ThemeManager.Shared.ControlBackground;
        }

        if (_tableTitleLabel != null)
        {
            _tableTitleLabel.Foreground = ThemeManager.Shared.TextPrimary;
        }

        _quotaCardView?.ApplyTheme();

        for (int i = 0; i < 4; i++)
        {
            if (_cardBorders[i] != null)
            {
                _cardBorders[i].Background = ThemeManager.Shared.CardBackground;
                _cardBorders[i].BorderBrush = ThemeManager.Shared.CardBorderBrush;
                _cardTitleLabels[i].Foreground = ThemeManager.Shared.TextSecondary;
                _cardSubLabels[i].Foreground = ThemeManager.Shared.TextMuted;
            }
        }

        if (_tableBorder != null)
        {
            _tableBorder.Background = ThemeManager.Shared.TableBackground;
            _tableBorder.BorderBrush = ThemeManager.Shared.CardBorderBrush;
        }

        if (_tableView != null)
        {
            ThemeManager.Shared.ApplyDataGridTheme(_tableView);
            _tableView.Background = ThemeManager.Shared.TableBackground;
            _tableView.RowBackground = ThemeManager.Shared.TableBackground;
            _tableView.AlternatingRowBackground = ThemeManager.Shared.TableAlternatingBackground;
            _tableView.HorizontalGridLinesBrush = ThemeManager.Shared.TableGridLineBrush;
            _tableView.Foreground = ThemeManager.Shared.TextPrimary;
        }

        UpdateSegmentButtonStyles();
        ThemeManager.Shared.ApplyComboBoxTheme(_ehallSubModeCombo);
        ApplyToolbarButtonTheme(_settingsBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_exportBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_ssoBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_ehallAuthBtn, isPrimary: false);
        ApplyToolbarButtonTheme(_refreshBtn, isPrimary: true);
    }

    private static Button CreateToolbarButton(string title, double width, Action onClick, bool isPrimary = false)
    {
        var btn = new Button
        {
            Content = title,
            Width = width,
            Height = 28,
            FontSize = 12,
            Cursor = Cursors.Hand,
            Background = isPrimary ? ThemeManager.Shared.Accent : ThemeManager.Shared.ControlBackground,
            Foreground = isPrimary ? Brushes.White : ThemeManager.Shared.TextPrimary,
            BorderBrush = isPrimary ? ThemeManager.Shared.Accent : ThemeManager.Shared.ControlBorderBrush,
            BorderThickness = new Thickness(1)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void UpdateSegmentButtonStyles()
    {
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool selected = (i == _currentMode);
            _tabButtons[i].Background = selected
                ? ThemeManager.Shared.Accent
                : Brushes.Transparent;
            _tabButtons[i].Foreground = selected
                ? Brushes.White
                : ThemeManager.Shared.TextSecondary;
            _tabButtons[i].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private static void ApplyToolbarButtonTheme(Button button, bool isPrimary)
    {
        button.Background = isPrimary ? ThemeManager.Shared.Accent : ThemeManager.Shared.ControlBackground;
        button.Foreground = isPrimary ? Brushes.White : ThemeManager.Shared.TextPrimary;
        button.BorderBrush = isPrimary ? ThemeManager.Shared.Accent : ThemeManager.Shared.ControlBorderBrush;
    }

    public void ShowWindow(int mode = 0)
    {
        CampusMainWindow.Shared.ShowHistoryStats(mode);
        return;
    }

    private void LegacyShowWindow(int mode = 0)
    {
        _currentMode = Math.Clamp(mode, 0, 3);
        ApplyTheme();
        UpdateSegmentButtonStyles();

        if (!IsVisible)
            Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        Focus();

        ReloadData();

        if (_currentMode == 1 || ElectricityService.Shared.LatestData == null)
        {
            ElectricityService.Shared.FetchData((_, _) => ReloadData());
        }
        if (_currentMode == 2 || CampusCardService.Shared.LatestData == null)
        {
            CampusCardService.Shared.FetchData((_, _) => ReloadData());
        }
        if (_currentMode == 3 && StudentPortraitEatService.Shared.LatestData == null)
        {
            _ = StudentPortraitEatService.Shared.SyncAsync();
        }
        if (_currentMode == 0 || _currentFlowRecords.Count == 0)
        {
            CampusNetworkClient.Shared.FetchData();
            CampusNetworkClient.Shared.FetchOnlineDevices();
        }
    }

    private void OnSegmentChanged(int mode)
    {
        _currentMode = mode;
        UpdateSegmentButtonStyles();
        ReloadData();

        if (_currentMode == 1 && ElectricityService.Shared.LatestData == null)
        {
            ElectricityService.Shared.FetchData((_, _) => ReloadData());
        }
        else if (_currentMode == 2 && CampusCardService.Shared.LatestData == null)
        {
            CampusCardService.Shared.FetchData((_, _) => ReloadData());
        }
        else if (_currentMode == 3 && StudentPortraitEatService.Shared.LatestData == null)
        {
            _ = StudentPortraitEatService.Shared.SyncAsync();
        }
    }

    private void OnRefreshClicked()
    {
        CampusNetworkClient.Shared.FetchData();
        CampusNetworkClient.Shared.FetchOnlineDevices();
        ElectricityService.Shared.FetchData((_, _) => ReloadData());
        CampusCardService.Shared.FetchData((_, _) => ReloadData());
        if (_currentMode == 3)
        {
            _ = StudentPortraitEatService.Shared.SyncAsync();
        }
    }

    private async void OnEhallAuthClicked()
    {
        // 与 macOS 一致：没有 TGC 时直接拉起统一身份认证窗口，而不是先报错
        if (string.IsNullOrWhiteSpace(SettingsManager.Shared.CasTgcCookie))
        {
            OnOpenUnifiedLogin();
            return;
        }

        _ehallAuthBtn.IsEnabled = false;
        _ehallAuthBtn.Content = "授权中...";
        try
        {
            var (ok, _, err) = await StudentPortraitEatService.Shared.SyncAsync();
            if (!ok)
            {
                var message = err ?? "授权失败，请先完成统一身份认证";
                // 统一认证过期（401）时 macOS 会直接弹出登录窗口；Windows 先询问再打开，避免打断用户操作
                var needRelogin = message.Contains("统一身份认证") || message.Contains("重新登录") || message.Contains("失效");
                if (needRelogin)
                {
                    var choice = MessageBox.Show(this,
                        $"{message}\n\n是否立即打开统一身份认证窗口重新登录？登录成功后会自动重新授权并同步画像。",
                        "EHALL 授权提示", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (choice == MessageBoxResult.Yes) OnOpenUnifiedLogin();
                }
                else
                {
                    MessageBox.Show(this, message, "EHALL 授权提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                ReloadData();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"EHALL 授权失败：{ex.Message}", "EHALL 授权提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _ehallAuthBtn.IsEnabled = true;
            _ehallAuthBtn.Content = "EHALL授权";
        }
    }

    private static void OnOpenUnifiedLogin()
    {
        UnifiedLoginWebWindow.Shared.ShowLoginWindow();
    }

    private void OnOpenSettings()
    {
        if (_currentMode == 2)
        {
            PromptCampusCardBudgetSettings();
        }
        else
        {
            SettingsWindow.Shared.ShowSettings();
        }
    }

    /// <summary>打开一卡通账单导出对话框（对照 macOS CampusCardExportDialog）。</summary>
    private void OnExportBillClicked()
    {
        var card = CampusCardService.Shared.LatestData;
        var transactions = card?.Transactions ?? _currentCardTransactions;
        if (transactions == null || transactions.Count == 0)
        {
            MessageBox.Show(this,
                "暂无可导出的一卡通流水。请先在一卡通标签页点击「立即刷新」拉取最新账单。",
                "没有交易记录", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        new CampusCardExportDialog(this, transactions, card).Show();
    }

    private void PromptCampusCardBudgetSettings()    {
        var dialog = new Window
        {
            Title = "校园一卡通消费预算与预警设置",
            Width = 400,
            Height = 235,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = ThemeManager.Shared.WindowBackground,
            Foreground = ThemeManager.Shared.TextPrimary
        };

        var root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        root.Children.Add(new TextBlock
        {
            Text = "可自定义单日餐饮/日常消费参考基准（默认 30 元）以及卡内余额不足提醒红线（默认 15 元）：",
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        });

        var row1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        row1.Children.Add(new TextBlock
        {
            Text = "单日消费预算基准：",
            Width = 130,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Right
        });
        var budgetBox = new TextBox
        {
            Width = 90,
            Height = 24,
            VerticalContentAlignment = VerticalAlignment.Center,
            Text = $"{SettingsManager.Shared.CampusCardDailyBudget:F0}"
        };
        row1.Children.Add(budgetBox);
        row1.Children.Add(new TextBlock
        {
            Text = " 元 / 天",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(110, 116, 128))
        });
        root.Children.Add(row1);

        var row2 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
        row2.Children.Add(new TextBlock
        {
            Text = "低余额预警红线：",
            Width = 130,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Right
        });
        var threshBox = new TextBox
        {
            Width = 90,
            Height = 24,
            VerticalContentAlignment = VerticalAlignment.Center,
            Text = $"{SettingsManager.Shared.CampusCardLowWarningThreshold:F0}"
        };
        row2.Children.Add(threshBox);
        row2.Children.Add(new TextBlock
        {
            Text = " 元",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(110, 116, 128))
        });
        root.Children.Add(row2);

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var resetBtn = CreateToolbarButton("恢复默认 (30元/15元)", 135, () =>
        {
            SettingsManager.Shared.CampusCardDailyBudget = 30.0;
            SettingsManager.Shared.CampusCardLowWarningThreshold = 15.0;
            SettingsManager.Shared.Save();
            ReloadData();
            AppEvents.RaiseCampusCardUpdated();
            dialog.Close();
        });
        resetBtn.Margin = new Thickness(0, 0, 8, 0);
        btnRow.Children.Add(resetBtn);

        var cancelBtn = CreateToolbarButton("取消", 68, () => dialog.Close());
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        btnRow.Children.Add(cancelBtn);

        var saveBtn = CreateToolbarButton("保存", 76, () =>
        {
            if (double.TryParse(budgetBox.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double b) && b > 0)
                SettingsManager.Shared.CampusCardDailyBudget = b;
            if (double.TryParse(threshBox.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double t) && t > 0)
                SettingsManager.Shared.CampusCardLowWarningThreshold = t;
            SettingsManager.Shared.Save();
            ReloadData();
            AppEvents.RaiseCampusCardUpdated();
            dialog.Close();
        }, isPrimary: true);
        btnRow.Children.Add(saveBtn);

        root.Children.Add(btnRow);
        dialog.Content = root;
        ThemeManager.Shared.ApplyWindowTheme(dialog);
        dialog.ShowDialog();
    }

    public void ReloadData()
    {
        _currentFlowRecords = CampusHistoryManager.Shared.GetPastDaysFlowRecords(90).AsEnumerable().Reverse().ToList();
        _currentElectricityRecords = CampusHistoryManager.Shared.GetPastDaysElectricityRecords(90).AsEnumerable().Reverse().ToList();
        _currentCardTransactions = CampusCardService.Shared.LatestData?.Transactions ?? new List<CampusCardTransaction>();

        if (_currentMode == 0)
        {
            _settingsBtn.Content = "宿舍配置...";
            _tableTitleLabel.Text = "校园网每日流量明细";
            _ehallSubModeCombo.Visibility = Visibility.Collapsed;
            _quotaCardView.Visibility = Visibility.Visible;
            _exportBtn.Visibility = Visibility.Collapsed;
        }
        else if (_currentMode == 1)
        {
            _settingsBtn.Content = "宿舍配置...";
            _tableTitleLabel.Text = "宿舍每日用电历史记录";
            _ehallSubModeCombo.Visibility = Visibility.Collapsed;
            _quotaCardView.Visibility = Visibility.Visible;
            _exportBtn.Visibility = Visibility.Collapsed;
        }
        else if (_currentMode == 2)
        {
            _settingsBtn.Content = "一卡通预算...";
            _ehallSubModeCombo.Visibility = Visibility.Collapsed;
            _quotaCardView.Visibility = Visibility.Visible;
            _exportBtn.Visibility = Visibility.Visible;
            if (CampusCardService.Shared.LatestData is { } card)
            {
                var breakdown = card.ExpenseStructureBreakdown();
                _tableTitleLabel.Text =
                    $"校园一卡通近期账单 ({_currentCardTransactions.Count}笔 · 早 ¥{breakdown.BreakfastRMB:F0} / 午 ¥{breakdown.LunchRMB:F0} / 晚 ¥{breakdown.DinnerRMB:F0} / 其他 ¥{breakdown.OtherRMB:F0})";
            }
            else
            {
                _tableTitleLabel.Text = $"校园一卡通近期交易流水 (最近 {_currentCardTransactions.Count} 笔)";
            }
        }
        else
        {
            _settingsBtn.Content = "宿舍配置...";
            _ehallSubModeCombo.Visibility = Visibility.Visible;
            _quotaCardView.Visibility = Visibility.Collapsed;
            _exportBtn.Visibility = Visibility.Collapsed;
            var data = StudentPortraitEatService.Shared.LatestData;
            _tableTitleLabel.Text = PortraitTableTitle(data);
        }

        UpdateCards();
        if (_currentMode < 3)
        {
            _quotaCardView.Refresh(_currentMode);
        }
        UpdateChart();
        PopulateTable();
    }

    private void UpdateCards()
    {
        if (_currentMode == 0)
        {
            SetCard(0, "今日新增用量", FormatMB(CampusHistoryManager.Shared.TodayFlowDeltaMB), "今日产生流量消耗", Color.FromRgb(0, 122, 255));
            SetCard(1, "近 7 天累计消耗", FormatMB(CampusHistoryManager.Shared.Past7DaysFlowTotalMB), "近一周网络流量总计", Color.FromRgb(88, 86, 214));
            SetCard(2, "近 7 天日均消耗", FormatMB(CampusHistoryManager.Shared.Past7DaysFlowDailyAverageMB) + "/天", "每日平均使用水平", Color.FromRgb(48, 176, 199));

            var netData = CampusNetworkClient.Shared.LatestData;
            string balText;
            if (!string.IsNullOrWhiteSpace(netData.Balance) && netData.Balance != "-- 元")
            {
                balText = netData.Balance;
            }
            else if ((_currentFlowRecords.FirstOrDefault()?.BalanceRMB ?? CampusHistoryManager.Shared.LatestFlowBalanceRMB) is { } lastBal)
            {
                balText = $"{lastBal:F2} 元";
            }
            else
            {
                balText = "-- 元";
            }

            double bestMonthlyMB = Math.Max(netData.UsedMB ?? 0.0, CampusHistoryManager.Shared.CurrentMonthUsedFlowMB);
            string monthlyUsedStr = (bestMonthlyMB > 0 || netData.UsedMB.HasValue)
                ? $"本月累计已用 {FormatMB(bestMonthlyMB)}"
                : "校园网账户实时余额";

            SetCard(3, "校园网账户余额", balText, monthlyUsedStr, Color.FromRgb(40, 180, 99));
        }
        else if (_currentMode == 1)
        {
            if (!SettingsManager.Shared.IsDormConfigured)
            {
                var gray = Color.FromRgb(142, 142, 147);
                SetCard(0, "当前剩余电费", "未配置", "请先在「设置」中填写楼栋与房间号", gray);
                SetCard(1, "今日消耗电费", "--", "配置宿舍后可查看", gray);
                SetCard(2, "近 7 天日均支出", "--", "配置宿舍后可查看", gray);
                SetCard(3, "预计可用天数", "--", "配置宿舍后可查看", gray);
                return;
            }

            var elec = ElectricityService.Shared.LatestData;
            var fallbackElec = _currentElectricityRecords.FirstOrDefault() ?? CampusHistoryManager.Shared.LatestElectricityRecord;
            double? balRMB = elec?.BalanceRMB ?? fallbackElec?.BalanceRMB;
            double? kwhVal = elec?.RemainingKWh ?? fallbackElec?.RemainingKWh;
            bool isLow = balRMB.HasValue && balRMB.Value < SettingsManager.Shared.ElectricityLowWarningThreshold;
            string balStr = elec?.DisplayBalance ?? (balRMB.HasValue ? $"{balRMB.Value:F2} 元" : "获取中...");
            Color balColor = isLow ? Color.FromRgb(220, 53, 69) : Color.FromRgb(245, 158, 11);
            string powerStr = elec?.DisplayPower ?? (kwhVal.HasValue ? $"剩余 {kwhVal.Value:F1} 度" : "正在查询电量...");
            string warnText = isLow ? "⚠️ 余额偏低，请及时充值" : powerStr;
            SetCard(0, "当前剩余电费", balStr, warnText, balColor);

            double todayCost = CampusHistoryManager.Shared.TodayElectricityCostRMB;
            double todayKWh = CampusHistoryManager.Shared.TodayElectricityUsedKWh;
            SetCard(1, "今日消耗电费", $"{todayCost:F2} 元", $"今日用电约 {todayKWh:F1} 度", Color.FromRgb(155, 89, 182));

            double dailyAvg = CampusHistoryManager.Shared.Past7DaysElectricityDailyAverageCostRMB;
            SetCard(2, "近 7 天日均支出", $"{dailyAvg:F2} 元/天", "基于一周消费模型测算", Color.FromRgb(160, 105, 55));

            int? daysLeft = CampusHistoryManager.Shared.EstimatedElectricityDaysRemaining;
            string daysStr = daysLeft.HasValue ? $"约 {daysLeft.Value} 天" : "测算中...";
            SetCard(3, "预计可用天数", daysStr, "智能预测电费耗尽时间", Color.FromRgb(40, 180, 99));
        }
        else if (_currentMode == 2)
        {
            var card = CampusCardService.Shared.LatestData;
            if (card == null)
            {
                var gray = Color.FromRgb(142, 142, 147);
                SetCard(0, "校园卡当前余额", "获取中...", "正在向慧新易校查询一卡通", gray);
                SetCard(1, "今日 / 本月消费", "--", "等待同步账单流水", gray);
                SetCard(2, "近 7 天日均消费", "--", "等待同步账单流水", gray);
                SetCard(3, "消费结构占比", "--", "等待同步", gray);
                return;
            }

            bool isLow = card.IsLowBalance;
            Color balColor = isLow ? Color.FromRgb(220, 53, 69) : Color.FromRgb(40, 180, 99);
            double monthRecharged = card.CurrentMonthRechargedRMB();
            string subInfo;
            if (isLow)
                subInfo = $"⚠️ 低于预警阈值 ({SettingsManager.Shared.CampusCardLowWarningThreshold:F0}元)";
            else if (monthRecharged > 0)
                subInfo = $"本月已充值 {monthRecharged:F0} 元 · 状态{card.CardStatusText}";
            else
                subInfo = $"卡号 {card.CardAccount} · 状态{card.CardStatusText}";

            SetCard(0, "校园卡当前余额", card.DisplayBalance, subInfo, balColor);

            double todaySpent = card.TodaySpentRMB();
            int todayCount = card.TodayExpenseCount();
            double monthSpent = card.CurrentMonthSpentRMB();
            int monthCount = card.CurrentMonthExpenseCount();
            SetCard(
                1,
                $"今日消费 ({todayCount}笔)",
                $"{todaySpent:F2} 元",
                $"本月累计 {monthSpent:F2} 元 ({monthCount}笔)",
                Color.FromRgb(245, 158, 11));

            var dailyList = card.DailyExpenseSummary(7);
            int activeDays = Math.Max(1, dailyList.Count(x => x.SpentRMB > 0));
            double weekSum = dailyList.Sum(x => x.SpentRMB);
            double dailyAvg = weekSum / activeDays;
            SetCard(
                2,
                "近 7 日活跃日均",
                $"{dailyAvg:F2} 元/天",
                $"近 7 日共支出 {weekSum:F2} 元",
                Color.FromRgb(88, 86, 214));

            var breakdown = card.ExpenseStructureBreakdown();
            SetCard(
                3,
                "消费场景与三餐占比",
                breakdown.RatioSummaryText,
                breakdown.TopMerchantsText,
                Color.FromRgb(48, 176, 199));
        }
        else
        {
            UpdatePortraitCards(StudentPortraitEatService.Shared.LatestData);
        }
    }

    /// <summary>
    /// EHALL 画像表格标题：与 macOS 端按子视图生成统计摘要的文案一致。
    /// </summary>
    private string PortraitTableTitle(StudentPortraitEatData? data)
    {
        if (data == null)
        {
            return StudentPortraitEatService.Shared.LastErrorMessage != null
                ? $"EHALL画像未同步：{StudentPortraitEatService.Shared.LastErrorMessage}"
                : "EHALL学生画像：点击「EHALL授权 / 刷新」同步";
        }

        switch (_currentEhallSubMode)
        {
            case 0:
                return $"常去消费档口与金额排行 (已归档 Top {data.TopMine.Count} 热门地点)";
            case 1:
                return $"消费就餐地点频次分布 (累计已记录 {data.FrequencyMine.Sum(x => x.Count)} 次刷卡)";
            case 2:
                return "各学年月度与日度消费模型 (本人 vs 全校对比)";
            case 3:
                return "本科培养方案修读学分与历学期 GPA 走势对比";
            case 4:
                return "各类别课程均分与成绩极值对比分析";
            case 5:
                return "第二课堂成绩单考核与 8 大素养星级画像";
            case 6:
                return $"各学年总消费归档 ({data.Annual.Count} 个学年 · EHALL 授权独立)";
            case 7:
                {
                    int totalAwards = data.AwardSummary?.TotalCount ?? (data.AwardList?.Sum(x => x.Count) ?? 0);
                    double totalMoney = data.AwardSummary?.TotalMoney ?? (data.AwardList?.Sum(x => x.TotalMoney) ?? 0.0);
                    return $"荣誉表彰与奖学金 (累计获奖 {totalAwards} 项 · 奖金 ¥{totalMoney:F0})";
                }
            case 8:
                {
                    double totalHours = data.VolunteerCompare?.MyTotalHours ?? (data.VolunteerWelfare?.Sum(x => x.Hours) ?? 0.0);
                    double avgHours = data.VolunteerCompare?.AvgTotalHours ?? 0.0;
                    return $"志愿公益工时与德育积分 (本人 {totalHours:F1}h vs 全校均值 {avgHours:F1}h)";
                }
            case 9:
                return "历年学生体质健康标准测试 (本人成绩 vs 全校平均)";
            case 10:
                {
                    double schoolH = data.LibraryStudyTime?.CampusHours ?? 0.0;
                    double majorH = data.LibraryStudyTime?.MajorHours ?? 0.0;
                    return $"图书馆入馆学习时长与全校图书借阅分布 (全校均 {schoolH:F0}h · 专业均 {majorH:F1}h)";
                }
            default:
                return "EHALL综合学生画像";
        }
    }

    /// <summary>
    /// EHALL 画像 KPI 卡片：与 macOS 端按子视图切换的 4 卡片口径保持一致。
    /// </summary>
    private void UpdatePortraitCards(StudentPortraitEatData? data)
    {
        var gray = Color.FromRgb(142, 142, 147);
        if (data == null)
        {
            string message = StudentPortraitEatService.Shared.LastErrorMessage ?? "点击上方 EHALL 授权 / 刷新";
            SetCard(0, "年度消费累计", "等待授权", message, gray);
            SetCard(1, "个人日均 / 校区日均", "--", "学生画像授权后展示", gray);
            SetCard(2, "常去消费地点", "--", "EHALL 提供消费地点排行", gray);
            SetCard(3, "每日消费频次", "--", "EHALL 提供全校对比", gray);
            return;
        }

        switch (_currentEhallSubMode)
        {
            case 3: // 学分绩点
                {
                    var gpaList = data.GpaHistory ?? new List<StudentPortraitGPAPoint>();
                    var latestGpa = gpaList.LastOrDefault();
                    SetCard(
                        0,
                        "最新学期绩点 (GPA)",
                        latestGpa != null ? $"{latestGpa.Gpa:F2}" : "--",
                        latestGpa != null ? $"{latestGpa.Semester} · 年级均值 {latestGpa.AverageGPA:F2}" : "暂无学期绩点",
                        Color.FromRgb(175, 82, 222));

                    double? credits = data.CompletedCredits ?? latestGpa?.Credits;
                    double? totalReq = data.TotalRequiredCredits ?? latestGpa?.TotalCredits;
                    double pct = (credits.HasValue && totalReq.HasValue && totalReq.Value > 0)
                        ? credits.Value / totalReq.Value * 100.0
                        : 0.0;
                    SetCard(
                        1,
                        "已修学分 / 培养要求",
                        credits.HasValue ? $"{credits.Value:F1} 学分" : "--",
                        totalReq.HasValue ? $"总要求 {totalReq.Value:F0} 学分 · 完成 {pct:F1}%" : "学业修读进展",
                        Color.FromRgb(10, 132, 255));

                    if (latestGpa != null)
                    {
                        double depDiff = latestGpa.Gpa - latestGpa.AverageGPA;
                        SetCard(
                            2,
                            "最新绩点相对优势",
                            $"{(depDiff >= 0 ? "+" : "")}{depDiff:F2}",
                            depDiff >= 0 ? "领先年级均值 · 表现优异" : "低于年级均值",
                            depDiff >= 0 ? Color.FromRgb(52, 199, 89) : Color.FromRgb(255, 159, 10));
                    }
                    else
                    {
                        SetCard(2, "最新绩点相对优势", "--", "暂无年级对比数据", gray);
                    }

                    double avgGpaVal = gpaList.Count > 0 ? gpaList.Average(g => g.Gpa) : 0.0;
                    SetCard(
                        3,
                        "历年平均绩点 (GPA)",
                        avgGpaVal > 0 ? $"{avgGpaVal:F2}" : "--",
                        $"{gpaList.Count} 个学期 · 稳居前列",
                        Color.FromRgb(88, 86, 214));
                }
                break;

            case 4: // 课程成绩
                {
                    if (data.CourseExtremes is { } ext)
                    {
                        SetCard(0, "历史最高课程成绩", $"{ext.HighestScore:F0} 分", $"{ext.HighestCourseName} · 满分优异", Color.FromRgb(52, 199, 89));
                        SetCard(1, "历史最低课程成绩", $"{ext.LowestScore:F0} 分", $"{ext.LowestCourseName} · 合格通过", Color.FromRgb(255, 159, 10));
                    }
                    else
                    {
                        SetCard(0, "历史最高课程成绩", "--", "暂无极值数据", gray);
                        SetCard(1, "历史最低课程成绩", "--", "暂无极值数据", gray);
                    }

                    var pubStat = data.CourseTypeStats?.FirstOrDefault(x => x.CategoryName.Contains("公共"));
                    SetCard(
                        2,
                        "公共基础课均分",
                        pubStat != null ? $"{pubStat.AverageScore:F2} 分" : "--",
                        pubStat != null ? $"最高 {pubStat.HighestScore:F0} / 最低 {pubStat.LowestScore:F0}" : "基础理论扎实",
                        Color.FromRgb(48, 176, 199));

                    var reqStat = data.CourseTypeStats?.FirstOrDefault(x => x.CategoryName.Contains("必修"));
                    SetCard(
                        3,
                        "专业必修课均分",
                        reqStat != null ? $"{reqStat.AverageScore:F2} 分" : "--",
                        reqStat != null ? $"最高 {reqStat.HighestScore:F0} / 最低 {reqStat.LowestScore:F0}" : "专业核心过硬",
                        Color.FromRgb(10, 132, 255));
                }
                break;

            case 5: // 第二课堂
                {
                    if (data.SecondClass is { } secondClass)
                    {
                        var dims = new (string Name, int Stars)[]
                        {
                            ("科创", secondClass.TechInnovationStars),
                            ("体育", secondClass.SportsFitnessStars),
                            ("公益", secondClass.PublicWelfareStars),
                            ("劳动", secondClass.LaborPracticeStars),
                            ("文艺", secondClass.ArtsCultureStars),
                            ("技能", secondClass.SkillsProjectStars),
                            ("实践", secondClass.SocialPracticeStars),
                            ("思政", secondClass.IdeologicalStars)
                        };
                        var topDims = dims.OrderByDescending(d => d.Stars).Take(2).ToList();
                        var topText = topDims.Count > 0 ? string.Join(" / ", topDims.Select(d => $"{d.Name} {Math.Max(0, d.Stars)}★")) : "--";
                        int totalStars = dims.Sum(d => Math.Max(0, d.Stars));
                        string evalText = totalStars >= 32 ? "综合优秀" : (totalStars >= 20 ? "综合良好" : (totalStars > 0 ? "持续积累中" : "暂无星级记录"));
                        SetCard(0, "第二课堂必修等级", $"{secondClass.RequiredLevel} 级", "成绩单必修模块等级", Color.FromRgb(52, 199, 89));
                        SetCard(1, "第二课堂选修等级", $"{secondClass.ElectiveLevel} 级", "成绩单选修模块等级", Color.FromRgb(10, 132, 255));
                        string starsSummary = $"科创 {secondClass.TechInnovationStars}★ · 健身 {secondClass.SportsFitnessStars}★ · 公益 {secondClass.PublicWelfareStars}★";
                        SetCard(2, "优势特长维度", topText, starsSummary, Color.FromRgb(255, 159, 10));
                        SetCard(3, "综合星级评定", evalText, $"八大维度共 {totalStars}★", Color.FromRgb(175, 82, 222));
                    }
                    else
                    {
                        SetCard(0, "第二课堂必修等级", "--", "等待同步二课数据", gray);
                        SetCard(1, "第二课堂选修等级", "--", "等待同步二课数据", gray);
                        SetCard(2, "顶尖优势特长维度", "--", "等待同步二课数据", gray);
                        SetCard(3, "综合素养整体评定", "--", "等待同步二课数据", gray);
                    }
                }
                break;

            case 7: // 荣誉表彰与奖学金
                {
                    int count = data.AwardSummary?.TotalCount ?? (data.AwardList?.Sum(x => x.Count) ?? 0);
                    double money = data.AwardSummary?.TotalMoney ?? (data.AwardList?.Sum(x => x.TotalMoney) ?? 0.0);
                    SetCard(0, "累计获奖与荣誉总数", $"{count} 项", "国家/省/市/校级荣誉汇总", Color.FromRgb(255, 159, 10));
                    SetCard(1, "累计奖学金资助总额", $"{money:F0} 元", "各项奖学金与表彰奖励", Color.FromRgb(52, 199, 89));
                    int schoolCount = data.AwardList?.FirstOrDefault(x => x.Code == 4)?.Count ?? 0;
                    int provCount = data.AwardList?.FirstOrDefault(x => x.Code == 2)?.Count ?? 0;
                    SetCard(2, "荣誉级别分布", $"{schoolCount} 项校级 / {provCount} 项省级", "多层级表彰奖励分布", Color.FromRgb(48, 176, 199));
                    SetCard(3, "综合表彰等级", count > 0 ? "学业表彰优异" : "暂无表彰记录", "表彰记录同步自学工系统", Color.FromRgb(175, 82, 222));
                }
                break;

            case 8: // 志愿公益
                {
                    var comp = data.VolunteerCompare;
                    double myHours = comp?.MyTotalHours ?? (data.VolunteerWelfare?.Sum(x => x.Hours) ?? 0.0);
                    double? avgHours = comp is { AvgTotalHours: > 0 } ? comp.AvgTotalHours : null;
                    string avgSub = avgHours.HasValue
                        ? $"全校均值 {avgHours.Value:F1} 小时 · {myHours / avgHours.Value:F1}倍"
                        : "全校均值 --";
                    SetCard(0, "累计志愿服务工时", $"{myHours:F1} 小时", avgSub, Color.FromRgb(52, 199, 89));

                    int myTimes = comp?.MyTimes ?? 0;
                    double avgTimes = comp?.AvgTimes ?? 0.0;
                    SetCard(1, "志愿服务总频次", $"{myTimes} 次", $"全校均值 {avgTimes:F1} 次", Color.FromRgb(10, 132, 255));

                    string topOrg = !string.IsNullOrEmpty(comp?.TopOrganization)
                        ? comp!.TopOrganization
                        : (data.VolunteerWelfare?.FirstOrDefault()?.Organization ?? "--");
                    double topH = comp?.TopOrgHours ?? (data.VolunteerWelfare?.FirstOrDefault()?.Hours ?? 0.0);
                    SetCard(2, "最高工时组织", topOrg, $"累计贡献 {topH:F1} 小时工时", Color.FromRgb(255, 159, 10));

                    var topScore = data.VirtueScores?.OrderByDescending(x => x.MyScore).FirstOrDefault();
                    SetCard(
                        3,
                        "德育示范积分",
                        topScore != null ? $"{topScore.MyScore:F0} 积分" : "--",
                        topScore != null ? $"{topScore.Name} (全校均 {topScore.AvgScore:F1})" : "思想德育理论学习",
                        Color.FromRgb(175, 82, 222));
                }
                break;

            case 9: // 体质健康
                {
                    var latestTest = (data.HealthTests ?? new List<StudentPortraitHealthTest>())
                        .OrderByDescending(t => t.Year)
                        .FirstOrDefault();
                    double score = latestTest?.MyScore ?? 0.0;
                    double avgScore = latestTest?.AvgScore ?? 0.0;
                    SetCard(
                        0,
                        "最新体测总成绩",
                        score > 0 ? $"{score:F1} 分" : "--",
                        latestTest != null ? $"{latestTest.Year}年体测 (全校均 {avgScore:F1})" : "体测成绩档案",
                        score >= 75 ? Color.FromRgb(52, 199, 89) : Color.FromRgb(255, 159, 10));

                    string level = score >= 85 ? "优秀" : (score >= 75 ? "良好" : (score >= 60 ? "及格" : "需加强"));
                    SetCard(
                        1,
                        "体质健康等级",
                        score > 0 ? level : "--",
                        "国家学生体质健康标准",
                        score >= 75 ? Color.FromRgb(48, 176, 199) : Color.FromRgb(255, 159, 10));

                    double scoreDiff = score - avgScore;
                    string diffStr = $"{(scoreDiff >= 0 ? "+" : "")}{scoreDiff:F1} 分";
                    SetCard(
                        2,
                        "相对全校均分差额",
                        score > 0 ? diffStr : "--",
                        scoreDiff >= 0 ? "优于全校平均水平" : "低于全校平均水平",
                        scoreDiff >= 0 ? Color.FromRgb(52, 199, 89) : Color.FromRgb(255, 59, 48));

                    int countYears = data.HealthTests?.Count ?? 0;
                    SetCard(3, "参测学年累计", $"{countYears} 个学年", "体质健康连续归档监测", Color.FromRgb(88, 86, 214));
                }
                break;

            case 10: // 图书自习
                {
                    double schoolH = data.LibraryStudyTime?.CampusHours ?? 0.0;
                    double schoolCount = data.LibraryStudyTime?.CampusCount ?? 0.0;
                    SetCard(0, "全校入馆自习均时", $"{schoolH:F0} 小时", $"入馆总人次约 {schoolCount:F0} 次", Color.FromRgb(88, 86, 214));

                    double majorH = data.LibraryStudyTime?.MajorHours ?? 0.0;
                    double majorCount = data.LibraryStudyTime?.MajorCount ?? 0.0;
                    SetCard(1, "班级专业在馆均时", $"{majorH:F1} 小时", $"专业入馆约 {majorCount:F1} 次", Color.FromRgb(10, 132, 255));

                    string period = string.IsNullOrEmpty(data.LibraryStudyTime?.CampusPeriod)
                        ? "14:00-17:00"
                        : data.LibraryStudyTime!.CampusPeriod;
                    SetCard(2, "高频自习入馆时段", period, "全校读者自习高峰时段", Color.FromRgb(48, 176, 199));

                    var topRange = (data.LibraryBorrowRanges ?? new List<StudentPortraitLibraryBorrowRange>())
                        .OrderByDescending(r => r.StudentCount)
                        .FirstOrDefault();
                    SetCard(
                        3,
                        "主流借阅区间",
                        topRange?.Range ?? "0-5本",
                        topRange != null ? $"占比最高借阅区间 ({topRange.StudentCount}人)" : "全校图书借阅区间分布",
                        Color.FromRgb(255, 159, 10));
                }
                break;

            default: // 餐饮消费子视图（档口排行 / 频次 / 月度日度 / 学年总览）
                {
                    double total = data.Annual.Sum(x => x.PersonalRMB);
                    string rangeText = data.Annual.Count > 0
                        ? $"{data.Annual[0].AcademicYear} - {data.Annual[^1].AcademicYear}"
                        : "尚无年度数据";
                    SetCard(0, "年度消费累计", $"{total:F0} 元", $"{data.Annual.Count} 个学年 · {rangeText}", Color.FromRgb(255, 159, 10));

                    string daily = $"{data.Average.PersonalDayRMB:F1} / {data.Average.CampusDayRMB:F1} 元";
                    SetCard(1, "个人日均 / 校区日均", daily, $"月均 {data.Average.PersonalMonthRMB:F0} 元 / 校区 {data.Average.CampusMonthRMB:F0} 元", Color.FromRgb(10, 132, 255));

                    if (data.TopMine.Count > 0)
                    {
                        SetCard(2, "消费最多地点", data.TopMine[0].Place, $"画像排行 · 消费 {data.TopMine[0].AmountRMB:F0} 元", Color.FromRgb(48, 176, 199));
                    }
                    else
                    {
                        SetCard(2, "消费最多地点", "暂无排行", "画像接口未返回地点数据", gray);
                    }

                    string breakfast = data.OneDay.PersonalFirstTime == "--"
                        ? "--"
                        : $"{data.OneDay.PersonalFirstTime} · {data.OneDay.PersonalFirstPlace}";
                    string frequentPlace = data.FrequencyMine.Count > 0
                        ? $"常去 {data.FrequencyMine[0].Place} · {data.FrequencyMine[0].Count} 次"
                        : "暂无消费频次排行";
                    SetCard(3, "首笔消费 / 消费频次", breakfast, frequentPlace, Color.FromRgb(88, 86, 214));
                }
                break;
        }
    }

    private void SetCard(int index, string title, string value, string sub, Color color)
    {
        if (index < 0 || index >= 4) return;
        _cardTitleLabels[index].Text = title;
        _cardValueLabels[index].Text = value;
        _cardValueLabels[index].Foreground = new SolidColorBrush(color);
        _cardSubLabels[index].Text = sub;

        int charCount = value?.Length ?? 0;
        double fontSize = charCount <= 10 ? 20 : charCount <= 15 ? 17 : charCount <= 20 ? 14 : 12;
        _cardValueLabels[index].FontSize = fontSize;
    }

    private void UpdateChart()
    {
        if (_currentMode == 0)
        {
            var records = CampusHistoryManager.Shared.GetPastDaysFlowRecords(7);
            var items = records.Select(r =>
            {
                string shortDate = r.DateString.Length >= 5 ? r.DateString[^5..] : r.DateString;
                return new BarChartItem
                {
                    Label = shortDate,
                    Value = Math.Max(0.0, r.DailyDeltaMB),
                    DisplayValue = FormatMB(r.DailyDeltaMB)
                };
            });
            _chartView.SetData(items, Color.FromRgb(0, 122, 255), "MB");
        }
        else if (_currentMode == 1)
        {
            var records = CampusHistoryManager.Shared.GetPastDaysElectricityRecords(7);
            var items = records.Select(r =>
            {
                string shortDate = r.DateString.Length >= 5 ? r.DateString[^5..] : r.DateString;
                return new BarChartItem
                {
                    Label = shortDate,
                    Value = Math.Max(0.0, r.DailyCostRMB),
                    DisplayValue = $"{r.DailyCostRMB:F2}元"
                };
            });
            _chartView.SetData(items, Color.FromRgb(245, 158, 11), "元");
        }
        else if (_currentMode == 2)
        {
            // 对齐 macOS 端：一卡通账单展示近 12 个自然月的月度消费趋势
            var monthlySummary = CampusCardService.Shared.LatestData?.MonthlyExpenseSummary(12)
                                 ?? new List<(string MonthString, double SpentRMB, int Count)>();
            var items = monthlySummary.Select(m =>
            {
                string shortMonth = m.MonthString.Length >= 5 ? m.MonthString[^5..] : m.MonthString;
                return new BarChartItem
                {
                    Label = shortMonth,
                    Value = Math.Max(0.0, m.SpentRMB),
                    DisplayValue = $"{m.SpentRMB:F0}元"
                };
            });
            _chartView.SetData(items, Color.FromRgb(48, 176, 199), "元");
        }
        else
        {
            UpdatePortraitChart();
        }
    }

    /// <summary>
    /// EHALL 画像柱状图：与 macOS 端 11 个子视图的数据源、单位与配色一致。
    /// </summary>
    private void UpdatePortraitChart()
    {
        var data = StudentPortraitEatService.Shared.LatestData;
        if (data == null)
        {
            _chartView.SetData(new List<BarChartItem>(), Color.FromRgb(255, 159, 10), "元");
            return;
        }

        switch (_currentEhallSubMode)
        {
            case 0: // 消费档口排行
                _chartView.SetData(
                    data.TopMine.Select(x => new BarChartItem
                    {
                        Label = x.Place.Length > 6 ? x.Place[..6] + ".." : x.Place,
                        Value = Math.Max(0.0, x.AmountRMB),
                        DisplayValue = $"{x.AmountRMB:F0}元"
                    }),
                    Color.FromRgb(48, 176, 199), "元");
                break;

            case 1: // 消费频次分布
                _chartView.SetData(
                    data.FrequencyMine.Select(x => new BarChartItem
                    {
                        Label = x.Place.Length > 6 ? x.Place[..6] + ".." : x.Place,
                        Value = Math.Max(0, x.Count),
                        DisplayValue = $"{x.Count}次"
                    }),
                    Color.FromRgb(88, 86, 214), "次");
                break;

            case 2: // 各学年月度日度
                _chartView.SetData(
                    data.YearAverages.Select(x => new BarChartItem
                    {
                        Label = x.AcademicYear + "年",
                        Value = Math.Max(0.0, x.Average.PersonalMonthRMB),
                        DisplayValue = $"{x.Average.PersonalMonthRMB:F0}元/月"
                    }),
                    Color.FromRgb(10, 132, 255), "元/月");
                break;

            case 3: // 学分绩点
                _chartView.SetData(
                    (data.GpaHistory ?? new List<StudentPortraitGPAPoint>()).Select(g => new BarChartItem
                    {
                        Label = g.Semester.Replace("20", ""),
                        Value = Math.Max(0.0, g.Gpa),
                        DisplayValue = $"{g.Gpa:F2}"
                    }),
                    Color.FromRgb(175, 82, 222), "GPA");
                break;

            case 4: // 课程成绩
                _chartView.SetData(
                    (data.CourseTypeStats ?? new List<StudentPortraitCourseTypeStat>()).Select(s => new BarChartItem
                    {
                        Label = s.CategoryName,
                        Value = Math.Max(0.0, s.AverageScore),
                        DisplayValue = $"{s.AverageScore:F1}分"
                    }),
                    Color.FromRgb(48, 176, 199), "分");
                break;

            case 5: // 第二课堂八角星
                if (data.SecondClass is { } sc)
                {
                    var starList = new (string Label, int Stars)[]
                    {
                        ("科创", sc.TechInnovationStars),
                        ("体育", sc.SportsFitnessStars),
                        ("公益", sc.PublicWelfareStars),
                        ("劳动", sc.LaborPracticeStars),
                        ("文娱", sc.ArtsCultureStars),
                        ("技能", sc.SkillsProjectStars),
                        ("实践", sc.SocialPracticeStars),
                        ("思政", sc.IdeologicalStars)
                    };
                    _chartView.SetData(
                        starList.Select(x => new BarChartItem
                        {
                            Label = x.Label,
                            Value = Math.Max(0, x.Stars),
                            DisplayValue = $"{x.Stars}星"
                        }),
                        Color.FromRgb(255, 159, 10), "星");
                }
                else
                {
                    _chartView.SetData(new List<BarChartItem>(), Color.FromRgb(255, 159, 10), "星");
                }
                break;

            case 6: // 学年总览
                _chartView.SetData(
                    data.Annual.Select(x => new BarChartItem
                    {
                        Label = (x.AcademicYear.Length >= 4 ? x.AcademicYear[..4] : x.AcademicYear) + "学年",
                        Value = Math.Max(0.0, x.PersonalRMB),
                        DisplayValue = $"{x.PersonalRMB:F0}元"
                    }),
                    Color.FromRgb(255, 159, 10), "元");
                break;

            case 7: // 荣誉表彰
                _chartView.SetData(
                    (data.AwardList ?? new List<StudentPortraitAwardItem>())
                        .Where(x => x.Count > 0)
                        .Select(x => new BarChartItem
                        {
                            Label = x.Name,
                            Value = x.Count,
                            DisplayValue = $"{x.Count}项"
                        }),
                    Color.FromRgb(255, 159, 10), "项");
                break;

            case 8: // 志愿公益
                _chartView.SetData(
                    (data.VolunteerWelfare ?? new List<StudentPortraitVirtueWelfare>()).Select(x => new BarChartItem
                    {
                        Label = x.Organization.Length > 6 ? x.Organization[..6] + ".." : x.Organization,
                        Value = x.Hours,
                        DisplayValue = $"{x.Hours:F1}h"
                    }),
                    Color.FromRgb(52, 199, 89), "h");
                break;

            case 9: // 体质健康
                _chartView.SetData(
                    (data.HealthTests ?? new List<StudentPortraitHealthTest>())
                        .OrderBy(t => t.Year)
                        .Select(t => new BarChartItem
                        {
                            Label = $"{t.Year}年",
                            Value = t.MyScore,
                            DisplayValue = $"{t.MyScore:F1}分"
                        }),
                    Color.FromRgb(48, 176, 199), "分");
                break;

            case 10: // 图书自习
                _chartView.SetData(
                    (data.LibraryBorrowRanges ?? new List<StudentPortraitLibraryBorrowRange>()).Select(r => new BarChartItem
                    {
                        Label = r.Range,
                        Value = r.StudentCount,
                        DisplayValue = $"{r.StudentCount}人"
                    }),
                    Color.FromRgb(88, 86, 214), "人");
                break;

            default:
                _chartView.SetData(new List<BarChartItem>(), Color.FromRgb(255, 159, 10), "元");
                break;
        }
    }
    private void PopulateTable()
    {
        _tableView.ItemsSource = null;
        _tableView.Columns.Clear();

        if (_currentMode == 0)
        {
            AddTextColumn("日期", nameof(HistoryTableRow.Col1), 120);
            AddTextColumn("今日新增用量", nameof(HistoryTableRow.Col2), 145);
            AddTextColumn("当月累计已用", nameof(HistoryTableRow.Col3), 145);
            AddTextColumn("月免费剩余 (200G)", nameof(HistoryTableRow.Col4), 145);
            AddTextColumn("校园网余额", nameof(HistoryTableRow.Col5), 130);
            AddTextColumn("更新时间", nameof(HistoryTableRow.Col6), 130);

            var rows = _currentFlowRecords.Select(r =>
            {
                double freeRemMB = Math.Max(0.0, 200.0 * 1024.0 - r.TotalUsedMB);
                return new HistoryTableRow
                {
                    Col1 = r.DateString,
                    Col2 = r.FormattedDailyDelta,
                    Col3 = FormatMB(r.TotalUsedMB),
                    Col4 = FormatMB(freeRemMB),
                    Col5 = r.BalanceRMB.HasValue ? $"{r.BalanceRMB.Value:F2} 元" : "--",
                    Col6 = r.LastUpdated.ToString("HH:mm:ss")
                };
            }).ToList();
            _tableView.ItemsSource = rows;
        }
        else if (_currentMode == 1)
        {
            AddTextColumn("日期", nameof(HistoryTableRow.Col1), 120);
            AddTextColumn("当日消耗电费", nameof(HistoryTableRow.Col2), 145);
            AddTextColumn("当日用电度数", nameof(HistoryTableRow.Col3), 135);
            AddTextColumn("最新剩余电费", nameof(HistoryTableRow.Col4), 145);
            AddTextColumn("剩余度数", nameof(HistoryTableRow.Col5), 130);
            AddTextColumn("更新时间", nameof(HistoryTableRow.Col6), 130);

            var rows = _currentElectricityRecords.Select(r => new HistoryTableRow
            {
                Col1 = r.DateString,
                Col2 = r.FormattedDailyCost,
                Col3 = r.FormattedDailyKWh,
                Col4 = $"{r.BalanceRMB:F2} 元",
                Col5 = r.RemainingKWh.HasValue ? $"{r.RemainingKWh.Value:F1} 度" : "--",
                Col6 = r.LastUpdated.ToString("HH:mm:ss")
            }).ToList();
            _tableView.ItemsSource = rows;
        }
        else if (_currentMode == 2)
        {
            AddTextColumn("交易时间", nameof(HistoryTableRow.Col1), 160);
            AddTextColumn("消费商户 / 档口名称", nameof(HistoryTableRow.Col2), 265);
            AddStyledColumn("消费场景与餐段", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 130);
            AddStyledColumn("交易金额", nameof(HistoryTableRow.Col4), nameof(HistoryTableRow.Col4Foreground), nameof(HistoryTableRow.Col4FontWeight), 120);
            AddTextColumn("交易后卡余额", nameof(HistoryTableRow.Col5), 130);

            var rows = _currentCardTransactions.Select(tx =>
            {
                string tag = tx.SceneCategoryTag;
                Brush tagBrush;
                if (tag == "圈存充值")
                    tagBrush = new SolidColorBrush(Color.FromRgb(40, 180, 99));
                else if (tag.StartsWith("午餐") || tag.StartsWith("晚餐"))
                    tagBrush = new SolidColorBrush(Color.FromRgb(0, 122, 255));
                else if (tag.StartsWith("早餐"))
                    tagBrush = new SolidColorBrush(Color.FromRgb(48, 176, 199));
                else
                    tagBrush = ThemeManager.Shared.TextSecondary;

                string sign = tx.IsExpense ? "-" : "+";
                Brush amtBrush = tx.IsExpense
                    ? new SolidColorBrush(ThemeManager.Shared.IsDarkTheme
                        ? Color.FromRgb(255, 105, 97)
                        : Color.FromRgb(180, 25, 35))
                    : new SolidColorBrush(Color.FromRgb(40, 180, 99));

                return new HistoryTableRow
                {
                    Col1 = tx.DateTimeString,
                    Col2 = tx.CleanMerchantName,
                    Col3 = tag,
                    Col4 = $"{sign}{tx.AmountRMB:F2} 元",
                    Col5 = tx.BalanceAfterRMB.HasValue ? $"{tx.BalanceAfterRMB.Value:F2} 元" : "--",
                    Col3Foreground = tagBrush,
                    Col4Foreground = amtBrush,
                    Col4FontWeight = FontWeights.SemiBold
                };
            }).ToList();
            _tableView.ItemsSource = rows;
        }
        else
        {
            var data = StudentPortraitEatService.Shared.LatestData;
            if (data == null)
            {
                AddTextColumn("提示", nameof(HistoryTableRow.Col1), 500);
                _tableView.ItemsSource = new List<HistoryTableRow>
                {
                    new() { Col1 = StudentPortraitEatService.Shared.LastErrorMessage ?? "尚未同步 EHALL 数据，请点击右上角「EHALL授权」" }
                };
                return;
            }

            PopulatePortraitTable(data);
        }
    }

    // ===== EHALL 综合画像：表格列与 macOS 端 11 个子视图逐列对齐 =====

    private static readonly Brush PortraitTeal = new SolidColorBrush(Color.FromRgb(48, 176, 199));
    private static readonly Brush PortraitPurple = new SolidColorBrush(Color.FromRgb(175, 82, 222));
    private static readonly Brush PortraitGreen = new SolidColorBrush(Color.FromRgb(52, 199, 89));
    private static readonly Brush PortraitOrange = new SolidColorBrush(Color.FromRgb(255, 159, 10));
    private static readonly Brush PortraitIndigo = new SolidColorBrush(Color.FromRgb(88, 86, 214));

    private void PopulatePortraitTable(StudentPortraitEatData data)
    {
        switch (_currentEhallSubMode)
        {
            case 0: // 消费档口排行
                AddTextColumn("排名", nameof(HistoryTableRow.Col1), 65);
                AddTextColumn("消费档口 / 就餐地点名称", nameof(HistoryTableRow.Col2), 320);
                AddStyledColumn("本人累计消费", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 180);
                AddTextColumn("占消费比例", nameof(HistoryTableRow.Col4), 150);
                AddTextColumn("全校同期参考", nameof(HistoryTableRow.Col5), 250);
                {
                    double total = data.TopMine.Sum(x => x.AmountRMB);
                    var rows = new List<HistoryTableRow>();
                    for (int i = 0; i < data.TopMine.Count; i++)
                    {
                        var item = data.TopMine[i];
                        double ratio = total > 0 ? item.AmountRMB / total * 100.0 : 0.0;
                        string campusRef = i < data.TopCampus.Count
                            ? $"全校Top{i + 1}: {data.TopCampus[i].Place} (¥{data.TopCampus[i].AmountRMB:F0})"
                            : "--";
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = $"第 {i + 1} 名",
                            Col2 = item.Place,
                            Col3 = $"{item.AmountRMB:F2} 元",
                            Col4 = $"{ratio:F1}%",
                            Col5 = campusRef,
                            Col3Foreground = PortraitTeal
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            case 1: // 消费频次分布
                AddTextColumn("频次排名", nameof(HistoryTableRow.Col1), 75);
                AddTextColumn("就餐地点 / 消费商户", nameof(HistoryTableRow.Col2), 340);
                AddStyledColumn("本人刷卡频次", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 180);
                AddTextColumn("全校高频对比", nameof(HistoryTableRow.Col4), 240);
                AddStyledColumn("就餐习惯评估", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 200);
                {
                    int totalFreq = data.FrequencyMine.Sum(x => x.Count);
                    string[] habits = { "核心就餐地点 · 占绝对高频", "日常优选用餐窗口", "特色餐饮拓展点" };
                    var rows = new List<HistoryTableRow>();
                    for (int i = 0; i < data.FrequencyMine.Count; i++)
                    {
                        var item = data.FrequencyMine[i];
                        double ratio = totalFreq > 0 ? item.Count * 100.0 / totalFreq : 0.0;
                        string campusRef = i < data.FrequencyCampus.Count
                            ? $"全校Top{i + 1}: {data.FrequencyCampus[i].Place} ({data.FrequencyCampus[i].Count}次)"
                            : "--";
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = $"Top {i + 1}",
                            Col2 = item.Place,
                            Col3 = $"{item.Count} 次 ({ratio:F1}%)",
                            Col4 = campusRef,
                            Col5 = i < habits.Length ? habits[i] : "常规就餐去处",
                            Col3Foreground = PortraitIndigo,
                            Col5Foreground = ThemeManager.Shared.TextSecondary
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            case 2: // 各学年月度与日度消费模型
                AddTextColumn("学年", nameof(HistoryTableRow.Col1), 120);
                AddTextColumn("本人月均消费", nameof(HistoryTableRow.Col2), 170);
                AddTextColumn("校区月均消费", nameof(HistoryTableRow.Col3), 170);
                AddStyledColumn("月均偏差差额", nameof(HistoryTableRow.Col4), nameof(HistoryTableRow.Col4Foreground), null, 160);
                AddTextColumn("本人日均消费", nameof(HistoryTableRow.Col5), 160);
                AddTextColumn("校区日均消费", nameof(HistoryTableRow.Col6), 160);
                _tableView.ItemsSource = data.YearAverages.Select(x =>
                {
                    double monthDiff = x.Average.PersonalMonthRMB - x.Average.CampusMonthRMB;
                    return new HistoryTableRow
                    {
                        Col1 = $"{x.AcademicYear} 学年",
                        Col2 = $"{x.Average.PersonalMonthRMB:F2} 元/月",
                        Col3 = $"{x.Average.CampusMonthRMB:F2} 元/月",
                        Col4 = $"{(monthDiff > 0 ? "+" : "")}{monthDiff:F2} 元",
                        Col5 = $"{x.Average.PersonalDayRMB:F2} 元/天",
                        Col6 = $"{x.Average.CampusDayRMB:F2} 元/天",
                        Col4Foreground = monthDiff > 0 ? PortraitOrange : PortraitGreen
                    };
                }).ToList();
                break;

            case 3: // 学分绩点
                AddTextColumn("学期 / 方案项目", nameof(HistoryTableRow.Col1), 220);
                AddTextColumn("修读学分", nameof(HistoryTableRow.Col2), 160);
                AddStyledColumn("个人绩点 (GPA)", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 170);
                AddTextColumn("年级专业均值", nameof(HistoryTableRow.Col4), 170);
                AddStyledColumn("绩点相对优势 / 状态", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 240);
                {
                    var rows = new List<HistoryTableRow>();
                    foreach (var pt in data.GpaHistory ?? new List<StudentPortraitGPAPoint>())
                    {
                        double diff = pt.Gpa - pt.AverageGPA;
                        string diffStr = $"{(diff >= 0 ? "+" : "")}{diff:F2}";
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = $"{pt.Semester} 学期",
                            Col2 = pt.Credits > 0 ? $"修读 {pt.Credits:F1} 学分" : "--",
                            Col3 = $"GPA {pt.Gpa:F2}",
                            Col4 = $"年级均值 {pt.AverageGPA:F2}",
                            Col5 = diff >= 0 ? $"领先年级均值 ({diffStr}) · 优异" : $"低于年级均值 ({diffStr})",
                            Col3Foreground = diff >= 0 ? PortraitPurple : ThemeManager.Shared.TextPrimary,
                            Col5Foreground = diff >= 0 ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    if (data.CompletedCredits.HasValue && data.TotalRequiredCredits.HasValue && data.TotalRequiredCredits.Value > 0)
                    {
                        double xf = data.CompletedCredits.Value;
                        double total = data.TotalRequiredCredits.Value;
                        double pct = xf / total * 100.0;
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "本科培养方案修读总要求",
                            Col2 = $"已修 {xf:F1} / {total:F0} 学分",
                            Col3 = $"完成度 {pct:F1}%",
                            Col4 = "标准学制 4 年",
                            Col5 = pct >= 30 ? "学业修读推进正常达标" : "学业修读推进中",
                            Col3Foreground = PortraitPurple,
                            Col5Foreground = PortraitGreen
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            case 4: // 课程成绩极值与类别
                AddTextColumn("课程类别 / 项目", nameof(HistoryTableRow.Col1), 180);
                AddTextColumn("代表课程 / 范畴", nameof(HistoryTableRow.Col2), 260);
                AddStyledColumn("个人成绩 / 均分", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 170);
                AddTextColumn("参考极值 / 分数区间", nameof(HistoryTableRow.Col4), 170);
                AddStyledColumn("学业评定 / 表现分析", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 200);
                {
                    var rows = new List<HistoryTableRow>();
                    if (data.CourseExtremes is { } ext)
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "历史最高分课程",
                            Col2 = ext.HighestCourseName,
                            Col3 = $"{ext.HighestScore:F0} 分",
                            Col4 = "历史最高分",
                            Col5 = ext.HighestScore >= 95 ? "满分优异 · 顶尖表现" : "优异表现",
                            Col3Foreground = PortraitGreen,
                            Col5Foreground = PortraitGreen
                        });
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "历史最低分课程",
                            Col2 = ext.LowestCourseName,
                            Col3 = $"{ext.LowestScore:F0} 分",
                            Col4 = "历史最低分",
                            Col5 = ext.LowestScore >= 60 ? "成绩合格 · 建议巩固核心基础" : "需注意重修",
                            Col3Foreground = PortraitOrange,
                            Col5Foreground = ThemeManager.Shared.TextSecondary
                        });
                    }
                    foreach (var stat in data.CourseTypeStats ?? new List<StudentPortraitCourseTypeStat>())
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = stat.CategoryName,
                            Col2 = $"最高: {stat.HighestCourse} / 最低: {stat.LowestCourse}",
                            Col3 = $"均分 {stat.AverageScore:F2}",
                            Col4 = $"最高 {stat.HighestScore:F0} / 最低 {stat.LowestScore:F0}",
                            Col5 = stat.AverageScore >= 85 ? "课程均分表现优异" : (stat.AverageScore >= 75 ? "基础扎实良好" : "合格通过"),
                            Col3Foreground = stat.AverageScore >= 85 ? PortraitGreen : ThemeManager.Shared.TextPrimary,
                            Col5Foreground = stat.AverageScore >= 85 ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            case 5: // 第二课堂八角星
                AddTextColumn("素养培育模块", nameof(HistoryTableRow.Col1), 180);
                AddTextColumn("涵盖项目 / 活动范畴", nameof(HistoryTableRow.Col2), 260);
                AddStyledColumn("获得星级 / 考核等级", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 170);
                AddTextColumn("满星标准 / 要求", nameof(HistoryTableRow.Col4), 160);
                AddStyledColumn("素养表现评价", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 210);
                if (data.SecondClass is { } sc)
                {
                    var rows = new List<HistoryTableRow>
                    {
                        new()
                        {
                            Col1 = "第二课堂达标考核",
                            Col2 = "第二课堂成绩单必修与选修学时达标",
                            Col3 = $"必修 {sc.RequiredLevel} 级 · 选修 {sc.ElectiveLevel} 级",
                            Col4 = "成绩单等级汇总",
                            Col5 = (sc.RequiredLevel <= 0 && sc.ElectiveLevel <= 0) ? "待同步" : "已同步二课成绩单",
                            Col3Foreground = PortraitOrange,
                            Col5Foreground = PortraitGreen
                        }
                    };
                    var starItems = new (string Module, string Scope, int Stars)[]
                    {
                        ("科技创新与创业", "学科竞赛、大创项目、学术科研、专利发明", sc.TechInnovationStars),
                        ("体育健身与锻炼", "阳光长跑、运动打卡、校运动会、竞技比赛", sc.SportsFitnessStars),
                        ("公益服务与奉献", "青年志愿服务、学雷锋行动、社区公益服务", sc.PublicWelfareStars),
                        ("劳动实践与教育", "宿舍文明卫生、劳动周实操、校园劳动实践", sc.LaborPracticeStars),
                        ("文娱活动与美育", "校园文化节、高雅艺术进校园、艺术社团", sc.ArtsCultureStars),
                        ("技能项目与认证", "专业技能培训、考级考证、计算机软件技能", sc.SkillsProjectStars),
                        ("社会实践与调研", "暑期三下乡、社会调研报告、政企挂职见习", sc.SocialPracticeStars),
                        ("思想政治与德育", "青年大学习、青马工程培训、主题党团日", sc.IdeologicalStars)
                    };
                    foreach (var (module, scope, stars) in starItems)
                    {
                        int star = Math.Clamp(stars, 0, 5);
                        string starStr = new string('★', star) + new string('☆', Math.Max(0, 5 - star));
                        string eval = star >= 5 ? "高段位表现 · 满星拔尖" : (star >= 4 ? "高段位表现 · 积极参与" : (star >= 2 ? "达标良好 · 踏实参与" : "待拓展学时"));
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = module,
                            Col2 = scope,
                            Col3 = $"{starStr} ({star}星)",
                            Col4 = "满星 5★",
                            Col5 = eval,
                            Col3Foreground = star >= 4 ? PortraitOrange : ThemeManager.Shared.TextPrimary,
                            Col5Foreground = star >= 4 ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            case 6: // 学年总览
                AddTextColumn("学年", nameof(HistoryTableRow.Col1), 140);
                AddTextColumn("本人消费总额", nameof(HistoryTableRow.Col2), 180);
                AddTextColumn("校区平均消费", nameof(HistoryTableRow.Col3), 180);
                AddStyledColumn("与校区均值差", nameof(HistoryTableRow.Col4), nameof(HistoryTableRow.Col4Foreground), null, 180);
                AddStyledColumn("相对校区消费水平", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 180);
                _tableView.ItemsSource = data.Annual.Select(x =>
                {
                    double difference = x.PersonalRMB - x.CampusAverageRMB;
                    double pct = x.CampusAverageRMB > 0 ? difference / x.CampusAverageRMB * 100.0 : 0.0;
                    return new HistoryTableRow
                    {
                        Col1 = $"{x.AcademicYear} 学年",
                        Col2 = $"{x.PersonalRMB:F2} 元",
                        Col3 = $"{x.CampusAverageRMB:F2} 元",
                        Col4 = $"{(difference > 0 ? "+" : "")}{difference:F2} 元",
                        Col5 = $"{(pct > 0 ? "高出 +" : "低于 ")}{Math.Abs(pct):F1}%",
                        Col4Foreground = difference > 0 ? PortraitOrange : PortraitGreen,
                        Col5Foreground = pct > 0 ? PortraitOrange : PortraitGreen
                    };
                }).ToList();
                break;

            case 7: // 荣誉表彰与奖学金
                AddTextColumn("奖项级别", nameof(HistoryTableRow.Col1), 150);
                AddTextColumn("表彰项目 / 奖学金类型", nameof(HistoryTableRow.Col2), 300);
                AddStyledColumn("获奖项数", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 140);
                AddStyledColumn("获得奖金额度", nameof(HistoryTableRow.Col4), nameof(HistoryTableRow.Col4Foreground), null, 170);
                AddStyledColumn("表彰归档状态", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 210);
                {
                    var rows = new List<HistoryTableRow>();
                    if (data.AwardSummary is { } summary)
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "全部荣誉汇总",
                            Col2 = "学工系统已归档表彰与奖学金总计",
                            Col3 = $"{summary.TotalCount} 项",
                            Col4 = summary.TotalMoney > 0 ? $"¥{summary.TotalMoney:F0}" : "--",
                            Col5 = summary.TotalCount > 0 ? "已表彰授奖达标" : "暂无表彰",
                            Col3Foreground = PortraitOrange,
                            Col4Foreground = PortraitGreen,
                            Col5Foreground = summary.TotalCount > 0 ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    foreach (var it in data.AwardList ?? new List<StudentPortraitAwardItem>())
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = $"{it.Name} 表彰",
                            Col2 = $"{it.Name}优秀个人 / 综合奖学金等",
                            Col3 = $"{it.Count} 项",
                            Col4 = it.TotalMoney > 0 ? $"¥{it.TotalMoney:F0}" : "--",
                            Col5 = it.Count > 0 ? $"已获评 {it.Count} 项表彰" : "暂未获评",
                            Col3Foreground = it.Count > 0 ? PortraitOrange : ThemeManager.Shared.TextPrimary,
                            Col4Foreground = it.Count > 0 ? PortraitGreen : ThemeManager.Shared.TextSecondary,
                            Col5Foreground = it.Count > 0 ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            case 8: // 志愿公益与德育工时
                AddTextColumn("服务组织 / 德育项目", nameof(HistoryTableRow.Col1), 300);
                AddTextColumn("服务范畴 / 考评类型", nameof(HistoryTableRow.Col2), 220);
                AddStyledColumn("本人服务工时 / 积分", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 180);
                AddTextColumn("全校基准 / 对比", nameof(HistoryTableRow.Col4), 180);
                AddStyledColumn("评价与成效", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 210);
                {
                    var rows = new List<HistoryTableRow>();
                    if (data.VolunteerCompare is { } comp)
                    {
                        string mult = comp.AvgTotalHours > 0 ? $" · {comp.MyTotalHours / comp.AvgTotalHours:F1}倍" : "";
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "累计志愿公益总时长",
                            Col2 = "全校青年志愿服务工时累计",
                            Col3 = $"{comp.MyTotalHours:F1} 小时",
                            Col4 = $"全校均值 {comp.AvgTotalHours:F1} 小时",
                            Col5 = comp.MyTotalHours >= comp.AvgTotalHours ? $"大幅领先全校均值{mult} · 奉献先锋" : "积极奉献",
                            Col3Foreground = PortraitGreen,
                            Col5Foreground = PortraitGreen
                        });
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "志愿服务总参与场次",
                            Col2 = "志愿公益活动参与频次",
                            Col3 = $"{comp.MyTimes} 次",
                            Col4 = $"全校均值 {comp.AvgTimes:F1} 次",
                            Col5 = "累计多次躬行奉献",
                            Col3Foreground = PortraitGreen,
                            Col5Foreground = PortraitGreen
                        });
                    }
                    foreach (var org in data.VolunteerWelfare ?? new List<StudentPortraitVirtueWelfare>())
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = org.Organization,
                            Col2 = "服务组织 / 归属单位",
                            Col3 = $"{org.Hours:F1} 小时",
                            Col4 = "组织认证工时",
                            Col5 = org.Hours >= 20 ? "核心主力骨干 · 贡献突出" : "活跃奉献",
                            Col3Foreground = org.Hours >= 20 ? PortraitGreen : ThemeManager.Shared.TextPrimary,
                            Col5Foreground = org.Hours >= 20 ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    foreach (var virtue in data.VirtueScores ?? new List<StudentPortraitVirtueScore>())
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = virtue.Name,
                            Col2 = "德育积分与理论学习",
                            Col3 = $"{virtue.MyScore:F0} 积分",
                            Col4 = $"全校均值 {virtue.AvgScore:F1}",
                            Col5 = virtue.MyScore >= virtue.AvgScore ? "达标领先 · 理论扎实" : "合格达标",
                            Col3Foreground = virtue.MyScore >= virtue.AvgScore ? PortraitGreen : ThemeManager.Shared.TextPrimary,
                            Col5Foreground = virtue.MyScore >= virtue.AvgScore ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            case 9: // 体质健康测试
                AddTextColumn("测试学年", nameof(HistoryTableRow.Col1), 140);
                AddTextColumn("测试项目", nameof(HistoryTableRow.Col2), 220);
                AddStyledColumn("本人总成绩", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 170);
                AddTextColumn("全校平均分", nameof(HistoryTableRow.Col4), 170);
                AddStyledColumn("体测等级评定 / 相对优势", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 260);
                _tableView.ItemsSource = (data.HealthTests ?? new List<StudentPortraitHealthTest>())
                    .OrderByDescending(t => t.Year)
                    .Select(t =>
                    {
                        double diff = t.MyScore - t.AvgScore;
                        string level = t.MyScore >= 85 ? "优秀" : (t.MyScore >= 75 ? "良好" : (t.MyScore >= 60 ? "及格" : "需加强"));
                        string diffStr = $"{(diff >= 0 ? "+" : "")}{diff:F1}分";
                        return new HistoryTableRow
                        {
                            Col1 = $"{t.Year} 年",
                            Col2 = "国家学生体质健康标准总分",
                            Col3 = $"{t.MyScore:F1} 分",
                            Col4 = $"全校均值 {t.AvgScore:F2} 分",
                            Col5 = $"{level} · 相对全校均值 {diffStr}",
                            Col3Foreground = t.MyScore >= 75 ? PortraitGreen : PortraitOrange,
                            Col5Foreground = t.MyScore >= 75 ? PortraitTeal : PortraitOrange
                        };
                    }).ToList();
                break;

            case 10: // 图书自习与借阅分布
                AddTextColumn("分析项目 / 借阅区间", nameof(HistoryTableRow.Col1), 220);
                AddTextColumn("指标范围 / 统计范畴", nameof(HistoryTableRow.Col2), 260);
                AddStyledColumn("指标数值 / 样本人数", nameof(HistoryTableRow.Col3), nameof(HistoryTableRow.Col3Foreground), null, 180);
                AddTextColumn("全校基准 / 班级专业", nameof(HistoryTableRow.Col4), 180);
                AddStyledColumn("自习与阅读习惯评定", nameof(HistoryTableRow.Col5), nameof(HistoryTableRow.Col5Foreground), null, 220);
                {
                    var rows = new List<HistoryTableRow>();
                    if (data.LibraryStudyTime is { } st)
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "全校学生在馆自习均时",
                            Col2 = "全校读者年度在馆学习",
                            Col3 = $"{st.CampusHours:F0} 小时",
                            Col4 = $"入馆约 {st.CampusCount:F0} 次",
                            Col5 = "校园崇学尚读氛围浓厚",
                            Col3Foreground = PortraitIndigo,
                            Col5Foreground = PortraitGreen
                        });
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "班级专业在馆均时",
                            Col2 = "所属专业班级在馆学习",
                            Col3 = $"{st.MajorHours:F1} 小时",
                            Col4 = $"入馆约 {st.MajorCount:F1} 次",
                            Col5 = "专业学习刻苦研读",
                            Col3Foreground = PortraitIndigo,
                            Col5Foreground = PortraitGreen
                        });
                        string period = string.IsNullOrEmpty(st.CampusPeriod) ? "14:00-17:00" : st.CampusPeriod;
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = "读者高频入馆时段",
                            Col2 = "全校自习入馆峰值区间",
                            Col3 = period,
                            Col4 = $"本专业: {st.MajorPeriod}",
                            Col5 = "主流午后自习研讨时段",
                            Col3Foreground = PortraitIndigo,
                            Col5Foreground = ThemeManager.Shared.TextSecondary
                        });
                    }
                    foreach (var r in data.LibraryBorrowRanges ?? new List<StudentPortraitLibraryBorrowRange>())
                    {
                        rows.Add(new HistoryTableRow
                        {
                            Col1 = $"图书借阅区间: {r.Range}",
                            Col2 = "全校借阅区间人数分布",
                            Col3 = $"{r.StudentCount} 人",
                            Col4 = "全校读者统计",
                            Col5 = r.StudentCount >= 3000 ? "主力主流借阅群体" : "常态借阅群体",
                            Col3Foreground = PortraitIndigo,
                            Col5Foreground = r.StudentCount >= 3000 ? PortraitGreen : ThemeManager.Shared.TextSecondary
                        });
                    }
                    _tableView.ItemsSource = rows;
                }
                break;

            default:
                break;
        }
    }

    private void AddTextColumn(string header, string bindingPath, double width)
    {
        var col = new DataGridTextColumn
        {
            Header = header,
            Binding = new System.Windows.Data.Binding(bindingPath),
            Width = new DataGridLength(width)
        };
        _tableView.Columns.Add(col);
    }

    private void AddStyledColumn(string header, string textPath, string foregroundPath, string? weightPath, double width)
    {
        var col = new DataGridTemplateColumn
        {
            Header = header,
            Width = new DataGridLength(width)
        };

        var factory = new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(textPath));
        factory.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(foregroundPath));
        factory.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        factory.SetValue(TextBlock.MarginProperty, new Thickness(6, 0, 6, 0));
        if (!string.IsNullOrEmpty(weightPath))
        {
            factory.SetBinding(TextBlock.FontWeightProperty, new System.Windows.Data.Binding(weightPath));
        }

        col.CellTemplate = new DataTemplate { VisualTree = factory };
        _tableView.Columns.Add(col);
    }

    private static string FormatMB(double mb)
    {
        if (mb >= 1024.0)
            return $"{mb / 1024.0:F2} GB";
        return $"{mb:F0} MB";
    }
}
