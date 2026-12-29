using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace HFUTCampusNet;

/// <summary>
/// 统一主控制台窗口（1:1 复刻 macOS 3.0.0 CampusMainWindowController.swift）。
/// 左侧 Liquid Glass 侧边栏 + 右侧动态工具栏与 8 大业务视图懒加载宿主 + 底部浮动 Toast。
/// </summary>
public sealed class CampusMainWindow : Window
{
    private static CampusMainWindow? _shared;
    public static CampusMainWindow Shared => _shared ??= new CampusMainWindow();

    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly Dictionary<CampusMainSection, System.Windows.Controls.UserControl> _viewCache = new();
    private bool _allowRealClose;

    private readonly Grid _mainAreaGrid = new();
    private readonly Border _sidebarBorder = new();
    private readonly StackPanel _sidebarStack = new();
    private readonly Border _toolbarBorder = new();
    private readonly Grid _toolbarGrid = new();
    private readonly ContentControl _moduleHost = new();
    private readonly Border _toastContainer = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(0, 0, 0, 20),
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    };

    private CampusMainSection _lastRenderedSection = (CampusMainSection)(-1);
    private int _toastAnimGen;

    private CampusMainWindow()
    {
        Title = "HFUT 校园网助手 · 总览";
        Width = 1240;
        Height = 820;
        MinWidth = 980;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        ThemeManager.Shared.ApplyWindowTheme(this);

        var rootGrid = new Grid();
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // 左侧边栏
        _sidebarBorder.BorderThickness = new Thickness(0, 0, 1, 0);
        _sidebarBorder.Child = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(10, 14, 10, 14),
            Content = _sidebarStack
        };
        Grid.SetColumn(_sidebarBorder, 0);
        rootGrid.Children.Add(_sidebarBorder);

        // 右侧主区
        _mainAreaGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
        _mainAreaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _mainAreaGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var ambient = LiquidGlassUI.CreateAmbientBackground();
        Grid.SetRowSpan(ambient, 3);
        _mainAreaGrid.Children.Add(ambient);

        _toolbarBorder.BorderThickness = new Thickness(0, 0, 0, 1);
        _toolbarBorder.Padding = new Thickness(18, 0, 16, 0);
        _toolbarBorder.Child = _toolbarGrid;
        Grid.SetRow(_toolbarBorder, 0);
        _mainAreaGrid.Children.Add(_toolbarBorder);

        var notice = new TextBlock
        {
            Background = new SolidColorBrush(Color.FromArgb(46, 255, 160, 0)),
            TextAlignment = TextAlignment.Center,
            Padding = new Thickness(12, 8, 12, 8),
            FontSize = 13, FontWeight = FontWeights.Medium,
            Visibility = Visibility.Collapsed
        };
        Grid.SetRow(notice, 1);
        _mainAreaGrid.Children.Add(notice);
        var hide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        hide.Tick += (_, _) => { hide.Stop(); notice.Visibility = Visibility.Collapsed; };
        void UpdateNotice() => Dispatcher.InvokeAsync(() =>
        {
            hide.Stop();
            var active = WebVPNQueryHandler.IsActive;
            notice.Text = active ? "当前使用 WebVPN 模式，网络请求可能较慢" : "刚刚通过 WebVPN 访问，网络请求可能较慢";
            notice.Foreground = ThemeManager.Shared.TextPrimary;
            notice.Visibility = Visibility.Visible;
            if (!active) hide.Start();
        });
        WebVPNQueryHandler.ActivityChanged += UpdateNotice;
        Closed += (_, _) => { WebVPNQueryHandler.ActivityChanged -= UpdateNotice; hide.Stop(); };
        if (WebVPNQueryHandler.IsActive) UpdateNotice();

        Grid.SetRow(_moduleHost, 2);
        _mainAreaGrid.Children.Add(_moduleHost);

        Grid.SetRow(_toastContainer, 2);
        _mainAreaGrid.Children.Add(_toastContainer);

        Grid.SetColumn(_mainAreaGrid, 1);
        rootGrid.Children.Add(_mainAreaGrid);

        Content = rootGrid;

        // 绑定 AppStore 事件
        _store.StateAreaChanged += area => AppEvents.InvokeOnUI(() => OnStoreStateChanged(area));
        _store.NavigationRequested += sec => AppEvents.InvokeOnUI(() => ActivateSection(sec));
        _store.ToastChanged += (msg, isErr) => AppEvents.InvokeOnUI(() => RenderToast(msg, isErr));
        _store.DiagnosticsRequested += () => AppEvents.InvokeOnUI(() => CampusServiceDiagnosticsWindow.ShowDiagnostics(this));
        _store.OnboardingRequested += () => AppEvents.InvokeOnUI(() =>
            CampusOnboardingWindow.ShowOnboarding(OnboardingStep.Welcome, () => ShowSection(CampusMainSection.Dashboard)));

        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(ApplyThemeAndRender);
        PreviewKeyDown += OnWindowPreviewKeyDown;

        ApplyThemeAndRender();
        ActivateSection(_store.SelectedSection);
    }

    public void AllowRealClose() => _allowRealClose = true;

    public static void CloseIfCreated()
    {
        if (_shared == null) return;
        _shared.AllowRealClose();
        _shared.Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    // MARK: - 公开导航 API（1:1 对齐 macOS CampusMainWindowController）

    public void ShowSection(CampusMainSection section = CampusMainSection.Dashboard)
    {
        _store.Navigate(section);
        BringToFront();
    }

    public void ShowHistoryStats(int mode = 0)
    {
        _store.OpenHistoryStats(mode);
        BringToFront();
    }

    public void ShowStudentPortrait()
    {
        _store.OpenStudentPortrait();
        BringToFront();
    }

    public void ShowCourseSchedule()
    {
        _store.OpenCourseSchedule();
        BringToFront();
    }

    public void ShowAcademic(int mode = 0)
    {
        _store.OpenAcademic(mode);
        BringToFront();
    }

    public void ShowEmptyClassroom(bool selectTomorrow = false)
    {
        _store.OpenEmptyClassroom(selectTomorrow);
        BringToFront();
    }

    public void ShowLibrary()
    {
        _store.OpenLibrary();
        BringToFront();
    }

    public void ShowSettings()
    {
        _store.OpenSettings();
        BringToFront();
    }

    private void BringToFront()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    // MARK: - 主题与渲染

    private void ApplyThemeAndRender()
    {
        ThemeManager.Shared.ApplyWindowTheme(this);
        _sidebarBorder.Background = ThemeManager.Shared.SidebarBackground;
        _sidebarBorder.BorderBrush = ThemeManager.Shared.ContentCardBorder;
        _toolbarBorder.Background = LiquidGlassUI.FrozenBrush(
            ThemeManager.Shared.IsDarkTheme
                ? Color.FromArgb(42, 255, 255, 255)
                : Color.FromArgb(14, 255, 255, 255));
        _toolbarBorder.BorderBrush = ThemeManager.Shared.ContentCardBorder;

        // 重建渐变背景层
        _mainAreaGrid.Children.RemoveAt(0);
        var ambient = LiquidGlassUI.CreateAmbientBackground();
        Grid.SetRowSpan(ambient, 3);
        _mainAreaGrid.Children.Insert(0, ambient);

        RenderSidebar();
        RenderToolbar();
    }

    private void OnStoreStateChanged(CampusStoreChangeArea area)
    {
        if (area.HasFlag(CampusStoreChangeArea.Sidebar))
            RenderSidebar();
        if (area.HasFlag(CampusStoreChangeArea.Toolbar))
            RenderToolbar();

        CampusStoreChangeArea currentArea = _store.SelectedSection switch
        {
            CampusMainSection.Dashboard => CampusStoreChangeArea.Dashboard,
            CampusMainSection.HistoryStats => CampusStoreChangeArea.HistoryStats,
            CampusMainSection.StudentPortrait => CampusStoreChangeArea.StudentPortrait,
            CampusMainSection.CourseSchedule => CampusStoreChangeArea.CourseSchedule,
            CampusMainSection.Academic => CampusStoreChangeArea.Academic,
            CampusMainSection.EmptyClassroom => CampusStoreChangeArea.EmptyClassroom,
            CampusMainSection.Library => CampusStoreChangeArea.Library,
            CampusMainSection.Settings => CampusStoreChangeArea.Settings,
            _ => CampusStoreChangeArea.Dashboard
        };

        if (area.HasFlag(currentArea))
            RefreshCurrentView();
    }

    private void ActivateSection(CampusMainSection section)
    {
        Title = $"HFUT 校园网助手 · {section.Title()}";
        bool sectionChanged = _lastRenderedSection != section;
        bool wasCached = _viewCache.ContainsKey(section);
        _lastRenderedSection = section;

        var view = GetOrCreateView(section);
        _moduleHost.Content = view;

        RenderSidebar();
        RenderToolbar();

        if (sectionChanged)
        {
            // 首次创建视图时由其内部交错入场动画呈现，切回已缓存视图仅做轻淡入，杜绝双重位移叠加
            if (wasCached)
                CampusMotion.ApplyFadeTransition(_moduleHost, fromOpacity: 0.72, durationMs: 180);
            CallOnActivated(view);
        }
        else
        {
            RefreshView(view);
        }
    }

    private System.Windows.Controls.UserControl GetOrCreateView(CampusMainSection section)
    {
        if (_viewCache.TryGetValue(section, out var existing)) return existing;

        System.Windows.Controls.UserControl created = section switch
        {
            CampusMainSection.Dashboard => new CampusDashboardView(),
            CampusMainSection.HistoryStats => new CampusUsageStatsView(),
            CampusMainSection.StudentPortrait => new CampusStudentPortraitView(),
            CampusMainSection.CourseSchedule => new CampusCourseScheduleView(),
            CampusMainSection.Academic => new CampusAcademicView(),
            CampusMainSection.EmptyClassroom => new CampusEmptyClassroomView(),
            CampusMainSection.Library => new CampusLibraryView(),
            CampusMainSection.Settings => new CampusSettingsView(),
            _ => new CampusDashboardView()
        };
        _viewCache[section] = created;
        return created;
    }

    private void RefreshCurrentView()
    {
        if (_moduleHost.Content is System.Windows.Controls.UserControl uc)
            RefreshView(uc);
    }

    private static void CallOnActivated(System.Windows.Controls.UserControl view)
    {
        switch (view)
        {
            case CampusDashboardView v: v.OnActivated(); break;
            case CampusAcademicView v: v.OnActivated(); break;
            case CampusEmptyClassroomView v: v.OnActivated(); break;
            case CampusLibraryView v: v.OnActivated(); break;
            case CampusSettingsView v: v.OnActivated(); break;
            default: RefreshView(view); break;
        }
    }

    private static void RefreshView(System.Windows.Controls.UserControl view)
    {
        switch (view)
        {
            case CampusDashboardView v: v.RefreshView(); break;
            case CampusUsageStatsView v: v.RefreshView(); break;
            case CampusStudentPortraitView v: v.RefreshView(); break;
            case CampusCourseScheduleView v: v.RefreshView(); break;
            case CampusAcademicView v: v.RefreshView(); break;
            case CampusEmptyClassroomView v: v.RefreshView(); break;
            case CampusLibraryView v: v.RefreshView(); break;
            case CampusSettingsView v: v.RefreshView(); break;
        }
    }

    // MARK: - 侧边栏

    private void RenderSidebar()
    {
        _sidebarStack.Children.Clear();
        AddSidebarGroup("概览", CampusMainSection.Dashboard);

        AddSidebarGroup("校园服务",
            (CampusMainSection.HistoryStats, 0),
            (CampusMainSection.StudentPortrait, 0),
            (CampusMainSection.CourseSchedule, _store.TodayCourseBadgeCount),
            (CampusMainSection.Academic, _store.UpcomingExamBadgeCount),
            (CampusMainSection.EmptyClassroom, 0),
            (CampusMainSection.Library, 0));

        AddSidebarGroup("系统", CampusMainSection.Settings);
    }

    private void AddSidebarGroup(string header, params CampusMainSection[] sections) =>
        AddSidebarGroup(header, sections.Select(s => (s, 0)).ToArray());

    private void AddSidebarGroup(string header, params (CampusMainSection Section, int Badge)[] items)
    {
        _sidebarStack.Children.Add(new TextBlock
        {
            Text = header,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextMuted,
            Margin = new Thickness(10, _sidebarStack.Children.Count == 0 ? 4 : 14, 0, 5)
        });

        foreach (var (sec, badge) in items)
        {
            _sidebarStack.Children.Add(BuildSidebarItem(sec, badge));
        }
    }

    private Border BuildSidebarItem(CampusMainSection section, int badge)
    {
        bool selected = _store.SelectedSection == section;
        var accent = ThemeManager.Shared.ColorBlue;

        var row = new DockPanel();
        if (badge > 0)
        {
            var pill = LiquidGlassUI.ApplyCapsuleRadius(new Border
            {
                Padding = new Thickness(6.5, 1, 6.5, 1),
                Background = selected
                    ? LiquidGlassUI.FrozenBrush(Color.FromArgb(62, 255, 255, 255))
                    : ThemeManager.Shared.PillBackground,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = badge.ToString(),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = selected ? Brushes.White : ThemeManager.Shared.TextSecondary
                }
            }, initialRadius: 9);
            DockPanel.SetDock(pill, Dock.Right);
            row.Children.Add(pill);
        }

        var icon = LiquidGlassUI.CreateIcon(
            section.IconGlyph(),
            13.5,
            selected ? Brushes.White : LiquidGlassUI.FrozenBrush(accent));
        icon.Width = 20;
        icon.Margin = new Thickness(0, 0, 9, 0);
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);

        row.Children.Add(new TextBlock
        {
            Text = section.Title(),
            FontSize = 13,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium,
            Foreground = selected ? Brushes.White : ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });

        var border = new Border
        {
            Child = row,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 1.5, 0, 1.5),
            Background = selected ? LiquidGlassUI.FrozenBrush(accent) : Brushes.Transparent,
            Cursor = Cursors.Hand
        };

        if (!selected)
        {
            var hoverColor = (ThemeManager.Shared.PillBackground as SolidColorBrush)?.Color
                ?? Color.FromArgb(24, 128, 128, 128);
            border.MouseEnter += (_, _) => CampusMotion.AnimateBackgroundColor(border, hoverColor, 140);
            border.MouseLeave += (_, _) => CampusMotion.AnimateBackgroundColor(border, Colors.Transparent, 140);
        }
        border.MouseLeftButtonUp += (_, _) => _store.Navigate(section);
        return border;
    }

    // MARK: - 动态工具栏

    private void RenderToolbar()
    {
        _toolbarGrid.Children.Clear();
        _toolbarGrid.ColumnDefinitions.Clear();
        _toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 左：标题（空教室模块额外附带校区选择器）
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (_store.SelectedSection == CampusMainSection.EmptyClassroom)
        {
            var campusCombo = new ComboBox { Width = 108, Height = 30, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var allCampuses = StudyCampusExtensions.AllCases;
            foreach (var c in allCampuses) campusCombo.Items.Add(c.Title());
            campusCombo.SelectedIndex = Math.Max(0, Array.IndexOf(allCampuses, _store.EmptyRoomCampus));
            campusCombo.SelectionChanged += (_, _) =>
            {
                if (campusCombo.SelectedIndex >= 0)
                {
                    _store.EmptyRoomCampus = allCampuses[campusCombo.SelectedIndex];
                    _store.RaiseStateChanged();
                }
            };
            ThemeManager.Shared.ApplyComboBoxTheme(campusCombo);
            left.Children.Add(campusCombo);
        }

        left.Children.Add(new TextBlock
        {
            Text = _store.SelectedSection.Title(),
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(left, 0);
        _toolbarGrid.Children.Add(left);

        // 中：模块子标签分段器 / 周次 / 日期
        var center = BuildToolbarPrincipalPicker();
        if (center != null)
        {
            center.HorizontalAlignment = HorizontalAlignment.Center;
            center.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(center, 1);
            _toolbarGrid.Children.Add(center);
        }

        // 右：按模块动态切换的操作按钮组
        var right = BuildPrimaryToolbarActions();
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 2);
        _toolbarGrid.Children.Add(right);
    }

    private FrameworkElement? BuildToolbarPrincipalPicker()
    {
        switch (_store.SelectedSection)
        {
            case CampusMainSection.HistoryStats:
                return LiquidGlassUI.CreateSegmentedControl(new[] { "校园网", "宿舍电费", "一卡通" }, _store.UsageTab, idx =>
                {
                    _store.UsageTab = idx;
                    _store.RaiseStateChanged();
                });

            case CampusMainSection.StudentPortrait:
                return LiquidGlassUI.CreateSegmentedControl(new[] { "餐饮消费", "学业成就", "综合素养" }, _store.PortraitDomain, idx =>
                {
                    _store.PortraitDomain = idx;
                    _store.RaiseStateChanged();
                });

            case CampusMainSection.CourseSchedule:
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var prevBtn = LiquidGlassUI.CreateGlassButton("", "\uE76B", compact: true);
                prevBtn.Padding = new Thickness(7, 5, 7, 5);
                prevBtn.IsEnabled = _store.CourseWeek > 1;
                prevBtn.Click += (_, _) => { if (_store.CourseWeek > 1) { _store.CourseWeek--; _store.RaiseStateChanged(); } };
                row.Children.Add(prevBtn);

                var weekCombo = new ComboBox { Width = 96, Height = 28, Margin = new Thickness(6, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center };
                for (int w = 1; w <= _store.MaxCourseWeek; w++) weekCombo.Items.Add($"第 {w} 周");
                weekCombo.SelectedIndex = Math.Clamp(_store.CourseWeek - 1, 0, _store.MaxCourseWeek - 1);
                weekCombo.SelectionChanged += (_, _) =>
                {
                    int w = weekCombo.SelectedIndex + 1;
                    if (w >= 1 && w != _store.CourseWeek)
                    {
                        _store.CourseWeek = w;
                        _store.RaiseStateChanged();
                    }
                };
                ThemeManager.Shared.ApplyComboBoxTheme(weekCombo);
                row.Children.Add(weekCombo);

                var nextBtn = LiquidGlassUI.CreateGlassButton("", "\uE76C", compact: true);
                nextBtn.Padding = new Thickness(7, 5, 7, 5);
                nextBtn.IsEnabled = _store.CourseWeek < _store.MaxCourseWeek;
                nextBtn.Click += (_, _) => { if (_store.CourseWeek < _store.MaxCourseWeek) { _store.CourseWeek++; _store.RaiseStateChanged(); } };
                row.Children.Add(nextBtn);

                if (_store.CourseSchedule?.CurrentWeek() is int curWk && _store.CourseWeek != curWk)
                {
                    var todayBtn = LiquidGlassUI.CreateGlassButton("本周", compact: true);
                    todayBtn.Margin = new Thickness(8, 0, 0, 0);
                    todayBtn.ToolTip = $"回到本周（第 {curWk} 周）";
                    todayBtn.Click += (_, _) => { _store.CourseWeek = curWk; _store.RaiseStateChanged(); };
                    row.Children.Add(todayBtn);
                }
                return row;
            }

            case CampusMainSection.EmptyClassroom:
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var seg = LiquidGlassUI.CreateSegmentedControl(new[] { "今天", "明天" },
                    _store.EmptyRoomDateMode <= 1 ? _store.EmptyRoomDateMode : -1,
                    idx =>
                    {
                        _store.EmptyRoomDateMode = idx;
                        _store.EmptyRoomDateString = idx == 0
                            ? EmptyClassroomService.TodayDateString()
                            : EmptyClassroomService.TomorrowDateString();
                        _store.RaiseStateChanged();
                    });
                row.Children.Add(seg);

                string dateLabel = _store.EmptyRoomDateMode == 2 && _store.EmptyRoomDateString.Length >= 5
                    ? _store.EmptyRoomDateString[^5..]
                    : "指定日期";
                var dateBtn = LiquidGlassUI.CreateGlassButton(dateLabel, "\uE787", prominent: _store.EmptyRoomDateMode == 2, compact: true);
                dateBtn.Margin = new Thickness(8, 0, 0, 0);
                dateBtn.Click += (_, _) => OpenCustomDatePopup(dateBtn);
                row.Children.Add(dateBtn);
                return row;
            }

            case CampusMainSection.Academic:
                return LiquidGlassUI.CreateSegmentedControl(new[] { "成绩与 GPA", "考试校历", "培养方案", "教材评教" }, _store.AcademicTab, idx =>
                {
                    _store.AcademicTab = idx;
                    _store.RaiseStateChanged();
                });

            case CampusMainSection.Library:
                return LiquidGlassUI.CreateSegmentedControl(new[] { "我的借阅", "馆藏检索" }, _store.LibraryTab, idx =>
                {
                    _store.LibraryTab = idx;
                    _store.RaiseStateChanged();
                });

            default:
                return null;
        }
    }

    private void OpenCustomDatePopup(FrameworkElement target)
    {
        var cal = new System.Windows.Controls.Calendar
        {
            SelectedDate = _store.EmptyRoomCustomDate,
            DisplayDate = _store.EmptyRoomCustomDate
        };

        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true
        };

        var stack = new StackPanel();
        stack.Children.Add(cal);
        var confirmBtn = LiquidGlassUI.CreateGlassButton("查询该日期", prominent: true, compact: true);
        confirmBtn.Margin = new Thickness(0, 8, 0, 0);
        confirmBtn.HorizontalAlignment = HorizontalAlignment.Right;
        confirmBtn.Click += (_, _) =>
        {
            var picked = cal.SelectedDate ?? CourseCalendarHelper.BeijingToday;
            _store.EmptyRoomCustomDate = picked;
            _store.EmptyRoomDateString = CourseCalendarHelper.DateString(picked);
            _store.EmptyRoomDateMode = 2;
            popup.IsOpen = false;
            _store.RaiseStateChanged();
        };
        stack.Children.Add(confirmBtn);

        popup.Child = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12),
            Background = ThemeManager.Shared.IsDarkTheme
                ? LiquidGlassUI.FrozenBrush(Color.FromRgb(42, 46, 58))
                : Brushes.White,
            BorderBrush = ThemeManager.Shared.GlassCardBorder,
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.25, Color = Colors.Black },
            Child = stack
        };
        popup.IsOpen = true;
    }

    private StackPanel BuildPrimaryToolbarActions()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };

        void Add(string text, string glyph, Action onClick, bool enabled = true, string? tooltip = null, Color? tint = null, bool prominent = false)
        {
            var btn = LiquidGlassUI.CreateGlassButton(text, glyph, prominent: prominent, tint: tint, compact: true);
            btn.IsEnabled = enabled;
            btn.Margin = new Thickness(6, 0, 0, 0);
            if (!string.IsNullOrEmpty(tooltip)) btn.ToolTip = tooltip;
            btn.Click += (_, _) => onClick();
            row.Children.Add(btn);
        }

        void AddDiag(bool all = false) =>
            Add("", "\uE95E", () => _store.OpenServiceDiagnostics(all),
                tooltip: all ? "诊断全部校园服务连接 (Ctrl+Shift+D)" : "诊断当前服务连接状态 (Ctrl+Shift+D)");

        switch (_store.SelectedSection)
        {
            case CampusMainSection.Dashboard:
                AddDiag(all: true);
                Add(_store.IsRefreshing ? "刷新中" : "刷新全部", "\uE72C", () => _store.RefreshAll(), !_store.IsRefreshing, "立即刷新全部校园数据 (Ctrl+R)");
                Add("统一认证", "\uE8D7", () => _store.OpenUnifiedSSO(), tooltip: "打开统一身份认证登录窗口");
                break;

            case CampusMainSection.HistoryStats:
                AddDiag();
                if (_store.UsageTab == 0)
                {
                    if (_store.IsPortalOnline)
                        Add(_store.IsLoggingOutPortal ? "登出中" : "登出校园网", "\uE8CD", () => _store.LogoutPortal(), !_store.IsLoggingOutPortal, tint: ThemeManager.Shared.ColorRed);
                    else
                        Add(_store.IsLoggingInPortal ? "登录中" : "登录网关", "\uE701", () => _store.LoginPortal(), !_store.IsLoggingInPortal);
                }
                Add("导出", "\uEDE1", () => _store.ExportCurrentUsageTab(this), tooltip: "导出当前数据 (Ctrl+Shift+E)");
                Add(_store.IsRefreshingUsage ? "刷新中" : "刷新", "\uE72C", () => _store.RefreshCurrentUsageTab(), !_store.IsRefreshingUsage, "刷新当前数据 (Ctrl+R)");
                break;

            case CampusMainSection.StudentPortrait:
                AddDiag();
                Add("导出", "\uEDE1", () => _store.ExportStudentPortrait(this), _store.PortraitData != null, "导出综合画像 JSON (Ctrl+Shift+E)");
                Add(_store.IsSyncingPortrait ? "同步中" : "云同步", "\uE753", () => _store.SyncStudentPortrait(), !_store.IsSyncingPortrait, "从 EHALL 云端同步综合画像 (Ctrl+R)");
                break;

            case CampusMainSection.CourseSchedule:
                AddDiag();
                Add("导出日历", "\uEDE1", () => _store.ExportCourseSchedule(this), _store.CourseSchedule?.Lessons.Count > 0, "导出课表 .ics 日历文件 (Ctrl+Shift+E)");
                Add(_store.IsSyncingCourse ? "同步中" : "云同步", "\uE753", () => _store.SyncCourseSchedule(), !_store.IsSyncingCourse, "云同步课程表 (Ctrl+R)");
                break;

            case CampusMainSection.Academic:
                AddDiag();
                if (_store.AcademicTab == 0)
                {
                    Add("导出成绩", "\uEDE1", () => _store.ExportAcademicGrades(this), _store.AcademicSnapshot?.AllGrades.Count > 0, "导出成绩单 CSV (Ctrl+Shift+E)");
                }
                else if (_store.AcademicTab == 1)
                {
                    Add("官方校历", "\uE774", () => OpenUrl(CampusCalendarService.CalendarURL()), tooltip: "在浏览器中打开合工大官方校历");
                    Add("导出排考", "\uEDE1", () => _store.ExportAcademicExams(this), _store.AcademicSnapshot?.Exams.Count > 0, "导出考试安排 .ics (Ctrl+Shift+E)");
                }
                Add(_store.IsSyncingAcademic ? "同步中" : "云同步", "\uE753", () => _store.SyncAcademic(), !_store.IsSyncingAcademic, "云同步教务数据 (Ctrl+R)");
                break;

            case CampusMainSection.EmptyClassroom:
                AddDiag();
                Add(_store.IsRefreshingEmptyRooms ? "刷新中" : "刷新", "\uE72C", () => _store.RefreshEmptyClassrooms(), !_store.IsRefreshingEmptyRooms, "刷新当前校区与日期的空教室数据 (Ctrl+R)");
                break;

            case CampusMainSection.Library:
                AddDiag();
                if (_store.LibraryTab == 0)
                {
                    Add(_store.IsSyncingLibrary ? "同步中" : "云同步", "\uE753", () => _store.SyncLibraryBorrows(), !_store.IsSyncingLibrary, "云同步图书馆借阅记录 (Ctrl+R)");
                }
                else
                {
                    Add("馆网", "\uE774", () => OpenUrl("https://lib.hfut.edu.cn"), tooltip: "在浏览器中打开合工大图书馆官网");
                    Add(_store.LibraryIsSearching ? "检索中" : "重试", "\uE72C", () =>
                    {
                        _store.LibrarySearchRefreshToken++;
                        _store.RaiseStateChanged();
                    }, _store.LibrarySearchHasQuery && !_store.LibraryIsSearching, "重新检索当前关键词 (Ctrl+R)");
                }
                break;

            case CampusMainSection.Settings:
                Add(_store.IsCheckingAuthValidity ? "检测中" : "刷新状态", "\uE72C", () => _ = _store.CheckLoginValidityAsync(true), !_store.IsCheckingAuthValidity);
                AddDiag(all: true);
                Add("新手引导", "\uE734", () => _store.OpenOnboarding());
                Add("统一认证", "\uE8D7", () => _store.OpenUnifiedSSO());
                Add("检查更新", "\uE896", () => _store.CheckForUpdates());
                break;
        }

        return row;
    }

    private void RenderToast(string? message, bool isError)
    {
        int gen = ++_toastAnimGen;
        var (_, translate) = CampusMotion.EnsureMotionTransforms(_toastContainer);

        if (string.IsNullOrWhiteSpace(message))
        {
            if (_toastContainer.Visibility != Visibility.Visible) return;
            if (CampusMotion.ReduceMotion)
            {
                _toastContainer.Visibility = Visibility.Collapsed;
                _toastContainer.Child = null;
                return;
            }

            var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = CampusMotion.SnappyEase
            };
            var slideOut = new System.Windows.Media.Animation.DoubleAnimation(12.0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = CampusMotion.SnappyEase
            };
            fadeOut.Completed += (_, _) =>
            {
                if (gen != _toastAnimGen) return;
                _toastContainer.Visibility = Visibility.Collapsed;
                _toastContainer.Child = null;
            };
            _toastContainer.BeginAnimation(OpacityProperty, fadeOut);
            translate.BeginAnimation(TranslateTransform.YProperty, slideOut);
            return;
        }

        _toastContainer.Child = LiquidGlassUI.CreateToastPill(message, isError);
        _toastContainer.Visibility = Visibility.Visible;

        if (CampusMotion.ReduceMotion)
        {
            _toastContainer.BeginAnimation(OpacityProperty, null);
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            _toastContainer.Opacity = 1.0;
            translate.Y = 0.0;
            return;
        }

        CampusMotion.AnimateDouble(_toastContainer, OpacityProperty, 0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(260)), TimeSpan.Zero, CampusMotion.SnappyEase, v => _toastContainer.Opacity = v);
        CampusMotion.AnimateDouble(translate, TranslateTransform.YProperty, 18.0, 0.0, new Duration(TimeSpan.FromMilliseconds(300)), TimeSpan.Zero, CampusMotion.SpringEase, v => translate.Y = v);
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (!mods.HasFlag(ModifierKeys.Control)) return;

        bool shift = mods.HasFlag(ModifierKeys.Shift);
        if (shift && e.Key == Key.D)
        {
            e.Handled = true;
            _store.OpenServiceDiagnostics(_store.SelectedSection is CampusMainSection.Dashboard or CampusMainSection.Settings);
            return;
        }
        if (shift && e.Key == Key.E)
        {
            e.Handled = true;
            switch (_store.SelectedSection)
            {
                case CampusMainSection.HistoryStats: _store.ExportCurrentUsageTab(this); break;
                case CampusMainSection.StudentPortrait: _store.ExportStudentPortrait(this); break;
                case CampusMainSection.CourseSchedule: _store.ExportCourseSchedule(this); break;
                case CampusMainSection.Academic:
                    if (_store.AcademicTab == 0) _store.ExportAcademicGrades(this);
                    else if (_store.AcademicTab == 1) _store.ExportAcademicExams(this);
                    break;
            }
            return;
        }

        if (shift) return;

        switch (e.Key)
        {
            case Key.D1: e.Handled = true; _store.Navigate(CampusMainSection.Dashboard); break;
            case Key.D2: e.Handled = true; _store.Navigate(CampusMainSection.HistoryStats); break;
            case Key.D3: e.Handled = true; _store.Navigate(CampusMainSection.StudentPortrait); break;
            case Key.D4: e.Handled = true; _store.Navigate(CampusMainSection.CourseSchedule); break;
            case Key.D5: e.Handled = true; _store.Navigate(CampusMainSection.Academic); break;
            case Key.D6: e.Handled = true; _store.Navigate(CampusMainSection.EmptyClassroom); break;
            case Key.D7: e.Handled = true; _store.Navigate(CampusMainSection.Library); break;
            case Key.OemComma: e.Handled = true; _store.Navigate(CampusMainSection.Settings); break;
            case Key.R:
                e.Handled = true;
                switch (_store.SelectedSection)
                {
                    case CampusMainSection.Dashboard: _store.RefreshAll(); break;
                    case CampusMainSection.HistoryStats: _store.RefreshCurrentUsageTab(); break;
                    case CampusMainSection.StudentPortrait: _store.SyncStudentPortrait(); break;
                    case CampusMainSection.CourseSchedule: _store.SyncCourseSchedule(); break;
                    case CampusMainSection.Academic: _store.SyncAcademic(); break;
                    case CampusMainSection.EmptyClassroom: _store.RefreshEmptyClassrooms(); break;
                    case CampusMainSection.Library:
                        if (_store.LibraryTab == 0) _store.SyncLibraryBorrows();
                        else { _store.LibrarySearchRefreshToken++; _store.RaiseStateChanged(); }
                        break;
                    case CampusMainSection.Settings: _ = _store.CheckLoginValidityAsync(true); break;
                }
                break;
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch { }
    }
}
