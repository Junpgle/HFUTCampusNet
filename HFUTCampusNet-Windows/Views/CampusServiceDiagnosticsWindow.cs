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
/// 全服务连接诊断窗口（1:1 复刻 macOS CampusServiceDiagnosticsSheet）。
/// </summary>
public sealed class CampusServiceDiagnosticsWindow : Window
{
    private static CampusServiceDiagnosticsWindow? _activeInstance;

    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private int _scopeMode; // 0: 当前模块, 1: 全部服务
    private readonly Dictionary<CampusDiagnosticServiceID, CampusDiagnosticItemResult> _results = new();

    private readonly Grid _rootGrid = new();
    private readonly DockPanel _headerPanel = new();
    private readonly Grid _summaryGrid = new();
    private readonly StackPanel _listStack = new();

    private bool HasFilteredScope =>
        _store.DiagnosticsFocusServices.Count < CampusDiagnosticServiceExtensions.AllCases.Length;

    private List<CampusDiagnosticServiceID> DisplayedServices =>
        HasFilteredScope && _scopeMode == 0
            ? _store.DiagnosticsFocusServices
            : CampusDiagnosticServiceExtensions.AllCases.ToList();

    private List<CampusDiagnosticItemResult> DisplayedResults =>
        DisplayedServices.Select(id => _results.TryGetValue(id, out var r)
            ? r
            : new CampusDiagnosticItemResult { Id = id }).ToList();

    private bool IsAnyChecking => DisplayedResults.Any(r => r.Status == DiagnosticHealthStatus.Checking);

    public static void ShowDiagnostics(Window? owner = null)
    {
        AppEvents.InvokeOnUI(() =>
        {
            if (_activeInstance != null)
            {
                _activeInstance.ResetScopeAndRun();
                if (_activeInstance.WindowState == WindowState.Minimized)
                    _activeInstance.WindowState = WindowState.Normal;
                _activeInstance.Activate();
                return;
            }

            var win = new CampusServiceDiagnosticsWindow(owner);
            _activeInstance = win;
            win.Show();
            win.Activate();
        });
    }

    private CampusServiceDiagnosticsWindow(Window? owner)
    {
        Title = "服务连接诊断";
        Width = 720;
        Height = 580;
        MinWidth = 640;
        MinHeight = 480;
        WindowStartupLocation = owner != null && owner.IsVisible
            ? WindowStartupLocation.CenterOwner
            : WindowStartupLocation.CenterScreen;
        if (owner != null && owner.IsVisible) Owner = owner;

        ThemeManager.Shared.ApplyWindowTheme(this);

        _rootGrid.Children.Add(LiquidGlassUI.CreateAmbientBackground());

        var mainLayout = new Grid { Margin = new Thickness(20) };
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _headerPanel.Margin = new Thickness(0, 0, 0, 14);
        Grid.SetRow(_headerPanel, 0);
        mainLayout.Children.Add(_headerPanel);

        _summaryGrid.Margin = new Thickness(0, 0, 0, 14);
        Grid.SetRow(_summaryGrid, 1);
        mainLayout.Children.Add(_summaryGrid);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _listStack
        };
        Grid.SetRow(scroll, 2);
        mainLayout.Children.Add(scroll);

        _rootGrid.Children.Add(mainLayout);
        Content = _rootGrid;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };

        ThemeManager.Shared.ThemeChanged += OnThemeChanged;
        Closed += (_, _) =>
        {
            ThemeManager.Shared.ThemeChanged -= OnThemeChanged;
            if (ReferenceEquals(_activeInstance, this)) _activeInstance = null;
        };

        ResetScopeAndRun();
    }

    private void OnThemeChanged() => AppEvents.InvokeOnUI(() =>
    {
        if (!ReferenceEquals(_activeInstance, this)) return;
        ThemeManager.Shared.ApplyWindowTheme(this);
        _rootGrid.Children.RemoveAt(0);
        _rootGrid.Children.Insert(0, LiquidGlassUI.CreateAmbientBackground());
        RenderUI();
    });

    private void ResetScopeAndRun()
    {
        _scopeMode = HasFilteredScope ? 0 : 1;
        RenderUI();
        RunDiagnostics(DisplayedServices);
    }

    private void RenderUI()
    {
        RenderHeader();
        RenderSummary();
        RenderList();
    }

    private void RenderHeader()
    {
        _headerPanel.Children.Clear();
        _headerPanel.LastChildFill = false;

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "服务连接诊断",
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = HasFilteredScope && _scopeMode == 0
                ? $"范围：{_store.DiagnosticsScopeTitle}相关服务"
                : $"范围：全部 {CampusDiagnosticServiceExtensions.AllCases.Length} 项校园服务",
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 2, 0, 0)
        });
        DockPanel.SetDock(titleStack, Dock.Left);
        _headerPanel.Children.Add(titleStack);

        if (HasFilteredScope)
        {
            var seg = LiquidGlassUI.CreateSegmentedControl(
                new[] { _store.DiagnosticsScopeTitle, $"全部服务 ({CampusDiagnosticServiceExtensions.AllCases.Length})" },
                _scopeMode,
                idx =>
                {
                    _scopeMode = idx;
                    var pending = DisplayedServices
                        .Where(id => !_results.TryGetValue(id, out var r) || r.Status == DiagnosticHealthStatus.Idle)
                        .ToList();
                    RenderUI();
                    if (pending.Count > 0) RunDiagnostics(pending);
                });
            seg.Margin = new Thickness(14, 0, 0, 0);
            DockPanel.SetDock(seg, Dock.Left);
            _headerPanel.Children.Add(seg);
        }

        var actionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        var copyBtn = LiquidGlassUI.CreateGlassButton("复制报告", "\uE8C8", prominent: false, compact: true);
        copyBtn.Margin = new Thickness(0, 0, 8, 0);
        copyBtn.Click += (_, _) =>
        {
            var report = CampusDiagnosticsRunner.BuildPlainTextReport(DisplayedResults);
            try
            {
                System.Windows.Clipboard.SetText(report);
                _store.ShowToast("已复制脱敏诊断报告到剪贴板");
            }
            catch (Exception ex)
            {
                _store.ShowToast($"复制失败：{ex.Message}", isError: true);
            }
        };
        actionRow.Children.Add(copyBtn);

        bool checking = IsAnyChecking;
        var rerunBtn = LiquidGlassUI.CreateGlassButton(
            checking ? "诊断中..." : "重新诊断",
            "\uE72C",
            prominent: true,
            compact: true);
        rerunBtn.IsEnabled = !checking;
        rerunBtn.Margin = new Thickness(0, 0, 8, 0);
        rerunBtn.Click += (_, _) => RunDiagnostics(DisplayedServices);
        actionRow.Children.Add(rerunBtn);

        var doneBtn = LiquidGlassUI.CreateGlassButton("完成", prominent: false, compact: true);
        doneBtn.Click += (_, _) => Close();
        actionRow.Children.Add(doneBtn);

        DockPanel.SetDock(actionRow, Dock.Right);
        _headerPanel.Children.Add(actionRow);
    }

    private void RenderSummary()
    {
        _summaryGrid.Children.Clear();
        _summaryGrid.ColumnDefinitions.Clear();

        var items = DisplayedResults;
        int healthy = items.Count(r => r.Status == DiagnosticHealthStatus.Healthy);
        int warning = items.Count(r => r.Status == DiagnosticHealthStatus.Warning);
        int failed = items.Count(r => r.Status == DiagnosticHealthStatus.Failed);
        var latencies = items.Where(r => r.LatencyMs.HasValue).Select(r => r.LatencyMs!.Value).ToList();
        string avgText = latencies.Count > 0 ? $"{latencies.Sum() / latencies.Count} ms" : "--";

        var kpis = new[]
        {
            ("连接正常", healthy.ToString(), ThemeManager.Shared.ColorGreen),
            ("待认证/配置", warning.ToString(), ThemeManager.Shared.ColorOrange),
            ("连接异常", failed.ToString(), ThemeManager.Shared.ColorRed),
            ("平均延迟", avgText, ThemeManager.Shared.ColorBlue)
        };

        for (int i = 0; i < kpis.Length; i++)
        {
            _summaryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var card = LiquidGlassUI.CreateKpiCard(kpis[i].Item1, kpis[i].Item2, kpis[i].Item3);
            card.Margin = new Thickness(i == 0 ? 0 : 5, 0, i == kpis.Length - 1 ? 0 : 5, 0);
            Grid.SetColumn(card, i);
            _summaryGrid.Children.Add(card);
        }
    }

    private void RenderList()
    {
        _listStack.Children.Clear();

        foreach (var item in DisplayedResults)
        {
            var row = BuildDiagnosticRow(item);
            row.Margin = new Thickness(0, 0, 0, 9);
            _listStack.Children.Add(row);
        }
    }

    private Border BuildDiagnosticRow(CampusDiagnosticItemResult item)
    {
        var (statusColor, statusText) = item.Status switch
        {
            DiagnosticHealthStatus.Healthy => (ThemeManager.Shared.ColorGreen, "正常"),
            DiagnosticHealthStatus.Warning => (ThemeManager.Shared.ColorOrange, "待处理"),
            DiagnosticHealthStatus.Failed => (ThemeManager.Shared.ColorRed, "异常"),
            DiagnosticHealthStatus.Checking => (ThemeManager.Shared.ColorBlue, "检测中"),
            _ => (Color.FromRgb(142, 142, 147), "未检测")
        };

        var outer = new StackPanel();

        var topRow = new DockPanel { LastChildFill = true };

        // 右侧状态标签与重试按钮
        var rightStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (item.HttpStatusCode.HasValue)
        {
            var codePill = LiquidGlassUI.ApplyCapsuleRadius(new Border
            {
                Padding = new Thickness(8, 2.5, 8, 2.5),
                Background = ThemeManager.Shared.PillBackground,
                Margin = new Thickness(0, 0, 6, 0),
                Child = new TextBlock
                {
                    Text = $"HTTP {item.HttpStatusCode.Value}",
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextSecondary
                }
            }, initialRadius: 9);
            rightStack.Children.Add(codePill);
        }

        if (item.LatencyMs.HasValue)
        {
            var msPill = LiquidGlassUI.ApplyCapsuleRadius(new Border
            {
                Padding = new Thickness(8, 2.5, 8, 2.5),
                Background = ThemeManager.Shared.PillBackground,
                Margin = new Thickness(0, 0, 6, 0),
                Child = new TextBlock
                {
                    Text = $"{item.LatencyMs.Value} ms",
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Shared.TextSecondary
                }
            }, initialRadius: 9);
            rightStack.Children.Add(msPill);
        }

        var badge = LiquidGlassUI.CreatePillBadge(statusText, statusColor, showDot: true);
        badge.Margin = new Thickness(0, 0, 8, 0);
        rightStack.Children.Add(badge);

        var retryBtn = LiquidGlassUI.CreateGlassButton("", "\uE72C", prominent: false, compact: true);
        retryBtn.Padding = new Thickness(6, 4, 6, 4);
        retryBtn.ToolTip = "重新诊断该服务";
        retryBtn.IsEnabled = item.Status != DiagnosticHealthStatus.Checking;
        var serviceId = item.Id;
        retryBtn.Click += (_, _) => RunDiagnostics(new[] { serviceId });
        rightStack.Children.Add(retryBtn);

        DockPanel.SetDock(rightStack, Dock.Right);
        topRow.Children.Add(rightStack);

        // 左侧图标徽章 + 名称与域名
        var accent = item.Id.AccentColor();
        var iconBox = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(9),
            Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(accent, ThemeManager.Shared.IsDarkTheme ? (byte)46 : (byte)32)),
            Margin = new Thickness(0, 0, 12, 0),
            Child = LiquidGlassUI.CreateIcon(item.Id.IconGlyph(), 14, LiquidGlassUI.FrozenBrush(accent))
        };
        DockPanel.SetDock(iconBox, Dock.Left);
        topRow.Children.Add(iconBox);

        var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        infoStack.Children.Add(new TextBlock
        {
            Text = item.Id.DisplayName(),
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        });
        infoStack.Children.Add(new TextBlock
        {
            Text = item.Id.HostDisplay(),
            FontSize = 11,
            FontFamily = new FontFamily("Consolas, Courier New"),
            Foreground = ThemeManager.Shared.TextMuted,
            Margin = new Thickness(0, 1, 0, 0)
        });
        topRow.Children.Add(infoStack);

        outer.Children.Add(topRow);

        // 下行：诊断摘要与快捷修复
        var bottomRow = new DockPanel
        {
            Margin = new Thickness(44, 7, 0, 0),
            LastChildFill = true
        };

        if (item.QuickFix != DiagnosticQuickFix.None)
        {
            var fixBtn = LiquidGlassUI.CreateGlassButton(item.QuickFix.ButtonTitle(), prominent: false, compact: true);
            var fix = item.QuickFix;
            fixBtn.Margin = new Thickness(10, 0, 0, 0);
            fixBtn.Click += (_, _) => PerformQuickFix(fix);
            DockPanel.SetDock(fixBtn, Dock.Right);
            bottomRow.Children.Add(fixBtn);
        }

        bottomRow.Children.Add(new TextBlock
        {
            Text = item.Summary,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = item.Status == DiagnosticHealthStatus.Failed
                ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorRed)
                : ThemeManager.Shared.TextSecondary
        });

        outer.Children.Add(bottomRow);
        return LiquidGlassUI.CreateContentCard(outer, cornerRadius: 14, padding: new Thickness(14, 11, 14, 11));
    }

    private void RunDiagnostics(IReadOnlyList<CampusDiagnosticServiceID> services)
    {
        foreach (var svc in services)
        {
            _results[svc] = new CampusDiagnosticItemResult
            {
                Id = svc,
                Status = DiagnosticHealthStatus.Checking,
                Summary = "正在探测连接与会话状态..."
            };
        }
        RenderUI();

        foreach (var svc in services)
        {
            var currentSvc = svc;
            _ = CampusDiagnosticsRunner.Shared.DiagnoseAsync(currentSvc).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    AppEvents.InvokeOnUI(() =>
                    {
                        if (!ReferenceEquals(_activeInstance, this)) return;
                        _results[currentSvc] = t.Result;
                        RenderUI();
                    });
                }
            });
        }
    }

    private void PerformQuickFix(DiagnosticQuickFix fix)
    {
        switch (fix)
        {
            case DiagnosticQuickFix.LoginPortal:
                _store.LoginPortal();
                break;
            case DiagnosticQuickFix.RefreshSelfService:
                CampusNetworkClient.Shared.FetchData();
                _store.ShowToast("正在刷新校园网自服务会话...");
                break;
            case DiagnosticQuickFix.OpenUnifiedSSO:
                Close();
                _store.OpenUnifiedSSO();
                break;
            case DiagnosticQuickFix.OpenSettings:
                Close();
                _store.OpenSettings();
                break;
        }
    }
}
