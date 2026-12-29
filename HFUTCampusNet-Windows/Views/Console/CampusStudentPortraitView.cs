using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HFUTCampusNet;

/// <summary>
/// EHALL 综合画像视图（1:1 复刻 macOS CampusStudentPortraitView.swift）。
/// </summary>
public sealed class CampusStudentPortraitView : System.Windows.Controls.UserControl
{
    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly StackPanel _contentStack = new()
    {
        MaxWidth = 1080,
        Margin = new Thickness(24, 18, 24, 24),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private bool _showAllTopPlaces;
    private bool _showAllFrequency;
    private bool _showAllVirtueScores;
    private bool _showYearAverages;
    private int _lastDomain = -1;
    private bool _animateNextRender = true;

    public CampusStudentPortraitView()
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
        bool isDomainSwitch = _lastDomain != -1 && _lastDomain != _store.PortraitDomain;
        if (_lastDomain != _store.PortraitDomain)
        {
            _lastDomain = _store.PortraitDomain;
            _animateNextRender = true;
        }
        bool shouldAnimate = _animateNextRender;
        _animateNextRender = false;

        _contentStack.Children.Clear();
        var d = _store.PortraitData;
        if (d == null)
        {
            _contentStack.Children.Add(LiquidGlassUI.CreateEmptyHintCard(
                "\uE77B",
                "尚未同步综合画像数据",
                "登录并同步",
                () => _store.SyncStudentPortrait()));
            return;
        }

        UIElement flow = _store.PortraitDomain switch
        {
            0 => BuildDiningFlow(d, shouldAnimate),
            1 => BuildAcademicFlow(d, shouldAnimate),
            _ => BuildQualityFlow(d, shouldAnimate)
        };
        _contentStack.Children.Add(flow);

        _contentStack.Children.Add(new TextBlock
        {
            Text = $"上次同步：{d.LastSyncTime:MM-dd HH:mm}",
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextMuted,
            Margin = new Thickness(2, 10, 0, 0)
        });
        if (isDomainSwitch) CampusMotion.ApplyPageTransition(_contentStack, yOffset: 6);
    }

    // MARK: - Domain 0: 餐饮消费

    private UIElement BuildDiningFlow(StudentPortraitEatData d, bool animate)
    {
        var root = new StackPanel();
        int totalSwipes = d.FrequencyMine.Sum(f => f.Count);

        var kpiRow = BuildKpiRow(
            ("月均消费", $"{d.Average.PersonalMonthRMB:F0} 元", ThemeManager.Shared.ColorOrange),
            ("日均消费", $"{d.Average.PersonalDayRMB:F1} 元", ThemeManager.Shared.ColorBlue),
            ("累计刷卡", $"{totalSwipes} 次", ThemeManager.Shared.ColorTeal));
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        AddWithSpacing(root, kpiRow, 16);

        if (!string.IsNullOrEmpty(d.OneDay.PersonalFirstTime) || !string.IsNullOrEmpty(d.OneDay.PersonalFirstPlace))
        {
            var pill = LiquidGlassUI.ApplyCapsuleRadius(new Border
            {
                Padding = new Thickness(12, 6, 12, 6),
                Background = ThemeManager.Shared.PillBackground,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 16),
                Child = new TextBlock
                {
                    Text = $"首餐记录：{d.OneDay.PersonalFirstTime} · {d.OneDay.PersonalFirstPlace}（日均 {d.OneDay.PersonalMealCount} 餐 / 全校 {d.OneDay.CampusMealCount} 餐）",
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextSecondary
                }
            }, initialRadius: 12);
            root.Children.Add(pill);
        }

        // 常去消费档口
        var places = _showAllTopPlaces ? d.TopMine : d.TopMine.Take(5).ToList();
        var placeBlock = new StackPanel();
        AddWithSpacing(placeBlock, BuildSectionHeader("常去消费档口", d.TopMine.Count > 5, _showAllTopPlaces, d.TopMine.Count,
            () => { _showAllTopPlaces = !_showAllTopPlaces; RefreshView(); }), 10);
        AddWithSpacing(placeBlock, LiquidGlassUI.CreateBarChartCard(
            "金额排行",
            d.TopMine.Take(6).Select(p => new LiquidGlassBarDatum(ShortLabel(p.Place), p.AmountRMB, $"{p.AmountRMB:F0}元")).ToList(),
            ThemeManager.Shared.ColorOrange), 10);
        AddWithSpacing(placeBlock, BuildDetailCards(
            places.Select(p => (p.Place, "本人消费", $"{p.AmountRMB:F2} 元", ThemeManager.Shared.ColorOrange)).ToList()), 18);
        if (animate) CampusMotion.ApplyStaggeredAppear(placeBlock, 1);
        root.Children.Add(placeBlock);

        // 就餐频次
        var freq = _showAllFrequency ? d.FrequencyMine : d.FrequencyMine.Take(5).ToList();
        var freqBlock = new StackPanel();
        AddWithSpacing(freqBlock, BuildSectionHeader("就餐频次", d.FrequencyMine.Count > 5, _showAllFrequency, d.FrequencyMine.Count,
            () => { _showAllFrequency = !_showAllFrequency; RefreshView(); }), 10);
        AddWithSpacing(freqBlock, LiquidGlassUI.CreateBarChartCard(
            "刷卡次数分布",
            d.FrequencyMine.Take(6).Select(f => new LiquidGlassBarDatum(ShortLabel(f.Place), f.Count, $"{f.Count}次")).ToList(),
            ThemeManager.Shared.ColorTeal), 10);
        AddWithSpacing(freqBlock, BuildDetailCards(
            freq.Select(f => (f.Place, "就餐频次", $"{f.Count} 次", ThemeManager.Shared.ColorTeal)).ToList()), 18);
        if (animate) CampusMotion.ApplyStaggeredAppear(freqBlock, 2);
        root.Children.Add(freqBlock);

        // 学年趋势
        if (d.Annual.Count > 0)
        {
            var annualBlock = new StackPanel();
            AddWithSpacing(annualBlock, BuildSectionTitle("学年趋势"), 10);
            AddWithSpacing(annualBlock, LiquidGlassUI.CreateBarChartCard(
                "个人年度支出",
                d.Annual.Select(a => new LiquidGlassBarDatum(a.AcademicYear, a.PersonalRMB, $"{a.PersonalRMB:F0}元")).ToList(),
                ThemeManager.Shared.ColorOrange), 10);
            AddWithSpacing(annualBlock, BuildDetailCards(
                d.Annual.Select(a => (a.AcademicYear, $"全校均值 {a.CampusAverageRMB:F0} 元", $"{a.PersonalRMB:F0} 元", ThemeManager.Shared.ColorOrange)).ToList()), 10);

            if (d.YearAverages.Count > 0)
            {
                var exp = new Expander
                {
                    Header = new TextBlock
                    {
                        Text = $"各学年日均 / 月均明细 ({d.YearAverages.Count})",
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = ThemeManager.Shared.TextSecondary
                    },
                    IsExpanded = _showYearAverages,
                    Content = BuildDetailCards(
                        d.YearAverages.Select(y => (
                            y.AcademicYear,
                            $"全校月均 {y.Average.CampusMonthRMB:F0} · 日均 {y.Average.CampusDayRMB:F1} 元",
                            $"月 {y.Average.PersonalMonthRMB:F0} · 日 {y.Average.PersonalDayRMB:F1}",
                            ThemeManager.Shared.ColorBlue)).ToList(), topMargin: 8)
                };
                exp.Expanded += (_, _) => _showYearAverages = true;
                exp.Collapsed += (_, _) => _showYearAverages = false;
                annualBlock.Children.Add(LiquidGlassUI.CreateGlassCard(exp, cornerRadius: 14, padding: new Thickness(14)));
            }
            if (animate) CampusMotion.ApplyStaggeredAppear(annualBlock, 3);
            root.Children.Add(annualBlock);
        }

        return root;
    }

    // MARK: - Domain 1: 学业成就

    private UIElement BuildAcademicFlow(StudentPortraitEatData d, bool animate)
    {
        var root = new StackPanel();
        var points = d.GpaHistory ?? new List<StudentPortraitGPAPoint>();
        var stats = d.CourseTypeStats ?? new List<StudentPortraitCourseTypeStat>();
        var awards = d.AwardList ?? new List<StudentPortraitAwardItem>();

        var latestGpa = points.OrderBy(p => p.Semester, StringComparer.Ordinal).LastOrDefault();
        var kpiRow = BuildKpiRow(
            ("最新绩点", latestGpa != null ? $"{latestGpa.Gpa:F2}" : "--", ThemeManager.Shared.ColorPurple),
            ("累计学分", d.CompletedCredits.HasValue ? $"{d.CompletedCredits.Value:F1} 分" : "--", ThemeManager.Shared.ColorBlue),
            ("累计获奖", $"{d.AwardSummary?.TotalCount ?? 0} 项", ThemeManager.Shared.ColorOrange));
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        AddWithSpacing(root, kpiRow, 16);

        if (points.Count > 0)
        {
            var gpaBlock = new StackPanel();
            AddWithSpacing(gpaBlock, BuildSectionTitle("学分绩点"), 10);
            AddWithSpacing(gpaBlock, LiquidGlassUI.CreateBarChartCard(
                "历学期 GPA 走势",
                points.Select(p => new LiquidGlassBarDatum(p.Semester, p.Gpa, $"{p.Gpa:F2}")).ToList(),
                ThemeManager.Shared.ColorPurple), 10);
            AddWithSpacing(gpaBlock, BuildDetailCards(
                points.AsEnumerable().Reverse()
                    .Select(p => (p.Semester, $"全校均绩 {p.AverageGPA:F2} · 学分 {p.Credits:F1}", $"{p.Gpa:F2}", ThemeManager.Shared.ColorPurple))
                    .ToList()), 18);
            if (animate) CampusMotion.ApplyStaggeredAppear(gpaBlock, 1);
            root.Children.Add(gpaBlock);
        }

        if (stats.Count > 0)
        {
            var statsBlock = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            if (d.CourseExtremes != null)
            {
                var ext = new TextBlock
                {
                    Text = $"最高 {d.CourseExtremes.HighestScore:F0} · 最低 {d.CourseExtremes.LowestScore:F0}",
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(ext, Dock.Right);
                header.Children.Add(ext);
            }
            header.Children.Add(BuildSectionTitle("课程类别成绩"));
            statsBlock.Children.Add(header);

            AddWithSpacing(statsBlock, LiquidGlassUI.CreateBarChartCard(
                "各类课程平均分",
                stats.Select(s => new LiquidGlassBarDatum(ShortLabel(s.CategoryName), s.AverageScore, $"{s.AverageScore:F1}")).ToList(),
                ThemeManager.Shared.ColorBlue), 10);
            AddWithSpacing(statsBlock, BuildDetailCards(
                stats.Select(s => (s.CategoryName, $"最高 {s.HighestCourse} · {s.HighestScore:F0} 分", $"均 {s.AverageScore:F1}", ThemeManager.Shared.ColorBlue)).ToList()), 18);
            if (animate) CampusMotion.ApplyStaggeredAppear(statsBlock, 2);
            root.Children.Add(statsBlock);
        }

        if (awards.Count > 0)
        {
            var awardBlock = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var money = new TextBlock
            {
                Text = $"奖助总额 {d.AwardSummary?.TotalMoney ?? 0:F0} 元",
                FontSize = 11.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(money, Dock.Right);
            header.Children.Add(money);
            header.Children.Add(BuildSectionTitle("荣誉表彰"));
            awardBlock.Children.Add(header);

            awardBlock.Children.Add(BuildDetailCards(
                awards.Select(a => (a.Name, $"奖金 {a.TotalMoney:F0} 元", $"{a.Count} 项", ThemeManager.Shared.ColorOrange)).ToList()));
            if (animate) CampusMotion.ApplyStaggeredAppear(awardBlock, 3);
            root.Children.Add(awardBlock);
        }

        return root;
    }

    // MARK: - Domain 2: 综合素养

    private UIElement BuildQualityFlow(StudentPortraitEatData d, bool animate)
    {
        var root = new StackPanel();
        var orgs = d.VolunteerWelfare ?? new List<StudentPortraitVirtueWelfare>();
        var tests = d.HealthTests ?? new List<StudentPortraitHealthTest>();
        var ranges = d.LibraryBorrowRanges ?? new List<StudentPortraitLibraryBorrowRange>();
        int? scStars = d.SecondClass != null
            ? d.SecondClass.TechInnovationStars + d.SecondClass.SportsFitnessStars + d.SecondClass.LaborPracticeStars
              + d.SecondClass.PublicWelfareStars + d.SecondClass.SocialPracticeStars + d.SecondClass.ArtsCultureStars
              + d.SecondClass.SkillsProjectStars + d.SecondClass.IdeologicalStars
            : null;

        var latestTest = tests.OrderBy(t => t.Year).LastOrDefault();
        var kpiRow = BuildKpiRow(
            ("志愿工时", d.VolunteerCompare != null ? $"{d.VolunteerCompare.MyTotalHours:F1} 小时" : "--", ThemeManager.Shared.ColorGreen),
            ("最新体测", latestTest != null ? $"{latestTest.MyScore:F1} 分" : "--", ThemeManager.Shared.ColorBlue),
            ("第二课堂", scStars.HasValue ? $"{scStars.Value} 星" : "--", ThemeManager.Shared.ColorIndigo));
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        AddWithSpacing(root, kpiRow, 16);

        if (orgs.Count > 0 || (d.VirtueScores?.Count ?? 0) > 0)
        {
            var volBlock = new StackPanel();
            AddWithSpacing(volBlock, BuildSectionTitle("志愿公益"), 10);
            if (orgs.Count > 0)
            {
                AddWithSpacing(volBlock, LiquidGlassUI.CreateBarChartCard(
                    "志愿组织工时分布",
                    orgs.Take(6).Select(o => new LiquidGlassBarDatum(ShortLabel(o.Organization), o.Hours, $"{o.Hours:F1}h")).ToList(),
                    ThemeManager.Shared.ColorGreen), 10);
                AddWithSpacing(volBlock, BuildDetailCards(
                    orgs.Select(o => (o.Organization, "认证志愿工时", $"{o.Hours:F1} 小时", ThemeManager.Shared.ColorGreen)).ToList()), 10);
            }
            if (d.VirtueScores is { Count: > 0 } scores)
            {
                var exp = new Expander
                {
                    Header = new TextBlock
                    {
                        Text = $"德育示范积分明细 ({scores.Count})",
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = ThemeManager.Shared.TextSecondary
                    },
                    IsExpanded = _showAllVirtueScores,
                    Content = BuildDetailCards(
                        scores.Select(s => (s.Name, $"全校均值 {s.AvgScore:F1} 分", $"{s.MyScore:F1} 分", ThemeManager.Shared.ColorPurple)).ToList(), topMargin: 8)
                };
                exp.Expanded += (_, _) => _showAllVirtueScores = true;
                exp.Collapsed += (_, _) => _showAllVirtueScores = false;
                volBlock.Children.Add(LiquidGlassUI.CreateGlassCard(exp, cornerRadius: 14, padding: new Thickness(14)));
            }
            if (animate) CampusMotion.ApplyStaggeredAppear(volBlock, 1);
            AddWithSpacing(root, volBlock, 18);
        }

        if (tests.Count > 0)
        {
            var healthBlock = new StackPanel();
            AddWithSpacing(healthBlock, BuildSectionTitle("体质健康"), 10);
            AddWithSpacing(healthBlock, LiquidGlassUI.CreateBarChartCard(
                "历年体测成绩",
                tests.Select(t => new LiquidGlassBarDatum($"{t.Year}", t.MyScore, $"{t.MyScore:F1}")).ToList(),
                ThemeManager.Shared.ColorBlue), 10);
            AddWithSpacing(healthBlock, BuildDetailCards(
                tests.AsEnumerable().Reverse()
                    .Select(t => ($"{t.Year} 学年", $"全校均值 {t.AvgScore:F1} 分", $"{t.MyScore:F1} 分", ThemeManager.Shared.ColorBlue))
                    .ToList()), 18);
            if (animate) CampusMotion.ApplyStaggeredAppear(healthBlock, 2);
            root.Children.Add(healthBlock);
        }

        if (d.SecondClass is { } sc)
        {
            var scBlock = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var lv = new TextBlock
            {
                Text = $"必修 Lv.{sc.RequiredLevel} · 选修 Lv.{sc.ElectiveLevel}",
                FontSize = 11.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(lv, Dock.Right);
            header.Children.Add(lv);
            header.Children.Add(BuildSectionTitle("第二课堂"));
            scBlock.Children.Add(header);

            var data = new List<LiquidGlassBarDatum>
            {
                new("科技创新", sc.TechInnovationStars, $"{sc.TechInnovationStars}★"),
                new("体育健身", sc.SportsFitnessStars, $"{sc.SportsFitnessStars}★"),
                new("劳动实践", sc.LaborPracticeStars, $"{sc.LaborPracticeStars}★"),
                new("公益服务", sc.PublicWelfareStars, $"{sc.PublicWelfareStars}★"),
                new("社会实践", sc.SocialPracticeStars, $"{sc.SocialPracticeStars}★"),
                new("文娱活动", sc.ArtsCultureStars, $"{sc.ArtsCultureStars}★"),
                new("技能项目", sc.SkillsProjectStars, $"{sc.SkillsProjectStars}★"),
                new("思政学习", sc.IdeologicalStars, $"{sc.IdeologicalStars}★")
            };
            AddWithSpacing(scBlock, LiquidGlassUI.CreateBarChartCard("八维星级分布", data, ThemeManager.Shared.ColorIndigo), 18);
            if (animate) CampusMotion.ApplyStaggeredAppear(scBlock, 3);
            root.Children.Add(scBlock);
        }

        if (ranges.Count > 0 || d.LibraryStudyTime != null)
        {
            var libBlock = new StackPanel();
            AddWithSpacing(libBlock, BuildSectionTitle("图书借阅与在馆自习"), 10);
            if (d.LibraryStudyTime is { } lib)
            {
                AddWithSpacing(libBlock, BuildKpiRow(
                    ("全校年均入馆", $"{lib.CampusCount:F0} 次", ThemeManager.Shared.ColorBrown),
                    ("全校年均时长", $"{lib.CampusHours:F0} 小时", ThemeManager.Shared.ColorOrange),
                    ("专业年均时长", $"{lib.MajorHours:F0} 小时", ThemeManager.Shared.ColorBlue)), 10);
            }
            if (ranges.Count > 0)
            {
                AddWithSpacing(libBlock, LiquidGlassUI.CreateBarChartCard(
                    "全校借阅区间分布",
                    ranges.Select(r => new LiquidGlassBarDatum(r.Range, r.StudentCount, $"{r.StudentCount}人")).ToList(),
                    ThemeManager.Shared.ColorBrown), 10);
                libBlock.Children.Add(BuildDetailCards(
                    ranges.Select(r => (r.Range, "全校分布", $"{r.StudentCount} 人", ThemeManager.Shared.ColorBrown)).ToList()));
            }
            if (animate) CampusMotion.ApplyStaggeredAppear(libBlock, 4);
            root.Children.Add(libBlock);
        }

        return root;
    }

    // MARK: - 辅助组件

    private static void AddWithSpacing(Panel panel, FrameworkElement child, double bottomMargin)
    {
        child.Margin = new Thickness(child.Margin.Left, child.Margin.Top, child.Margin.Right, bottomMargin);
        panel.Children.Add(child);
    }

    private TextBlock BuildSectionTitle(string title) => new()
    {
        Text = title,
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        Foreground = ThemeManager.Shared.TextPrimary
    };

    private DockPanel BuildSectionHeader(string title, bool expandable, bool expanded, int count, Action onToggle)
    {
        var header = new DockPanel();
        if (expandable)
        {
            var btn = LiquidGlassUI.CreateLinkButton(expanded ? "收起" : $"展开全部 ({count})");
            btn.Click += (_, _) => onToggle();
            DockPanel.SetDock(btn, Dock.Right);
            header.Children.Add(btn);
        }
        header.Children.Add(BuildSectionTitle(title));
        return header;
    }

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

    private StackPanel BuildDetailCards(List<(string Title, string Sub, string Trailing, Color Color)> items, double topMargin = 0)
    {
        var stack = new StackPanel { Margin = new Thickness(0, topMargin, 0, 0) };
        foreach (var item in items)
        {
            var row = new DockPanel();
            var right = new TextBlock
            {
                Text = item.Trailing,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassUI.FrozenBrush(item.Color),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);

            var left = new StackPanel();
            left.Children.Add(new TextBlock
            {
                Text = item.Title,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Shared.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            left.Children.Add(new TextBlock
            {
                Text = item.Sub,
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextMuted,
                Margin = new Thickness(0, 1, 0, 0)
            });
            row.Children.Add(left);

            var card = LiquidGlassUI.CreateContentCard(row, cornerRadius: 12, padding: new Thickness(16, 10, 16, 10));
            card.Margin = new Thickness(0, 0, 0, 7);
            stack.Children.Add(card);
        }
        return stack;
    }

    private static string ShortLabel(string text) =>
        text.Length > 6 ? text[..6] : text;
}
