using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 主控制台总览仪表盘视图（1:1 复刻 macOS CampusDashboardViewController.swift）。
/// </summary>
public sealed class CampusDashboardView : System.Windows.Controls.UserControl
{
    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly StackPanel _contentStack = new()
    {
        MaxWidth = 1180,
        Margin = new Thickness(24, 20, 24, 24),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly Grid _bentoGrid = new();
    private int _currentBentoColumns = 4;
    private ContentControl? _casStatusHost;
    private TextBlock? _portalStatusText;
    private CampusPulsingStatusDot? _portalStatusDot;
    private bool _animateNextRender = true;
    private bool _hasRenderedOnce;

    public CampusDashboardView()
    {
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _contentStack
        };
        scroll.SizeChanged += (_, e) =>
        {
            int cols = e.NewSize.Width >= 980 ? 4 : (e.NewSize.Width >= 720 ? 3 : 2);
            if (cols != _currentBentoColumns)
            {
                _currentBentoColumns = cols;
                RebuildBentoLayout();
            }
        };

        Content = scroll;
        _store.SpeedChanged += () => AppEvents.InvokeOnUI(UpdatePortalSpeedTextOnly);
        _store.AuthStateChanged += () => AppEvents.InvokeOnUI(UpdateAuthPillsOnly);
        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(RefreshView);
        RefreshView();
    }

    public void OnActivated()
    {
        _store.SyncAllSnapshots(CampusStoreChangeArea.None);
        if (_store.CasLoginState.Kind == CampusAuthCheckKind.Unknown
            || !_store.LastAuthCheckTime.HasValue
            || (CourseCalendarHelper.BeijingNow - _store.LastAuthCheckTime.Value).TotalSeconds > 60)
        {
            _ = _store.CheckLoginValidityAsync(showToastOnFinish: false);
        }
        // 已渲染过时仅就地刷新状态胶囊，不再整页重建或打断动画
        if (_hasRenderedOnce)
        {
            UpdateAuthPillsOnly();
            return;
        }
        _animateNextRender = true;
        RefreshView();
    }

    public void RefreshView()
    {
        bool shouldAnimate = _animateNextRender;
        _animateNextRender = false;
        _hasRenderedOnce = true;
        _contentStack.Children.Clear();

        var hero = BuildHeroSection();
        hero.Margin = new Thickness(0, 0, 0, 18);
        if (shouldAnimate) CampusMotion.ApplyStaggeredAppear(hero, 0);
        _contentStack.Children.Add(hero);

        var overviewRow = BuildTodayOverviewRow();
        overviewRow.Margin = new Thickness(0, 0, 0, 18);
        if (shouldAnimate) CampusMotion.ApplyStaggeredAppear(overviewRow, 1);
        _contentStack.Children.Add(overviewRow);

        RebuildBentoLayout(shouldAnimate);
        _contentStack.Children.Add(_bentoGrid);
    }

    private string GreetingText()
    {
        int hour = CourseCalendarHelper.BeijingNow.Hour;
        return hour switch
        {
            >= 5 and < 12 => "早上好，HFUTer",
            >= 12 and < 14 => "中午好，HFUTer",
            >= 14 and < 18 => "下午好，HFUTer",
            >= 18 and < 23 => "晚上好，HFUTer",
            _ => "夜深了，HFUTer"
        };
    }

    private string DateAndWeekText()
    {
        var now = CourseCalendarHelper.BeijingNow;
        var weekday = CourseCalendarHelper.WeekdayName(CourseCalendarHelper.Weekday(now));
        var text = $"{now:yyyy年M月d日} 星期{weekday.Replace("周", "")}";
        if (_store.CourseSchedule?.CurrentWeek(now) is int wk)
        {
            text += $"  ·  第 {wk} 教学周";
        }
        return text;
    }

    private string TodayFlowText() =>
        _store.TodayFlowMB >= 1024.0
            ? $"{_store.TodayFlowMB / 1024.0:F2} GB"
            : $"{_store.TodayFlowMB:F0} MB";

    private List<CourseLesson> TodayLessons() => _store.CourseSchedule?.TodayLessons() ?? new();

    private List<ExamItem> UpcomingExams() =>
        _store.AcademicSnapshot?.Exams.Where(e => !e.IsFinished()).OrderBy(e => e.StartDate ?? DateTime.MaxValue).ToList() ?? new();

    // MARK: - Hero 卡片

    private Border BuildHeroSection()
    {
        var stack = new StackPanel();

        var topRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 18) };

        var pills = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top
        };
        _casStatusHost = new ContentControl
        {
            Content = BuildCasStatusPill(),
            Margin = new Thickness(0, 0, 8, 0)
        };
        pills.Children.Add(_casStatusHost);
        pills.Children.Add(BuildPortalStatusPill());
        DockPanel.SetDock(pills, Dock.Right);
        topRow.Children.Add(pills);

        var greetStack = new StackPanel();
        greetStack.Children.Add(new TextBlock
        {
            Text = GreetingText(),
            FontSize = 26,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        greetStack.Children.Add(new TextBlock
        {
            Text = DateAndWeekText(),
            FontSize = 13,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 4, 0, 0)
        });
        topRow.Children.Add(greetStack);
        stack.Children.Add(topRow);

        var actionRow = new WrapPanel { Orientation = Orientation.Horizontal };

        if (_store.IsPortalOnline)
        {
            var logoutBtn = LiquidGlassUI.CreateGlassButton(
                _store.IsLoggingOutPortal ? "登出中..." : "登出校园网",
                "\uE8CD",
                prominent: false,
                tint: ThemeManager.Shared.ColorRed);
            logoutBtn.IsEnabled = !_store.IsLoggingOutPortal;
            logoutBtn.Margin = new Thickness(0, 0, 10, 0);
            logoutBtn.Click += (_, _) => _store.LogoutPortal();
            actionRow.Children.Add(logoutBtn);
        }
        else
        {
            var loginBtn = LiquidGlassUI.CreateGlassButton(
                _store.IsLoggingInPortal ? "登录中..." : "一键登录校园网",
                "\uE701",
                prominent: true);
            loginBtn.IsEnabled = !_store.IsLoggingInPortal;
            loginBtn.Margin = new Thickness(0, 0, 10, 0);
            loginBtn.Click += (_, _) => _store.LoginPortal();
            actionRow.Children.Add(loginBtn);
        }

        var ssoBtn = LiquidGlassUI.CreateGlassButton("统一身份认证", "\uE8D7");
        ssoBtn.Margin = new Thickness(0, 0, 10, 0);
        ssoBtn.Click += (_, _) => _store.OpenUnifiedSSO();
        actionRow.Children.Add(ssoBtn);

        var refreshBtn = LiquidGlassUI.CreateGlassButton(
            _store.IsRefreshing ? "刷新中..." : "立即刷新",
            "\uE72C");
        refreshBtn.IsEnabled = !_store.IsRefreshing;
        refreshBtn.Margin = new Thickness(0, 0, 10, 0);
        refreshBtn.Click += (_, _) => _store.RefreshAll();
        actionRow.Children.Add(refreshBtn);

        var widgetBtn = LiquidGlassUI.CreateGlassButton(
            _store.WidgetVisible ? "隐藏小组件" : "桌面小组件",
            "\uE737");
        widgetBtn.Click += (_, _) => _store.ToggleDesktopWidget();
        actionRow.Children.Add(widgetBtn);

        stack.Children.Add(actionRow);
        return LiquidGlassUI.CreateGlassCard(stack, cornerRadius: 22, padding: new Thickness(22));
    }

    private Border BuildCasStatusPill()
    {
        var (dotColor, label) = _store.CasLoginState.Kind switch
        {
            CampusAuthCheckKind.Checking => (ThemeManager.Shared.ColorBlue, "验证中…"),
            CampusAuthCheckKind.Valid => (ThemeManager.Shared.ColorGreen, "统一认证有效"),
            CampusAuthCheckKind.Expired => (ThemeManager.Shared.ColorOrange, "统一认证已失效"),
            CampusAuthCheckKind.NotLoggedIn => (Color.FromRgb(142, 142, 147), "统一认证未登录"),
            CampusAuthCheckKind.Unreachable => (ThemeManager.Shared.ColorRed, "认证不可达"),
            _ => (Color.FromRgb(142, 142, 147), "认证待检测")
        };

        var checkTime = _store.LastAuthCheckTime.HasValue
            ? $"检测于 {_store.LastAuthCheckTime.Value:HH:mm:ss}"
            : "尚未检测";
        var tooltip =
            $"统一身份认证：{_store.CasLoginState.DetailText}\n" +
            $"校园网网关：{_store.PortalLoginState.DetailText}\n" +
            $"自服务会话：{_store.SelfServiceLoginState.DetailText}\n" +
            $"{checkTime}（点击重新检测或登录）";

        var pill = LiquidGlassUI.CreatePillBadge(label, dotColor, showDot: true, fontSize: 11.5);
        pill.Padding = new Thickness(12, 6, 12, 6);
        pill.Cursor = Cursors.Hand;
        pill.ToolTip = tooltip;
        pill.MouseLeftButtonUp += (_, _) =>
        {
            if (_store.CasLoginState.NeedsLoginAction)
                _store.OpenUnifiedSSO();
            else
                _ = _store.CheckLoginValidityAsync(showToastOnFinish: true);
        };
        return pill;
    }

    private Border BuildPortalStatusPill()
    {
        var online = _store.IsPortalOnline;
        var dotColor = online ? ThemeManager.Shared.ColorGreen : ThemeManager.Shared.ColorOrange;
        var text = _store.IsSpeedMonitorSleeping
            ? (online ? "已在线" : "未认证")
            : $"{(online ? "已在线" : "未认证")} · {_store.SpeedCompact}";

        var pill = LiquidGlassUI.ApplyCapsuleRadius(new Border
        {
            Padding = new Thickness(12, 6, 12, 6),
            Background = ThemeManager.Shared.PillBackground,
            BorderBrush = ThemeManager.Shared.GlassCardBorder,
            BorderThickness = new Thickness(1),
            ToolTip = _store.IsSpeedMonitorSleeping ? "网速采样已休眠（省电模式）" : "校园网连接与实时网速"
        }, initialRadius: 12);

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _portalStatusDot = new CampusPulsingStatusDot(
            dotColor,
            isPulsing: online && !_store.IsSpeedMonitorSleeping,
            size: 8.0)
        {
            Margin = new Thickness(0, 0, 7, 0)
        };
        row.Children.Add(_portalStatusDot);
        _portalStatusText = new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(_portalStatusText);
        pill.Child = row;
        return pill;
    }

    private void UpdateAuthPillsOnly()
    {
        if (_casStatusHost != null)
            _casStatusHost.Content = BuildCasStatusPill();
        UpdatePortalSpeedTextOnly();
    }

    private void UpdatePortalSpeedTextOnly()
    {
        if (_portalStatusText == null || _portalStatusDot == null) return;
        var online = _store.IsPortalOnline;
        var dotColor = online ? ThemeManager.Shared.ColorGreen : ThemeManager.Shared.ColorOrange;
        _portalStatusDot.Update(dotColor, isPulsing: online && !_store.IsSpeedMonitorSleeping);
        _portalStatusText.Text = _store.IsSpeedMonitorSleeping
            ? (online ? "已在线" : "未认证")
            : $"{(online ? "已在线" : "未认证")} · {_store.SpeedCompact}";
    }

    // MARK: - 置顶双栏速览（近期排考提醒 + 今日课表安排）

    private Grid BuildTodayOverviewRow()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var examCard = BuildUpcomingExamsCard();
        var courseCard = BuildTodayCoursesCard();
        Grid.SetColumn(examCard, 0);
        Grid.SetColumn(courseCard, 2);
        grid.Children.Add(examCard);
        grid.Children.Add(courseCard);
        return grid;
    }

    private Border BuildUpcomingExamsCard()
    {
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var link = LiquidGlassUI.CreateLinkButton("排考与校历");
        link.Click += (_, _) => _store.OpenAcademic(1);
        DockPanel.SetDock(link, Dock.Right);
        header.Children.Add(link);

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(LiquidGlassUI.CreateIcon("\uE823", 13.5, ThemeManager.Shared.TextPrimary));
        titleRow.Children.Add(new TextBlock
        {
            Text = "近期排考提醒",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            Margin = new Thickness(7, 0, 0, 0)
        });
        header.Children.Add(titleRow);
        stack.Children.Add(header);

        var exams = UpcomingExams();
        if (exams.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "暂无待考科目，同步教务后将自动显示考试倒计时。",
                FontSize = 12.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                Margin = new Thickness(0, 10, 0, 10)
            });
        }
        else
        {
            foreach (var exam in exams.Take(5))
            {
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var badge = LiquidGlassUI.CreatePillBadge(exam.CountdownBadgeText(), ThemeManager.Shared.ColorPurple, fontSize: 10.5);
                DockPanel.SetDock(badge, Dock.Right);
                row.Children.Add(badge);

                var info = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
                info.Children.Add(new TextBlock
                {
                    Text = exam.CourseName,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                info.Children.Add(new TextBlock
                {
                    Text = $"{exam.DateTimeString} · {exam.DisplayLocation}",
                    FontSize = 11,
                    Foreground = ThemeManager.Shared.TextMuted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 1, 0, 0)
                });
                row.Children.Add(info);
                stack.Children.Add(row);
            }
        }

        return LiquidGlassUI.CreateGlassCard(stack, cornerRadius: 20, padding: new Thickness(18));
    }

    private Border BuildTodayCoursesCard()
    {
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var link = LiquidGlassUI.CreateLinkButton("查看全部");
        link.Click += (_, _) => _store.OpenCourseSchedule();
        DockPanel.SetDock(link, Dock.Right);
        header.Children.Add(link);

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(LiquidGlassUI.CreateIcon("\uE787", 13.5, ThemeManager.Shared.TextPrimary));
        titleRow.Children.Add(new TextBlock
        {
            Text = "今日课表安排",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            Margin = new Thickness(7, 0, 0, 0)
        });
        header.Children.Add(titleRow);
        stack.Children.Add(header);

        var lessons = TodayLessons();
        if (lessons.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "今天没有课程安排，适合自习或休息。",
                FontSize = 12.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                Margin = new Thickness(0, 10, 0, 10)
            });
        }
        else
        {
            foreach (var lesson in lessons.Take(5))
            {
                bool ongoing = lesson.IsOngoing();
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var timeTb = new TextBlock
                {
                    Text = lesson.FormattedStartTime,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ongoing ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue) : ThemeManager.Shared.TextSecondary,
                    Width = 46,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(timeTb, Dock.Left);
                row.Children.Add(timeTb);

                if (ongoing)
                {
                    var liveRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    liveRow.Children.Add(new CampusPulsingStatusDot(ThemeManager.Shared.ColorBlue, isPulsing: true, size: 5.5)
                    {
                        Margin = new Thickness(0, 0, 5, 0)
                    });
                    liveRow.Children.Add(new TextBlock
                    {
                        Text = "进行中",
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    var badge = LiquidGlassUI.ApplyCapsuleRadius(new Border
                    {
                        Padding = new Thickness(7, 2, 7, 2),
                        Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorBlue, 36)),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = liveRow
                    }, initialRadius: 9);
                    DockPanel.SetDock(badge, Dock.Right);
                    row.Children.Add(badge);
                }

                var info = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
                info.Children.Add(new TextBlock
                {
                    Text = lesson.CourseName,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                info.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(lesson.Classroom) ? "教室待定" : lesson.Classroom,
                    FontSize = 11,
                    Foreground = ThemeManager.Shared.TextMuted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 1, 0, 0)
                });
                row.Children.Add(info);
                stack.Children.Add(row);
            }
        }

        return LiquidGlassUI.CreateGlassCard(stack, cornerRadius: 20, padding: new Thickness(18));
    }

    // MARK: - 8 张 Bento 液态玻璃卡片

    private void RebuildBentoLayout(bool animate = false)
    {
        _bentoGrid.Children.Clear();
        _bentoGrid.ColumnDefinitions.Clear();
        _bentoGrid.RowDefinitions.Clear();

        var tiles = BuildBentoTiles();
        int cols = Math.Max(2, _currentBentoColumns);
        int rows = (int)Math.Ceiling(tiles.Count / (double)cols);

        for (int c = 0; c < cols; c++)
            _bentoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < rows; r++)
            _bentoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < tiles.Count; i++)
        {
            int r = i / cols;
            int c = i % cols;
            var card = tiles[i];
            card.Margin = new Thickness(c == 0 ? 0 : 7, r == 0 ? 0 : 7, c == cols - 1 ? 0 : 7, r == rows - 1 ? 0 : 7);
            if (animate)
                CampusMotion.ApplyStaggeredAppear(card, Math.Min(7, i + 2), yOffset: 10);
            Grid.SetRow(card, r);
            Grid.SetColumn(card, c);
            _bentoGrid.Children.Add(card);
        }
    }

    private List<Border> BuildBentoTiles()
    {
        var list = new List<Border>();

        // 1. 考试与成绩
        {
            var snap = _store.AcademicSnapshot;
            var upcoming = UpcomingExams();
            string val = "--", detail = "点击同步成绩、排考与培养方案";
            int mode = 0;
            if (snap != null)
            {
                if (upcoming.Count > 0)
                {
                    var nearest = upcoming[0];
                    val = nearest.CountdownBadgeText();
                    detail = $"{nearest.CourseName} · {nearest.DateString}";
                    mode = 1;
                }
                else if (snap.OverallWeightedGPA.HasValue)
                {
                    val = $"GPA {snap.OverallWeightedGPA.Value:F2}";
                    detail = $"已修 {snap.TotalEarnedCredits:F1} 学分 · {snap.AllGrades.Count} 门成绩";
                    mode = 0;
                }
                else
                {
                    val = "暂无排考";
                    detail = "点击查看成绩单与培养方案";
                }
            }
            list.Add(CreateBentoCard("考试与成绩", "\uE7BE", ThemeManager.Shared.ColorPurple, val, detail, null, () => _store.OpenAcademic(mode)));
        }

        // 2. 今日课程
        {
            var schedule = _store.CourseSchedule;
            var today = TodayLessons();
            string val = "未同步", detail = "统一认证登录后自动同步课表";
            if (schedule != null)
            {
                if (schedule.CurrentLesson() is CourseLesson cur)
                {
                    val = cur.CourseName;
                    detail = $"正在上课 · {cur.FormattedTime} · {cur.Classroom ?? "待定"}";
                }
                else if (schedule.NextLesson() is CourseLesson next)
                {
                    val = next.CourseName;
                    detail = $"下节 {next.FormattedStartTime} · {next.Classroom ?? "待定"}";
                }
                else if (today.Count > 0)
                {
                    val = "今日已完课";
                    detail = $"共 {today.Count} 节课 · 点击查看全周课表";
                }
                else
                {
                    val = "今日无课";
                    detail = "点击查看全周课程表";
                }
            }
            list.Add(CreateBentoCard("今日课程", "\uE787", ThemeManager.Shared.ColorIndigo, val, detail, null, () => _store.OpenCourseSchedule()));
        }

        // 3. 校园网流量
        list.Add(CreateBentoCard(
            "校园网流量",
            "\uE701",
            ThemeManager.Shared.ColorBlue,
            TodayFlowText(),
            $"本月 {_store.NetworkData.FormattedUsed} · 余额 {_store.NetworkData.Balance}",
            null,
            () => _store.OpenHistoryStats(0)));

        // 4. 宿舍电费
        {
            var elec = _store.ElectricityData;
            string val, detail;
            bool isLow = false;
            if (elec != null)
            {
                val = elec.DisplayBalance;
                detail = $"{elec.FormattedRoom} · {elec.DisplayPower}";
                isLow = elec.IsLowBalance;
            }
            else if (SettingsManager.Shared.IsDormConfigured)
            {
                val = "获取中…";
                detail = $"{SettingsManager.Shared.DormCampus} {SettingsManager.Shared.DormBuilding}-{SettingsManager.Shared.DormRoom}";
            }
            else
            {
                val = "未配置";
                detail = "点击前往绑定宿舍电费";
            }
            list.Add(CreateBentoCard(
                "宿舍电费",
                "\uE945",
                isLow ? ThemeManager.Shared.ColorRed : ThemeManager.Shared.ColorOrange,
                val,
                detail,
                isLow ? ThemeManager.Shared.ColorRed : null,
                () =>
                {
                    if (SettingsManager.Shared.IsDormConfigured) _store.OpenHistoryStats(1);
                    else _store.OpenSettings();
                }));
        }

        // 5. 校园一卡通
        {
            var card = _store.CampusCardData;
            string val = "--", detail = "点击查看消费账单与分析";
            bool isLow = false;
            if (card != null)
            {
                val = card.DisplayBalance;
                isLow = card.IsLowBalance;
                var latest = card.Transactions.FirstOrDefault();
                if (latest != null)
                {
                    string sign = latest.IsExpense ? "-" : "+";
                    detail = $"最近：{latest.CleanMerchantName} {sign}{latest.AmountRMB:F2}";
                }
                else
                {
                    detail = $"卡状态：{card.CardStatusText}";
                }
            }
            list.Add(CreateBentoCard(
                "校园一卡通",
                "\uE8C7",
                ThemeManager.Shared.ColorTeal,
                val,
                detail,
                isLow ? ThemeManager.Shared.ColorRed : null,
                () => _store.OpenHistoryStats(2)));
        }

        // 6. 自习教室
        {
            string val = _store.CachedRoomsCount > 0 ? $"{_store.EmptyRoomsFreeNow} 间空闲" : "查询教室";
            string detail = _store.CachedRoomsCount > 0
                ? $"{_store.PreferredCampus.Title()} · 共缓存 {_store.CachedRoomsCount} 间教室"
                : $"{_store.PreferredCampus.Title()} · 点击刷新今日空教室";
            list.Add(CreateBentoCard("自习教室", "\uE80F", ThemeManager.Shared.ColorGreen, val, detail, null, () => _store.OpenEmptyClassroom()));
        }

        // 7. 图书馆借阅
        {
            int count = _store.CurrentLoans.Count;
            string val = count > 0 ? $"{count} 本在借" : "无在借图书";
            string detail = "支持在借查询与校内 OPAC 检索";
            if (_store.NearestDueBook is CampusBorrowedBook nearest && nearest.DaysRemaining is int days)
            {
                string hint = days < 0 ? $"已逾期 {-days} 天" : $"剩 {days} 天应还";
                detail = $"{hint} · {nearest.Title}";
            }
            list.Add(CreateBentoCard("图书馆借阅", "\uE8F1", ThemeManager.Shared.ColorBrown, val, detail, null, () => _store.OpenLibrary()));
        }

        // 8. 综合画像
        list.Add(CreateBentoCard(
            "综合画像",
            "\uE77B",
            ThemeManager.Shared.ColorCyan,
            "EHALL 画像",
            "餐饮消费 · 学业成就 · 综合素养",
            null,
            () => _store.OpenStudentPortrait()));

        return list;
    }

    private Border CreateBentoCard(
        string title,
        string iconGlyph,
        Color accent,
        string value,
        string detail,
        Color? valueColor,
        Action onClick)
    {
        var stack = new StackPanel();

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var chevron = LiquidGlassUI.CreateIcon("\uE76C", 11, ThemeManager.Shared.TextMuted);
        DockPanel.SetDock(chevron, Dock.Right);
        top.Children.Add(chevron);

        var iconWrap = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(10),
            Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(accent, ThemeManager.Shared.IsDarkTheme ? (byte)48 : (byte)34)),
            Margin = new Thickness(0, 0, 10, 0),
            Child = LiquidGlassUI.CreateIcon(iconGlyph, 14, LiquidGlassUI.FrozenBrush(accent))
        };
        DockPanel.SetDock(iconWrap, Dock.Left);
        top.Children.Add(iconWrap);

        top.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        stack.Children.Add(top);

        stack.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = valueColor.HasValue ? LiquidGlassUI.FrozenBrush(valueColor.Value) : ThemeManager.Shared.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        stack.Children.Add(new TextBlock
        {
            Text = detail,
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 4, 0, 0)
        });

        var card = LiquidGlassUI.CreateGlassCard(stack, cornerRadius: 20, padding: new Thickness(16), interactive: true);
        card.MinHeight = 126;
        CampusMotion.ApplyHoverLift(card, scale: 1.012, yOffset: -2.0, accent: accent);
        card.MouseLeftButtonUp += (_, _) => onClick();
        return card;
    }
}
