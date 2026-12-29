using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HFUTCampusNet;

/// <summary>
/// 一卡通账单导出对话框，对应 macOS CampusCardExportDialog。
/// 支持日期区间、商户关键词、消费场景、收支方向筛选与三种导出格式，附实时统计预览。
/// </summary>
public sealed class CampusCardExportDialog
{
    private readonly Window _window;
    private readonly IReadOnlyList<CampusCardTransaction> _transactions;
    private readonly CampusCardData? _cardData;

    private readonly TextBox _startBox = new();
    private readonly TextBox _endBox = new();
    private readonly TextBox _keywordBox = new();
    private readonly ComboBox _sceneCombo = new();
    private readonly ComboBox _directionCombo = new();
    private readonly ComboBox _formatCombo = new();
    private readonly CheckBox _neutralCheck = new();
    private readonly CheckBox _syncBalanceCheck = new();
    private readonly TextBlock _summaryText = new();
    private Button _cancelBtn = null!;
    private Button _cloudSyncBtn = null!;
    private Button _exportBtn = null!;
    private bool _isSyncing;

    public CampusCardExportDialog(Window? owner, IReadOnlyList<CampusCardTransaction> transactions, CampusCardData? cardData)
    {
        _transactions = transactions;
        _cardData = cardData;

        _window = new Window
        {
            Title = "导出一卡通账单",
            Width = 520,
            SizeToContent = SizeToContent.Height,
            // 从托盘直接打开时没有 Owner，居中到屏幕，否则 WPF 会把它甩到左上角
            WindowStartupLocation = owner != null
                ? WindowStartupLocation.CenterOwner
                : WindowStartupLocation.CenterScreen,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            Background = ThemeManager.Shared.WindowBackground,
            Foreground = ThemeManager.Shared.TextPrimary
        };
        ThemeManager.Shared.ApplyWindowTheme(_window);
        _window.Closing += (_, e) =>
        {
            if (_isSyncing) e.Cancel = true;
        };

        var root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        root.Children.Add(new TextBlock
        {
            Text = "按需筛选后导出明细。微信兼容格式可直接导入微信/支付宝账单分析工具。",
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        });

        // 日期区间
        var dateRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        dateRow.Children.Add(FieldLabel("日期区间："));
        _startBox.Width = 96;
        _startBox.Height = 28;
        _startBox.VerticalContentAlignment = VerticalAlignment.Center;
        _startBox.ToolTip = "起始日期，格式 yyyy-MM-dd，留空表示不限";
        dateRow.Children.Add(_startBox);
        dateRow.Children.Add(new TextBlock
        {
            Text = " 至 ",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ThemeManager.Shared.TextSecondary
        });
        _endBox.Width = 96;
        _endBox.Height = 28;
        _endBox.VerticalContentAlignment = VerticalAlignment.Center;
        _endBox.ToolTip = "结束日期，格式 yyyy-MM-dd，留空表示不限";
        dateRow.Children.Add(_endBox);
        root.Children.Add(dateRow);

        // 商户关键词
        var keywordRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        keywordRow.Children.Add(FieldLabel("商户关键词："));
        _keywordBox.Width = 212;
        _keywordBox.Height = 28;
        _keywordBox.VerticalContentAlignment = VerticalAlignment.Center;
        _keywordBox.ToolTip = "模糊匹配商户名、交易类型、消费场景与单号，留空表示不限";
        keywordRow.Children.Add(_keywordBox);
        root.Children.Add(keywordRow);

        // 消费场景
        var sceneRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        sceneRow.Children.Add(FieldLabel("消费场景："));
        _sceneCombo.Width = 212;
        _sceneCombo.Height = 28;
        _sceneCombo.Items.Add("全部分类");
        foreach (var tag in CampusCardBillExporter.AvailableSceneTags(_transactions))
        {
            _sceneCombo.Items.Add(tag);
        }
        _sceneCombo.SelectedIndex = 0;
        ThemeManager.Shared.ApplyComboBoxTheme(_sceneCombo);
        sceneRow.Children.Add(_sceneCombo);
        root.Children.Add(sceneRow);

        // 收支方向
        var dirRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        dirRow.Children.Add(FieldLabel("收支方向："));
        _directionCombo.Width = 212;
        _directionCombo.Height = 28;
        foreach (CampusCardBillDirection d in Enum.GetValues<CampusCardBillDirection>())
        {
            _directionCombo.Items.Add(d.DisplayName());
        }
        _directionCombo.SelectedIndex = 0;
        ThemeManager.Shared.ApplyComboBoxTheme(_directionCombo);
        dirRow.Children.Add(_directionCombo);
        root.Children.Add(dirRow);

        // 导出格式
        var fmtRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        fmtRow.Children.Add(FieldLabel("导出格式："));
        _formatCombo.Width = 212;
        _formatCombo.Height = 28;
        foreach (CampusCardBillFormat f in Enum.GetValues<CampusCardBillFormat>())
        {
            _formatCombo.Items.Add(f.DisplayName());
        }
        _formatCombo.SelectedIndex = 0;
        ThemeManager.Shared.ApplyComboBoxTheme(_formatCombo);
        fmtRow.Children.Add(_formatCombo);
        root.Children.Add(fmtRow);

        // 圈存口径
        _neutralCheck.Content = "圈存充值计为「不计收支」（微信账单口径）";
        _neutralCheck.IsChecked = true;
        _neutralCheck.FontSize = 12;
        _neutralCheck.Margin = new Thickness(76, 0, 0, 8);
        root.Children.Add(_neutralCheck);

        // 云同步余额快照
        _syncBalanceCheck.Content = $"云同步时更新 CountDownTodo「{SettingsManager.Shared.CdtAccountName}」余额";
        _syncBalanceCheck.IsChecked = SettingsManager.Shared.CdtSyncBalanceSnapshot;
        _syncBalanceCheck.FontSize = 12;
        _syncBalanceCheck.Margin = new Thickness(76, 0, 0, 14);
        root.Children.Add(_syncBalanceCheck);

        // 统计预览
        var summaryBorder = new Border
        {
            Background = ThemeManager.Shared.CardBackground,
            BorderBrush = ThemeManager.Shared.CardBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 16)
        };
        _summaryText.FontSize = 12;
        _summaryText.TextWrapping = TextWrapping.Wrap;
        _summaryText.LineHeight = 20;
        summaryBorder.Child = _summaryText;
        root.Children.Add(summaryBorder);

        // 按钮
        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _cancelBtn = new Button
        {
            Content = "取消",
            Width = 76,
            Height = 28,
            FontSize = 12,
            Cursor = Cursors.Hand,
            Background = ThemeManager.Shared.ControlBackground,
            Foreground = ThemeManager.Shared.TextPrimary,
            BorderBrush = ThemeManager.Shared.ControlBorderBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 8, 0)
        };
        _cancelBtn.Click += (_, _) => _window.Close();
        btnRow.Children.Add(_cancelBtn);

        _cloudSyncBtn = new Button
        {
            Content = "同步到 CountDownTodo",
            Width = 152,
            Height = 28,
            FontSize = 12,
            Cursor = Cursors.Hand,
            Background = ThemeManager.Shared.ControlBackground,
            Foreground = ThemeManager.Shared.TextPrimary,
            BorderBrush = ThemeManager.Shared.ControlBorderBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 8, 0)
        };
        _cloudSyncBtn.Click += async (_, _) => await DoCloudSyncAsync();
        btnRow.Children.Add(_cloudSyncBtn);

        _exportBtn = new Button
        {
            Content = "导出...",
            Width = 88,
            Height = 28,
            FontSize = 12,
            Cursor = Cursors.Hand,
            Background = ThemeManager.Shared.Accent,
            Foreground = Brushes.White,
            BorderBrush = ThemeManager.Shared.Accent,
            BorderThickness = new Thickness(1)
        };
        _exportBtn.Click += (_, _) => DoExport();
        btnRow.Children.Add(_exportBtn);
        root.Children.Add(btnRow);

        _window.Content = root;

        // 任一条件变化都刷新预览
        _startBox.TextChanged += (_, _) => RefreshPreview();
        _endBox.TextChanged += (_, _) => RefreshPreview();
        _keywordBox.TextChanged += (_, _) => RefreshPreview();
        _sceneCombo.SelectionChanged += (_, _) => RefreshPreview();
        _directionCombo.SelectionChanged += (_, _) => RefreshPreview();
        _formatCombo.SelectionChanged += (_, _) => RefreshPreview();
        _neutralCheck.Checked += (_, _) => RefreshPreview();
        _neutralCheck.Unchecked += (_, _) => RefreshPreview();

        RefreshPreview();
    }

    public void Show()
    {
        _window.ShowDialog();
    }

    private static TextBlock FieldLabel(string text) => new()
    {
        Text = text,
        Width = 76,
        VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Right,
        FontSize = 12
    };

    private CampusCardBillFilter BuildFilter() => new()
    {
        StartDateString = NormalizeDate(_startBox.Text),
        EndDateString = NormalizeDate(_endBox.Text),
        MerchantKeyword = _keywordBox.Text ?? string.Empty,
        SceneTag = _sceneCombo.SelectedItem as string,
        Direction = (CampusCardBillDirection)Math.Max(0, _directionCombo.SelectedIndex)
    };

    private CampusCardBillFormat CurrentFormat =>
        (CampusCardBillFormat)Math.Max(0, _formatCombo.SelectedIndex);

    private static string? NormalizeDate(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        return text.Length == 0 ? null : text;
    }

    private void RefreshPreview()
    {
        var filter = BuildFilter();
        var filtered = filter.Apply(_transactions);
        var summary = CampusCardBillExporter.Summarize(filtered, _neutralCheck.IsChecked == true);

        if (filtered.Count == 0)
        {
            _summaryText.Text = "当前筛选条件下没有匹配的交易记录。";
            _summaryText.Foreground = ThemeManager.Shared.TextSecondary;
            _exportBtn.IsEnabled = false;
            _cloudSyncBtn.IsEnabled = false;
            return;
        }

        if (_isSyncing)
        {
            _exportBtn.IsEnabled = false;
            _cloudSyncBtn.IsEnabled = false;
            _cancelBtn.IsEnabled = false;
            return;
        }

        _exportBtn.IsEnabled = true;
        _cloudSyncBtn.IsEnabled = true;
        var minDate = filtered.Min(tx => tx.DateOnlyString);
        var maxDate = filtered.Max(tx => tx.DateOnlyString);
        _summaryText.Text =
            $"命中 {summary.Count} 笔（{minDate} ~ {maxDate}）\n" +
            $"支出 {summary.ExpenseCount} 笔  ¥{summary.ExpenseRMB:F2}\n" +
            $"收入 {summary.IncomeCount} 笔  ¥{summary.IncomeRMB:F2}\n" +
            $"中性 {summary.NeutralCount} 笔  ¥{summary.NeutralRMB:F2}";
        _summaryText.Foreground = ThemeManager.Shared.TextPrimary;
    }

    private void DoExport()
    {
        var filter = BuildFilter();
        var filtered = filter.Apply(_transactions);
        if (filtered.Count == 0)
        {
            MessageBox.Show(_window, "当前筛选条件下没有可导出的交易记录。", "无数据",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (filter.StartDateString != null && filter.EndDateString != null &&
            string.CompareOrdinal(filter.StartDateString, filter.EndDateString) > 0)
        {
            MessageBox.Show(_window, "起始日期不能晚于结束日期。", "日期区间无效",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var format = CurrentFormat;
        var options = new CampusCardBillExportOptions
        {
            Format = format,
            TreatRechargeAsNeutral = _neutralCheck.IsChecked == true,
            ExportDate = CourseCalendarHelper.BeijingNow
        };

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "保存一卡通账单",
            FileName = CampusCardBillExporter.SuggestedFilename(format, filter),
            DefaultExt = format.FileExtension(),
            Filter = format == CampusCardBillFormat.Json
                ? "JSON 数据 (*.json)|*.json"
                : "CSV 账单 (*.csv)|*.csv",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(_window) != true) return;

        try
        {
            var bytes = CampusCardBillExporter.ExportData(_transactions, _cardData, filter, options);
            File.WriteAllBytes(dialog.FileName, bytes);
            MessageBox.Show(_window,
                $"已导出 {filtered.Count} 笔记录到：\n{dialog.FileName}",
                "导出成功", MessageBoxButton.OK, MessageBoxImage.Information);
            _window.Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(_window, $"写入文件失败：{ex.Message}", "导出失败",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SetFilterInputsEnabled(bool enabled)
    {
        _startBox.IsEnabled = enabled;
        _endBox.IsEnabled = enabled;
        _keywordBox.IsEnabled = enabled;
        _sceneCombo.IsEnabled = enabled;
        _directionCombo.IsEnabled = enabled;
        _formatCombo.IsEnabled = enabled;
        _neutralCheck.IsEnabled = enabled;
        _syncBalanceCheck.IsEnabled = enabled;
    }

    private void ShowSafeMessage(string text, string title, MessageBoxImage image)
    {
        if (_window.IsLoaded && _window.IsVisible)
            MessageBox.Show(_window, text, title, MessageBoxButton.OK, image);
        else
            MessageBox.Show(text, title, MessageBoxButton.OK, image);
    }

    private async System.Threading.Tasks.Task DoCloudSyncAsync()
    {
        if (_isSyncing) return;

        var filter = BuildFilter();
        var filtered = filter.Apply(_transactions);
        if (filtered.Count == 0)
        {
            ShowSafeMessage("当前筛选条件下没有可同步的交易记录。", "无数据", MessageBoxImage.Information);
            return;
        }

        if (filter.StartDateString != null && filter.EndDateString != null &&
            string.CompareOrdinal(filter.StartDateString, filter.EndDateString) > 0)
        {
            ShowSafeMessage("起始日期不能晚于结束日期。", "日期区间无效", MessageBoxImage.Warning);
            return;
        }

        var settings = SettingsManager.Shared;
        if (!settings.IsCountDownTodoConfigured)
        {
            if (!PromptQuickCountDownTodoConfig()) return;
            _syncBalanceCheck.Content = $"云同步时更新 CountDownTodo「{settings.CdtAccountName}」余额";
        }

        var syncBalance = _syncBalanceCheck.IsChecked == true;
        settings.CdtSyncBalanceSnapshot = syncBalance;
        settings.Save();

        _isSyncing = true;
        SetFilterInputsEnabled(false);
        _cloudSyncBtn.IsEnabled = false;
        _exportBtn.IsEnabled = false;
        _cancelBtn.IsEnabled = false;
        _cloudSyncBtn.Content = "同步中...";

        try
        {
            var (result, error) = await CountDownTodoSyncService.Shared.SyncBillsAsync(
                _transactions,
                _cardData,
                filter,
                treatRechargeAsNeutral: _neutralCheck.IsChecked == true,
                syncBalanceSnapshot: syncBalance,
                token: settings.CdtAuthToken,
                accountName: settings.CdtAccountName);

            if (result != null)
            {
                ShowSafeMessage(result.SummaryText, "已同步到 CountDownTodo", MessageBoxImage.Information);
            }
            else
            {
                ShowSafeMessage(error ?? "未知错误", "云同步失败", MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            ShowSafeMessage(ex.Message, "云同步失败", MessageBoxImage.Warning);
        }
        finally
        {
            _isSyncing = false;
            _cloudSyncBtn.Content = "同步到 CountDownTodo";
            SetFilterInputsEnabled(true);
            _cancelBtn.IsEnabled = true;
            RefreshPreview();
        }
    }

    private bool PromptQuickCountDownTodoConfig()
    {
        var s = SettingsManager.Shared;
        var dlg = new Window
        {
            Title = "配置 CountDownTodo 云同步",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = _window,
            ResizeMode = ResizeMode.NoResize,
            Background = ThemeManager.Shared.WindowBackground,
            Foreground = ThemeManager.Shared.TextPrimary
        };
        ThemeManager.Shared.ApplyWindowTheme(dlg);

        var stack = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
        stack.Children.Add(new TextBlock
        {
            Text = "请在 CountDownTodo「设置 → 云端 MCP」创建读写 Token 并勾选「个人记账」模块后粘贴到下方。",
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });

        var tokenBox = new PasswordBox { Width = 310, Height = 28, Password = s.CdtAuthToken, VerticalContentAlignment = VerticalAlignment.Center };
        var accountBox = new TextBox { Width = 310, Height = 28, Text = s.CdtAccountName, VerticalContentAlignment = VerticalAlignment.Center };

        StackPanel MakeRow(string label, FrameworkElement field)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            r.Children.Add(FieldLabel(label));
            r.Children.Add(field);
            return r;
        }

        stack.Children.Add(MakeRow("同步 Token：", tokenBox));
        stack.Children.Add(MakeRow("记账账户名：", accountBox));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        var cancel = new Button { Content = "取消", Width = 72, Height = 26, Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand };
        cancel.Click += (_, _) => dlg.DialogResult = false;
        var save = new Button
        {
            Content = "保存并同步",
            Width = 96,
            Height = 26,
            Cursor = Cursors.Hand,
            Background = ThemeManager.Shared.Accent,
            Foreground = Brushes.White,
            BorderBrush = ThemeManager.Shared.Accent
        };
        save.Click += (_, _) =>
        {
            var trimmedToken = (tokenBox.Password ?? string.Empty).Trim();
            if (trimmedToken.Length == 0)
            {
                MessageBox.Show(dlg, "同步 Token 不能为空。", "请填写同步 Token", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            s.CdtAuthToken = trimmedToken;
            var acc = (accountBox.Text ?? string.Empty).Trim();
            s.CdtAccountName = acc.Length == 0 ? CountDownTodoBillMapper.DefaultAccountName : acc;
            s.Save();
            dlg.DialogResult = true;
        };
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        stack.Children.Add(actions);

        dlg.Content = stack;
        return dlg.ShowDialog() == true;
    }
}
