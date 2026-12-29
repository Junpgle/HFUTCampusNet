using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HFUTCampusNet;

/// <summary>
/// 原生 WPF 图书馆与馆藏借阅中心窗口
/// </summary>
public sealed class LibraryWindow : Window
{
    private static LibraryWindow? _shared;
    public static LibraryWindow Shared => _shared ??= new LibraryWindow();

    public void ShowWindow() => CampusMainWindow.Shared.ShowLibrary();
    public new void Show() => CampusMainWindow.Shared.ShowLibrary();

    private int _currentMode = 0; // 0: 我的借阅与历史, 1: 馆藏图书检索
    private bool _isSyncing = false;
    private bool _isSearching = false;

    // 顶部模式切换按钮
    private readonly Button[] _modeButtons = new Button[2];
    private readonly TextBlock _statusLabel;
    private readonly Button _syncButton;
    private readonly Button _portalButton;

    // Mode 0: 我的借阅
    private readonly Grid _loansView;
    private readonly Border[] _cardBorders = new Border[4];
    private readonly TextBlock[] _cardTitles = new TextBlock[4];
    private readonly TextBlock[] _cardValues = new TextBlock[4];
    private readonly TextBlock[] _cardSubs = new TextBlock[4];
    private readonly ComboBox _loanFilterComboBox;
    private readonly DataGrid _loansDataGrid;

    // Mode 1: 馆藏检索
    private readonly Grid _searchView;
    private readonly TextBox _searchBox;
    private readonly ComboBox _campusFilterComboBox;
    private readonly CheckBox _availableOnlyCheckBox;
    private readonly Button _searchExecButton;
    private readonly DataGrid _searchResultsDataGrid;
    private readonly TextBlock _searchSummaryLabel;
    private readonly Border _holdingDetailPanel;
    private readonly TextBlock _detailTitleLabel;
    private readonly TextBlock _detailHoldingSummary;
    private readonly DataGrid _holdingsDataGrid;
    private readonly Button _collectButton;
    private readonly Button _shelfButton;
    private readonly Button _reserveButton;

    private List<CampusBookItem> _currentSearchResults = new();
    private CampusBookItem? _selectedSearchItem;

    private LibraryWindow()
    {
        Title = "合肥工业大学 - 图书馆与馆藏借阅中心";
        Width = 1020;
        Height = 740;
        MinWidth = 920;
        MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 顶部工具栏
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 内容区

        // Top Bar
        var topBar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var segmentGrid = new Grid { Width = 260, Height = 28 };
        segmentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        segmentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var segmentBorder = new Border
        {
            Background = ThemeManager.Shared.SurfaceCard,
            CornerRadius = new CornerRadius(6),
            BorderBrush = ThemeManager.Shared.BorderSubtle,
            BorderThickness = new Thickness(1),
            Child = segmentGrid
        };

        string[] modeNames = { "我的借阅与历史", "馆藏检索与预约" };
        for (int i = 0; i < 2; i++)
        {
            var btn = new Button
            {
                Content = modeNames[i],
                FontSize = 12,
                FontWeight = i == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                Background = i == 0 ? ThemeManager.Shared.Primary : Brushes.Transparent,
                Foreground = i == 0 ? Brushes.White : ThemeManager.Shared.TextSecondary,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Tag = i
            };
            btn.Click += ModeButton_Click;
            _modeButtons[i] = btn;
            Grid.SetColumn(btn, i);
            segmentGrid.Children.Add(btn);
        }
        leftTools.Children.Add(segmentBorder);
        Grid.SetColumn(leftTools, 0);
        topBar.Children.Add(leftTools);

        // 右侧工具
        var rightTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _statusLabel = new TextBlock
        {
            Text = LibraryBorrowManager.Shared.StatusSummaryText,
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };
        rightTools.Children.Add(_statusLabel);

        _portalButton = new Button
        {
            Content = "官方借阅门户 ↗",
            Height = 28,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(0, 0, 8, 0),
            Background = ThemeManager.Shared.SurfaceCard,
            Foreground = ThemeManager.Shared.TextPrimary,
            BorderBrush = ThemeManager.Shared.BorderSubtle,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            FontSize = 12
        };
        _portalButton.Click += (s, e) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://lib.hfut.edu.cn") { UseShellExecute = true });
            }
            catch { }
        };
        rightTools.Children.Add(_portalButton);

        _syncButton = new Button
        {
            Content = "刷新借阅 (SSO)",
            Height = 28,
            Padding = new Thickness(14, 0, 14, 0),
            Background = ThemeManager.Shared.Primary,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        };
        _syncButton.Click += SyncButton_Click;
        rightTools.Children.Add(_syncButton);

        Grid.SetColumn(rightTools, 1);
        topBar.Children.Add(rightTools);

        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        // ===================== Mode 0: 借阅视图 =====================
        _loansView = new Grid();
        _loansView.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4 Cards
        _loansView.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Filter Header
        _loansView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // DataGrid

        // 4 指标卡片
        var cardsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++) cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (int i = 0; i < 4; i++)
        {
            var card = new Border
            {
                Background = ThemeManager.Shared.SurfaceCard,
                CornerRadius = new CornerRadius(8),
                BorderBrush = ThemeManager.Shared.BorderSubtle,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(i == 0 ? 0 : 5, 0, i == 3 ? 0 : 5, 0)
            };
            var cardStack = new StackPanel();
            _cardTitles[i] = new TextBlock { FontSize = 11, Foreground = ThemeManager.Shared.TextSecondary };
            _cardValues[i] = new TextBlock { FontSize = 20, FontWeight = FontWeights.Bold, Foreground = ThemeManager.Shared.TextPrimary, Margin = new Thickness(0, 2, 0, 2) };
            _cardSubs[i] = new TextBlock { FontSize = 10, Foreground = ThemeManager.Shared.TextSecondary };

            cardStack.Children.Add(_cardTitles[i]);
            cardStack.Children.Add(_cardValues[i]);
            cardStack.Children.Add(_cardSubs[i]);
            card.Child = cardStack;

            _cardBorders[i] = card;
            Grid.SetColumn(card, i);
            cardsGrid.Children.Add(card);
        }
        Grid.SetRow(cardsGrid, 0);
        _loansView.Children.Add(cardsGrid);

        // 借阅子筛选
        var loanHeader = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        loanHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        loanHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var loanTitle = new TextBlock
        {
            Text = "图书借还明细清单",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(loanTitle, 0);
        loanHeader.Children.Add(loanTitle);

        _loanFilterComboBox = new ComboBox
        {
            Width = 140,
            Height = 26,
            FontSize = 12
        };
        _loanFilterComboBox.Items.Add("全部借阅记录");
        _loanFilterComboBox.Items.Add("仅在借图书");
        _loanFilterComboBox.Items.Add("仅已归还历史");
        _loanFilterComboBox.SelectedIndex = 1; // 默认仅在借
        _loanFilterComboBox.SelectionChanged += (s, e) => RefreshLoansGrid();
        Grid.SetColumn(_loanFilterComboBox, 1);
        loanHeader.Children.Add(_loanFilterComboBox);

        Grid.SetRow(loanHeader, 1);
        _loansView.Children.Add(loanHeader);

        // 借阅 DataGrid
        _loansDataGrid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserSortColumns = true,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = ThemeManager.Shared.BorderSubtle,
            Background = ThemeManager.Shared.SurfaceCard,
            RowHeight = 32,
            FontSize = 12,
            BorderBrush = ThemeManager.Shared.BorderSubtle,
            BorderThickness = new Thickness(1)
        };
        SetupLoansDataGridColumns();
        Grid.SetRow(_loansDataGrid, 2);
        _loansView.Children.Add(_loansDataGrid);

        // ===================== Mode 1: 馆藏检索视图 =====================
        _searchView = new Grid { Visibility = Visibility.Collapsed };
        _searchView.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 搜索栏
        _searchView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) }); // 结果列表
        _searchView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) }); // 下部物理分布与操作

        var searchBar = new Border
        {
            Background = ThemeManager.Shared.SurfaceCard,
            CornerRadius = new CornerRadius(8),
            BorderBrush = ThemeManager.Shared.BorderSubtle,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 10)
        };
        var searchStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        _searchBox = new TextBox
        {
            Width = 320,
            Height = 28,
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(8, 0, 8, 0),
            Margin = new Thickness(0, 0, 10, 0)
        };
        _searchBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) ExecuteSearch(); };
        searchStack.Children.Add(_searchBox);

        _campusFilterComboBox = new ComboBox
        {
            Width = 130,
            Height = 28,
            FontSize = 12,
            Margin = new Thickness(0, 0, 10, 0)
        };
        _campusFilterComboBox.Items.Add("全部校区");
        _campusFilterComboBox.Items.Add("翡翠湖校区");
        _campusFilterComboBox.Items.Add("屯溪路校区");
        _campusFilterComboBox.Items.Add("宣城校区");
        _campusFilterComboBox.SelectedIndex = 0;
        _campusFilterComboBox.SelectionChanged += (s, e) => FilterSearchResults();
        searchStack.Children.Add(_campusFilterComboBox);

        _availableOnlyCheckBox = new CheckBox
        {
            Content = "仅看在馆/可借",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
            Foreground = ThemeManager.Shared.TextPrimary
        };
        _availableOnlyCheckBox.Checked += (s, e) => FilterSearchResults();
        _availableOnlyCheckBox.Unchecked += (s, e) => FilterSearchResults();
        searchStack.Children.Add(_availableOnlyCheckBox);

        _searchExecButton = new Button
        {
            Content = "检索校内馆藏",
            Height = 28,
            Padding = new Thickness(16, 0, 16, 0),
            Background = ThemeManager.Shared.Primary,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        };
        _searchExecButton.Click += (s, e) => ExecuteSearch();
        searchStack.Children.Add(_searchExecButton);

        _searchSummaryLabel = new TextBlock
        {
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0)
        };
        searchStack.Children.Add(_searchSummaryLabel);

        // 快捷检索标签（对齐 macOS 端快捷搜索胶囊）
        var tagPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        foreach (var tag in new[] { "朝花夕拾", "编译原理", "计算机网络", "操作系统", "算法导论", "考研英语" })
        {
            string keyword = tag;
            var tagBtn = new Button
            {
                Content = tag,
                FontSize = 11,
                Height = 24,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 6, 0),
                Background = Brushes.Transparent,
                Foreground = ThemeManager.Shared.TextSecondary,
                BorderBrush = ThemeManager.Shared.BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            tagBtn.Click += (s, e) =>
            {
                _searchBox.Text = keyword;
                ExecuteSearch();
            };
            tagPanel.Children.Add(tagBtn);
        }

        var searchOuter = new StackPanel();
        searchOuter.Children.Add(searchStack);
        searchOuter.Children.Add(tagPanel);
        searchBar.Child = searchOuter;
        Grid.SetRow(searchBar, 0);
        _searchView.Children.Add(searchBar);

        // 搜索结果列表
        _searchResultsDataGrid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserSortColumns = true,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = ThemeManager.Shared.BorderSubtle,
            Background = ThemeManager.Shared.SurfaceCard,
            RowHeight = 32,
            FontSize = 12,
            BorderBrush = ThemeManager.Shared.BorderSubtle,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 8)
        };
        SetupSearchDataGridColumns();
        _searchResultsDataGrid.SelectionChanged += SearchResultsDataGrid_SelectionChanged;
        Grid.SetRow(_searchResultsDataGrid, 1);
        _searchView.Children.Add(_searchResultsDataGrid);

        // 物理分布与动作面板
        _holdingDetailPanel = new Border
        {
            Background = ThemeManager.Shared.SurfaceCard,
            CornerRadius = new CornerRadius(8),
            BorderBrush = ThemeManager.Shared.BorderSubtle,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10, 12, 10)
        };
        var detailGrid = new Grid();
        detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        detailGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var detailHeader = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        detailHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        detailHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel();
        _detailTitleLabel = new TextBlock
        {
            Text = "请在上方列表中选择图书查看馆藏单册分布",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary
        };
        _detailHoldingSummary = new TextBlock
        {
            Text = "",
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 2, 0, 0)
        };
        titleStack.Children.Add(_detailTitleLabel);
        titleStack.Children.Add(_detailHoldingSummary);
        Grid.SetColumn(titleStack, 0);
        detailHeader.Children.Add(titleStack);

        var actionStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _collectButton = new Button
        {
            Content = "⭐ 加入收藏",
            Height = 26,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 6, 0),
            FontSize = 11,
            IsEnabled = false
        };
        _collectButton.Click += CollectButton_Click;
        actionStack.Children.Add(_collectButton);

        _shelfButton = new Button
        {
            Content = "📖 加入书架",
            Height = 26,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 6, 0),
            FontSize = 11,
            IsEnabled = false
        };
        _shelfButton.Click += ShelfButton_Click;
        actionStack.Children.Add(_shelfButton);

        _reserveButton = new Button
        {
            Content = "🔔 预约该书",
            Height = 26,
            Padding = new Thickness(10, 0, 10, 0),
            FontSize = 11,
            IsEnabled = false
        };
        _reserveButton.Click += ReserveButton_Click;
        actionStack.Children.Add(_reserveButton);

        Grid.SetColumn(actionStack, 1);
        detailHeader.Children.Add(actionStack);
        Grid.SetRow(detailHeader, 0);
        detailGrid.Children.Add(detailHeader);

        _holdingsDataGrid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = ThemeManager.Shared.BorderSubtle,
            Background = Brushes.Transparent,
            RowHeight = 28,
            FontSize = 11,
            BorderThickness = new Thickness(0)
        };
        SetupHoldingsDataGridColumns();
        Grid.SetRow(_holdingsDataGrid, 1);
        detailGrid.Children.Add(_holdingsDataGrid);

        _holdingDetailPanel.Child = detailGrid;
        Grid.SetRow(_holdingDetailPanel, 2);
        _searchView.Children.Add(_holdingDetailPanel);

        // 组装视图
        Grid.SetRow(_loansView, 1);
        root.Children.Add(_loansView);

        Grid.SetRow(_searchView, 1);
        root.Children.Add(_searchView);

        Content = root;

        Closing += (s, e) =>
        {
            e.Cancel = true;
            Hide();
        };

        LibraryBorrowManager.Shared.OnDataChanged += () =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                UpdateCards();
                RefreshLoansGrid();
                _statusLabel.Text = LibraryBorrowManager.Shared.StatusSummaryText;
            });
        };

        UpdateCards();
        RefreshLoansGrid();

        // 首次打开若无记录自动同步
        if (LibraryBorrowManager.Shared.Books.Count == 0 && !string.IsNullOrEmpty(SettingsManager.Shared.CasTgcCookie))
        {
            _ = LibraryBorrowManager.Shared.SyncWithRemoteAsync();
        }
    }

    private void SetupLoansDataGridColumns()
    {
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "状态",
            Binding = new System.Windows.Data.Binding("StatusBadgeText"),
            Width = new DataGridLength(110)
        });
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "图书题名",
            Binding = new System.Windows.Data.Binding("Title"),
            Width = new DataGridLength(2, DataGridLengthUnitType.Star)
        });
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "著者 / 责任者",
            Binding = new System.Windows.Data.Binding("Author"),
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "索书号",
            Binding = new System.Windows.Data.Binding("CallNumber"),
            Width = new DataGridLength(120)
        });
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "条形码",
            Binding = new System.Windows.Data.Binding("Barcode"),
            Width = new DataGridLength(100)
        });
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "馆藏地",
            Binding = new System.Windows.Data.Binding("Location"),
            Width = new DataGridLength(130)
        });
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "借出日期",
            Binding = new System.Windows.Data.Binding("BorrowDate"),
            Width = new DataGridLength(130)
        });
        _loansDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "应还日期",
            Binding = new System.Windows.Data.Binding("DueDate"),
            Width = new DataGridLength(100)
        });
    }

    private void SetupSearchDataGridColumns()
    {
        _searchResultsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "图书题名",
            Binding = new System.Windows.Data.Binding("Title"),
            Width = new DataGridLength(3, DataGridLengthUnitType.Star)
        });
        _searchResultsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "著者 / 责任者",
            Binding = new System.Windows.Data.Binding("Authors"),
            Width = new DataGridLength(1.5, DataGridLengthUnitType.Star)
        });
        _searchResultsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "出版者 / 年份",
            Binding = new System.Windows.Data.Binding("Publishers"),
            Width = new DataGridLength(1.5, DataGridLengthUnitType.Star)
        });
        _searchResultsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "中图分类号",
            Binding = new System.Windows.Data.Binding("ClassNo"),
            Width = new DataGridLength(90)
        });
        _searchResultsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "馆藏分布概要",
            Binding = new System.Windows.Data.Binding("HoldingSummaryText"),
            Width = new DataGridLength(2.5, DataGridLengthUnitType.Star)
        });
    }

    private void SetupHoldingsDataGridColumns()
    {
        _holdingsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "校区",
            Binding = new System.Windows.Data.Binding("Campus"),
            Width = new DataGridLength(90)
        });
        _holdingsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "馆藏具体位置 / 借阅处",
            Binding = new System.Windows.Data.Binding("Location"),
            Width = new DataGridLength(2, DataGridLengthUnitType.Star)
        });
        _holdingsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "索书号",
            Binding = new System.Windows.Data.Binding("CallNumber"),
            Width = new DataGridLength(130)
        });
        _holdingsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "条码号",
            Binding = new System.Windows.Data.Binding("Barcode"),
            Width = new DataGridLength(110)
        });
        _holdingsDataGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "在架状态",
            Binding = new System.Windows.Data.Binding("Status"),
            Width = new DataGridLength(80)
        });
    }

    private void ModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int mode)
        {
            _currentMode = mode;
            for (int i = 0; i < 2; i++)
            {
                _modeButtons[i].Background = i == mode ? ThemeManager.Shared.Primary : Brushes.Transparent;
                _modeButtons[i].Foreground = i == mode ? Brushes.White : ThemeManager.Shared.TextSecondary;
                _modeButtons[i].FontWeight = i == mode ? FontWeights.SemiBold : FontWeights.Normal;
            }

            _loansView.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
            _searchView.Visibility = mode == 1 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void UpdateCards()
    {
        var mgr = LibraryBorrowManager.Shared;
        var current = mgr.CurrentLoans;
        var history = mgr.HistoryLoans;

        // 卡片 0: 在借
        _cardTitles[0].Text = "在借图书";
        _cardValues[0].Text = $"{current.Count} 册";
        _cardSubs[0].Text = $"累计借还历史 {history.Count} 册";

        // 卡片 1: 临期与逾期
        var overdue = mgr.OverdueLoans.Count;
        var dueSoon = mgr.DueSoonLoans.Count;
        _cardTitles[1].Text = "临期 / 逾期预警";
        if (overdue > 0)
        {
            _cardValues[1].Text = $"{overdue} 册逾期";
            _cardValues[1].Foreground = Brushes.Crimson;
            _cardSubs[1].Text = "请尽快归还或办理续借";
        }
        else if (dueSoon > 0)
        {
            _cardValues[1].Text = $"{dueSoon} 册临期";
            _cardValues[1].Foreground = Brushes.DarkOrange;
            _cardSubs[1].Text = "7 天内应还";
        }
        else
        {
            _cardValues[1].Text = "暂无逾期";
            _cardValues[1].Foreground = Brushes.MediumSeaGreen;
            _cardSubs[1].Text = "全部在借图书状态良好";
        }

        // 卡片 2: 我的书架
        _cardTitles[2].Text = "图书馆书架";
        _cardValues[2].Text = $"{mgr.TotalBookshelfStatsCount} 册";
        _cardSubs[2].Text = "OPAC 我的书架";

        // 卡片 3: CAS 读者凭据
        var user = SettingsManager.Shared.LibraryUserName ?? SettingsManager.Shared.PortalUsername;
        _cardTitles[3].Text = "认证状态";
        _cardValues[3].Text = !string.IsNullOrEmpty(SettingsManager.Shared.LibraryToken) ? "已认证 SSO" : "未认证";
        _cardValues[3].Foreground = !string.IsNullOrEmpty(SettingsManager.Shared.LibraryToken) ? ThemeManager.Shared.TextPrimary : Brushes.Gray;
        _cardSubs[3].Text = !string.IsNullOrEmpty(user) ? $"读者: {user}" : "支持免密同步";
    }

    private void RefreshLoansGrid()
    {
        var mgr = LibraryBorrowManager.Shared;
        var mode = _loanFilterComboBox?.SelectedIndex ?? 1;
        List<CampusBorrowedBook> items = mode switch
        {
            0 => mgr.Books,
            1 => mgr.CurrentLoans,
            2 => mgr.HistoryLoans,
            _ => mgr.CurrentLoans
        };

        _loansDataGrid.ItemsSource = null;
        _loansDataGrid.ItemsSource = items;
    }

    private async void SyncButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isSyncing) return;
        _isSyncing = true;
        _syncButton.IsEnabled = false;
        _syncButton.Content = "正在同步...";

        try
        {
            var (ok, msg) = await LibraryBorrowManager.Shared.SyncWithRemoteAsync(forceSSO: true);
            _statusLabel.Text = msg;
            UpdateCards();
            RefreshLoansGrid();
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"同步异常: {ex.Message}";
        }
        finally
        {
            _isSyncing = false;
            _syncButton.IsEnabled = true;
            _syncButton.Content = "刷新借阅 (SSO)";
        }
    }

    private async void ExecuteSearch()
    {
        var kw = _searchBox.Text.Trim();
        if (string.IsNullOrEmpty(kw)) return;

        if (_isSearching) return;
        _isSearching = true;
        _searchExecButton.IsEnabled = false;
        _searchExecButton.Content = "检索中...";
        _searchSummaryLabel.Text = "正在连接校内 OPAC 接口...";

        try
        {
            var (items, err) = await LibrarySearchService.Shared.SearchAsync(kw);
            if (err != null)
            {
                _searchSummaryLabel.Text = $"检索异常: {err}";
                return;
            }

            _currentSearchResults = items;
            FilterSearchResults();
        }
        catch (Exception ex)
        {
            _searchSummaryLabel.Text = $"检索异常: {ex.Message}";
        }
        finally
        {
            _isSearching = false;
            _searchExecButton.IsEnabled = true;
            _searchExecButton.Content = "检索校内馆藏";
        }
    }

    private void FilterSearchResults()
    {
        var campusFilter = _campusFilterComboBox?.SelectedIndex ?? 0;
        var availableOnly = _availableOnlyCheckBox?.IsChecked == true;

        var filtered = _currentSearchResults.AsEnumerable();

        if (campusFilter > 0)
        {
            string campusName = campusFilter switch
            {
                1 => "翡翠湖",
                2 => "屯溪路",
                3 => "宣城",
                _ => ""
            };
            if (!string.IsNullOrEmpty(campusName))
            {
                filtered = filtered.Where(b => b.Holdings.Any(h => h.Campus.Contains(campusName)));
            }
        }

        if (availableOnly)
        {
            filtered = filtered.Where(b => b.AvailableCount > 0);
        }

        var list = filtered.ToList();
        _searchResultsDataGrid.ItemsSource = null;
        _searchResultsDataGrid.ItemsSource = list;
        _searchSummaryLabel.Text = $"共检索到 {list.Count} 本相关图书";
    }

    private void SearchResultsDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedSearchItem = _searchResultsDataGrid.SelectedItem as CampusBookItem;
        if (_selectedSearchItem == null)
        {
            _detailTitleLabel.Text = "请在上方列表中选择图书查看馆藏单册分布";
            _detailHoldingSummary.Text = "";
            _holdingsDataGrid.ItemsSource = null;
            _collectButton.IsEnabled = false;
            _shelfButton.IsEnabled = false;
            _reserveButton.IsEnabled = false;
            return;
        }

        _detailTitleLabel.Text = _selectedSearchItem.Title;
        _detailHoldingSummary.Text = _selectedSearchItem.HoldingSummaryText;
        _holdingsDataGrid.ItemsSource = null;
        _holdingsDataGrid.ItemsSource = _selectedSearchItem.Holdings;

        _collectButton.IsEnabled = true;
        _shelfButton.IsEnabled = true;
        _reserveButton.IsEnabled = _selectedSearchItem.Holdings.Any(h => !string.IsNullOrEmpty(h.Barcode));
    }

    private async void CollectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSearchItem == null) return;
        _collectButton.IsEnabled = false;
        try
        {
            var (ok, msg) = await LibrarySearchService.Shared.CollectBookAsync(_selectedSearchItem);
            MessageBox.Show(this, msg, ok ? "收藏成功" : "收藏提示", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "收藏失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _collectButton.IsEnabled = _selectedSearchItem != null;
        }
    }

    private async void ShelfButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSearchItem == null) return;
        _shelfButton.IsEnabled = false;
        try
        {
            var (ok, msg) = await LibrarySearchService.Shared.AddBookToShelfAsync(_selectedSearchItem);
            MessageBox.Show(this, msg, ok ? "书架操作成功" : "书架操作提示", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "书架操作失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _shelfButton.IsEnabled = _selectedSearchItem != null;
        }
    }

    private async void ReserveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedSearchItem == null) return;
        var barcode = _selectedSearchItem.Holdings.FirstOrDefault(h => !string.IsNullOrEmpty(h.Barcode))?.Barcode;
        if (string.IsNullOrEmpty(barcode))
        {
            MessageBox.Show(this, "该图书未找到有效条码，无法在线预约", "预约提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _reserveButton.IsEnabled = false;
        try
        {
            var (ok, msg) = await LibrarySearchService.Shared.ReserveBookAsync(barcode);
            MessageBox.Show(this, msg, ok ? "预约成功" : "预约提示", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "预约失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _reserveButton.IsEnabled = _selectedSearchItem != null && _selectedSearchItem.Holdings.Any(h => !string.IsNullOrEmpty(h.Barcode));
        }
    }
}
