using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 新手引导步骤模型（1:1 复刻 macOS CampusOnboardingView.swift）。
/// </summary>
public enum OnboardingStep
{
    Welcome = 0,
    CampusNetwork,
    CasAuth,
    DormElectricity,
    Preferences,
    Finish
}

/// <summary>
/// 6 步苹果安装助理风格新手引导向导窗口。
/// </summary>
public sealed class CampusOnboardingWindow : Window
{
    private static CampusOnboardingWindow? _activeInstance;

    private readonly Action? _onOpenMain;
    private OnboardingStep _currentStep;
    private int _direction = 1;

    // 表单状态
    private string _portalUsername = string.Empty;
    private string _portalPassword = string.Empty;
    private string _casPassword = string.Empty;
    private bool _autoLoginPortal = true;

    private string _dormCampus = "宣城校区";
    private string _dormBuilding = string.Empty;
    private string _dormRoom = string.Empty;
    private string _dormEndNumber = "11";
    private string _electricityThreshold = "10";

    private bool _courseTableEnabled = true;
    private bool _hideScoreInNotification;
    private bool _powerSaverEnabled = true;
    private bool _autoCheckUpdate = true;
    private bool _showDesktopWidget = true;

    // 测试状态
    private bool _isTestingPortal;
    private string? _portalTestMessage;
    private bool _portalTestSuccess;

    private bool _isTestingElectricity;
    private string? _electricityTestMessage;
    private bool _electricityTestSuccess;

    private bool _hasCasCookie;

    // 布局引用
    private readonly Grid _rootGrid = new();
    private readonly Border _backdropGlow = new() { IsHitTestVisible = false };
    private readonly ContentControl _pageHost = new();
    private readonly Border _footerContainer = new();

    private static readonly string[] CampusOptions = { "宣城校区", "合肥翡翠湖校区", "合肥屯溪路校区" };
    private static readonly (string Code, string Title)[] EndOptions =
    {
        ("11", "南楼/南照明 (11)"),
        ("12", "南楼空调 (12)"),
        ("21", "北楼/北照明 (21)"),
        ("22", "北楼空调 (22)")
    };

    public static void ShowOnboarding(OnboardingStep startAt = OnboardingStep.Welcome, Action? onOpenMain = null)
    {
        AppEvents.InvokeOnUI(() =>
        {
            if (_activeInstance != null)
            {
                if (_activeInstance.WindowState == WindowState.Minimized)
                    _activeInstance.WindowState = WindowState.Normal;
                _activeInstance.Activate();
                return;
            }

            var win = new CampusOnboardingWindow(startAt, onOpenMain);
            _activeInstance = win;
            win.Show();
            win.Activate();
        });
    }

    private CampusOnboardingWindow(OnboardingStep startAt, Action? onOpenMain)
    {
        _currentStep = startAt;
        _onOpenMain = onOpenMain;

        Title = "欢迎使用 HFUT 校园网助手";
        Width = 680;
        Height = 560;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        ThemeManager.Shared.ApplyWindowTheme(this);
        LoadFromSettings();

        _rootGrid.Background = ThemeManager.Shared.WindowBackground;
        _rootGrid.Children.Add(_backdropGlow);

        var mainGrid = new Grid();
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _pageHost.Margin = new Thickness(42, 24, 42, 14);
        _pageHost.VerticalAlignment = VerticalAlignment.Center;
        _pageHost.RenderTransform = new TranslateTransform();
        Grid.SetRow(_pageHost, 0);
        mainGrid.Children.Add(_pageHost);

        _footerContainer.BorderBrush = ThemeManager.Shared.ContentCardBorder;
        _footerContainer.BorderThickness = new Thickness(0, 1, 0, 0);
        _footerContainer.Padding = new Thickness(28, 14, 28, 14);
        Grid.SetRow(_footerContainer, 1);
        mainGrid.Children.Add(_footerContainer);

        _rootGrid.Children.Add(mainGrid);
        Content = _rootGrid;

        AppEvents.AuthStatusUpdated += OnAuthUpdated;
        ThemeManager.Shared.ThemeChanged += OnThemeChanged;
        Closed += (_, _) =>
        {
            AppEvents.AuthStatusUpdated -= OnAuthUpdated;
            ThemeManager.Shared.ThemeChanged -= OnThemeChanged;
            if (ReferenceEquals(_activeInstance, this)) _activeInstance = null;
        };

        RenderStep(animate: false);
    }

    private void OnAuthUpdated() => AppEvents.InvokeOnUI(() =>
    {
        _hasCasCookie = !string.IsNullOrEmpty(SettingsManager.Shared.CasTgcCookie);
        if (_currentStep == OnboardingStep.CasAuth || _currentStep == OnboardingStep.Finish)
        {
            RenderStep(animate: false);
        }
    });

    private void OnThemeChanged() => AppEvents.InvokeOnUI(() =>
    {
        ThemeManager.Shared.ApplyWindowTheme(this);
        _rootGrid.Background = ThemeManager.Shared.WindowBackground;
        RenderStep(animate: false);
    });

    private Color StepAccent(OnboardingStep step) => step switch
    {
        OnboardingStep.Welcome => ThemeManager.Shared.ColorBlue,
        OnboardingStep.CampusNetwork => ThemeManager.Shared.ColorBlue,
        OnboardingStep.CasAuth => ThemeManager.Shared.ColorIndigo,
        OnboardingStep.DormElectricity => ThemeManager.Shared.ColorOrange,
        OnboardingStep.Preferences => ThemeManager.Shared.ColorTeal,
        OnboardingStep.Finish => ThemeManager.Shared.ColorGreen,
        _ => ThemeManager.Shared.ColorBlue
    };

    private string StepTitle(OnboardingStep step) => step switch
    {
        OnboardingStep.Welcome => "欢迎使用 HFUT 校园网助手",
        OnboardingStep.CampusNetwork => "连接校园网",
        OnboardingStep.CasAuth => "统一身份认证 (CAS)",
        OnboardingStep.DormElectricity => "宿舍电费与校区",
        OnboardingStep.Preferences => "个性化偏好",
        OnboardingStep.Finish => "一切准备就绪",
        _ => ""
    };

    private string StepSubtitle(OnboardingStep step) => step switch
    {
        OnboardingStep.Welcome => "一站式管理校园网、课表、成绩、电费、空教室与图书馆",
        OnboardingStep.CampusNetwork => "填写学号与校园网密码，连入校园网时自动登录网关",
        OnboardingStep.CasAuth => "用于同步课程表、成绩单、排考、一卡通与综合画像",
        OnboardingStep.DormElectricity => "绑定宿舍房间后可实时监测电费余额，并自动匹配空教室校区",
        OnboardingStep.Preferences => "按你的日常习惯定制提醒与省电策略，随时可在偏好设置修改",
        OnboardingStep.Finish => "配置已保存，点击下方按钮立即开始同步校园服务",
        _ => ""
    };

    private string StepGlyph(OnboardingStep step) => step switch
    {
        OnboardingStep.Welcome => "\uE734",
        OnboardingStep.CampusNetwork => "\uE701",
        OnboardingStep.CasAuth => "\uE8D7",
        OnboardingStep.DormElectricity => "\uE945",
        OnboardingStep.Preferences => "\uE9E9",
        OnboardingStep.Finish => "\uE73E",
        _ => "\uE734"
    };

    private static bool IsSkippable(OnboardingStep step) =>
        step is OnboardingStep.CampusNetwork or OnboardingStep.CasAuth or OnboardingStep.DormElectricity;

    private void UpdateBackdropGlow()
    {
        var accent = StepAccent(_currentStep);
        var radial = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.0),
            GradientOrigin = new Point(0.5, 0.0),
            RadiusX = 0.72,
            RadiusY = 0.68
        };
        radial.GradientStops.Add(new GradientStop(
            LiquidGlassUI.WithAlpha(accent, ThemeManager.Shared.IsDarkTheme ? (byte)42 : (byte)28), 0.0));
        radial.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
        radial.Freeze();
        _backdropGlow.Background = radial;
    }

    private void RenderStep(bool animate)
    {
        _hasCasCookie = !string.IsNullOrEmpty(SettingsManager.Shared.CasTgcCookie);
        UpdateBackdropGlow();

        _pageHost.Content = _currentStep switch
        {
            OnboardingStep.Welcome => BuildWelcomePage(),
            OnboardingStep.CampusNetwork => BuildCampusNetworkPage(),
            OnboardingStep.CasAuth => BuildCasAuthPage(),
            OnboardingStep.DormElectricity => BuildDormElectricityPage(),
            OnboardingStep.Preferences => BuildPreferencesPage(),
            OnboardingStep.Finish => BuildFinishPage(),
            _ => BuildWelcomePage()
        };

        RenderFooter();

        if (animate && !CampusMotion.ReduceMotion && _pageHost.RenderTransform is TranslateTransform tt)
        {
            var dur = new Duration(TimeSpan.FromMilliseconds(220));
            CampusMotion.AnimateDouble(_pageHost, OpacityProperty, 0.0, 1.0, dur, TimeSpan.Zero, CampusMotion.SnappyEase, v => _pageHost.Opacity = v);
            CampusMotion.AnimateDouble(tt, TranslateTransform.XProperty, _direction >= 0 ? 28.0 : -28.0, 0.0, new Duration(TimeSpan.FromMilliseconds(240)), TimeSpan.Zero, CampusMotion.SnappyEase, v => tt.X = v);
        }
    }

    // MARK: - Page 0: 欢迎页

    private UIElement BuildWelcomePage()
    {
        var root = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };

        var iconWrap = new Grid
        {
            Width = 96,
            Height = 96,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 16)
        };
        iconWrap.Children.Add(new Ellipse
        {
            Fill = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorBlue, 30))
        });

        try
        {
            var uri = new Uri("pack://application:,,,/HFUTCampusNet;component/Assets/HFUTCampusNet.ico", UriKind.Absolute);
            var decoder = BitmapDecoder.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
            iconWrap.Children.Add(new System.Windows.Controls.Image
            {
                Source = frame,
                Width = 72,
                Height = 72,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        catch
        {
            iconWrap.Children.Add(LiquidGlassUI.CreateIcon("\uE701", 40, LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue)));
        }

        root.Children.Add(iconWrap);

        root.Children.Add(new TextBlock
        {
            Text = StepTitle(OnboardingStep.Welcome),
            FontSize = 25,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeManager.Shared.TextPrimary,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });

        root.Children.Add(new TextBlock
        {
            Text = StepSubtitle(OnboardingStep.Welcome),
            FontSize = 13.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 22)
        });

        var features = new StackPanel();
        features.Children.Add(BuildFeatureRow("\uE701", ThemeManager.Shared.ColorBlue,
            "校园网与流量监控", "自动完成网关认证，实时掌握流量与余额"));
        features.Children.Add(BuildFeatureRow("\uE787", ThemeManager.Shared.ColorIndigo,
            "课表、成绩与排考", "统一身份认证后自动同步全学期教务数据"));
        features.Children.Add(BuildFeatureRow("\uE945", ThemeManager.Shared.ColorOrange,
            "电费、一卡通与自习室", "低余额预警、账单导出与空教室推荐", isLast: true));

        root.Children.Add(LiquidGlassUI.CreateGlassCard(features, cornerRadius: 20, padding: new Thickness(20)));
        return root;
    }

    private UIElement BuildFeatureRow(string glyph, Color color, string title, string desc, bool isLast = false)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, isLast ? 0 : 14) };
        var badge = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(10),
            Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(color, 36)),
            Margin = new Thickness(0, 0, 14, 0),
            Child = LiquidGlassUI.CreateIcon(glyph, 16, LiquidGlassUI.FrozenBrush(color))
        };
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        text.Children.Add(new TextBlock
        {
            Text = desc,
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 2, 0, 0)
        });
        row.Children.Add(text);
        return row;
    }

    // MARK: - Page 1: 连接校园网

    private UIElement BuildCampusNetworkPage()
    {
        var root = new StackPanel();
        root.Children.Add(BuildStepHeader(OnboardingStep.CampusNetwork));

        var form = new StackPanel();

        var userBox = CreateStyledTextBox("例如 2024xxxxxx", _portalUsername, v => _portalUsername = v);
        form.Children.Add(BuildLabeledField("学号 / 账号", userBox));

        var pwdBox = CreatePasswordInput("用于 172.18.3.3 网关与自服务系统", _portalPassword, v => _portalPassword = v);
        form.Children.Add(BuildLabeledField("校园网密码", pwdBox));

        var autoRow = new DockPanel { Margin = new Thickness(0, 4, 0, 12) };
        var sw = LiquidGlassUI.CreateToggleSwitch(_autoLoginPortal, v => _autoLoginPortal = v);
        DockPanel.SetDock(sw, Dock.Right);
        autoRow.Children.Add(sw);
        autoRow.Children.Add(new TextBlock
        {
            Text = "连接校园网时自动登录网关",
            FontSize = 12.5,
            Foreground = ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });
        form.Children.Add(autoRow);

        form.Children.Add(CreateSubtleDivider());

        var testRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 10) };
        var testBtn = LiquidGlassUI.CreateGlassButton(
            _isTestingPortal ? "登录中..." : "测试登录",
            "\uE701",
            prominent: false,
            compact: true);
        testBtn.IsEnabled = !_isTestingPortal;
        testBtn.Click += (_, _) => TestPortalLogin();
        testRow.Children.Add(testBtn);

        if (!string.IsNullOrEmpty(_portalTestMessage))
        {
            var pill = LiquidGlassUI.CreatePillBadge(
                _portalTestMessage,
                _portalTestSuccess ? ThemeManager.Shared.ColorGreen : ThemeManager.Shared.ColorOrange,
                showDot: true);
            pill.Margin = new Thickness(10, 0, 0, 0);
            testRow.Children.Add(pill);
        }
        form.Children.Add(testRow);

        var privacy = new StackPanel { Orientation = Orientation.Horizontal };
        privacy.Children.Add(LiquidGlassUI.CreateIcon("\uE72E", 11, ThemeManager.Shared.TextSecondary));
        privacy.Children.Add(new TextBlock
        {
            Text = "密码仅保存于本机，不上传任何第三方服务器",
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        form.Children.Add(privacy);

        root.Children.Add(LiquidGlassUI.CreateGlassCard(form, cornerRadius: 20, padding: new Thickness(22)));
        return root;
    }

    // MARK: - Page 2: 统一身份认证 CAS

    private UIElement BuildCasAuthPage()
    {
        var root = new StackPanel();
        root.Children.Add(BuildStepHeader(OnboardingStep.CasAuth));

        var form = new StackPanel();
        form.Children.Add(BuildLabeledField("学号 / 账号",
            CreateStyledTextBox("例如 2024xxxxxx", _portalUsername, v => _portalUsername = v)));
        form.Children.Add(BuildLabeledField("信息门户密码",
            CreatePasswordInput("cas.hfut.edu.cn 统一认证密码（与校园网密码独立）", _casPassword, v => _casPassword = v)));

        form.Children.Add(new TextBlock
        {
            Text = "用于后台自动保活与无感同步课表、成绩、排考、图书馆与一卡通。",
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 12),
            TextWrapping = TextWrapping.Wrap
        });

        form.Children.Add(CreateSubtleDivider());

        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var ssoBtn = LiquidGlassUI.CreateGlassButton("立即统一认证登录", "\uE8D7", prominent: false, compact: true);
        ssoBtn.Click += (_, _) =>
        {
            PersistAllSettings();
            UnifiedLoginWebWindow.Shared.ShowWindow();
        };
        actionRow.Children.Add(ssoBtn);

        if (_hasCasCookie)
        {
            var pill = LiquidGlassUI.CreatePillBadge("已获取统一认证会话", ThemeManager.Shared.ColorGreen, showDot: true);
            pill.Margin = new Thickness(10, 0, 0, 0);
            actionRow.Children.Add(pill);
        }
        form.Children.Add(actionRow);

        root.Children.Add(LiquidGlassUI.CreateGlassCard(form, cornerRadius: 20, padding: new Thickness(22)));
        return root;
    }

    // MARK: - Page 3: 宿舍电费与校区

    private UIElement BuildDormElectricityPage()
    {
        var root = new StackPanel();
        root.Children.Add(BuildStepHeader(OnboardingStep.DormElectricity));

        var form = new StackPanel();

        int campusIdx = Math.Max(0, Array.IndexOf(CampusOptions, _dormCampus));
        var campusSeg = LiquidGlassUI.CreateSegmentedControl(CampusOptions, campusIdx, idx =>
        {
            _dormCampus = CampusOptions[idx];
        });
        campusSeg.HorizontalAlignment = HorizontalAlignment.Left;
        form.Children.Add(BuildLabeledField("所在校区", campusSeg));

        var roomGrid = new Grid();
        roomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        roomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        roomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var bldBox = CreateStyledTextBox("楼栋，如 1", _dormBuilding, v => _dormBuilding = v);
        var rmBox = CreateStyledTextBox("房间号，如 212", _dormRoom, v => _dormRoom = v);
        Grid.SetColumn(bldBox, 0);
        Grid.SetColumn(rmBox, 2);
        roomGrid.Children.Add(bldBox);
        roomGrid.Children.Add(rmBox);
        form.Children.Add(BuildLabeledField("楼栋 / 房间号", roomGrid));

        var bottomFields = new Grid();
        bottomFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottomFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        bottomFields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(148) });

        var endCombo = new ComboBox
        {
            Height = 32,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        foreach (var opt in EndOptions)
        {
            endCombo.Items.Add(opt.Title);
        }
        int endIdx = Array.FindIndex(EndOptions, o => o.Code == _dormEndNumber);
        endCombo.SelectedIndex = endIdx >= 0 ? endIdx : 0;
        endCombo.SelectionChanged += (_, _) =>
        {
            if (endCombo.SelectedIndex >= 0 && endCombo.SelectedIndex < EndOptions.Length)
                _dormEndNumber = EndOptions[endCombo.SelectedIndex].Code;
        };
        ThemeManager.Shared.ApplyComboBoxTheme(endCombo);

        var portField = BuildLabeledField("电表端口", endCombo);
        var thField = BuildLabeledField("低电费提醒 (元)",
            CreateStyledTextBox("10", _electricityThreshold, v => _electricityThreshold = v));
        Grid.SetColumn(portField, 0);
        Grid.SetColumn(thField, 2);
        bottomFields.Children.Add(portField);
        bottomFields.Children.Add(thField);
        form.Children.Add(bottomFields);

        form.Children.Add(CreateSubtleDivider());

        var testRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var testBtn = LiquidGlassUI.CreateGlassButton(
            _isTestingElectricity ? "查询中..." : "测试查询电费",
            "\uE945",
            prominent: false,
            compact: true);
        testBtn.IsEnabled = !_isTestingElectricity;
        testBtn.Click += (_, _) => TestElectricityQuery();
        testRow.Children.Add(testBtn);

        if (!string.IsNullOrEmpty(_electricityTestMessage))
        {
            var pill = LiquidGlassUI.CreatePillBadge(
                _electricityTestMessage,
                _electricityTestSuccess ? ThemeManager.Shared.ColorGreen : ThemeManager.Shared.ColorOrange,
                showDot: true);
            pill.Margin = new Thickness(10, 0, 0, 0);
            testRow.Children.Add(pill);
        }
        form.Children.Add(testRow);

        root.Children.Add(LiquidGlassUI.CreateGlassCard(form, cornerRadius: 20, padding: new Thickness(22)));
        return root;
    }

    // MARK: - Page 4: 个性化偏好

    private UIElement BuildPreferencesPage()
    {
        var root = new StackPanel();
        root.Children.Add(BuildStepHeader(OnboardingStep.Preferences));

        var list = new StackPanel();
        list.Children.Add(BuildPrefToggleRow("\uE787", ThemeManager.Shared.ColorIndigo,
            "课表自动同步与上课提醒", "登录后自动拉取本学期课程并推送课前提醒", _courseTableEnabled, v => _courseTableEnabled = v));
        list.Children.Add(CreateSubtleDivider(42));
        list.Children.Add(BuildPrefToggleRow("\uED1A", ThemeManager.Shared.ColorPurple,
            "成绩通知中隐藏具体分数", "保护隐私，点击通知后在主窗口查看明细", _hideScoreInNotification, v => _hideScoreInNotification = v));
        list.Children.Add(CreateSubtleDivider(42));
        list.Children.Add(BuildPrefToggleRow("\uEC0A", ThemeManager.Shared.ColorGreen,
            "电池供电时启用智能省电", "使用电池时自动降低后台轮询频率", _powerSaverEnabled, v => _powerSaverEnabled = v));
        list.Children.Add(CreateSubtleDivider(42));
        list.Children.Add(BuildPrefToggleRow("\uE896", ThemeManager.Shared.ColorBlue,
            "启动后自动检查应用更新", "及时获取新功能与接口适配修复", _autoCheckUpdate, v => _autoCheckUpdate = v));
        list.Children.Add(CreateSubtleDivider(42));
        list.Children.Add(BuildPrefToggleRow("\uE737", ThemeManager.Shared.ColorOrange,
            "在桌面显示悬浮小组件", "可随时在托盘菜单或偏好设置中切换", _showDesktopWidget, v => _showDesktopWidget = v));

        root.Children.Add(LiquidGlassUI.CreateGlassCard(list, cornerRadius: 20, padding: new Thickness(18, 8, 18, 8)));
        return root;
    }

    private UIElement BuildPrefToggleRow(string glyph, Color color, string title, string subtitle, bool initial, Action<bool> onChanged)
    {
        var row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };
        var sw = LiquidGlassUI.CreateToggleSwitch(initial, onChanged);
        DockPanel.SetDock(sw, Dock.Right);
        row.Children.Add(sw);

        var badge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(color, 36)),
            Margin = new Thickness(0, 0, 12, 0),
            Child = LiquidGlassUI.CreateIcon(glyph, 13.5, LiquidGlassUI.FrozenBrush(color))
        };
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        text.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 1.5, 0, 0)
        });
        row.Children.Add(text);
        return row;
    }

    // MARK: - Page 5: 完成页

    private UIElement BuildFinishPage()
    {
        var user = _portalUsername.Trim();
        var bld = _dormBuilding.Trim();
        var room = _dormRoom.Trim();
        bool netOk = !string.IsNullOrEmpty(user) && !string.IsNullOrEmpty(_portalPassword);
        bool casOk = !string.IsNullOrEmpty(_casPassword) || _hasCasCookie;
        bool dormOk = !string.IsNullOrEmpty(bld) && !string.IsNullOrEmpty(room);

        var root = new StackPanel();
        root.Children.Add(BuildStepHeader(OnboardingStep.Finish));

        var list = new StackPanel();
        list.Children.Add(BuildSummaryRow("校园网账号",
            string.IsNullOrEmpty(user) ? "暂未填写" : $"{user} · {(string.IsNullOrEmpty(_portalPassword) ? "未填密码" : "已填密码")}",
            netOk));
        list.Children.Add(CreateSubtleDivider());
        list.Children.Add(BuildSummaryRow("统一身份认证 CAS",
            casOk ? (string.IsNullOrEmpty(_casPassword) ? "已获取统一认证会话" : "已配置信息门户密码") : "暂未填写",
            casOk));
        list.Children.Add(CreateSubtleDivider());
        list.Children.Add(BuildSummaryRow("宿舍电费",
            dormOk ? $"{_dormCampus} {bld}号楼 {room}室" : "暂未绑定",
            dormOk));
        list.Children.Add(CreateSubtleDivider());
        list.Children.Add(BuildSummaryRow("课表与省电",
            $"{(_courseTableEnabled ? "已开启课表" : "已关闭课表")} · {(_powerSaverEnabled ? "智能省电" : "标准模式")}",
            true));

        root.Children.Add(LiquidGlassUI.CreateGlassCard(list, cornerRadius: 20, padding: new Thickness(20, 10, 20, 10)));
        return root;
    }

    private UIElement BuildSummaryRow(string title, string value, bool ready)
    {
        var row = new DockPanel { Margin = new Thickness(0, 11, 0, 11) };
        var icon = LiquidGlassUI.CreateIcon(
            ready ? "\uE73E" : "\uEA3A",
            14,
            ready ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorGreen) : ThemeManager.Shared.TextMuted);
        icon.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);

        var valBlock = new TextBlock
        {
            Text = value,
            FontSize = 12.5,
            Foreground = ready ? ThemeManager.Shared.TextSecondary : ThemeManager.Shared.TextMuted,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(valBlock, Dock.Right);
        row.Children.Add(valBlock);

        row.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });
        return row;
    }

    // MARK: - 通用页头、表单与底部导航栏

    private UIElement BuildStepHeader(OnboardingStep step)
    {
        var accent = StepAccent(step);
        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 18)
        };

        var grad = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        grad.GradientStops.Add(new GradientStop(LiquidGlassUI.WithAlpha(accent, 235), 0));
        grad.GradientStops.Add(new GradientStop(LiquidGlassUI.WithAlpha(accent, 175), 1));
        grad.Freeze();

        var badge = new Border
        {
            Width = 60,
            Height = 60,
            CornerRadius = new CornerRadius(17),
            Background = grad,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12),
            Effect = new DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 5,
                Opacity = 0.28,
                Color = accent
            },
            Child = LiquidGlassUI.CreateIcon(StepGlyph(step), 25, Brushes.White)
        };
        stack.Children.Add(badge);

        stack.Children.Add(new TextBlock
        {
            Text = StepTitle(step),
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeManager.Shared.TextPrimary,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 4)
        });

        stack.Children.Add(new TextBlock
        {
            Text = StepSubtitle(step),
            FontSize = 12.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center
        });
        return stack;
    }

    private UIElement BuildLabeledField(string label, UIElement input)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 5)
        });
        stack.Children.Add(input);
        return stack;
    }

    private static UIElement CreateSubtleDivider(double leftMargin = 0) => new Border
    {
        Height = 1,
        Margin = new Thickness(leftMargin, 0, 0, 0),
        Background = ThemeManager.Shared.ContentCardBorder
    };

    private UIElement CreateStyledTextBox(string placeholder, string initial, Action<string> onChanged)
    {
        var grid = new Grid();
        var ph = new TextBlock
        {
            Text = placeholder,
            FontSize = 12.5,
            Foreground = ThemeManager.Shared.TextMuted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(11, 0, 11, 0),
            IsHitTestVisible = false,
            Visibility = string.IsNullOrEmpty(initial) ? Visibility.Visible : Visibility.Collapsed
        };
        var tb = new TextBox
        {
            Text = initial,
            Height = 32,
            FontSize = 13,
            Padding = new Thickness(10, 4, 10, 4),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        tb.TextChanged += (_, _) =>
        {
            ph.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed;
            onChanged(tb.Text);
        };
        grid.Children.Add(tb);
        grid.Children.Add(ph);
        return grid;
    }

    private UIElement CreatePasswordInput(string placeholder, string initial, Action<string> onChanged)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var inputHost = new Grid();
        var ph = new TextBlock
        {
            Text = placeholder,
            FontSize = 12.5,
            Foreground = ThemeManager.Shared.TextMuted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(11, 0, 32, 0),
            IsHitTestVisible = false,
            Visibility = string.IsNullOrEmpty(initial) ? Visibility.Visible : Visibility.Collapsed
        };

        var pwdBox = new PasswordBox
        {
            Password = initial,
            Height = 32,
            FontSize = 13,
            Padding = new Thickness(10, 4, 10, 4),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var plainBox = new TextBox
        {
            Text = initial,
            Height = 32,
            FontSize = 13,
            Padding = new Thickness(10, 4, 10, 4),
            VerticalContentAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };

        bool revealed = false;
        pwdBox.PasswordChanged += (_, _) =>
        {
            if (revealed) return;
            ph.Visibility = string.IsNullOrEmpty(pwdBox.Password) ? Visibility.Visible : Visibility.Collapsed;
            onChanged(pwdBox.Password);
        };
        plainBox.TextChanged += (_, _) =>
        {
            if (!revealed) return;
            ph.Visibility = string.IsNullOrEmpty(plainBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            onChanged(plainBox.Text);
        };

        inputHost.Children.Add(pwdBox);
        inputHost.Children.Add(plainBox);
        inputHost.Children.Add(ph);

        var eyeBtn = new Button
        {
            Content = LiquidGlassUI.CreateIcon("\uE7B3", 13, ThemeManager.Shared.TextSecondary),
            Width = 30,
            Height = 30,
            Margin = new Thickness(6, 0, 0, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = "显示/隐藏密码"
        };
        var tpl = new ControlTemplate(typeof(Button));
        tpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        eyeBtn.Template = tpl;

        eyeBtn.Click += (_, _) =>
        {
            revealed = !revealed;
            if (revealed)
            {
                plainBox.Text = pwdBox.Password;
                pwdBox.Visibility = Visibility.Collapsed;
                plainBox.Visibility = Visibility.Visible;
                eyeBtn.Content = LiquidGlassUI.CreateIcon("\uED1A", 13, ThemeManager.Shared.TextSecondary);
            }
            else
            {
                pwdBox.Password = plainBox.Text;
                plainBox.Visibility = Visibility.Collapsed;
                pwdBox.Visibility = Visibility.Visible;
                eyeBtn.Content = LiquidGlassUI.CreateIcon("\uE7B3", 13, ThemeManager.Shared.TextSecondary);
            }
        };

        Grid.SetColumn(inputHost, 0);
        Grid.SetColumn(eyeBtn, 1);
        grid.Children.Add(inputHost);
        grid.Children.Add(eyeBtn);
        return grid;
    }

    private void RenderFooter()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });

        // 左侧按钮
        if (_currentStep == OnboardingStep.Welcome)
        {
            var laterBtn = LiquidGlassUI.CreateLinkButton("稍后配置");
            laterBtn.Content = new TextBlock
            {
                Text = "稍后配置",
                FontSize = 12.5,
                Foreground = ThemeManager.Shared.TextSecondary
            };
            laterBtn.HorizontalAlignment = HorizontalAlignment.Left;
            laterBtn.Click += (_, _) =>
            {
                SettingsManager.Shared.HasCompletedOnboarding = true;
                SettingsManager.Shared.Save();
                Close();
                _onOpenMain?.Invoke();
            };
            Grid.SetColumn(laterBtn, 0);
            grid.Children.Add(laterBtn);
        }
        else
        {
            var backBtn = LiquidGlassUI.CreateGlassButton("上一步", "\uE76B", prominent: false, compact: true);
            backBtn.HorizontalAlignment = HorizontalAlignment.Left;
            backBtn.Click += (_, _) => NavigateTo(_currentStep - 1);
            Grid.SetColumn(backBtn, 0);
            grid.Children.Add(backBtn);
        }

        // 中央圆点指示器
        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var accent = StepAccent(_currentStep);
        foreach (OnboardingStep step in Enum.GetValues<OnboardingStep>())
        {
            bool isCurrent = step == _currentStep;
            bool isDone = step < _currentStep;
            var dot = new Border
            {
                Width = isCurrent ? 22 : 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Margin = new Thickness(3.5, 0, 3.5, 0),
                Background = isCurrent
                    ? LiquidGlassUI.FrozenBrush(accent)
                    : (isDone
                        ? LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(accent, 100))
                        : ThemeManager.Shared.PillBackground),
                Cursor = isDone ? Cursors.Hand : Cursors.Arrow
            };
            if (isDone)
            {
                var target = step;
                dot.MouseLeftButtonUp += (_, _) => NavigateTo(target);
            }
            dots.Children.Add(dot);
        }
        Grid.SetColumn(dots, 1);
        grid.Children.Add(dots);

        // 右侧跳过 + 主按钮
        var rightStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (IsSkippable(_currentStep))
        {
            var skipBtn = LiquidGlassUI.CreateLinkButton("跳过");
            skipBtn.Content = new TextBlock
            {
                Text = "跳过",
                FontSize = 12.5,
                Foreground = ThemeManager.Shared.TextSecondary
            };
            skipBtn.Margin = new Thickness(0, 0, 12, 0);
            skipBtn.Click += (_, _) => NavigateTo(_currentStep + 1);
            rightStack.Children.Add(skipBtn);
        }

        string primaryTitle = _currentStep switch
        {
            OnboardingStep.Welcome => "开始配置",
            OnboardingStep.Finish => "开始使用",
            _ => "继续"
        };
        var nextBtn = LiquidGlassUI.CreateGlassButton(primaryTitle, prominent: true, compact: true);
        nextBtn.Padding = new Thickness(16, 6, 16, 6);
        nextBtn.IsDefault = true;
        nextBtn.Click += (_, _) =>
        {
            if (_currentStep == OnboardingStep.Finish)
                CompleteOnboarding();
            else
                NavigateTo(_currentStep + 1);
        };
        rightStack.Children.Add(nextBtn);
        Grid.SetColumn(rightStack, 2);
        grid.Children.Add(rightStack);

        _footerContainer.Child = grid;
    }

    private void NavigateTo(OnboardingStep target)
    {
        if (target < OnboardingStep.Welcome || target > OnboardingStep.Finish) return;
        PersistAllSettings();
        _direction = target >= _currentStep ? 1 : -1;
        _currentStep = target;
        RenderStep(animate: true);
    }

    private void LoadFromSettings()
    {
        var s = SettingsManager.Shared;
        _portalUsername = s.PortalUsername;
        _portalPassword = s.PortalPassword;
        _casPassword = s.CasPassword;
        _autoLoginPortal = s.AutoLoginPortal;

        if (CampusOptions.Contains(s.DormCampus))
            _dormCampus = s.DormCampus;
        else if (s.DormCampus.Contains("屯溪路", StringComparison.Ordinal))
            _dormCampus = "合肥屯溪路校区";
        else if (s.DormCampus.Contains("翡翠湖", StringComparison.Ordinal) || s.DormCampus.Contains("合肥", StringComparison.Ordinal))
            _dormCampus = "合肥翡翠湖校区";
        else
            _dormCampus = "宣城校区";

        _dormBuilding = s.DormBuilding;
        _dormRoom = s.DormRoom;
        _dormEndNumber = string.IsNullOrEmpty(s.DormEndNumber) ? "11" : s.DormEndNumber;
        _electricityThreshold = s.ElectricityLowWarningThreshold.ToString("F0", CultureInfo.InvariantCulture);

        _courseTableEnabled = s.CourseTableEnabled;
        _hideScoreInNotification = s.HideScoreInNotification;
        _powerSaverEnabled = s.PowerSaverEnabled;
        _autoCheckUpdate = s.AutoCheckUpdate;
        _showDesktopWidget = s.ShowDesktopWidget;
        _hasCasCookie = !string.IsNullOrEmpty(s.CasTgcCookie);
    }

    private void PersistAllSettings()
    {
        var s = SettingsManager.Shared;
        var prevDorm = (s.DormCampus, s.DormBuilding, s.DormRoom, s.DormEndNumber);
        var prevUsername = (s.PortalUsername ?? string.Empty).Trim();
        var newUsername = _portalUsername.Trim();

        s.PortalUsername = newUsername;
        if (!string.IsNullOrEmpty(prevUsername) && !string.Equals(prevUsername, newUsername, StringComparison.OrdinalIgnoreCase))
        {
            SettingsWindow.InvalidateAccountScopedData();
        }
        s.PortalPassword = _portalPassword;
        s.CasPassword = _casPassword;
        s.AutoLoginPortal = _autoLoginPortal;

        s.DormCampus = _dormCampus;
        s.DormBuilding = _dormBuilding.Trim();
        s.DormRoom = _dormRoom.Trim();
        s.DormEndNumber = _dormEndNumber;
        if (double.TryParse(_electricityThreshold.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double th) && th >= 0)
        {
            s.ElectricityLowWarningThreshold = th;
        }
        if (prevDorm != (s.DormCampus, s.DormBuilding, s.DormRoom, s.DormEndNumber))
        {
            ElectricityService.Shared.InvalidateCacheIfDormChanged();
        }

        s.CourseTableEnabled = _courseTableEnabled;
        s.HideScoreInNotification = _hideScoreInNotification;
        s.PowerSaverEnabled = _powerSaverEnabled;
        s.AutoCheckUpdate = _autoCheckUpdate;
        s.Save();
    }

    private void TestPortalLogin()
    {
        PersistAllSettings();
        if (string.IsNullOrWhiteSpace(_portalUsername) || string.IsNullOrEmpty(_portalPassword))
        {
            _portalTestSuccess = false;
            _portalTestMessage = "请先填写学号与校园网密码";
            RenderStep(animate: false);
            return;
        }

        _isTestingPortal = true;
        _portalTestMessage = null;
        RenderStep(animate: false);

        PortalAuthService.Shared.Login(_portalUsername.Trim(), _portalPassword, (ok, msg) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                if (!ReferenceEquals(_activeInstance, this)) return;
                _isTestingPortal = false;
                _portalTestSuccess = ok;
                _portalTestMessage = string.IsNullOrWhiteSpace(msg)
                    ? (ok ? "校园网网关登录成功" : "登录失败，请检查账号或网络")
                    : msg;
                RenderStep(animate: false);
            });
        });
    }

    private void TestElectricityQuery()
    {
        PersistAllSettings();
        if (string.IsNullOrWhiteSpace(_dormBuilding) || string.IsNullOrWhiteSpace(_dormRoom))
        {
            _electricityTestSuccess = false;
            _electricityTestMessage = "请先填写楼栋与房间号";
            RenderStep(animate: false);
            return;
        }

        _isTestingElectricity = true;
        _electricityTestMessage = null;
        RenderStep(animate: false);

        ElectricityService.Shared.FetchData((data, err) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                if (!ReferenceEquals(_activeInstance, this)) return;
                _isTestingElectricity = false;
                if (data != null && data.IsSuccess)
                {
                    _electricityTestSuccess = true;
                    _electricityTestMessage = $"余额 {data.DisplayBalance} · {data.DisplayPower}";
                }
                else
                {
                    _electricityTestSuccess = false;
                    _electricityTestMessage = err ?? "查询失败，请检查配置或先统一认证";
                }
                RenderStep(animate: false);
            });
        });
    }

    private void CompleteOnboarding()
    {
        PersistAllSettings();
        SettingsManager.Shared.HasCompletedOnboarding = true;
        SettingsManager.Shared.Save();

        if (_showDesktopWidget != SettingsManager.Shared.ShowDesktopWidget)
        {
            DesktopWidgetWindow.Shared.SetWidgetVisible(_showDesktopWidget);
        }

        bool shouldLoginPortal = _autoLoginPortal
            && !string.IsNullOrWhiteSpace(_portalUsername)
            && !string.IsNullOrEmpty(_portalPassword);

        CampusAppStore.Shared.SyncAllSnapshots();
        CampusAppStore.Shared.RefreshAll();
        if (shouldLoginPortal)
        {
            CampusAppStore.Shared.LoginPortal();
        }

        Close();
        _onOpenMain?.Invoke();
    }
}
