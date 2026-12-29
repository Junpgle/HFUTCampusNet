using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 教务学业视图（1:1 复刻 macOS CampusAcademicView.swift，含历年专业排名自适应高亮卡片）。
/// </summary>
public sealed class CampusAcademicView : System.Windows.Controls.UserControl
{
    private sealed class ProgramTreeNode
    {
        public string Id { get; init; } = string.Empty;
        public ProgramModuleItem Item { get; init; } = new();
        public List<ProgramTreeNode> Children { get; } = new();

        public static List<ProgramTreeNode> Build(IReadOnlyList<ProgramModuleItem> flat)
        {
            var roots = new List<ProgramTreeNode>();
            foreach (var mod in flat)
            {
                var node = new ProgramTreeNode { Id = mod.Id, Item = mod };
                if (mod.Level <= 0 || roots.Count == 0)
                {
                    roots.Add(node);
                }
                else if (mod.Level == 1)
                {
                    roots[^1].Children.Add(node);
                }
                else
                {
                    var root = roots[^1];
                    if (root.Children.Count > 0)
                        root.Children[^1].Children.Add(node);
                    else
                        root.Children.Add(node);
                }
            }
            return roots;
        }
    }

    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly StackPanel _contentStack = new()
    {
        MaxWidth = 1120,
        Margin = new Thickness(24, 18, 24, 24),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private int _selectedTermIndex;
    private readonly HashSet<string> _expandedGradeIds = new();
    private readonly HashSet<string> _expandedProgramIds = new();
    private string _textbookQuery = string.Empty;
    private bool _showFinishedExams;
    private bool _showExamForecasts = true;
    private bool _programDefaultsInitialized;
    private StackPanel? _surveySectionPanel;
    private StackPanel? _textbookListPanel;
    private TextBlock? _textbookCountLabel;
    private ComboBox? _termComboBox;
    private bool _pendingRefreshAfterDropDown;
    private int _lastTab = -1;

    public CampusAcademicView()
    {
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _contentStack
        };

        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(() =>
        {
            _lastTab = -1;
            RefreshView();
        });
        RefreshView();
    }

    public void OnActivated()
    {
        SyncExpandedDefaults();
        if (_store.AcademicSnapshot == null)
        {
            _store.SyncAcademic();
        }
        RefreshView();
    }

    public void RefreshView()
    {
        if (_termComboBox is { IsDropDownOpen: true })
        {
            _pendingRefreshAfterDropDown = true;
            return;
        }

        SyncExpandedDefaults();

        // 若处于教材评教页且搜索框已存在，则仅局部刷新评教与教材列表，避免输入丢焦点
        if (_lastTab == 3 && _store.AcademicTab == 3 && _textbookListPanel != null)
        {
            PopulateSurveySection();
            PopulateTextbookList();
            return;
        }

        bool isTabSwitch = _lastTab != -1 && _lastTab != _store.AcademicTab;
        bool shouldStagger = _lastTab != _store.AcademicTab;
        _lastTab = _store.AcademicTab;
        _termComboBox = null;
        _surveySectionPanel = null;
        _textbookListPanel = null;
        _textbookCountLabel = null;
        _contentStack.Children.Clear();

        UIElement section = _store.AcademicTab switch
        {
            0 => BuildGradesSection(shouldStagger),
            1 => BuildExamsAndCalendarSection(),
            2 => BuildProgramSection(),
            _ => BuildTextbooksAndSurveysSection()
        };
        _contentStack.Children.Add(section);
        if (isTabSwitch) CampusMotion.ApplyPageTransition(_contentStack, yOffset: 6);
    }

    private void SyncExpandedDefaults()
    {
        if (_programDefaultsInitialized) return;
        var modules = _store.AcademicSnapshot?.ProgramCompletion?.Modules;
        if (modules == null || modules.Count == 0) return;
        _programDefaultsInitialized = true;
        foreach (var m in modules.Where(x => x.Level == 0))
        {
            _expandedProgramIds.Add(m.Id);
        }
    }

    // MARK: - Tab 0: 成绩与 GPA

    private UIElement BuildGradesSection(bool animate)
    {
        var root = new StackPanel();
        var snap = _store.AcademicSnapshot;
        var termGroups = snap?.TermGroups ?? new List<SemesterGradeGroup>();

        if (_selectedTermIndex > termGroups.Count) _selectedTermIndex = 0;

        if (termGroups.Count > 0)
        {
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var combo = new ComboBox
            {
                Width = 230,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            foreach (var g in termGroups)
                combo.Items.Add($"{g.TermName} ({g.Grades.Count})");
            combo.Items.Add($"全部学期 ({snap?.AllGrades.Count ?? 0})");
            combo.SelectedIndex = _selectedTermIndex;
            combo.DropDownClosed += (_, _) =>
            {
                if (_pendingRefreshAfterDropDown)
                {
                    _pendingRefreshAfterDropDown = false;
                    RefreshView();
                }
            };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex >= 0 && combo.SelectedIndex != _selectedTermIndex)
                {
                    _selectedTermIndex = combo.SelectedIndex;
                    _pendingRefreshAfterDropDown = false;
                    RefreshView();
                }
            };
            ThemeManager.Shared.ApplyComboBoxTheme(combo);
            _termComboBox = combo;
            DockPanel.SetDock(combo, Dock.Left);
            bar.Children.Add(combo);
            root.Children.Add(bar);
        }

        var displayedGroup = _selectedTermIndex < termGroups.Count ? termGroups[_selectedTermIndex] : null;
        var displayedGrades = displayedGroup?.Grades ?? snap?.AllGrades ?? new List<GradeItem>();
        double? gpaVal = displayedGroup?.WeightedGPA ?? snap?.OverallWeightedGPA;
        double? scoreVal = displayedGroup?.WeightedAverageScore ?? snap?.OverallWeightedAverageScore;
        double totalCredits = displayedGroup?.TotalCredits ?? snap?.TotalEarnedCredits ?? 0;

        var kpiRow = BuildKpiRow(
            (displayedGroup == null ? "总加权 GPA" : "学期加权 GPA", gpaVal.HasValue ? $"{gpaVal.Value:F3}" : "--", ThemeManager.Shared.ColorPurple),
            ("加权均分", scoreVal.HasValue ? $"{scoreVal.Value:F1} 分" : "--", ThemeManager.Shared.ColorBlue),
            ("已获学分 / 门数", $"{totalCredits:F1} 分 · {displayedGrades.Count} 门", ThemeManager.Shared.ColorGreen));
        kpiRow.Margin = new Thickness(0, 0, 0, 14);
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        root.Children.Add(kpiRow);

        // 历年专业排名自适应卡片（1:1 复刻 commit dba4e18）
        if (snap?.YearGpaRanks is { Count: > 0 } ranks)
        {
            var rankCard = BuildYearGpaRankCard(ranks, displayedGroup);
            rankCard.Margin = new Thickness(0, 0, 0, 14);
            if (animate) CampusMotion.ApplyStaggeredAppear(rankCard, 1);
            root.Children.Add(rankCard);
        }

        if (displayedGrades.Count == 0)
        {
            var empty = LiquidGlassUI.CreateEmptyHintCard(
                "\uE7BE",
                "暂无成绩记录，请点击右上角云同步按钮拉取教务数据。");
            if (animate) CampusMotion.ApplyStaggeredAppear(empty, 2);
            root.Children.Add(empty);
        }
        else
        {
            var gradesList = new StackPanel();
            foreach (var grade in displayedGrades)
            {
                var row = BuildGradeCardRow(grade, _selectedTermIndex >= termGroups.Count);
                row.Margin = new Thickness(0, 0, 0, 9);
                gradesList.Children.Add(row);
            }
            if (animate) CampusMotion.ApplyStaggeredAppear(gradesList, 2);
            root.Children.Add(gradesList);
        }

        return root;
    }

    private Border BuildYearGpaRankCard(IReadOnlyList<AcademicYearGpaRank> ranks, SemesterGradeGroup? currentGroup)
    {
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var hint = new TextBlock
        {
            Text = "按学年总学分绩点统计",
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextMuted,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(hint, Dock.Right);
        header.Children.Add(hint);

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(LiquidGlassUI.CreateIcon("\uE734", 13.5, LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorPurple)));
        titleRow.Children.Add(new TextBlock
        {
            Text = "历年专业排名",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorPurple),
            Margin = new Thickness(6, 0, 0, 0)
        });
        header.Children.Add(titleRow);
        stack.Children.Add(header);

        int cols = Math.Min(3, Math.Max(1, ranks.Count));
        int rows = (int)Math.Ceiling(ranks.Count / (double)cols);
        var grid = new Grid();
        for (int c = 0; c < cols; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < rows; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < ranks.Count; i++)
        {
            var rItem = ranks[i];
            int rowIdx = i / cols;
            int colIdx = i % cols;
            bool isCurrentYear = currentGroup?.TermName.Contains(rItem.AcademicYear, StringComparison.Ordinal) == true;

            var inner = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            if (isCurrentYear)
            {
                var badge = LiquidGlassUI.CreatePillBadge("当前学年", ThemeManager.Shared.ColorPurple, fontSize: 10);
                badge.Padding = new Thickness(7, 1.5, 7, 1.5);
                DockPanel.SetDock(badge, Dock.Right);
                top.Children.Add(badge);
            }
            top.Children.Add(new TextBlock
            {
                Text = $"{rItem.AcademicYear} 学年",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Shared.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            });
            inner.Children.Add(top);

            var bottom = new DockPanel();
            var points = new TextBlock
            {
                Text = $"总绩点 {rItem.TotalGpaPoints}",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Shared.TextSecondary,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(6, 0, 0, 2)
            };
            DockPanel.SetDock(points, Dock.Right);
            bottom.Children.Add(points);

            bottom.Children.Add(new TextBlock
            {
                Text = $"第 {rItem.MajorRank} 名",
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorPurple),
                VerticalAlignment = VerticalAlignment.Bottom
            });
            inner.Children.Add(bottom);

            Color? tint = isCurrentYear
                ? LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorPurple, ThemeManager.Shared.IsDarkTheme ? (byte)36 : (byte)22)
                : null;
            var card = LiquidGlassUI.CreateContentCard(inner, cornerRadius: 12, padding: new Thickness(14, 12, 14, 12), tint: tint);
            if (isCurrentYear)
            {
                card.BorderBrush = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorPurple, 96));
                card.BorderThickness = new Thickness(1.2);
            }
            card.Margin = new Thickness(colIdx == 0 ? 0 : 5, rowIdx == 0 ? 0 : 5, colIdx == cols - 1 ? 0 : 5, rowIdx == rows - 1 ? 0 : 5);
            CampusMotion.ApplyHoverLift(card, scale: 1.015, yOffset: -1.5, accent: ThemeManager.Shared.ColorPurple, strokeTarget: card);
            Grid.SetRow(card, rowIdx);
            Grid.SetColumn(card, colIdx);
            grid.Children.Add(card);
        }

        stack.Children.Add(grid);
        return LiquidGlassUI.CreateGlassCard(stack, cornerRadius: 16, padding: new Thickness(16));
    }

    private Border BuildGradeCardRow(GradeItem grade, bool showTermName)
    {
        bool expanded = _expandedGradeIds.Contains(grade.Id);
        Color scoreColor;
        if (!grade.Passed) scoreColor = ThemeManager.Shared.ColorRed;
        else if (grade.NumericScore is >= 90) scoreColor = ThemeManager.Shared.ColorGreen;
        else if (grade.NumericScore is >= 80) scoreColor = ThemeManager.Shared.ColorBlue;
        else if (grade.NumericScore is >= 70) scoreColor = ThemeManager.Shared.ColorOrange;
        else scoreColor = ThemeManager.Shared.IsDarkTheme ? Color.FromRgb(230, 232, 240) : Color.FromRgb(45, 48, 56);

        var outer = new StackPanel();
        var top = new DockPanel();

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (grade.Gpa.HasValue)
        {
            right.Children.Add(new TextBlock
            {
                Text = $"GPA {grade.Gpa.Value:F1}",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Shared.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            });
        }
        var scorePill = LiquidGlassUI.CreatePillBadge(grade.ScoreText, scoreColor, fontSize: 13.5);
        scorePill.MinWidth = 54;
        scorePill.Padding = new Thickness(11, 3.5, 11, 3.5);
        if (scorePill.Child is StackPanel sp) sp.HorizontalAlignment = HorizontalAlignment.Center;
        right.Children.Add(scorePill);
        DockPanel.SetDock(right, Dock.Right);
        top.Children.Add(right);

        var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock
        {
            Text = grade.CourseName,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        meta.Children.Add(new TextBlock
        {
            Text = $"{grade.Credits:F1} 学分",
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!string.IsNullOrWhiteSpace(grade.MajorRank))
        {
            var rPill = LiquidGlassUI.CreatePillBadge($"专业第 {grade.MajorRank} 名", ThemeManager.Shared.ColorPurple, fontSize: 10.5);
            rPill.Margin = new Thickness(8, 0, 0, 0);
            rPill.Padding = new Thickness(7, 1.5, 7, 1.5);
            meta.Children.Add(rPill);
        }
        if (showTermName)
        {
            meta.Children.Add(new TextBlock
            {
                Text = grade.TermName,
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextMuted,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        left.Children.Add(meta);
        top.Children.Add(left);
        outer.Children.Add(top);

        if (expanded && !string.IsNullOrEmpty(grade.DetailText))
        {
            outer.Children.Add(new Border
            {
                Height = 1,
                Background = ThemeManager.Shared.ContentCardBorder,
                Margin = new Thickness(0, 8, 0, 6)
            });
            outer.Children.Add(new TextBlock
            {
                Text = grade.DetailText,
                FontSize = 12,
                Foreground = ThemeManager.Shared.TextSecondary
            });
        }

        var card = LiquidGlassUI.CreateContentCard(outer, cornerRadius: 14, padding: new Thickness(16, 12, 16, 12));
        card.Cursor = Cursors.Hand;
        var gid = grade.Id;
        card.MouseLeftButtonUp += (_, _) =>
        {
            if (!_expandedGradeIds.Add(gid)) _expandedGradeIds.Remove(gid);
            RefreshView();
        };
        return card;
    }

    // MARK: - Tab 1: 考试校历

    private UIElement BuildExamsAndCalendarSection()
    {
        var root = new StackPanel();
        var info = SemesterMilestoneInfo.Calculate(schedule: _store.CourseSchedule);
        var allExams = _store.AcademicSnapshot?.Exams ?? new List<ExamItem>();
        var upcoming = allExams.Where(e => !e.IsFinished()).ToList();
        var finished = allExams.Where(e => e.IsFinished()).ToList();
        var forecasts = CourseExamForecastService.Upcoming(_store.CourseSchedule, allExams);

        // 校历进度卡
        var calStack = new StackPanel();
        var calTop = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var wkPill = LiquidGlassUI.CreatePillBadge(info.CurrentTeachingWeekText, ThemeManager.Shared.ColorBlue, fontSize: 12);
        DockPanel.SetDock(wkPill, Dock.Right);
        calTop.Children.Add(wkPill);

        var calTitles = new StackPanel();
        calTitles.Children.Add(new TextBlock
        {
            Text = info.SemesterName,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        calTitles.Children.Add(new TextBlock
        {
            Text = $"{info.CampusName} · {info.StartDateString} 至 {info.EndDateString}",
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 2, 0, 0)
        });
        calTop.Children.Add(calTitles);
        calStack.Children.Add(calTop);

        var bar = LiquidGlassUI.CreateProgressRow(
            $"已完成 {info.ProgressPercentage:F0}% · 剩余 {info.RemainingDays} 天",
            info.DaysUntilExamWeek > 0 ? $"距期末考试周 {info.DaysUntilExamWeek} 天" : "期末周阶段",
            info.ProgressPercentage / 100.0,
            ThemeManager.Shared.ColorBlue);
        calStack.Children.Add(bar);

        var calCard = LiquidGlassUI.CreateGlassCard(calStack, cornerRadius: 18, padding: new Thickness(18));
        calCard.Margin = new Thickness(0, 0, 0, 16);
        root.Children.Add(calCard);

        // 待考安排
        root.Children.Add(new TextBlock
        {
            Text = $"待考安排 ({upcoming.Count})",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 10)
        });

        if (upcoming.Count == 0)
        {
            var empty = LiquidGlassUI.CreateEmptyHintCard("\uE73E", "目前没有即将到来的正式排考。");
            empty.Margin = new Thickness(0, 0, 0, 16);
            root.Children.Add(empty);
        }
        else
        {
            foreach (var exam in upcoming)
            {
                var row = BuildExamRowCard(exam, finished: false);
                row.Margin = new Thickness(0, 0, 0, 9);
                root.Children.Add(row);
            }
        }

        // 结课考试周预测
        if (forecasts.Count > 0)
        {
            var fList = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var fc in forecasts)
            {
                var row = new DockPanel();
                var badge = LiquidGlassUI.CreatePillBadge(fc.PredictedDateDisplayText, ThemeManager.Shared.ColorOrange, fontSize: 11);
                DockPanel.SetDock(badge, Dock.Right);
                row.Children.Add(badge);

                var left = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
                left.Children.Add(new TextBlock
                {
                    Text = fc.CourseName,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextPrimary
                });
                left.Children.Add(new TextBlock
                {
                    Text = fc.BasisDisplayText,
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextMuted
                });
                row.Children.Add(left);
                var card = LiquidGlassUI.CreateContentCard(row, cornerRadius: 10, padding: new Thickness(14, 10, 14, 10));
                card.Margin = new Thickness(0, 0, 0, 7);
                fList.Children.Add(card);
            }

            var exp = new Expander
            {
                Header = new TextBlock
                {
                    Text = $"结课考试周预测 ({forecasts.Count})",
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Shared.TextSecondary
                },
                IsExpanded = _showExamForecasts,
                Content = fList
            };
            exp.Expanded += (_, _) => _showExamForecasts = true;
            exp.Collapsed += (_, _) => _showExamForecasts = false;
            var fcCard = LiquidGlassUI.CreateGlassCard(exp, cornerRadius: 16, padding: new Thickness(16));
            fcCard.Margin = new Thickness(0, 6, 0, 14);
            root.Children.Add(fcCard);
        }

        // 已结束考试
        if (finished.Count > 0)
        {
            var eList = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var exam in finished)
            {
                var row = BuildExamRowCard(exam, finished: true);
                row.Margin = new Thickness(0, 0, 0, 7);
                eList.Children.Add(row);
            }

            var exp = new Expander
            {
                Header = new TextBlock
                {
                    Text = $"已结束考试 ({finished.Count})",
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Shared.TextSecondary
                },
                IsExpanded = _showFinishedExams,
                Content = eList
            };
            exp.Expanded += (_, _) => _showFinishedExams = true;
            exp.Collapsed += (_, _) => _showFinishedExams = false;
            root.Children.Add(LiquidGlassUI.CreateGlassCard(exp, cornerRadius: 16, padding: new Thickness(16)));
        }

        return root;
    }

    private Border BuildExamRowCard(ExamItem exam, bool finished)
    {
        var row = new DockPanel();
        var badge = LiquidGlassUI.CreatePillBadge(
            finished ? "已结束" : exam.CountdownBadgeText(),
            finished ? Color.FromRgb(142, 142, 147) : ThemeManager.Shared.ColorPurple,
            fontSize: 11.5);
        DockPanel.SetDock(badge, Dock.Right);
        row.Children.Add(badge);

        var left = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        left.Children.Add(new TextBlock
        {
            Text = exam.CourseName,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = finished ? ThemeManager.Shared.TextSecondary : ThemeManager.Shared.TextPrimary
        });
        left.Children.Add(new TextBlock
        {
            Text = $"{exam.DateTimeString} · {exam.DisplayLocation}",
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 2, 0, 0)
        });
        row.Children.Add(left);
        return LiquidGlassUI.CreateContentCard(row, cornerRadius: 14, padding: new Thickness(16, 12, 16, 12));
    }

    // MARK: - Tab 2: 培养方案（双层进度条 + 分层可折叠树）

    private UIElement BuildProgramSection()
    {
        var prog = _store.AcademicSnapshot?.ProgramCompletion;
        if (prog == null)
        {
            return LiquidGlassUI.CreateEmptyHintCard("\uE8FD", "暂无培养方案数据，请点击右上角云同步按钮。");
        }

        var root = new StackPanel();

        double safeRequired = double.IsFinite(prog.RequiredCredits) ? prog.RequiredCredits : 0;
        double safePassed = double.IsFinite(prog.PassedCredits) ? prog.PassedCredits : 0;
        double safeTaking = double.IsFinite(prog.TakingCredits) ? prog.TakingCredits : 0;
        double passedRatio = safeRequired > 0 ? Math.Clamp(safePassed / safeRequired, 0, 1) : 0;
        double projectedRatio = safeRequired > 0 ? Math.Clamp((safePassed + safeTaking) / safeRequired, 0, 1) : 0;

        var summary = new StackPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var pct = new TextBlock
        {
            Text = $"{prog.ProjectedPercentageWithTaking:F1}%",
            FontSize = 21,
            FontWeight = FontWeights.Bold,
            Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorGreen),
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(pct, Dock.Right);
        top.Children.Add(pct);

        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock
        {
            Text = prog.ProgramName,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = $"毕业要求 {FormatCredit(prog.RequiredCredits)} 学分 · 已通过 {prog.PassedCourseCount} 门 · 在修 {prog.TakingCourseCount} 门",
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 3, 0, 0)
        });
        top.Children.Add(titleStack);
        summary.Children.Add(top);

        var dualBar = CreateDualProgressBar(passedRatio, projectedRatio, height: 10);
        dualBar.Margin = new Thickness(0, 0, 0, 12);
        summary.Children.Add(dualBar);

        var legend = new DockPanel();
        double deficit = prog.RemainingCreditsAfterTaking;
        var deficitBlock = new TextBlock
        {
            Text = deficit > 0 ? $"扣除在修还差 {FormatCredit(deficit)} 分" : "含在修已达到毕业学分",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = LiquidGlassUI.FrozenBrush(deficit > 0 ? ThemeManager.Shared.ColorOrange : ThemeManager.Shared.ColorGreen),
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(deficitBlock, Dock.Right);
        legend.Children.Add(deficitBlock);

        var items = new StackPanel { Orientation = Orientation.Horizontal };
        items.Children.Add(CreateLegendDot(ThemeManager.Shared.ColorBlue, $"已获 {FormatCredit(prog.PassedCredits)} 分"));
        items.Children.Add(CreateLegendDot(LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorGreen, 195), $"在修 +{FormatCredit(prog.TakingCredits)} 分"));
        if (prog.OuterPassedCredits > 0 || prog.OuterTakingCredits > 0)
        {
            items.Children.Add(CreateLegendDot(Color.FromRgb(142, 142, 147), $"计划外 {FormatCredit(prog.OuterPassedCredits + prog.OuterTakingCredits)} 分"));
        }
        legend.Children.Add(items);
        summary.Children.Add(legend);

        var summaryCard = LiquidGlassUI.CreateGlassCard(summary, cornerRadius: 20, padding: new Thickness(20));
        summaryCard.Margin = new Thickness(0, 0, 0, 14);
        root.Children.Add(summaryCard);

        foreach (var node in ProgramTreeNode.Build(prog.Modules))
        {
            var card = BuildProgramRootCard(node);
            card.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(card);
        }

        return root;
    }

    private Border BuildProgramRootCard(ProgramTreeNode node)
    {
        if (node.Children.Count == 0)
        {
            return LiquidGlassUI.CreateGlassCard(BuildProgramModuleHeader(node.Item, isTopLevel: true), cornerRadius: 16, padding: new Thickness(16));
        }

        var childrenPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var child in node.Children)
        {
            var row = BuildProgramChildRow(child);
            row.Margin = new Thickness(0, 0, 0, 8);
            childrenPanel.Children.Add(row);
        }

        var exp = new Expander
        {
            Header = BuildProgramModuleHeader(node.Item, isTopLevel: true),
            IsExpanded = _expandedProgramIds.Contains(node.Id),
            Content = childrenPanel,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        exp.Expanded += (_, _) => _expandedProgramIds.Add(node.Id);
        exp.Collapsed += (_, _) => _expandedProgramIds.Remove(node.Id);

        return LiquidGlassUI.CreateGlassCard(exp, cornerRadius: 16, padding: new Thickness(16));
    }

    private Border BuildProgramChildRow(ProgramTreeNode node)
    {
        var stack = new StackPanel();
        if (node.Children.Count == 0)
        {
            stack.Children.Add(BuildProgramModuleHeader(node.Item, isTopLevel: false));
            var chips = BuildCourseTagLines(node.Item.TakingCourseNames, node.Item.UnrepairedCourseNames);
            if (chips != null) stack.Children.Add(chips);
        }
        else
        {
            var grandPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var grand in node.Children)
            {
                var row = new DockPanel();
                var creditsText = FormatCredit(grand.Item.PassedCredits)
                    + (grand.Item.TakingCredits > 0 ? $" (+{FormatCredit(grand.Item.TakingCredits)})" : "");
                var val = new TextBlock
                {
                    Text = creditsText,
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = grand.Item.PassedCredits > 0 ? ThemeManager.Shared.TextPrimary : ThemeManager.Shared.TextMuted
                };
                DockPanel.SetDock(val, Dock.Right);
                row.Children.Add(val);
                row.Children.Add(new TextBlock
                {
                    Text = grand.Item.Name,
                    FontSize = 12,
                    Foreground = ThemeManager.Shared.TextSecondary
                });
                var gCard = LiquidGlassUI.CreateContentCard(row, cornerRadius: 8, padding: new Thickness(12, 6, 12, 6));
                gCard.Margin = new Thickness(0, 0, 0, 5);
                grandPanel.Children.Add(gCard);
            }

            var exp = new Expander
            {
                Header = BuildProgramModuleHeader(node.Item, isTopLevel: false),
                IsExpanded = _expandedProgramIds.Contains(node.Id),
                Content = grandPanel,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            exp.Expanded += (_, _) => _expandedProgramIds.Add(node.Id);
            exp.Collapsed += (_, _) => _expandedProgramIds.Remove(node.Id);
            stack.Children.Add(exp);
        }

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 12, padding: new Thickness(12, 10, 12, 10));
    }

    private DockPanel BuildProgramModuleHeader(ProgramModuleItem item, bool isTopLevel)
    {
        double safeRequired = double.IsFinite(item.RequiredCredits) ? item.RequiredCredits : 0;
        double safePassed = double.IsFinite(item.PassedCredits) ? item.PassedCredits : 0;
        double safeTaking = double.IsFinite(item.TakingCredits) ? item.TakingCredits : 0;
        double passedRatio = safeRequired > 0 ? Math.Clamp(safePassed / safeRequired, 0, 1) : 0;
        double projRatio = safeRequired > 0 ? Math.Clamp((safePassed + safeTaking) / safeRequired, 0, 1) : 0;
        var (statusText, statusColor) = ModuleStatusBadge(item);

        var row = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Stretch };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        if (item.RequiredCredits > 0)
        {
            right.Children.Add(new TextBlock
            {
                Text = $"{FormatCredit(item.PassedCredits)} / {FormatCredit(item.RequiredCredits)}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Shared.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (item.TakingCredits > 0)
            {
                right.Children.Add(new TextBlock
                {
                    Text = $"+{FormatCredit(item.TakingCredits)}",
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 0, 0)
                });
            }
        }

        var badge = LiquidGlassUI.CreatePillBadge(statusText, statusColor, fontSize: 11);
        badge.Margin = new Thickness(10, 0, 0, 0);
        right.Children.Add(badge);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);

        var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontSize = isTopLevel ? 14 : 13,
            FontWeight = isTopLevel ? FontWeights.SemiBold : FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        if (item.RequiredCredits > 0)
        {
            var bar = CreateDualProgressBar(passedRatio, projRatio, height: 5);
            bar.Width = isTopLevel ? 180 : 120;
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.Margin = new Thickness(0, 5, 0, 0);
            left.Children.Add(bar);
        }
        row.Children.Add(left);
        return row;
    }

    private StackPanel? BuildCourseTagLines(List<string> taking, List<string> pending)
    {
        if (taking.Count == 0 && pending.Count == 0) return null;
        var stack = new StackPanel { Margin = new Thickness(2, 7, 0, 0) };
        if (taking.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = $"在修：{string.Join("、", taking.Take(4))}{(taking.Count > 4 ? $" 等 {taking.Count} 门" : "")}",
                FontSize = 11,
                Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue),
                TextWrapping = TextWrapping.Wrap
            });
        }
        if (pending.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = $"待修：{string.Join("、", pending.Take(4))}{(pending.Count > 4 ? $" 等 {pending.Count} 门" : "")}",
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
        }
        return stack;
    }

    private (string Text, Color Color) ModuleStatusBadge(ProgramModuleItem item)
    {
        if (item.RequiredCredits <= 0) return ("任选模块", Color.FromRgb(142, 142, 147));
        if (item.DeficitAfterPassed <= 0) return ("已达标", ThemeManager.Shared.ColorGreen);
        if (item.DeficitAfterTaking <= 0) return ("含在修达标", ThemeManager.Shared.ColorBlue);
        return ($"差 {FormatCredit(item.DeficitAfterTaking)} 分", ThemeManager.Shared.ColorOrange);
    }

    // MARK: - Tab 3: 教材评教

    private UIElement BuildTextbooksAndSurveysSection()
    {
        var root = new StackPanel();
        _surveySectionPanel = new StackPanel();
        root.Children.Add(_surveySectionPanel);
        PopulateSurveySection();

        // 课程教材搜索（持久搜索栏防止按键失焦）
        var tbHeader = new DockPanel { Margin = new Thickness(0, 8, 0, 10) };
        var searchBar = LiquidGlassUI.CreateSearchBar("搜索课程或教材", _textbookQuery, q =>
        {
            _textbookQuery = q;
            PopulateTextbookList();
        });
        searchBar.Width = 230;
        DockPanel.SetDock(searchBar, Dock.Right);
        tbHeader.Children.Add(searchBar);

        _textbookCountLabel = new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center
        };
        tbHeader.Children.Add(_textbookCountLabel);
        root.Children.Add(tbHeader);

        _textbookListPanel = new StackPanel();
        root.Children.Add(_textbookListPanel);
        PopulateTextbookList();
        return root;
    }

    private void PopulateSurveySection()
    {
        if (_surveySectionPanel == null) return;
        _surveySectionPanel.Children.Clear();

        var pending = (_store.AcademicSnapshot?.Surveys ?? new List<LessonSurveyItem>())
            .Where(s => s.PendingTeachers.Count > 0).ToList();

        _surveySectionPanel.Children.Add(new TextBlock
        {
            Text = "评教状态",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 10)
        });

        if (pending.Count == 0)
        {
            var doneRow = new StackPanel { Orientation = Orientation.Horizontal };
            doneRow.Children.Add(LiquidGlassUI.CreateIcon("\uE73E", 15, LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorGreen)));
            doneRow.Children.Add(new TextBlock
            {
                Text = "本学期课程评教已全部完成",
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Shared.TextPrimary,
                Margin = new Thickness(8, 0, 0, 0)
            });
            var okCard = LiquidGlassUI.CreateGlassCard(doneRow, cornerRadius: 14, padding: new Thickness(16));
            okCard.Margin = new Thickness(0, 0, 0, 18);
            _surveySectionPanel.Children.Add(okCard);
        }
        else
        {
            foreach (var s in pending)
            {
                var row = new DockPanel();
                var endTime = new TextBlock
                {
                    Text = s.OpenEndTimeText,
                    FontSize = 11,
                    Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorOrange),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(endTime, Dock.Right);
                row.Children.Add(endTime);

                var left = new StackPanel();
                left.Children.Add(new TextBlock
                {
                    Text = s.CourseName,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Shared.TextPrimary
                });
                left.Children.Add(new TextBlock
                {
                    Text = $"待评教师：{string.Join("、", s.PendingTeachers)}",
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextSecondary
                });
                row.Children.Add(left);

                var card = LiquidGlassUI.CreateGlassCard(row, cornerRadius: 14, padding: new Thickness(14));
                card.Margin = new Thickness(0, 0, 0, 8);
                _surveySectionPanel.Children.Add(card);
            }
        }
    }

    private void PopulateTextbookList()
    {
        if (_textbookListPanel == null) return;
        _textbookListPanel.Children.Clear();

        var kw = _textbookQuery.Trim();
        var books = (_store.AcademicSnapshot?.Textbooks ?? new List<CourseTextbookItem>())
            .Where(b => string.IsNullOrEmpty(kw)
                || b.CourseName.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || b.DisplayTextbook.Contains(kw, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (_textbookCountLabel != null)
            _textbookCountLabel.Text = $"课程教材 ({books.Count})";

        if (books.Count == 0)
        {
            _textbookListPanel.Children.Add(LiquidGlassUI.CreateEmptyHintCard("\uE8F1", "暂无匹配的课程教材信息。"));
            return;
        }

        foreach (var book in books)
        {
            var stack = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var meta = new TextBlock
            {
                Text = $"{book.Credits:F1} 学分 · {book.ExamMode}",
                FontSize = 11.5,
                Foreground = ThemeManager.Shared.TextSecondary
            };
            DockPanel.SetDock(meta, Dock.Right);
            top.Children.Add(meta);
            top.Children.Add(new TextBlock
            {
                Text = book.CourseName,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Shared.TextPrimary
            });
            stack.Children.Add(top);

            stack.Children.Add(new TextBlock
            {
                Text = book.DisplayTextbook,
                FontSize = 12,
                Foreground = ThemeManager.Shared.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrWhiteSpace(book.ReferenceBookName))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"参考书：{book.ReferenceBookName}",
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextSecondary,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            var footer = string.Join(" · ", new[] { book.Department, book.ScheduleSummary }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (!string.IsNullOrEmpty(footer))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = footer,
                    FontSize = 11,
                    Foreground = ThemeManager.Shared.TextMuted,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }

            var card = LiquidGlassUI.CreateContentCard(stack, cornerRadius: 14, padding: new Thickness(14));
            card.Margin = new Thickness(0, 0, 0, 8);
            _textbookListPanel.Children.Add(card);
        }
    }

    // MARK: - 通用辅助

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

    private Border CreateDualProgressBar(double passedRatio, double projectedRatio, double height)
    {
        double safePassedRatio = double.IsFinite(passedRatio) ? Math.Clamp(passedRatio, 0, 1) : 0;
        double safeProjectedRatio = double.IsFinite(projectedRatio) ? Math.Clamp(projectedRatio, 0, 1) : 0;
        var track = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(height / 2.0),
            Background = ThemeManager.Shared.PillBackground,
            ClipToBounds = true
        };
        var host = new Grid();
        var projBar = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(height / 2.0),
            Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorGreen, 130)),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        var passBar = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(height / 2.0),
            Background = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        host.Children.Add(projBar);
        host.Children.Add(passBar);
        track.Child = host;

        track.SizeChanged += (_, _) =>
        {
            double w = track.ActualWidth;
            projBar.Width = safeProjectedRatio > 0 ? Math.Max(height, w * safeProjectedRatio) : 0;
            passBar.Width = safePassedRatio > 0 ? Math.Max(height, w * safePassedRatio) : 0;
        };
        return track;
    }

    private StackPanel CreateLegendDot(Color color, string label)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = LiquidGlassUI.FrozenBrush(color),
            Margin = new Thickness(0, 0, 6, 0)
        });
        row.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary
        });
        return row;
    }

    private static string FormatCredit(double val) =>
        Math.Abs(val % 1) < 0.001 ? $"{val:F0}" : $"{val:F1}";
}
