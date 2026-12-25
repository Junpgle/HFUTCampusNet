using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 偏好设置视图（1:1 复刻 macOS CampusSettingsView.swift）。
/// 所有开关与下拉即改即生效，保留 Windows 端开机自启选项。
/// </summary>
public sealed class CampusSettingsView : System.Windows.Controls.UserControl
{
    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly StackPanel _contentStack = new()
    {
        MaxWidth = 760,
        Margin = new Thickness(24, 20, 24, 28),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private string _gatewayStatus = "未检测";
    private bool? _gatewayOnline;
    private bool _showCredits;

    // 表单控件引用（避免外部状态更新时清空用户未保存输入）
    private TextBox _portalUserBox = null!;
    private PasswordBox _portalPwdBox = null!;
    private PasswordBox _casPwdBox = null!;
    private TextBox _courseStudentIdBox = null!;
    private TextBox _courseSemesterIdBox = null!;
    private TextBox _dormBuildingBox = null!;
    private TextBox _dormRoomBox = null!;
    private TextBox _elecThresholdBox = null!;
    private TextBox _cardBudgetBox = null!;
    private TextBox _cardThresholdBox = null!;
    private TextBlock _gatewayStatusText = null!;
    private Ellipse _gatewayStatusDot = null!;
    private StackPanel _ssoBadgesPanel = null!;
    private CheckBox _widgetToggle = null!;

    private static readonly string[] CampusOptions = { "宣城校区", "合肥翡翠湖校区", "合肥屯溪路校区" };
    private static readonly (string Code, string Title)[] EndOptions =
    {
        ("11", "南楼/南照明 (11)"),
        ("12", "南楼空调 (12)"),
        ("21", "北楼/北照明 (21)"),
        ("22", "北楼空调 (22)")
    };

    private static readonly (double Seconds, string Label)[] RefreshOptions =
    {
        (60, "1 分钟"),
        (180, "3 分钟"),
        (300, "5 分钟（推荐）"),
        (600, "10 分钟"),
        (1800, "30 分钟")
    };

    public CampusSettingsView()
    {
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _contentStack
        };

        BuildAllCards();
        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(BuildAllCards);
    }

    public void OnActivated()
    {
        SyncAuthBadges();
        CheckGatewayStatus();
        _ = _store.CheckLoginValidityAsync(showToastOnFinish: false);
    }

    public void RefreshView()
    {
        SyncAuthBadges();
        if (_widgetToggle != null && _widgetToggle.IsChecked != _store.WidgetVisible)
        {
            _widgetToggle.IsChecked = _store.WidgetVisible;
        }
    }

    private void BuildAllCards()
    {
        _contentStack.Children.Clear();
        AddCard(BuildSsoCard());
        AddCard(BuildNetworkCard());
        AddCard(BuildCourseCard());
        AddCard(BuildDormCard());
        AddCard(BuildCardBudgetCard());
        AddCard(BuildAppearanceAndRefreshCard());
        AddCard(BuildPowerAndUpdateCard());
        AddCard(BuildAboutCard());
        SyncAuthBadges();
    }

    private void AddCard(Border card)
    {
        int idx = _contentStack.Children.Count;
        card.Margin = new Thickness(0, 0, 0, 16);
        CampusMotion.ApplyStaggeredAppear(card, idx, yOffset: 8);
        _contentStack.Children.Add(card);
    }

    // MARK: - 1. 统一身份认证卡片

    private Border BuildSsoCard()
    {
        var stack = new StackPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var refreshBtn = LiquidGlassUI.CreateGlassButton("刷新状态", "\uE72C", compact: true);
        refreshBtn.Margin = new Thickness(0, 0, 7, 0);
        refreshBtn.Click += (_, _) =>
        {
            _ = _store.CheckLoginValidityAsync(showToastOnFinish: true);
            CheckGatewayStatus();
        };
        buttons.Children.Add(refreshBtn);

        var diagBtn = LiquidGlassUI.CreateGlassButton("连接诊断", "\uE95E", compact: true);
        diagBtn.Margin = new Thickness(0, 0, 7, 0);
        diagBtn.Click += (_, _) => _store.OpenServiceDiagnostics(allServices: true);
        buttons.Children.Add(diagBtn);

        var guideBtn = LiquidGlassUI.CreateGlassButton("新手引导", "\uE734", compact: true);
        guideBtn.Margin = new Thickness(0, 0, 7, 0);
        guideBtn.Click += (_, _) => _store.OpenOnboarding();
        buttons.Children.Add(guideBtn);

        var loginBtn = LiquidGlassUI.CreateGlassButton("统一认证登录", prominent: true, compact: true);
        loginBtn.Click += (_, _) => _store.OpenUnifiedSSO();
        buttons.Children.Add(loginBtn);
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(buttons);

        var left = new StackPanel();
        left.Children.Add(new TextBlock
        {
            Text = "统一身份认证",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        left.Children.Add(new TextBlock
        {
            Text = "登录后自动联动课表、电费、校园卡与自服务",
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 3, 0, 0)
        });
        top.Children.Add(left);
        stack.Children.Add(top);

        stack.Children.Add(new Border { Height = 1, Background = ThemeManager.Shared.ContentCardBorder, Margin = new Thickness(0, 0, 0, 10) });

        _ssoBadgesPanel = new StackPanel { Orientation = Orientation.Horizontal };
        stack.Children.Add(_ssoBadgesPanel);

        return LiquidGlassUI.CreateGlassCard(stack, cornerRadius: 18, padding: new Thickness(18));
    }

    private void SyncAuthBadges()
    {
        if (_ssoBadgesPanel == null) return;
        _ssoBadgesPanel.Children.Clear();
        _ssoBadgesPanel.Children.Add(CreateAuthBadge("统一认证 CAS", _store.CasLoginState));
        _ssoBadgesPanel.Children.Add(CreateAuthBadge("校园网网关", _store.PortalLoginState));
        _ssoBadgesPanel.Children.Add(CreateAuthBadge("自服务会话", _store.SelfServiceLoginState));

        if (_store.LastAuthCheckTime.HasValue)
        {
            _ssoBadgesPanel.Children.Add(new TextBlock
            {
                Text = $"检测于 {_store.LastAuthCheckTime.Value:HH:mm:ss}",
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            });
        }
    }

    private Border CreateAuthBadge(string label, CampusAuthCheckState state)
    {
        Color tint = state.Kind switch
        {
            CampusAuthCheckKind.Valid => ThemeManager.Shared.ColorGreen,
            CampusAuthCheckKind.Expired => ThemeManager.Shared.ColorOrange,
            CampusAuthCheckKind.Unreachable => ThemeManager.Shared.ColorRed,
            CampusAuthCheckKind.Checking => ThemeManager.Shared.ColorBlue,
            _ => Color.FromRgb(142, 142, 147)
        };
        var pill = LiquidGlassUI.CreatePillBadge($"{label}：{state.ShortLabel}", tint, showDot: true, fontSize: 11);
        pill.Margin = new Thickness(0, 0, 8, 0);
        pill.ToolTip = state.DetailText;
        return pill;
    }

    // MARK: - 2. 校园网网关与信息门户账号

    private Border BuildNetworkCard()
    {
        var s = SettingsManager.Shared;
        var stack = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var gwRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _gatewayStatusDot = new Ellipse
        {
            Width = 7,
            Height = 7,
            Margin = new Thickness(0, 0, 6, 0),
            Fill = LiquidGlassUI.FrozenBrush(_gatewayOnline == true ? ThemeManager.Shared.ColorGreen : ThemeManager.Shared.ColorOrange),
            Visibility = _gatewayOnline.HasValue ? Visibility.Visible : Visibility.Collapsed
        };
        _gatewayStatusText = new TextBlock
        {
            Text = _gatewayStatus,
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary
        };
        gwRow.Children.Add(_gatewayStatusDot);
        gwRow.Children.Add(_gatewayStatusText);
        DockPanel.SetDock(gwRow, Dock.Right);
        header.Children.Add(gwRow);
        header.Children.Add(SectionTitle("\uE701", "校园网网关与信息门户账号"));
        stack.Children.Add(header);
        stack.Children.Add(Divider());

        _portalUserBox = new TextBox { Text = s.PortalUsername, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        _portalPwdBox = new PasswordBox { Password = s.PortalPassword, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        _casPwdBox = new PasswordBox { Password = s.CasPassword, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };

        stack.Children.Add(FormRow("学号 / 账号", _portalUserBox));
        stack.Children.Add(FormRow("校园网密码", _portalPwdBox));
        stack.Children.Add(FormRow("信息门户密码", _casPwdBox));

        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        var webBtn = LiquidGlassUI.CreateGlassButton("自服务网页", compact: true);
        webBtn.Margin = new Thickness(0, 0, 6, 0);
        webBtn.Click += (_, _) => OpenUrl("https://xywzz.hfut.edu.cn:8443/Self/dashboard");
        btns.Children.Add(webBtn);

        var authBtn = LiquidGlassUI.CreateGlassButton("自服务授权", compact: true);
        authBtn.Margin = new Thickness(0, 0, 6, 0);
        authBtn.Click += (_, _) => LoginWebWindow.Shared.ShowWindow();
        btns.Children.Add(authBtn);

        var logoutBtn = LiquidGlassUI.CreateGlassButton("注销网关", compact: true);
        logoutBtn.Margin = new Thickness(0, 0, 6, 0);
        logoutBtn.Click += (_, _) =>
        {
            SaveAccountFields();
            _store.LogoutPortal();
        };
        btns.Children.Add(logoutBtn);

        var saveTestBtn = LiquidGlassUI.CreateGlassButton("保存并测试登录", prominent: true, compact: true);
        saveTestBtn.Click += (_, _) =>
        {
            SaveAccountFields();
            _store.LoginPortal();
            System.Threading.Tasks.Task.Delay(1800).ContinueWith(_ => AppEvents.InvokeOnUI(CheckGatewayStatus));
        };
        btns.Children.Add(saveTestBtn);
        DockPanel.SetDock(btns, Dock.Right);
        footer.Children.Add(btns);

        footer.Children.Add(BuildInlineToggle("连接校园网时自动登录网关", s.AutoLoginPortal, v =>
        {
            SettingsManager.Shared.AutoLoginPortal = v;
            SettingsManager.Shared.Save();
        }));
        stack.Children.Add(footer);

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 16, padding: new Thickness(18));
    }

    // MARK: - 3. 教务课表设置

    private Border BuildCourseCard()
    {
        var s = SettingsManager.Shared;
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        var webBtn = LiquidGlassUI.CreateGlassButton("网页登录", compact: true);
        webBtn.Margin = new Thickness(0, 0, 6, 0);
        webBtn.Click += (_, _) => CourseLoginWebWindow.Shared.ShowWindow();
        btns.Children.Add(webBtn);

        var syncBtn = LiquidGlassUI.CreateGlassButton("保存并同步课表", compact: true);
        syncBtn.Click += (_, _) =>
        {
            SettingsManager.Shared.CourseStudentId = _courseStudentIdBox.Text.Trim();
            SettingsManager.Shared.CourseSemesterId = _courseSemesterIdBox.Text.Trim();
            SettingsManager.Shared.Save();
            _store.SyncCourseSchedule();
        };
        btns.Children.Add(syncBtn);
        DockPanel.SetDock(btns, Dock.Right);
        header.Children.Add(btns);
        header.Children.Add(SectionTitle("\uE787", "教务课表设置"));
        stack.Children.Add(header);
        stack.Children.Add(Divider());

        var toggle = BuildInlineToggle("启用教务课表自动同步与提醒", s.CourseTableEnabled, v =>
        {
            SettingsManager.Shared.CourseTableEnabled = v;
            SettingsManager.Shared.Save();
        });
        toggle.Margin = new Thickness(0, 0, 0, 10);
        stack.Children.Add(toggle);

        _courseStudentIdBox = new TextBox { Text = s.CourseStudentId, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        _courseSemesterIdBox = new TextBox { Text = s.CourseSemesterId, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        stack.Children.Add(FormRow("教务学号 ID", _courseStudentIdBox));
        stack.Children.Add(FormRow("学期 ID", _courseSemesterIdBox));

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 16, padding: new Thickness(18));
    }

    // MARK: - 4. 宿舍电费配置

    private Border BuildDormCard()
    {
        var s = SettingsManager.Shared;
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

        var saveBtn = LiquidGlassUI.CreateGlassButton("保存并查询电费", compact: true);
        saveBtn.Click += (_, _) =>
        {
            SaveDormFields();
            _store.ShowToast("正在查询宿舍电费...");
            ElectricityService.Shared.FetchData((data, err) => AppEvents.InvokeOnUI(() =>
            {
                if (data != null && data.IsSuccess)
                    _store.ShowToast($"电费已更新：{data.DisplayBalance}");
                else
                    _store.ShowToast($"电费查询失败：{err ?? "未知错误"}", isError: true);
            }));
        };
        DockPanel.SetDock(saveBtn, Dock.Right);
        header.Children.Add(saveBtn);
        header.Children.Add(SectionTitle("\uE945", "宿舍电费配置"));
        stack.Children.Add(header);
        stack.Children.Add(Divider());

        var campusCombo = new ComboBox { Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var c in CampusOptions) campusCombo.Items.Add(c);
        campusCombo.SelectedIndex = Math.Max(0, Array.IndexOf(CampusOptions, NormalizeCampus(s.DormCampus)));
        campusCombo.SelectionChanged += (_, _) =>
        {
            if (campusCombo.SelectedIndex >= 0)
            {
                SettingsManager.Shared.DormCampus = CampusOptions[campusCombo.SelectedIndex];
                ElectricityService.Shared.InvalidateCacheIfDormChanged();
                SettingsManager.Shared.Save();
            }
        };
        ThemeManager.Shared.ApplyComboBoxTheme(campusCombo);
        stack.Children.Add(FormRow("校区", campusCombo));

        var roomGrid = new Grid();
        roomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        roomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        roomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _dormBuildingBox = new TextBox { Text = s.DormBuilding, Height = 30, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "楼栋，如 1" };
        _dormRoomBox = new TextBox { Text = s.DormRoom, Height = 30, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "房间号，如 212" };
        Grid.SetColumn(_dormBuildingBox, 0);
        Grid.SetColumn(_dormRoomBox, 2);
        roomGrid.Children.Add(_dormBuildingBox);
        roomGrid.Children.Add(_dormRoomBox);
        stack.Children.Add(FormRow("楼栋 / 房间号", roomGrid));

        var portCombo = new ComboBox { Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var opt in EndOptions) portCombo.Items.Add(opt.Title);
        int pIdx = Array.FindIndex(EndOptions, o => o.Code == s.DormEndNumber);
        portCombo.SelectedIndex = pIdx >= 0 ? pIdx : 0;
        portCombo.SelectionChanged += (_, _) =>
        {
            if (portCombo.SelectedIndex >= 0)
            {
                SettingsManager.Shared.DormEndNumber = EndOptions[portCombo.SelectedIndex].Code;
                ElectricityService.Shared.InvalidateCacheIfDormChanged();
                SettingsManager.Shared.Save();
            }
        };
        ThemeManager.Shared.ApplyComboBoxTheme(portCombo);
        stack.Children.Add(FormRow("电表端口", portCombo));

        _elecThresholdBox = new TextBox
        {
            Text = s.ElectricityLowWarningThreshold.ToString("F0", CultureInfo.InvariantCulture),
            Width = 120,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(FormRow("低电费提醒 (元)", _elecThresholdBox));

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 16, padding: new Thickness(18));
    }

    // MARK: - 5. 一卡通预算与预警

    private Border BuildCardBudgetCard()
    {
        var s = SettingsManager.Shared;
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

        var applyBtn = LiquidGlassUI.CreateGlassButton("应用预算", compact: true);
        applyBtn.Click += (_, _) =>
        {
            if (double.TryParse(_cardBudgetBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double b) && b > 0)
                SettingsManager.Shared.CampusCardDailyBudget = b;
            if (double.TryParse(_cardThresholdBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && t >= 0)
                SettingsManager.Shared.CampusCardLowWarningThreshold = t;
            SettingsManager.Shared.Save();
            _store.SyncAllSnapshots();
            _store.ShowToast("已更新一卡通预算设置");
        };
        DockPanel.SetDock(applyBtn, Dock.Right);
        header.Children.Add(applyBtn);
        header.Children.Add(SectionTitle("\uE8C7", "一卡通预算与预警"));
        stack.Children.Add(header);
        stack.Children.Add(Divider());

        _cardBudgetBox = new TextBox
        {
            Text = s.CampusCardDailyBudget.ToString("F0", CultureInfo.InvariantCulture),
            Width = 120,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _cardThresholdBox = new TextBox
        {
            Text = s.CampusCardLowWarningThreshold.ToString("F0", CultureInfo.InvariantCulture),
            Width = 120,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        stack.Children.Add(FormRow("日均消费预算 (元)", _cardBudgetBox));
        stack.Children.Add(FormRow("余额预警红线 (元)", _cardThresholdBox));

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 16, padding: new Thickness(18));
    }

    // MARK: - 6. 托盘、桌面小组件与刷新

    private Border BuildAppearanceAndRefreshCard()
    {
        var s = SettingsManager.Shared;
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("\uE737", "托盘、桌面小组件与刷新"));
        stack.Children.Add(Divider(topMargin: 10));

        var styleCombo = new ComboBox { Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var lbl in new[]
        {
            "智能轮播（流量与网速交替）",
            "仅显示校园网流量与余额",
            "仅显示实时下载与上传速度",
            "并排紧凑显示（流量 · 网速）"
        }) styleCombo.Items.Add(lbl);
        styleCombo.SelectedIndex = Math.Clamp(s.MenubarStyle, 0, 3);
        styleCombo.SelectionChanged += (_, _) =>
        {
            if (styleCombo.SelectedIndex >= 0)
            {
                SettingsManager.Shared.MenubarStyle = styleCombo.SelectedIndex;
                SettingsManager.Shared.Save();
                _store.SyncAllSnapshots();
            }
        };
        ThemeManager.Shared.ApplyComboBoxTheme(styleCombo);
        stack.Children.Add(FormRow("托盘显示模式", styleCombo));

        var refreshCombo = new ComboBox { Width = 180, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var opt in RefreshOptions) refreshCombo.Items.Add(opt.Label);
        int rIdx = Array.FindIndex(RefreshOptions, o => Math.Abs(o.Seconds - s.RefreshInterval) < 1);
        refreshCombo.SelectedIndex = rIdx >= 0 ? rIdx : 2;
        refreshCombo.SelectionChanged += (_, _) =>
        {
            if (refreshCombo.SelectedIndex >= 0)
            {
                double sec = RefreshOptions[refreshCombo.SelectedIndex].Seconds;
                SettingsManager.Shared.RefreshInterval = sec;
                SettingsManager.Shared.Save();
                CampusNetworkClient.Shared.UpdateInterval(sec);
            }
        };
        ThemeManager.Shared.ApplyComboBoxTheme(refreshCombo);
        stack.Children.Add(FormRow("数据刷新频率", refreshCombo));

        var widgetRow = BuildInlineToggle("显示桌面悬浮小组件", _store.WidgetVisible, v =>
        {
            if (v != _store.WidgetVisible) _store.ToggleDesktopWidget();
        });
        _widgetToggle = (CheckBox)((DockPanel)widgetRow).Children[0];
        widgetRow.Margin = new Thickness(0, 6, 0, 6);
        stack.Children.Add(widgetRow);

        var pinRow = BuildInlineToggle("小组件嵌入桌面层（不遮挡窗口，Win+D 驻留）", s.WidgetPinToDesktop, v =>
        {
            SettingsManager.Shared.WidgetPinToDesktop = v;
            SettingsManager.Shared.Save();
            DesktopWidgetWindow.Shared.ApplyWindowLayerMode();
        });
        pinRow.Margin = new Thickness(0, 4, 0, 6);
        stack.Children.Add(pinRow);

        var bootRow = BuildInlineToggle("开机自动启动 HFUTCampusNet", s.AutoStartOnBoot, v =>
        {
            SettingsManager.Shared.AutoStartOnBoot = v;
        });
        bootRow.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(bootRow);

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 16, padding: new Thickness(18));
    }

    // MARK: - 7. 通知、省电与更新

    private Border BuildPowerAndUpdateCard()
    {
        var s = SettingsManager.Shared;
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

        var updBtn = LiquidGlassUI.CreateGlassButton("检查更新", compact: true);
        updBtn.Click += (_, _) => _store.CheckForUpdates();
        DockPanel.SetDock(updBtn, Dock.Right);
        header.Children.Add(updBtn);
        header.Children.Add(SectionTitle("\uEA8F", "通知、省电与更新"));
        stack.Children.Add(header);
        stack.Children.Add(Divider());

        AddToggleRow(stack, "成绩通知中隐藏具体分数", s.HideScoreInNotification, v =>
        {
            SettingsManager.Shared.HideScoreInNotification = v;
            SettingsManager.Shared.Save();
        });
        AddToggleRow(stack, "启用应用内省电措施（仅电池供电时生效）", s.PowerSaverEnabled, v =>
        {
            SettingsManager.Shared.PowerSaverEnabled = v;
            SettingsManager.Shared.Save();
            NetworkSpeedMonitor.Shared.EvaluateState();
            AppEvents.RaisePowerModeConfigChanged();
        });
        AddToggleRow(stack, "插电时也应用省电措施", s.PowerSaverApplyOnAC, v =>
        {
            SettingsManager.Shared.PowerSaverApplyOnAC = v;
            SettingsManager.Shared.Save();
            NetworkSpeedMonitor.Shared.EvaluateState();
            AppEvents.RaisePowerModeConfigChanged();
        });
        AddToggleRow(stack, "使用电池时隐藏实时网速", s.HideSpeedOnBattery, v =>
        {
            SettingsManager.Shared.HideSpeedOnBattery = v;
            SettingsManager.Shared.Save();
            NetworkSpeedMonitor.Shared.EvaluateState();
            AppEvents.RaisePowerModeConfigChanged();
            _store.SyncAllSnapshots();
        });
        AddToggleRow(stack, "启动后自动检查软件更新", s.AutoCheckUpdate, v =>
        {
            SettingsManager.Shared.AutoCheckUpdate = v;
            SettingsManager.Shared.Save();
        }, isLast: true);

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 16, padding: new Thickness(18));
    }

    // MARK: - 8. 关于卡片

    private Border BuildAboutCard()
    {
        var stack = new StackPanel();
        var top = new DockPanel();

        var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var updBtn = LiquidGlassUI.CreateGlassButton("检查更新", compact: true);
        updBtn.Margin = new Thickness(0, 0, 7, 0);
        updBtn.Click += (_, _) => _store.CheckForUpdates();
        btns.Children.Add(updBtn);

        var repoBtn = LiquidGlassUI.CreateGlassButton("GitHub 仓库", compact: true);
        repoBtn.Click += (_, _) => OpenUrl("https://github.com/Junpgle/HFUTCampusNet");
        btns.Children.Add(repoBtn);
        DockPanel.SetDock(btns, Dock.Right);
        top.Children.Add(btns);

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        try
        {
            var uri = new Uri("pack://application:,,,/HFUTCampusNet;component/Assets/HFUTCampusNet.ico", UriKind.Absolute);
            var decoder = BitmapDecoder.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
            left.Children.Add(new System.Windows.Controls.Image
            {
                Source = frame,
                Width = 42,
                Height = 42,
                Margin = new Thickness(0, 0, 12, 0)
            });
        }
        catch { }

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = $"HFUT 校园网与生活助手 · v{UpdateChecker.Shared.CurrentVersion}",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        info.Children.Add(new TextBlock
        {
            Text = "专为合肥工业大学学子打造的原生校园效率伴侣 · MIT License",
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 2, 0, 0)
        });
        left.Children.Add(info);
        top.Children.Add(left);
        stack.Children.Add(top);

        var credits = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var line in new[]
        {
            "• Chiu-xaH/HFUT-Schedule — 教务、CAS 统一认证与慧新生活协议参考",
            "• elonzh/hfut — 合工大教务系统 (EAMS) 接口与会话机制参考",
            "• drcom-generic — Dr.COM (172.18.3.3) 网关认证与重连思路参考"
        })
        {
            credits.Children.Add(new TextBlock
            {
                Text = line,
                FontSize = 11.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                Margin = new Thickness(0, 2, 0, 2)
            });
        }

        var exp = new Expander
        {
            Header = new TextBlock
            {
                Text = "开源鸣谢",
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Shared.TextSecondary
            },
            IsExpanded = _showCredits,
            Content = credits,
            Margin = new Thickness(0, 12, 0, 0)
        };
        exp.Expanded += (_, _) => _showCredits = true;
        exp.Collapsed += (_, _) => _showCredits = false;
        stack.Children.Add(exp);

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 16, padding: new Thickness(18));
    }

    // MARK: - 布局辅助与保存

    private static StackPanel SectionTitle(string glyph, string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(LiquidGlassUI.CreateIcon(glyph, 14, ThemeManager.Shared.TextPrimary));
        row.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            Margin = new Thickness(8, 0, 0, 0)
        });
        return row;
    }

    private static Border Divider(double topMargin = 0) => new()
    {
        Height = 1,
        Background = ThemeManager.Shared.ContentCardBorder,
        Margin = new Thickness(0, topMargin, 0, 12)
    };

    private static Grid FormRow(string label, UIElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 12.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(control, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(control);
        return grid;
    }

    private static DockPanel BuildInlineToggle(string label, bool initial, Action<bool> onChanged)
    {
        var dock = new DockPanel { LastChildFill = true };
        var sw = LiquidGlassUI.CreateToggleSwitch(initial, onChanged);
        DockPanel.SetDock(sw, Dock.Right);
        dock.Children.Add(sw);
        dock.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12.5,
            Foreground = ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });
        return dock;
    }

    private static void AddToggleRow(StackPanel panel, string label, bool initial, Action<bool> onChanged, bool isLast = false)
    {
        var row = BuildInlineToggle(label, initial, onChanged);
        row.Margin = new Thickness(0, 0, 0, isLast ? 0 : 10);
        panel.Children.Add(row);
    }

    private static string NormalizeCampus(string? raw)
    {
        var c = raw ?? string.Empty;
        if (CampusOptions.Contains(c)) return c;
        if (c.Contains("屯溪路", StringComparison.Ordinal)) return "合肥屯溪路校区";
        if (c.Contains("翡翠湖", StringComparison.Ordinal) || c.Contains("合肥", StringComparison.Ordinal)) return "合肥翡翠湖校区";
        return "宣城校区";
    }

    private void SaveAccountFields()
    {
        var s = SettingsManager.Shared;
        s.PortalUsername = _portalUserBox.Text.Trim();
        s.PortalPassword = _portalPwdBox.Password;
        s.CasPassword = _casPwdBox.Password;
        s.Save();
    }

    private void SaveDormFields()
    {
        var s = SettingsManager.Shared;
        var prev = (s.DormCampus, s.DormBuilding, s.DormRoom, s.DormEndNumber);
        s.DormBuilding = _dormBuildingBox.Text.Trim();
        s.DormRoom = _dormRoomBox.Text.Trim();
        if (double.TryParse(_elecThresholdBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double th) && th >= 0)
            s.ElectricityLowWarningThreshold = th;
        if (prev != (s.DormCampus, s.DormBuilding, s.DormRoom, s.DormEndNumber))
            ElectricityService.Shared.InvalidateCacheIfDormChanged();
        s.Save();
    }

    private void CheckGatewayStatus()
    {
        _ = PortalAuthService.Shared.CheckStatusAsync().ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully) return;
            var res = t.Result;
            AppEvents.InvokeOnUI(() =>
            {
                if (res.Online)
                {
                    _gatewayOnline = true;
                    string feePart = res.Fee >= 0 ? $" · 余额 {res.Fee:F2} 元" : "";
                    string ipPart = string.IsNullOrEmpty(res.Ip) ? "" : $" · {res.Ip}";
                    _gatewayStatus = $"已在线 ({res.Username}{ipPart}{feePart})";
                }
                else
                {
                    _gatewayOnline = false;
                    _gatewayStatus = PortalAuthService.Shared.LastGatewayReachable ? "未认证" : "未连接校园网";
                }
                if (_gatewayStatusDot != null)
                {
                    _gatewayStatusDot.Visibility = Visibility.Visible;
                    _gatewayStatusDot.Fill = LiquidGlassUI.FrozenBrush(_gatewayOnline == true ? ThemeManager.Shared.ColorGreen : ThemeManager.Shared.ColorOrange);
                }
                if (_gatewayStatusText != null) _gatewayStatusText.Text = _gatewayStatus;
            });
        });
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
