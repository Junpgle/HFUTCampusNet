using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HFUTCampusNet;

/// <summary>
/// 图书馆视图（1:1 复刻 macOS CampusLibraryView.swift）：我的借阅 + 馆藏检索。
/// </summary>
public sealed class CampusLibraryView : System.Windows.Controls.UserControl
{
    private readonly CampusAppStore _store = CampusAppStore.Shared;
    private readonly StackPanel _contentStack = new()
    {
        MaxWidth = 1080,
        Margin = new Thickness(24, 18, 24, 24),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static readonly string[] CampusOptions = { "全部", "翡翠湖", "屯溪路", "宣城" };
    private static readonly string[] QuickTags = { "编译原理", "计算机网络", "操作系统", "算法导论", "考研英语" };

    private bool _showHistoryBorrows;
    private string _searchKeyword = string.Empty;
    private int _selectedCampusIndex;
    private bool _onlyWithHoldings;
    private bool _isSearching;
    private int _searchGeneration;
    private List<CampusBookItem> _searchResults = new();
    private int _lastSearchRefreshToken;
    private int _lastTab = -1;

    // 持久检索区域（避免每次按键重建搜索框失焦）
    private StackPanel? _searchResultsPanel;
    private StackPanel? _searchChipRow;
    private Button? _searchBtn;
    private TextBlock? _searchCountLabel;
    private TextBox? _searchInputBox;

    public CampusLibraryView()
    {
        _lastSearchRefreshToken = _store.LibrarySearchRefreshToken;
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
        _store.SyncAllSnapshots(CampusStoreChangeArea.None);
        SyncSearchToolbarState();
        if (_store.CurrentLoans.Count == 0 && _store.HistoryLoans.Count == 0)
        {
            _store.SyncLibraryBorrows();
        }
        RefreshView();
    }

    public void RefreshView()
    {
        if (_lastSearchRefreshToken != _store.LibrarySearchRefreshToken)
        {
            _lastSearchRefreshToken = _store.LibrarySearchRefreshToken;
            PerformSearch();
        }

        // 若处于馆藏检索页且搜索栏已构建，只刷新筛选与结果区域
        if (_lastTab == 1 && _store.LibraryTab == 1 && _searchResultsPanel != null)
        {
            RenderSearchChips();
            RenderSearchResults();
            return;
        }

        bool isTabSwitch = _lastTab != -1 && _lastTab != _store.LibraryTab;
        bool shouldStagger = _lastTab != _store.LibraryTab;
        _lastTab = _store.LibraryTab;
        _searchResultsPanel = null;
        _searchChipRow = null;
        _searchCountLabel = null;
        _searchInputBox = null;
        _searchBtn = null;
        _contentStack.Children.Clear();

        _contentStack.Children.Add(_store.LibraryTab == 0 ? BuildBorrowSection(shouldStagger) : BuildSearchSection());
        if (isTabSwitch) CampusMotion.ApplyPageTransition(_contentStack, yOffset: 6);
    }

    // MARK: - Tab 0: 我的借阅

    private UIElement BuildBorrowSection(bool animate)
    {
        var root = new StackPanel();
        var current = _store.CurrentLoans;
        var history = _store.HistoryLoans;
        int overdue = LibraryBorrowManager.Shared.OverdueLoans.Count;
        int dueSoon = LibraryBorrowManager.Shared.DueSoonLoans.Count;

        var kpiRow = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        var kpis = new[]
        {
            ("当前在借", $"{current.Count} 本", ThemeManager.Shared.ColorBlue),
            (overdue > 0 ? "逾期未还" : "7 天内待还", $"{(overdue > 0 ? overdue : dueSoon)} 本",
                overdue > 0 ? ThemeManager.Shared.ColorRed : (dueSoon > 0 ? ThemeManager.Shared.ColorOrange : ThemeManager.Shared.ColorGreen)),
            ("历史累计", $"{history.Count} 本", ThemeManager.Shared.ColorBrown)
        };
        for (int i = 0; i < kpis.Length; i++)
        {
            kpiRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var c = LiquidGlassUI.CreateKpiCard(kpis[i].Item1, kpis[i].Item2, kpis[i].Item3);
            c.Margin = new Thickness(i == 0 ? 0 : 6, 0, i == kpis.Length - 1 ? 0 : 6, 0);
            Grid.SetColumn(c, i);
            kpiRow.Children.Add(c);
        }
        if (animate) CampusMotion.ApplyStaggeredAppear(kpiRow, 0);
        root.Children.Add(kpiRow);

        root.Children.Add(new TextBlock
        {
            Text = $"当前在借 ({current.Count})",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 10)
        });

        if (current.Count == 0)
        {
            var empty = LiquidGlassUI.CreateEmptyHintCard("\uE8F1", "当前没有在借图书");
            empty.Margin = new Thickness(0, 0, 0, 14);
            if (animate) CampusMotion.ApplyStaggeredAppear(empty, 1);
            root.Children.Add(empty);
        }
        else
        {
            var listPanel = new StackPanel();
            foreach (var book in current)
            {
                var card = BuildBorrowCardRow(book);
                card.Margin = new Thickness(0, 0, 0, 9);
                listPanel.Children.Add(card);
            }
            if (animate) CampusMotion.ApplyStaggeredAppear(listPanel, 1);
            root.Children.Add(listPanel);
        }

        if (history.Count > 0)
        {
            var histPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var book in history)
            {
                var card = BuildBorrowCardRow(book);
                card.Margin = new Thickness(0, 0, 0, 8);
                histPanel.Children.Add(card);
            }

            var exp = new Expander
            {
                Header = new TextBlock
                {
                    Text = $"历史借阅 ({history.Count})",
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Shared.TextSecondary
                },
                IsExpanded = _showHistoryBorrows,
                Content = histPanel
            };
            exp.Expanded += (_, _) => _showHistoryBorrows = true;
            exp.Collapsed += (_, _) => _showHistoryBorrows = false;
            var hCard = LiquidGlassUI.CreateGlassCard(exp, cornerRadius: 16, padding: new Thickness(16));
            hCard.Margin = new Thickness(0, 6, 0, 0);
            root.Children.Add(hCard);
        }

        return root;
    }

    private Border BuildBorrowCardRow(CampusBorrowedBook book)
    {
        Color badgeColor = book.IsReturned
            ? Color.FromRgb(142, 142, 147)
            : (book.DaysRemaining is < 0
                ? ThemeManager.Shared.ColorRed
                : (book.DaysRemaining is <= 7 ? ThemeManager.Shared.ColorOrange : ThemeManager.Shared.ColorGreen));

        var row = new DockPanel();
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        var badge = LiquidGlassUI.CreatePillBadge(book.StatusBadgeText, badgeColor, fontSize: 11);
        badge.HorizontalAlignment = HorizontalAlignment.Right;
        right.Children.Add(badge);
        right.Children.Add(new TextBlock
        {
            Text = book.isReturnedDisplay(),
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0)
        });
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);

        var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock
        {
            Text = book.Title,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        if (!string.IsNullOrWhiteSpace(book.Author))
        {
            meta.Children.Add(new TextBlock
            {
                Text = book.Author,
                FontSize = 11.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                Margin = new Thickness(0, 0, 8, 0)
            });
        }
        if (!string.IsNullOrWhiteSpace(book.CallNumber))
        {
            meta.Children.Add(new TextBlock
            {
                Text = book.CallNumber,
                FontSize = 11,
                FontFamily = new FontFamily("Consolas, Courier New"),
                Foreground = ThemeManager.Shared.TextSecondary
            });
        }
        left.Children.Add(meta);
        if (!string.IsNullOrWhiteSpace(book.Location))
        {
            left.Children.Add(new TextBlock
            {
                Text = book.Location,
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextMuted,
                Margin = new Thickness(0, 2, 0, 0)
            });
        }
        row.Children.Add(left);
        return LiquidGlassUI.CreateContentCard(row, cornerRadius: 14, padding: new Thickness(16, 12, 16, 12));
    }

    // MARK: - Tab 1: 馆藏检索

    private UIElement BuildSearchSection()
    {
        var root = new StackPanel();

        // 顶部液态玻璃大搜索栏
        var searchGrid = new Grid();
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bar = LiquidGlassUI.CreateSearchBar("搜索书名、著者、ISBN 或索书号", _searchKeyword, kw =>
        {
            _searchKeyword = kw;
            if (string.IsNullOrEmpty(kw)) _searchResults.Clear();
            SyncSearchToolbarState();
            RenderSearchResults();
        }, PerformSearch);
        bar.BorderThickness = new Thickness(0);
        bar.Background = Brushes.Transparent;
        _searchInputBox = bar.Tag as TextBox;
        Grid.SetColumn(bar, 0);
        searchGrid.Children.Add(bar);

        _searchBtn = LiquidGlassUI.CreateGlassButton(_isSearching ? "检索中" : "检索", prominent: true, compact: true);
        _searchBtn.Padding = new Thickness(16, 6, 16, 6);
        _searchBtn.Margin = new Thickness(8, 0, 0, 0);
        _searchBtn.IsEnabled = !_isSearching;
        _searchBtn.Click += (_, _) => PerformSearch();
        Grid.SetColumn(_searchBtn, 1);
        searchGrid.Children.Add(_searchBtn);

        var searchCard = LiquidGlassUI.CreateGlassCard(searchGrid, cornerRadius: 16, padding: new Thickness(10, 6, 10, 6));
        searchCard.Margin = new Thickness(0, 0, 0, 10);
        root.Children.Add(searchCard);

        _searchCountLabel = new TextBlock
        {
            FontSize = 11.5,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(2, 0, 0, 10),
            Visibility = Visibility.Collapsed
        };
        root.Children.Add(_searchCountLabel);

        // 校区筛选芯片 + 仅看纸质馆藏
        var filterRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var toggleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        toggleRow.Children.Add(new TextBlock
        {
            Text = "仅看纸质馆藏",
            FontSize = 12,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        toggleRow.Children.Add(LiquidGlassUI.CreateToggleSwitch(_onlyWithHoldings, val =>
        {
            _onlyWithHoldings = val;
            RenderSearchResults();
        }));
        DockPanel.SetDock(toggleRow, Dock.Right);
        filterRow.Children.Add(toggleRow);

        _searchChipRow = new StackPanel { Orientation = Orientation.Horizontal };
        filterRow.Children.Add(_searchChipRow);
        root.Children.Add(filterRow);
        RenderSearchChips();

        // 热门关键词标签
        var hotRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        hotRow.Children.Add(new TextBlock
        {
            Text = "热门",
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextMuted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        foreach (var tag in QuickTags)
        {
            var t = tag;
            var tagBtn = LiquidGlassUI.CreateGlassButton(t, prominent: false, compact: true);
            tagBtn.FontSize = 11;
            tagBtn.Padding = new Thickness(9, 2.5, 9, 2.5);
            tagBtn.Margin = new Thickness(0, 0, 6, 0);
            tagBtn.Click += (_, _) =>
            {
                _searchKeyword = t;
                if (_searchInputBox != null) _searchInputBox.Text = t;
                PerformSearch();
            };
            hotRow.Children.Add(tagBtn);
        }
        root.Children.Add(hotRow);

        _searchResultsPanel = new StackPanel();
        root.Children.Add(_searchResultsPanel);
        RenderSearchResults();

        return root;
    }

    private void RenderSearchChips()
    {
        if (_searchChipRow == null) return;
        _searchChipRow.Children.Clear();
        for (int i = 0; i < CampusOptions.Length; i++)
        {
            int idx = i;
            var chip = LiquidGlassUI.CreateGlassButton(CampusOptions[i], prominent: _selectedCampusIndex == idx, compact: true);
            chip.Padding = new Thickness(12, 4, 12, 4);
            chip.Margin = new Thickness(0, 0, 7, 0);
            chip.Click += (_, _) =>
            {
                _selectedCampusIndex = idx;
                RenderSearchChips();
                RenderSearchResults();
            };
            _searchChipRow.Children.Add(chip);
        }
    }

    private List<CampusBookItem> FilteredSearchResults()
    {
        string kw = _selectedCampusIndex > 0 ? CampusOptions[_selectedCampusIndex] : string.Empty;
        return _searchResults.Where(item =>
        {
            if (!string.IsNullOrEmpty(kw) && !item.Holdings.Any(h => h.Campus.Contains(kw, StringComparison.Ordinal)))
                return false;
            if (_onlyWithHoldings)
            {
                var count = string.IsNullOrEmpty(kw)
                    ? item.Holdings.Count
                    : item.Holdings.Count(h => h.Campus.Contains(kw, StringComparison.Ordinal));
                if (count == 0) return false;
            }
            return true;
        }).ToList();
    }

    private void RenderSearchResults()
    {
        if (_searchBtn != null)
        {
            _searchBtn.IsEnabled = !_isSearching;
            if (_searchBtn.Content is Panel p)
            {
                foreach (var child in p.Children)
                {
                    if (child is TextBlock tb)
                    {
                        tb.Text = _isSearching ? "检索中" : "检索";
                        break;
                    }
                }
            }
        }
        if (_searchResultsPanel == null) return;
        _searchResultsPanel.Children.Clear();
        var filtered = FilteredSearchResults();

        if (_searchCountLabel != null)
        {
            if (_searchResults.Count > 0)
            {
                _searchCountLabel.Text = $"共找到 {_searchResults.Count} 本 · 当前筛选 {filtered.Count} 本";
                _searchCountLabel.Visibility = Visibility.Visible;
            }
            else
            {
                _searchCountLabel.Visibility = Visibility.Collapsed;
            }
        }

        if (_isSearching && filtered.Count == 0)
        {
            var loading = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 48, 0, 48) };
            loading.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 140, Height = 5, Margin = new Thickness(0, 0, 0, 10) });
            loading.Children.Add(new TextBlock
            {
                Text = "正在检索全校馆藏...",
                FontSize = 13,
                Foreground = ThemeManager.Shared.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            _searchResultsPanel.Children.Add(loading);
            return;
        }

        if (filtered.Count == 0)
        {
            _searchResultsPanel.Children.Add(LiquidGlassUI.CreateEmptyHintCard(
                "\uE721",
                _searchResults.Count == 0 ? "输入关键词搜索全校馆藏与借阅状态" : "当前校区筛选下暂无匹配图书"));
            return;
        }

        string campusKw = _selectedCampusIndex > 0 ? CampusOptions[_selectedCampusIndex] : string.Empty;
        foreach (var item in filtered)
        {
            var card = BuildBookResultCard(item, campusKw);
            card.Margin = new Thickness(0, 0, 0, 9);
            _searchResultsPanel.Children.Add(card);
        }
    }

    private Border BuildBookResultCard(CampusBookItem item, string campusKw)
    {
        var stack = new StackPanel();
        var top = new DockPanel();

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var collectBtn = LiquidGlassUI.CreateGlassButton("收藏", prominent: false, compact: true);
        collectBtn.Margin = new Thickness(0, 0, 6, 0);
        collectBtn.Click += (_, _) => _ = RunBookActionAsync(collectBtn, () => LibrarySearchService.Shared.CollectBookAsync(item), "已收藏图书");
        actions.Children.Add(collectBtn);

        var shelfBtn = LiquidGlassUI.CreateGlassButton("书架", prominent: false, compact: true);
        shelfBtn.Click += (_, _) => _ = RunBookActionAsync(shelfBtn, () => LibrarySearchService.Shared.AddBookToShelfAsync(item), "已加入书架");
        actions.Children.Add(shelfBtn);
        DockPanel.SetDock(actions, Dock.Right);
        top.Children.Add(actions);

        var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock
        {
            Text = item.Title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            TextWrapping = TextWrapping.Wrap
        });
        var sub = string.Join(" · ", new[] { item.Authors, item.Publishers, item.Year }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!string.IsNullOrEmpty(sub))
        {
            left.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        top.Children.Add(left);
        stack.Children.Add(top);

        var visibleHoldings = string.IsNullOrEmpty(campusKw)
            ? item.Holdings
            : item.Holdings.Where(h => h.Campus.Contains(campusKw, StringComparison.Ordinal)).ToList();

        if (visibleHoldings.Count > 0)
        {
            stack.Children.Add(new Border
            {
                Height = 1,
                Background = ThemeManager.Shared.ContentCardBorder,
                Margin = new Thickness(0, 9, 0, 7)
            });

            foreach (var h in visibleHoldings.Take(4))
            {
                var hRow = new DockPanel { Margin = new Thickness(0, 2.5, 0, 2.5) };
                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                right.Children.Add(new TextBlock
                {
                    Text = h.CallNumber,
                    FontSize = 11,
                    FontFamily = new FontFamily("Consolas, Courier New"),
                    Foreground = ThemeManager.Shared.TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                });
                var stPill = LiquidGlassUI.CreatePillBadge(
                    h.Status,
                    h.IsAvailable ? ThemeManager.Shared.ColorGreen : Color.FromRgb(142, 142, 147),
                    fontSize: 10.5);
                stPill.Padding = new Thickness(7, 1.5, 7, 1.5);
                right.Children.Add(stPill);

                if (!h.IsAvailable && !string.IsNullOrWhiteSpace(h.Barcode))
                {
                    var barcode = h.Barcode;
                    var resBtn = LiquidGlassUI.CreateGlassButton("预约", prominent: false, compact: true);
                    resBtn.FontSize = 10.5;
                    resBtn.Padding = new Thickness(7, 1.5, 7, 1.5);
                    resBtn.Margin = new Thickness(6, 0, 0, 0);
                    resBtn.Click += (_, _) => _ = RunBookActionAsync(resBtn, () => LibrarySearchService.Shared.ReserveBookAsync(barcode), "已提交预约");
                    right.Children.Add(resBtn);
                }
                DockPanel.SetDock(right, Dock.Right);
                hRow.Children.Add(right);

                var leftH = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (!string.IsNullOrWhiteSpace(h.Campus))
                {
                    var cp = LiquidGlassUI.ApplyCapsuleRadius(new Border
                    {
                        Padding = new Thickness(7, 1.5, 7, 1.5),
                        Background = ThemeManager.Shared.PillBackground,
                        Margin = new Thickness(0, 0, 8, 0),
                        Child = new TextBlock
                        {
                            Text = h.Campus,
                            FontSize = 10.5,
                            FontWeight = FontWeights.Medium,
                            Foreground = ThemeManager.Shared.TextSecondary
                        }
                    }, initialRadius: 9);
                    leftH.Children.Add(cp);
                }
                leftH.Children.Add(new TextBlock
                {
                    Text = h.Location,
                    FontSize = 11.5,
                    Foreground = ThemeManager.Shared.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });
                hRow.Children.Add(leftH);
                stack.Children.Add(hRow);
            }
        }

        return LiquidGlassUI.CreateContentCard(stack, cornerRadius: 14, padding: new Thickness(16));
    }

    private async Task RunBookActionAsync(Button button, Func<Task<(bool Success, string Message)>> action, string fallbackOk)
    {
        button.IsEnabled = false;
        var expectedUser = (SettingsManager.Shared.PortalUsername ?? string.Empty).Trim();
        try
        {
            var (ok, msg) = await action().ConfigureAwait(false);
            AppEvents.InvokeOnUI(() =>
            {
                if (!string.Equals((SettingsManager.Shared.PortalUsername ?? string.Empty).Trim(), expectedUser, StringComparison.Ordinal))
                {
                    return;
                }
                _store.ShowToast(string.IsNullOrWhiteSpace(msg) ? fallbackOk : msg, isError: !ok);
            });
        }
        catch (Exception ex)
        {
            AppEvents.InvokeOnUI(() =>
            {
                if (!string.Equals((SettingsManager.Shared.PortalUsername ?? string.Empty).Trim(), expectedUser, StringComparison.Ordinal))
                {
                    return;
                }
                _store.ShowToast($"操作失败：{ex.Message}", isError: true);
            });
        }
        finally
        {
            AppEvents.InvokeOnUI(() => button.IsEnabled = true);
        }
    }

    private void SyncSearchToolbarState()
    {
        _store.LibrarySearchHasQuery = !string.IsNullOrWhiteSpace(_searchKeyword);
        _store.LibraryIsSearching = _isSearching;
    }

    private void PerformSearch()
    {
        var kw = _searchKeyword.Trim();
        if (string.IsNullOrEmpty(kw)) return;

        var gen = ++_searchGeneration;
        _isSearching = true;
        SyncSearchToolbarState();
        _store.RaiseStateChanged();
        RenderSearchResults();

        Task.Run(async () =>
        {
            List<CampusBookItem> items;
            string? err;
            try
            {
                (items, err) = await LibrarySearchService.Shared.SearchAsync(kw, page: 1, size: 20).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                items = new List<CampusBookItem>();
                err = ex.Message;
            }
            AppEvents.InvokeOnUI(() =>
            {
                if (gen != _searchGeneration) return;
                _isSearching = false;
                SyncSearchToolbarState();
                _store.RaiseStateChanged();
                if (!string.IsNullOrEmpty(err) && items.Count == 0)
                {
                    _store.ShowToast($"馆藏检索失败：{err}", isError: true);
                }
                else
                {
                    _searchResults = items;
                }
                RenderSearchResults();
            });
        });
    }
}

internal static class BorrowDisplayExtensions
{
    public static string isReturnedDisplay(this CampusBorrowedBook book) =>
        book.IsReturned ? $"已归还 {book.RealReturnDate ?? ""}".Trim() : $"应还 {book.DueDate}";
}
