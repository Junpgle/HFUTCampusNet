using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 用量统计视图（1:1 复刻 macOS CampusUsageStatsView.swift）：校园网 / 宿舍电费 / 一卡通。
/// </summary>
public sealed class CampusUsageStatsView : System.Windows.Controls.UserControl
{
    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly StackPanel _contentStack = new()
    {
        MaxWidth = 1080,
        Margin = new Thickness(24, 18, 24, 24),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private int _lastTab = -1;
    private bool _showAllRecords;
    private bool _devicesExpanded;
    private bool _animateNextRender = true;
    private readonly Dictionary<int, string> _lastChartSignatures = new();

    public CampusUsageStatsView()
    {
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _contentStack
        };

        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(RefreshView);
        RefreshView();
    }

    public void RefreshView()
    {
        bool isTabSwitch = _lastTab != -1 && _lastTab != _store.UsageTab;
        if (_lastTab != _store.UsageTab)
        {
            _lastTab = _store.UsageTab;
            _showAllRecords = false;
            _animateNextRender = true;
        }

        bool shouldAnimate = _animateNextRender;
        _animateNextRender = false;

        _contentStack.Children.Clear();
        UIElement section = _store.UsageTab switch
        {
            0 => BuildNetworkSection(shouldAnimate),
            1 => BuildElectricitySection(shouldAnimate),
            _ => BuildCampusCardSection(shouldAnimate)
        };
        _contentStack.Children.Add(section);
        if (isTabSwitch) CampusMotion.ApplyPageTransition(_contentStack, yOffset: 6);
    }

    private bool CheckChartRedraw(int tab, IReadOnlyList<LiquidGlassBarDatum> data)
    {
        string sig = string.Join("|", data.Select(d => $"{d.Label}:{d.Value:F2}"));
        if (_lastChartSignatures.TryGetValue(tab, out var prev))
        {
            _lastChartSignatures[tab] = sig;
            return prev != sig;
        }
        _lastChartSignatures[tab] = sig;
        return false;
    }

    // MARK: - Tab 0: 校园网

    private UIElement BuildNetworkSection(bool animate)
    {
        var root = new StackPanel();
        double rawTodayMB = _store.TodayFlowMB;
        double todayMB = double.IsFinite(rawTodayMB) ? Math.Max(0, rawTodayMB) : 0;
        double rawUsedMB = _store.NetworkData.UsedMB ?? 0;
        double rawHistMB = CampusHistoryManager.Shared.CurrentMonthUsedFlowMB;
        double monthMB = Math.Max(0, Math.Max(double.IsFinite(rawUsedMB) ? rawUsedMB : 0, double.IsFinite(rawHistMB) ? rawHistMB : 0));
        var records = CampusHistoryManager.Shared.GetPastDaysFlowRecords(30).OrderByDescending(r => r.DateString, StringComparer.Ordinal).ToList();

        var kpiRow = BuildKpiRow(
            ("今日用量", FormatMB(todayMB), ThemeManager.Shared.ColorBlue),
            ("本月已用", FormatMB(monthMB), ThemeManager.Shared.ColorIndigo),
            ("账户余额", _store.NetworkData.Balance, ThemeManager.Shared.ColorGreen));
        kpiRow.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        root.Children.Add(kpiRow);

        var progStack = new StackPanel();
        var daily = LiquidGlassUI.CreateProgressRow(
            $"今日限额 · {CampusHistoryManager.Shared.DailyResetCountdownString}",
            $"{FormatMB(todayMB)} / 30 GB",
            todayMB / (30.0 * 1024.0),
            ThemeManager.Shared.ColorBlue);
        daily.Margin = new Thickness(0, 0, 0, 12);
        progStack.Children.Add(daily);

        var monthly = LiquidGlassUI.CreateProgressRow(
            $"本月免费额度 · {CampusHistoryManager.Shared.MonthlyResetCountdownString}",
            $"{FormatMB(monthMB)} / 200 GB",
            monthMB / (200.0 * 1024.0),
            monthMB > 200 * 1024 ? ThemeManager.Shared.ColorOrange : ThemeManager.Shared.ColorGreen);
        monthly.Margin = new Thickness(0, 0, 0, 12);
        progStack.Children.Add(monthly);

        var metaRow = new DockPanel();
        var links = new StackPanel { Orientation = Orientation.Horizontal };
        var authLink = LiquidGlassUI.CreateLinkButton("自服务授权");
        authLink.Margin = new Thickness(0, 0, 12, 0);
        authLink.Click += (_, _) => LoginWebWindow.Shared.ShowWindow();
        links.Children.Add(authLink);

        var webLink = LiquidGlassUI.CreateLinkButton("自服务网页");
        webLink.Click += (_, _) => OpenUrl("https://xywzz.hfut.edu.cn:8443/Self/dashboard");
        links.Children.Add(webLink);
        DockPanel.SetDock(links, Dock.Right);
        metaRow.Children.Add(links);

        var badges = new StackPanel { Orientation = Orientation.Horizontal };
        var protPill = CreateNeutralPill($"消费保护 {_store.NetworkData.FlowProtection}");
        protPill.Margin = new Thickness(0, 0, 8, 0);
        badges.Children.Add(protPill);
        badges.Children.Add(CreateNeutralPill($"在线终端 {_store.NetworkData.OnlineDevices.Count}/3 台"));
        metaRow.Children.Add(badges);

        progStack.Children.Add(metaRow);
        var progCard = LiquidGlassUI.CreateGlassCard(progStack, cornerRadius: 18, padding: new Thickness(18));
        progCard.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(progCard, 1);
        root.Children.Add(progCard);

        // 在线终端列表（可折叠）
        if (_store.NetworkData.OnlineDevices.Count > 0)
        {
            var devList = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var dev in _store.NetworkData.OnlineDevices)
            {
                bool kicking = _store.KickingDeviceSessionIds.Contains(dev.SessionId);
                var row = new DockPanel();
                var kickBtn = LiquidGlassUI.CreateGlassButton(
                    kicking ? "下线中..." : "强制下线",
                    "\uE8CD",
                    prominent: false,
                    tint: ThemeManager.Shared.ColorRed,
                    compact: true);
                kickBtn.IsEnabled = !kicking;
                var target = dev;
                kickBtn.Click += (_, _) =>
                {
                    var ans = MessageBox.Show(
                        $"将立即断开 {target.Ip}（{target.FormattedMAC}）的校园网连接。\n如果该终端是当前这台电脑，本机校园网也会同步断开。\n\n确定强制下线吗？",
                        "强制下线该终端？",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (ans == MessageBoxResult.Yes)
                    {
                        _store.KickOnlineDevice(target);
                    }
                };
                DockPanel.SetDock(kickBtn, Dock.Right);
                row.Children.Add(kickBtn);

                var mbText = new TextBlock
                {
                    Text = $"{dev.UsedFlowMB:F0} MB",
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 12, 0)
                };
                DockPanel.SetDock(mbText, Dock.Right);
                row.Children.Add(mbText);

                var info = new StackPanel();
                info.Children.Add(new TextBlock
                {
                    Text = dev.DisplayTitle,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextPrimary
                });
                info.Children.Add(new TextBlock
                {
                    Text = $"{dev.Ip} · {dev.FormattedMAC}",
                    FontSize = 11,
                    FontFamily = new FontFamily("Consolas, Courier New"),
                    Foreground = ThemeManager.Shared.TextMuted
                });
                row.Children.Add(info);

                var card = LiquidGlassUI.CreateContentCard(row, cornerRadius: 8, padding: new Thickness(12, 7, 12, 7));
                card.Margin = new Thickness(0, 0, 0, 6);
                devList.Children.Add(card);
            }

            var expander = new Expander
            {
                Header = new TextBlock
                {
                    Text = $"在线终端明细 ({_store.NetworkData.OnlineDevices.Count})",
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Shared.TextSecondary
                },
                IsExpanded = _devicesExpanded,
                Content = devList,
                Foreground = ThemeManager.Shared.TextPrimary
            };
            expander.Expanded += (_, _) => _devicesExpanded = true;
            expander.Collapsed += (_, _) => _devicesExpanded = false;

            var expCard = LiquidGlassUI.CreateGlassCard(expander, cornerRadius: 16, padding: new Thickness(16));
            expCard.Margin = new Thickness(0, 0, 0, 14);
            root.Children.Add(expCard);
        }

        // 近 10 日趋势柱状图
        var chartData = records.Take(10).Reverse().Select(rec =>
        {
            string shortDate = rec.DateString.Length >= 5 ? rec.DateString[^5..] : rec.DateString;
            string label = rec.DailyDeltaMB >= 1024 ? $"{rec.DailyDeltaMB / 1024.0:F1}G" : $"{rec.DailyDeltaMB:F0}M";
            return new LiquidGlassBarDatum(shortDate, rec.DailyDeltaMB, label);
        }).ToList();

        var chart = LiquidGlassUI.CreateBarChartCard("近 10 日流量趋势", chartData, ThemeManager.Shared.ColorBlue, CheckChartRedraw(0, chartData));
        chart.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(chart, 2);
        root.Children.Add(chart);

        // 明细列表
        int limit = _showAllRecords ? records.Count : Math.Min(records.Count, 15);
        var recordSection = BuildRecordSection("每日流量明细", records.Count, limit,
            records.Take(limit).Select(rec =>
            {
                var row = new DockPanel();
                var delta = new TextBlock
                {
                    Text = $"+{FormatMB(rec.dailyDeltaCompat())}",
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue),
                    Width = 88,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(delta, Dock.Right);
                row.Children.Add(delta);

                var total = new TextBlock
                {
                    Text = $"本月 {FormatMB(rec.TotalUsedMB)}",
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextSecondary,
                    Margin = new Thickness(0, 0, 14, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(total, Dock.Right);
                row.Children.Add(total);

                row.Children.Add(new TextBlock
                {
                    Text = rec.DateString,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center
                });
                return LiquidGlassUI.CreateContentCard(row, cornerRadius: 12, padding: new Thickness(16, 10, 16, 10));
            }).ToList());
        if (animate) CampusMotion.ApplyStaggeredAppear(recordSection, 3);
        root.Children.Add(recordSection);

        return root;
    }

    // MARK: - Tab 1: 宿舍电费

    private UIElement BuildElectricitySection(bool animate)
    {
        var root = new StackPanel();
        var records = CampusHistoryManager.Shared.GetPastDaysElectricityRecords(30)
            .OrderByDescending(r => r.DateString, StringComparer.Ordinal).ToList();
        var positive = records.Take(7).Select(r => r.DailyCostRMB).Where(v => v > 0).ToList();
        double avgCost = positive.Count > 0 ? positive.Average() : 0;

        var elec = _store.ElectricityData;
        var kpiRow = BuildKpiRow(
            ("当前余额", elec?.DisplayBalance ?? "--", elec?.IsLowBalance == true ? ThemeManager.Shared.ColorRed : ThemeManager.Shared.ColorOrange),
            ("剩余电量", elec?.DisplayPower ?? "--", ThemeManager.Shared.ColorBlue),
            ("近 7 日均耗", avgCost > 0 ? $"{avgCost:F2} 元/天" : "--", ThemeManager.Shared.ColorTeal));
        kpiRow.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        root.Children.Add(kpiRow);

        if (elec?.BalanceRMB is double bal)
        {
            var bar = LiquidGlassUI.CreateProgressRow(
                elec.FormattedRoom,
                $"{bal:F2} 元",
                bal / 100.0,
                elec.IsLowBalance ? ThemeManager.Shared.ColorRed : ThemeManager.Shared.ColorOrange);
            var barCard = LiquidGlassUI.CreateGlassCard(bar, cornerRadius: 18, padding: new Thickness(18));
            barCard.Margin = new Thickness(0, 0, 0, 14);
            if (animate) CampusMotion.ApplyStaggeredAppear(barCard, 1);
            root.Children.Add(barCard);
        }

        var chartData = records.Take(10).Reverse().Select(rec =>
        {
            string shortDate = rec.DateString.Length >= 5 ? rec.DateString[^5..] : rec.DateString;
            return new LiquidGlassBarDatum(shortDate, Math.Max(0, rec.DailyCostRMB), $"{rec.DailyCostRMB:F1}元");
        }).ToList();
        var chart = LiquidGlassUI.CreateBarChartCard("近 10 日电费消耗", chartData, ThemeManager.Shared.ColorOrange, CheckChartRedraw(1, chartData));
        chart.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(chart, 2);
        root.Children.Add(chart);

        int limit = _showAllRecords ? records.Count : Math.Min(records.Count, 15);
        var recordSection = BuildRecordSection("每日用电记录", records.Count, limit,
            records.Take(limit).Select(rec =>
            {
                var row = new DockPanel();
                var cost = new TextBlock
                {
                    Text = $"-{rec.DailyCostRMB:F2} 元",
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorOrange),
                    Width = 88,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(cost, Dock.Right);
                row.Children.Add(cost);

                var rem = new TextBlock
                {
                    Text = $"余 {rec.BalanceRMB:F2} 元",
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextSecondary,
                    Margin = new Thickness(0, 0, 14, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(rem, Dock.Right);
                row.Children.Add(rem);

                row.Children.Add(new TextBlock
                {
                    Text = rec.DateString,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center
                });
                return LiquidGlassUI.CreateContentCard(row, cornerRadius: 12, padding: new Thickness(16, 10, 16, 10));
            }).ToList());
        if (animate) CampusMotion.ApplyStaggeredAppear(recordSection, 3);
        root.Children.Add(recordSection);

        return root;
    }

    // MARK: - Tab 2: 校园一卡通

    private UIElement BuildCampusCardSection(bool animate)
    {
        var root = new StackPanel();
        var card = _store.CampusCardData;
        var tx = card?.Transactions ?? new List<CampusCardTransaction>();
        var todayStr = EmptyClassroomService.TodayDateString();
        double todayExpense = tx.Where(t => t.IsExpense && t.DateOnlyString == todayStr).Sum(t => t.AmountRMB);
        double monthExpense = card?.CurrentMonthSpentRMB() ?? 0.0;
        double budget = Math.Max(1.0, SettingsManager.Shared.CampusCardDailyBudget);

        var kpiRow = BuildKpiRow(
            ("卡内余额", card?.DisplayBalance ?? "--", card?.IsLowBalance == true ? ThemeManager.Shared.ColorRed : ThemeManager.Shared.ColorGreen),
            ("今日消费", $"{todayExpense:F2} 元", ThemeManager.Shared.ColorOrange),
            ("本月支出", $"{monthExpense:F2} 元", ThemeManager.Shared.ColorTeal));
        kpiRow.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        root.Children.Add(kpiRow);

        var budgetStack = new StackPanel();
        var budgetBar = LiquidGlassUI.CreateProgressRow(
            "今日预算参考",
            $"{todayExpense:F0} / {budget:F0} 元",
            todayExpense / budget,
            todayExpense > budget ? ThemeManager.Shared.ColorRed : ThemeManager.Shared.ColorTeal);
        budgetBar.Margin = new Thickness(0, 0, 0, 12);
        budgetStack.Children.Add(budgetBar);

        if (card != null)
        {
            var b = card.ExpenseStructureBreakdown();
            var mealRow = new WrapPanel { Orientation = Orientation.Horizontal };
            mealRow.Children.Add(CreateMealPill("早", b.BreakfastRMB, Color.FromRgb(255, 204, 0)));
            mealRow.Children.Add(CreateMealPill("午", b.LunchRMB, ThemeManager.Shared.ColorOrange));
            mealRow.Children.Add(CreateMealPill("晚", b.DinnerRMB, ThemeManager.Shared.ColorIndigo));
            mealRow.Children.Add(CreateMealPill("其他", b.OtherRMB, Color.FromRgb(142, 142, 147)));
            budgetStack.Children.Add(mealRow);
        }

        var budgetCard = LiquidGlassUI.CreateGlassCard(budgetStack, cornerRadius: 18, padding: new Thickness(18));
        budgetCard.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(budgetCard, 1);
        root.Children.Add(budgetCard);

        var monthlyTotals = tx.Where(t => t.IsExpense)
            .GroupBy(t => t.MonthPrefixString)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .TakeLast(8)
            .Select(g =>
            {
                double sum = g.Sum(x => x.AmountRMB);
                string lbl = g.Key.Length >= 5 ? g.Key[^5..] : g.Key;
                return new LiquidGlassBarDatum(lbl, sum, $"{sum:F0}元");
            }).ToList();

        var chart = LiquidGlassUI.CreateBarChartCard("月度消费趋势", monthlyTotals, ThemeManager.Shared.ColorTeal, CheckChartRedraw(2, monthlyTotals));
        chart.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(chart, 2);
        root.Children.Add(chart);

        int limit = _showAllRecords ? tx.Count : Math.Min(tx.Count, 20);
        var recordSection = BuildRecordSection("交易流水", tx.Count, limit,
            tx.Take(limit).Select(item =>
            {
                var row = new DockPanel();
                var amt = new TextBlock
                {
                    Text = $"{(item.IsExpense ? "-" : "+")}{item.AmountRMB:F2} 元",
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = item.IsExpense
                        ? ThemeManager.Shared.TextPrimary
                        : LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorGreen),
                    Width = 92,
                    TextAlignment = TextAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(amt, Dock.Right);
                row.Children.Add(amt);

                var tag = CreateNeutralPill(item.SceneCategoryTag);
                tag.Margin = new Thickness(0, 0, 10, 0);
                DockPanel.SetDock(tag, Dock.Right);
                row.Children.Add(tag);

                var info = new StackPanel();
                info.Children.Add(new TextBlock
                {
                    Text = item.CleanMerchantName,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                info.Children.Add(new TextBlock
                {
                    Text = item.DateTimeString,
                    FontSize = 11,
                    Foreground = ThemeManager.Shared.TextMuted,
                    Margin = new Thickness(0, 1, 0, 0)
                });
                row.Children.Add(info);
                return LiquidGlassUI.CreateContentCard(row, cornerRadius: 12, padding: new Thickness(16, 10, 16, 10));
            }).ToList());
        if (animate) CampusMotion.ApplyStaggeredAppear(recordSection, 3);
        root.Children.Add(recordSection);

        return root;
    }

    // MARK: - 辅助控件

    private Grid BuildKpiRow(params (string Title, string Value, Color Accent)[] items)
    {
        var grid = new Grid();
        for (int i = 0; i < items.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var card = LiquidGlassUI.CreateKpiCard(items[i].Title, items[i].Value, items[i].Accent);
            card.Margin = new Thickness(i == 0 ? 0 : 6, 0, i == items.Length - 1 ? 0 : 6, 0);
            Grid.SetColumn(card, i);
            grid.Children.Add(card);
        }
        return grid;
    }

    private Border CreateNeutralPill(string text) => LiquidGlassUI.ApplyCapsuleRadius(new Border
    {
        Padding = new Thickness(9, 3, 9, 3),
        Background = ThemeManager.Shared.PillBackground,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary
        }
    }, initialRadius: 10);

    private Border CreateMealPill(string label, double amount, Color color)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = LiquidGlassUI.FrozenBrush(color),
            Margin = new Thickness(0, 0, 5, 0)
        });
        row.Children.Add(new TextBlock
        {
            Text = $"{label} ¥{amount:F0}",
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary
        });
        return LiquidGlassUI.ApplyCapsuleRadius(new Border
        {
            Padding = new Thickness(9, 4, 9, 4),
            Background = ThemeManager.Shared.PillBackground,
            Margin = new Thickness(0, 0, 8, 0),
            Child = row
        }, initialRadius: 10);
    }

    private StackPanel BuildRecordSection(string title, int totalCount, int displayedCount, List<Border> rows)
    {
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        if (totalCount > displayedCount || _showAllRecords)
        {
            var toggleBtn = LiquidGlassUI.CreateLinkButton(_showAllRecords ? "收起" : $"展开全部 ({totalCount})");
            toggleBtn.Click += (_, _) =>
            {
                _showAllRecords = !_showAllRecords;
                RefreshView();
            };
            DockPanel.SetDock(toggleBtn, Dock.Right);
            header.Children.Add(toggleBtn);
        }
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary
        });
        stack.Children.Add(header);

        foreach (var row in rows)
        {
            row.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(row);
        }
        return stack;
    }

    private static string FormatMB(double mb) =>
        mb >= 1024 ? $"{mb / 1024.0:F2} GB" : $"{mb:F0} MB";

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch { }
    }
}

internal static class FlowRecordCompatExtensions
{
    public static double dailyDeltaCompat(this FlowDailyRecord rec) => rec.DailyDeltaMB;
}
