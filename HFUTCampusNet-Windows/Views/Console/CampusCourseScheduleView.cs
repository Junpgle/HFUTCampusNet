using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HFUTCampusNet;

/// <summary>
/// 连续时间轴周课表视图（1:1 复刻 macOS CampusCourseScheduleView.swift）。
/// 固定周一～周日表头 + 08:00–22:00 连续时间轴 + 当前时间红线 + 课程详情浮层。
/// </summary>
public sealed class CampusCourseScheduleView : System.Windows.Controls.UserControl
{
    private const double HourStart = 8.0;
    private const double HourEnd = 22.0;
    private const double HourHeight = 56.0;
    private const double TimeRailWidth = 52.0;
    private static readonly string[] Weekdays = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };

    private static readonly Color[] CardPalette =
    {
        Color.FromRgb(10, 132, 255),
        Color.FromRgb(48, 176, 199),
        Color.FromRgb(88, 86, 214),
        Color.FromRgb(175, 82, 222),
        Color.FromRgb(255, 149, 0),
        Color.FromRgb(255, 45, 85),
        Color.FromRgb(52, 199, 89),
        Color.FromRgb(50, 173, 230)
    };

    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly Border _weekdayHeader = new();
    private readonly ContentControl _bodyHost = new();
    private readonly Border _footerBar = new();
    private readonly Canvas _timelineCanvas = new();
    private readonly DispatcherTimer _clockTimer;
    private int _lastRenderedWeek = -1;

    public CampusCourseScheduleView()
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(_weekdayHeader, 0);
        grid.Children.Add(_weekdayHeader);

        Grid.SetRow(_bodyHost, 1);
        grid.Children.Add(_bodyHost);

        Grid.SetRow(_footerBar, 2);
        grid.Children.Add(_footerBar);

        Content = grid;

        _timelineCanvas.Height = (HourEnd - HourStart) * HourHeight + 16;
        _timelineCanvas.SizeChanged += (_, _) => RenderTimelineGrid();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _clockTimer.Tick += (_, _) =>
        {
            if (IsVisible && _store.CourseSchedule != null)
            {
                RenderTimelineGrid();
            }
        };
        _clockTimer.Start();

        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(RefreshView);
        Unloaded += (_, _) => _clockTimer.Stop();
        Loaded += (_, _) =>
        {
            if (!_clockTimer.IsEnabled) _clockTimer.Start();
            RefreshView();
        };

        RefreshView();
    }

    public void RefreshView()
    {
        RenderWeekdayHeader();
        RenderFooter();

        var schedule = _store.CourseSchedule;
        if (schedule == null)
        {
            var empty = LiquidGlassUI.CreateEmptyHintCard(
                "\uE787",
                "尚未同步课程表",
                "立即同步课表",
                () => _store.SyncCourseSchedule());
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            _bodyHost.Content = empty;
            return;
        }

        if (_bodyHost.Content is not ScrollViewer)
        {
            _bodyHost.Content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(8, 8, 8, 10),
                Content = _timelineCanvas
            };
        }

        bool weekChanged = _lastRenderedWeek != -1 && _lastRenderedWeek != _store.CourseWeek;
        _lastRenderedWeek = _store.CourseWeek;
        RenderTimelineGrid();
        if (weekChanged)
        {
            CampusMotion.ApplyScaleFadeTransition(_timelineCanvas, fromScale: 0.99);
        }
    }

    private void RenderWeekdayHeader()
    {
        var schedule = _store.CourseSchedule;
        var dates = schedule?.DatesForWeek(_store.CourseWeek) ?? new Dictionary<int, DateTime>();
        var today = CourseCalendarHelper.BeijingToday;

        var headerGrid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TimeRailWidth) });
        for (int i = 0; i < 7; i++)
        {
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (int day = 1; day <= 7; day++)
        {
            bool isToday = dates.TryGetValue(day, out var d) && d.Date == today;
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 7, 0, 7)
            };

            var dayPill = LiquidGlassUI.ApplyCapsuleRadius(new Border
            {
                Padding = new Thickness(9, 2, 9, 2),
                Background = isToday ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue) : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = Weekdays[day - 1],
                    FontSize = 12,
                    FontWeight = isToday ? FontWeights.Bold : FontWeights.SemiBold,
                    Foreground = isToday ? Brushes.White : ThemeManager.Shared.TextPrimary
                }
            }, initialRadius: 10);
            stack.Children.Add(dayPill);

            if (dates.TryGetValue(day, out var colDate))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"{colDate.Month}/{colDate.Day}",
                    FontSize = 10.5,
                    Foreground = isToday ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue) : ThemeManager.Shared.TextSecondary,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            Grid.SetColumn(stack, day);
            headerGrid.Children.Add(stack);
        }

        _weekdayHeader.Background = LiquidGlassUI.FrozenBrush(
            ThemeManager.Shared.IsDarkTheme
                ? Color.FromArgb(40, 255, 255, 255)
                : Color.FromArgb(14, 0, 0, 0));
        _weekdayHeader.BorderBrush = ThemeManager.Shared.ContentCardBorder;
        _weekdayHeader.BorderThickness = new Thickness(0, 0, 0, 1);
        _weekdayHeader.Child = headerGrid;
    }

    private void RenderTimelineGrid()
    {
        _timelineCanvas.Children.Clear();
        var schedule = _store.CourseSchedule;
        if (schedule == null) return;

        double totalW = Math.Max(520, _timelineCanvas.ActualWidth);
        double gridW = Math.Max(420, totalW - TimeRailWidth);
        double dayW = gridW / 7.0;
        double totalH = (HourEnd - HourStart) * HourHeight;

        var dates = schedule.DatesForWeek(_store.CourseWeek);
        var today = CourseCalendarHelper.BeijingToday;
        var lineBrush = ThemeManager.Shared.IsDarkTheme
            ? LiquidGlassUI.FrozenBrush(Color.FromArgb(24, 255, 255, 255))
            : LiquidGlassUI.FrozenBrush(Color.FromArgb(20, 0, 0, 0));

        // 今日列浅色高亮
        for (int day = 1; day <= 7; day++)
        {
            if (dates.TryGetValue(day, out var d) && d.Date == today)
            {
                var highlight = new System.Windows.Shapes.Rectangle
                {
                    Width = dayW,
                    Height = totalH,
                    Fill = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorBlue, ThemeManager.Shared.IsDarkTheme ? (byte)22 : (byte)15))
                };
                Canvas.SetLeft(highlight, TimeRailWidth + (day - 1) * dayW);
                Canvas.SetTop(highlight, 0);
                _timelineCanvas.Children.Add(highlight);
            }
        }

        // 竖向分隔线
        for (int i = 0; i <= 7; i++)
        {
            var vLine = new System.Windows.Shapes.Rectangle { Width = 0.75, Height = totalH, Fill = lineBrush };
            Canvas.SetLeft(vLine, TimeRailWidth + i * dayW);
            Canvas.SetTop(vLine, 0);
            _timelineCanvas.Children.Add(vLine);
        }

        // 横向小时线与时间标尺
        for (int h = (int)HourStart; h <= (int)HourEnd; h++)
        {
            double y = (h - HourStart) * HourHeight;
            var label = new TextBlock
            {
                Text = $"{h:D2}:00",
                FontSize = 10.5,
                Foreground = ThemeManager.Shared.TextMuted,
                Width = TimeRailWidth - 8,
                TextAlignment = TextAlignment.Right
            };
            Canvas.SetLeft(label, 0);
            Canvas.SetTop(label, Math.Max(0, y - 7));
            _timelineCanvas.Children.Add(label);

            var hLine = new System.Windows.Shapes.Rectangle { Width = gridW, Height = 0.75, Fill = lineBrush };
            Canvas.SetLeft(hLine, TimeRailWidth);
            Canvas.SetTop(hLine, y);
            _timelineCanvas.Children.Add(hLine);
        }

        // 课程卡片
        var lessons = schedule.LessonsForWeek(_store.CourseWeek);
        foreach (var lesson in lessons)
        {
            int dayIdx = Math.Clamp(lesson.Weekday - 1, 0, 6);
            double startH = Math.Max(HourStart, lesson.StartMinutes / 60.0);
            double endH = Math.Min(HourEnd, lesson.EndMinutes / 60.0);
            if (endH <= startH) continue;

            double x = TimeRailWidth + dayIdx * dayW + 3;
            double y = (startH - HourStart) * HourHeight + 1.5;
            double w = Math.Max(28, dayW - 6);
            double h = Math.Max(30, (endH - startH) * HourHeight - 3);
            var color = CourseColor(lesson.CourseName);

            var card = BuildLessonCard(lesson, color, w, h, dayIdx);
            Canvas.SetLeft(card, x);
            Canvas.SetTop(card, y);
            _timelineCanvas.Children.Add(card);
        }

        // 当前时间红线
        var now = CourseCalendarHelper.BeijingNow;
        if (schedule.CurrentWeek(now) == _store.CourseWeek)
        {
            double nowH = now.Hour + now.Minute / 60.0;
            if (nowH >= HourStart && nowH <= HourEnd)
            {
                double y = (nowH - HourStart) * HourHeight;
                var red = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorRed);

                var dot = new Ellipse { Width = 7, Height = 7, Fill = red };
                Canvas.SetLeft(dot, TimeRailWidth - 3.5);
                Canvas.SetTop(dot, y - 3.5);
                _timelineCanvas.Children.Add(dot);

                var line = new System.Windows.Shapes.Rectangle { Width = gridW, Height = 1.5, Fill = red };
                Canvas.SetLeft(line, TimeRailWidth);
                Canvas.SetTop(line, y - 0.75);
                _timelineCanvas.Children.Add(line);
            }
        }
    }

    private Border BuildLessonCard(CourseLesson lesson, Color color, double w, double h, int dayIdx)
    {
        var grad = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        grad.GradientStops.Add(new GradientStop(LiquidGlassUI.WithAlpha(color, 236), 0));
        grad.GradientStops.Add(new GradientStop(LiquidGlassUI.WithAlpha(color, 186), 1));
        grad.Freeze();

        var grid = new Grid();
        var topStack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        topStack.Children.Add(new TextBlock
        {
            Text = lesson.FormattedTime,
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = LiquidGlassUI.FrozenBrush(Color.FromArgb(228, 255, 255, 255)),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        topStack.Children.Add(new TextBlock
        {
            Text = lesson.CourseName,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 34,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1.5, 0, 0)
        });
        grid.Children.Add(topStack);

        var bottomStack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        if (!string.IsNullOrWhiteSpace(lesson.Classroom))
        {
            bottomStack.Children.Add(new TextBlock
            {
                Text = lesson.Classroom,
                FontSize = 10,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassUI.FrozenBrush(Color.FromArgb(238, 255, 255, 255)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        if (!string.IsNullOrWhiteSpace(lesson.Teacher) && h >= 68)
        {
            bottomStack.Children.Add(new TextBlock
            {
                Text = lesson.Teacher,
                FontSize = 9.5,
                Foreground = LiquidGlassUI.FrozenBrush(Color.FromArgb(205, 255, 255, 255)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        grid.Children.Add(bottomStack);

        var card = new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(6.5, 5.5, 6.5, 5.5),
            Background = grad,
            BorderBrush = LiquidGlassUI.FrozenBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderThickness = new Thickness(0.8),
            Cursor = Cursors.Hand,
            Child = grid
        };

        card.MouseLeftButtonUp += (_, _) =>
        {
            var popup = new Popup
            {
                PlacementTarget = card,
                Placement = dayIdx >= 5 ? PlacementMode.Left : PlacementMode.Right,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = BuildLessonDetailCard(lesson, color)
            };
            popup.IsOpen = true;
        };

        return card;
    }

    private Border BuildLessonDetailCard(CourseLesson lesson, Color color)
    {
        var stack = new StackPanel { Width = 250 };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        titleRow.Children.Add(new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = LiquidGlassUI.FrozenBrush(color),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        titleRow.Children.Add(new TextBlock
        {
            Text = lesson.CourseName,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeManager.Shared.TextPrimary,
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(titleRow);

        stack.Children.Add(new Border
        {
            Height = 1,
            Background = ThemeManager.Shared.ContentCardBorder,
            Margin = new Thickness(0, 0, 0, 8)
        });
        stack.Children.Add(DetailRow("时间", $"{lesson.DateString}  {lesson.FormattedTime}"));
        stack.Children.Add(DetailRow("教室", string.IsNullOrWhiteSpace(lesson.Classroom) ? "未指定" : lesson.Classroom));
        stack.Children.Add(DetailRow("教师", string.IsNullOrWhiteSpace(lesson.Teacher) ? "未指定" : lesson.Teacher));
        stack.Children.Add(DetailRow("周次", $"第 {lesson.WeekIndex ?? _store.CourseWeek} 周"));

        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14),
            Background = ThemeManager.Shared.IsDarkTheme
                ? LiquidGlassUI.FrozenBrush(Color.FromRgb(42, 46, 58))
                : Brushes.White,
            BorderBrush = ThemeManager.Shared.GlassCardBorder,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(6),
            Effect = new DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 4,
                Opacity = 0.25,
                Color = Colors.Black
            },
            Child = stack
        };
    }

    private DockPanel DetailRow(string label, string value)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2.5, 0, 2.5) };
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            Width = 42
        };
        DockPanel.SetDock(lbl, Dock.Left);
        row.Children.Add(lbl);
        row.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextPrimary,
            TextWrapping = TextWrapping.Wrap
        });
        return row;
    }

    private void RenderFooter()
    {
        var schedule = _store.CourseSchedule;
        string syncStr = schedule?.LastSyncTime is DateTime dt
            ? $"更新于 {dt:yyyy-MM-dd HH:mm}"
            : "尚未同步";
        int weekCount = schedule?.LessonsForWeek(_store.CourseWeek).Count ?? 0;
        int totalCount = schedule?.Lessons.Count ?? 0;

        _footerBar.Background = LiquidGlassUI.FrozenBrush(
            ThemeManager.Shared.IsDarkTheme
                ? Color.FromArgb(30, 255, 255, 255)
                : Color.FromArgb(12, 0, 0, 0));
        _footerBar.BorderBrush = ThemeManager.Shared.ContentCardBorder;
        _footerBar.BorderThickness = new Thickness(0, 1, 0, 0);
        _footerBar.Padding = new Thickness(20, 8, 20, 8);
        _footerBar.Child = new TextBlock
        {
            Text = $"{schedule?.SemesterName ?? "当前学期"} · {syncStr} · 第 {_store.CourseWeek} 周共 {weekCount} 节 / 本学期 {totalCount} 节",
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary
        };
    }

    private static Color CourseColor(string name)
    {
        int hash = 0;
        foreach (char c in name)
        {
            hash = unchecked((hash * 31 + c) & 0x7fffffff);
        }
        return CardPalette[hash % CardPalette.Length];
    }
}
