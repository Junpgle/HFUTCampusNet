using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HFUTCampusNet;

/// <summary>
/// 空教室查询与三栏智能自习推荐视图（1:1 复刻 macOS CampusEmptyClassroomView.swift）。
/// </summary>
public sealed class CampusEmptyClassroomView : System.Windows.Controls.UserControl
{
    private sealed class DisplayRow
    {
        public ClassroomOccupationItem Room { get; init; } = new();
        public string SummaryText { get; init; } = string.Empty;
        public RoomFreeLevel SummaryLevel { get; init; }
        public bool IsAllDayFree { get; init; }
        public bool IsRestOfDayFree { get; init; }
        public bool IsFreeNow { get; init; }
    }

    private readonly CampusAppStore _store = CampusAppStore.Shared;

    private int? _selectedBuildingId;
    private int _selectedFloor;
    private int _statusFilter;
    private string _searchKeyword = string.Empty;
    private bool _isLoading = true;
    private int _loadGeneration;

    private StudyCampus _lastCampus;
    private string _lastDateString = string.Empty;
    private int _lastRefreshToken;

    private List<CampusBuildingOption> _buildings = new();
    private List<DisplayRow> _allRows = new();
    private string _lastSyncShort = "未同步";
    private string _diningBadgeText = string.Empty;

    // 持久布局槽位（搜索栏持久驻留避免按键失焦）
    private readonly Border _recommendationHost = new();
    private readonly StackPanel _buildingChipsPanel = new() { Orientation = Orientation.Horizontal };
    private readonly ComboBox _floorCombo = new();
    private readonly ComboBox _statusCombo = new();
    private bool _pendingRefreshAfterDropDown;
    private readonly Border _timeScaleHeader = new();
    private readonly ContentControl _listHost = new();
    private readonly StackPanel _rowsStack = new();
    private readonly Border _footerBar = new();

    public CampusEmptyClassroomView()
    {
        _lastCampus = _store.EmptyRoomCampus;
        _lastDateString = _store.EmptyRoomDateString;
        _lastRefreshToken = _store.EmptyRoomRefreshToken;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Row 0: 三栏智能推荐 + 单行筛选栏
        var topPanel = new StackPanel { Margin = new Thickness(20, 12, 20, 10) };
        _recommendationHost.Margin = new Thickness(0, 0, 0, 10);
        topPanel.Children.Add(_recommendationHost);
        topPanel.Children.Add(BuildFilterBar());
        Grid.SetRow(topPanel, 0);
        grid.Children.Add(topPanel);

        // Row 1: 共享时间刻度头
        Grid.SetRow(_timeScaleHeader, 1);
        grid.Children.Add(_timeScaleHeader);

        // Row 2: 列表区
        Grid.SetRow(_listHost, 2);
        grid.Children.Add(_listHost);

        // Row 3: 底部状态栏
        Grid.SetRow(_footerBar, 3);
        grid.Children.Add(_footerBar);

        Content = grid;
        ThemeManager.Shared.ThemeChanged += () => AppEvents.InvokeOnUI(() =>
        {
            ThemeManager.Shared.ApplyComboBoxTheme(_floorCombo);
            ThemeManager.Shared.ApplyComboBoxTheme(_statusCombo);
            RenderRecommendationPanel();
            RenderBuildingChips();
            RenderTimeScaleHeader();
            RenderRowsAndFooter();
        });

        RenderTimeScaleHeader();
        RenderRecommendationPanel();
        RenderBuildingChips();
        RenderRowsAndFooter();
    }

    public void OnActivated()
    {
        _lastCampus = _store.EmptyRoomCampus;
        _lastDateString = _store.EmptyRoomDateString;
        _lastRefreshToken = _store.EmptyRoomRefreshToken;
        LoadCachedAndSync(forceRefresh: false);
    }

    public void RefreshView()
    {
        if (_floorCombo.IsDropDownOpen || _statusCombo.IsDropDownOpen)
        {
            _pendingRefreshAfterDropDown = true;
            return;
        }

        bool campusChanged = _lastCampus != _store.EmptyRoomCampus;
        bool dateChanged = _lastDateString != _store.EmptyRoomDateString;
        bool tokenChanged = _lastRefreshToken != _store.EmptyRoomRefreshToken;

        if (campusChanged || dateChanged || tokenChanged)
        {
            _lastCampus = _store.EmptyRoomCampus;
            _lastDateString = _store.EmptyRoomDateString;
            _lastRefreshToken = _store.EmptyRoomRefreshToken;
            if (campusChanged) _selectedBuildingId = null;
            LoadCachedAndSync(forceRefresh: tokenChanged);
            return;
        }

        RenderTimeScaleHeader();
        RenderRecommendationPanel();
        RenderBuildingChips();
        RenderRowsAndFooter();
    }

    private StudyCampus SelectedCampus => _store.EmptyRoomCampus;
    private string SelectedDateString => _store.EmptyRoomDateString;
    private bool IsToday => SelectedDateString == EmptyClassroomService.TodayDateString();
    private bool IsTomorrow => SelectedDateString == EmptyClassroomService.TomorrowDateString();
    private string TomorrowShort
    {
        get
        {
            var s = EmptyClassroomService.TomorrowDateString();
            return s.Length >= 5 ? s[^5..] : s;
        }
    }

    private List<CampusBuildingOption> CampusBuildings =>
        (_buildings.Count > 0 ? _buildings : EmptyClassroomService.AllBuildings)
            .Where(b => b.CampusId == (int)SelectedCampus)
            .ToList();

    private List<CampusBuildingOption> MainBuildings =>
        CampusBuildings
            .Where(b => b.IsPreferredStudyBuilding)
            .OrderBy(b => b.CleanName, Comparer<string>.Create((a, b) => SelectedCampus.CompareBuildingNames(a, b)))
            .ToList();

    private List<CampusBuildingOption> ExtraBuildings =>
        CampusBuildings
            .Where(b => !b.IsPreferredStudyBuilding)
            .OrderBy(b => b.CleanName, Comparer<string>.Create((a, b) => SelectedCampus.CompareBuildingNames(a, b)))
            .ToList();

    // MARK: - 持久筛选栏

    private Grid BuildFilterBar()
    {
        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var chipScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _buildingChipsPanel,
            Margin = new Thickness(0, 0, 10, 0)
        };
        Grid.SetColumn(chipScroll, 0);
        bar.Children.Add(chipScroll);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        _floorCombo.Width = 92;
        _floorCombo.Height = 28;
        _floorCombo.Margin = new Thickness(0, 0, 8, 0);
        _floorCombo.Items.Add("全部楼层");
        for (int f = 1; f <= 5; f++) _floorCombo.Items.Add($"{f} 楼");
        _floorCombo.SelectedIndex = 0;
        _floorCombo.SelectionChanged += (_, _) =>
        {
            _selectedFloor = Math.Max(0, _floorCombo.SelectedIndex);
            RenderRowsAndFooter();
        };
        _floorCombo.DropDownClosed += (_, _) =>
        {
            if (_pendingRefreshAfterDropDown)
            {
                _pendingRefreshAfterDropDown = false;
                RefreshView();
            }
        };
        ThemeManager.Shared.ApplyComboBoxTheme(_floorCombo);
        controls.Children.Add(_floorCombo);

        _statusCombo.Width = 94;
        _statusCombo.Height = 28;
        _statusCombo.Margin = new Thickness(0, 0, 8, 0);
        foreach (var s in new[] { "全部状态", "全天无课", "余下无课", "当前空闲", "当前占用" })
            _statusCombo.Items.Add(s);
        _statusCombo.SelectedIndex = 0;
        _statusCombo.SelectionChanged += (_, _) =>
        {
            _statusFilter = Math.Max(0, _statusCombo.SelectedIndex);
            RenderRowsAndFooter();
        };
        _statusCombo.DropDownClosed += (_, _) =>
        {
            if (_pendingRefreshAfterDropDown)
            {
                _pendingRefreshAfterDropDown = false;
                RefreshView();
            }
        };
        ThemeManager.Shared.ApplyComboBoxTheme(_statusCombo);
        controls.Children.Add(_statusCombo);

        var search = LiquidGlassUI.CreateSearchBar("搜索教室", _searchKeyword, kw =>
        {
            _searchKeyword = kw;
            RenderRowsAndFooter();
        });
        search.Width = 150;
        controls.Children.Add(search);

        Grid.SetColumn(controls, 1);
        bar.Children.Add(controls);
        return bar;
    }

    private void RenderBuildingChips()
    {
        _buildingChipsPanel.Children.Clear();

        _buildingChipsPanel.Children.Add(CreateBuildingChip("常用楼", active: !_selectedBuildingId.HasValue, () =>
        {
            _selectedBuildingId = null;
            RenderBuildingChips();
            LoadCachedAndSync(forceRefresh: false);
        }));

        foreach (var b in MainBuildings)
        {
            int bid = b.BuildingId;
            _buildingChipsPanel.Children.Add(CreateBuildingChip(b.CleanName, active: _selectedBuildingId == bid, () =>
            {
                _selectedBuildingId = bid;
                RenderBuildingChips();
                LoadCachedAndSync(forceRefresh: false);
            }));
        }

        var extras = ExtraBuildings;
        if (extras.Count > 0)
        {
            var selectedExtra = _selectedBuildingId.HasValue ? extras.FirstOrDefault(e => e.BuildingId == _selectedBuildingId.Value) : null;
            var moreBtn = CreateBuildingChip($"{selectedExtra?.CleanName ?? "其他楼栋"} ▾", active: selectedExtra != null, () => { });
            moreBtn.Click += (_, _) =>
            {
                var menu = new ContextMenu();
                foreach (var ex in extras)
                {
                    int bid = ex.BuildingId;
                    var item = new MenuItem
                    {
                        Header = ex.CleanName,
                        IsCheckable = true,
                        IsChecked = _selectedBuildingId == bid
                    };
                    item.Click += (_, _) =>
                    {
                        _selectedBuildingId = bid;
                        RenderBuildingChips();
                        LoadCachedAndSync(forceRefresh: false);
                    };
                    menu.Items.Add(item);
                }
                menu.PlacementTarget = moreBtn;
                menu.IsOpen = true;
            };
            _buildingChipsPanel.Children.Add(moreBtn);
        }
    }

    private Button CreateBuildingChip(string title, bool active, Action onClick)
    {
        var btn = LiquidGlassUI.CreateGlassButton(
            title,
            prominent: active,
            compact: true);
        btn.Margin = new Thickness(0, 0, 6, 0);
        btn.Padding = new Thickness(11, 4, 11, 4);
        if (onClick != null) btn.Click += (_, _) => onClick();
        return btn;
    }

    // MARK: - 顶部三栏智能推荐面板

    private void RenderRecommendationPanel()
    {
        var service = EmptyClassroomService.Shared;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = BuildCurrentStudyColumn(service);
        left.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        var div1 = new Border { Background = ThemeManager.Shared.ContentCardBorder, Margin = new Thickness(0, 4, 0, 4) };
        Grid.SetColumn(div1, 1);
        grid.Children.Add(div1);

        var mid = BuildTodayRecColumn(service);
        mid.Margin = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(mid, 2);
        grid.Children.Add(mid);

        var div2 = new Border { Background = ThemeManager.Shared.ContentCardBorder, Margin = new Thickness(0, 4, 0, 4) };
        Grid.SetColumn(div2, 3);
        grid.Children.Add(div2);

        var right = BuildTomorrowRecColumn(service);
        right.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(right, 4);
        grid.Children.Add(right);

        _recommendationHost.Child = LiquidGlassUI.CreateGlassCard(grid, cornerRadius: 16, padding: new Thickness(14, 11, 14, 11));
    }

    private StackPanel BuildCurrentStudyColumn(EmptyClassroomService service)
    {
        var stack = new StackPanel();
        var cur = SettingsManager.Shared.CurrentStudyRoom;
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };

        if (cur != null)
        {
            var cancelBtn = LiquidGlassUI.CreateLinkButton("取消");
            cancelBtn.Click += (_, _) =>
            {
                service.ClearCurrentStudyRoom();
                _store.ShowToast("已取消当前自习室");
                RebuildFromCache();
            };
            DockPanel.SetDock(cancelBtn, Dock.Right);
            top.Children.Add(cancelBtn);
        }

        var tRow = new StackPanel { Orientation = Orientation.Horizontal };
        tRow.Children.Add(new TextBlock
        {
            Text = "当前自习室",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center
        });
        tRow.Children.Add(new TextBlock
        {
            Text = cur != null ? cur.RoomName : "未设定",
            FontSize = cur != null ? 12 : 11,
            FontWeight = cur != null ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = cur != null ? ThemeManager.Shared.TextPrimary : ThemeManager.Shared.TextMuted,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        top.Children.Add(tRow);
        stack.Children.Add(top);

        if (cur == null)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "点击右侧推荐或下方「自习」，即可在有课前收到隔壁空教室切换提醒。",
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextSecondary,
                TextWrapping = TextWrapping.Wrap
            });
            return stack;
        }

        var pinned = service.CachedRooms.FirstOrDefault(r =>
            r.RoomId == cur.RoomId && r.DateString == EmptyClassroomService.TodayDateString());
        if (pinned == null)
        {
            stack.Children.Add(new TextBlock
            {
                Text = _isLoading ? "正在同步该自习室今日排课..." : "刷新后将自动分析冲突与附近换座",
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextSecondary
            });
            return stack;
        }

        var curCampus = Enum.IsDefined(typeof(StudyCampus), cur.CampusId) ? (StudyCampus)cur.CampusId : SelectedCampus;
        var (occ, ongoing, minsUntil, recs) = service.NearbySwitchRecommendations(pinned, curCampus, limit: 3);

        if (occ != null)
        {
            bool urgent = ongoing || (minsUntil ?? 99) <= 35;
            string statusText = ongoing
                ? $"当前有{occ.CauseTitle}：{occ.ShortCourseName} ({occ.StartTimeString}-{occ.EndTimeString})"
                : (minsUntil is <= 35
                    ? $"{minsUntil.Value} 分钟后有{occ.CauseTitle}（{occ.StartTimeString} {occ.ShortCourseName}）"
                    : $"可自习至 {occ.StartTimeString}，附近全空：");

            var sRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            sRow.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = LiquidGlassUI.FrozenBrush(urgent ? ThemeManager.Shared.ColorOrange : ThemeManager.Shared.ColorGreen),
                Margin = new Thickness(0, 0, 5, 0)
            });
            sRow.Children.Add(new TextBlock
            {
                Text = statusText,
                FontSize = 11,
                Foreground = urgent ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorOrange) : ThemeManager.Shared.TextSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(sRow);

            if (recs.Count > 0)
            {
                var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var rec in recs)
                {
                    var shortProx = rec.Proximity.BadgeText.Replace("同楼层 · ", "");
                    var btn = LiquidGlassUI.CreateGlassButton($"{rec.Room.ShortRoomCode} ({shortProx})", prominent: false, compact: true);
                    btn.FontSize = 10.5;
                    btn.Padding = new Thickness(7, 2.5, 7, 2.5);
                    btn.Margin = new Thickness(0, 0, 5, 0);
                    var room = rec.Room;
                    btn.Click += (_, _) => SelectTodayStudyRoom(room);
                    btnRow.Children.Add(btn);
                }
                stack.Children.Add(new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = btnRow
                });
            }
        }
        else
        {
            var sRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
            sRow.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorGreen),
                Margin = new Thickness(0, 0, 5, 0)
            });
            sRow.Children.Add(new TextBlock
            {
                Text = "今日余下时段无课（至 22:00 闭楼无需换座）",
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(sRow);
            stack.Children.Add(new TextBlock
            {
                Text = "排课变动时将自动推荐附近空教室",
                FontSize = 10.5,
                Foreground = ThemeManager.Shared.TextMuted
            });
        }

        return stack;
    }

    private StackPanel BuildTodayRecColumn(EmptyClassroomService service)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "今日全天无课推荐",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary,
            Margin = new Thickness(0, 0, 0, 3)
        });
        stack.Children.Add(new TextBlock
        {
            Text = "08:00–22:00 无排课，点击设为当前自习室",
            FontSize = 10.5,
            Foreground = ThemeManager.Shared.TextMuted,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var recs = service.RecommendedTodayAllDayFreeRooms(SelectedCampus, limit: 6);
        int? curId = SettingsManager.Shared.CurrentStudyRoom?.RoomId;
        if (recs.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = _isLoading ? "正在同步..." : "暂无全天空闲教室",
                FontSize = 11,
                Foreground = ThemeManager.Shared.TextMuted
            });
            return stack;
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var room in recs)
        {
            var r = room;
            var btn = LiquidGlassUI.CreateGlassButton(r.RoomName, prominent: r.RoomId == curId, compact: true);
            btn.Padding = new Thickness(8, 2.5, 8, 2.5);
            btn.Margin = new Thickness(0, 0, 5, 0);
            btn.ToolTip = $"{r.RoomName}（{r.InferredFloor}F · 全天无课）";
            btn.Click += (_, _) => SelectTodayStudyRoom(r);
            row.Children.Add(btn);
        }
        stack.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = row
        });
        return stack;
    }

    private StackPanel BuildTomorrowRecColumn(EmptyClassroomService service)
    {
        var stack = new StackPanel();
        var nextRec = SettingsManager.Shared.NextDayStudyRoom;
        bool sameCampus = nextRec != null && nextRec.CampusId == (int)SelectedCampus;

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        if (sameCampus && nextRec != null)
        {
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(new TextBlock
            {
                Text = $"已约 {nextRec.RoomName}",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorBlue),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            var cancelBtn = LiquidGlassUI.CreateLinkButton("取消");
            cancelBtn.Click += (_, _) =>
            {
                service.ClearNextDayStudyRoom();
                _store.ShowToast("已取消明日自习室预约");
                RebuildFromCache();
            };
            right.Children.Add(cancelBtn);
            DockPanel.SetDock(right, Dock.Right);
            top.Children.Add(right);
        }

        top.Children.Add(new TextBlock
        {
            Text = $"明日全天无课 ({TomorrowShort})",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextSecondary
        });
        stack.Children.Add(top);

        var rec = service.BuildTomorrowRecommendation(SelectedCampus, limit: 5);
        if (rec == null)
        {
            stack.Children.Add(new TextBlock
            {
                Text = _isLoading ? "正在同步明日排课..." : "刷新后自动推荐明日搬书教室",
                FontSize = 10.5,
                Foreground = ThemeManager.Shared.TextMuted
            });
            return stack;
        }

        Brush statusBrush = rec.IsCurrentRoomAllDayFreeTomorrow
            ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorGreen)
            : (rec.CurrentRoomTomorrowFirstOccupation != null
                ? LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorOrange)
                : ThemeManager.Shared.TextSecondary);

        string statusLine = "离校前可预约明日全天无课且今晚空闲的教室：";
        if (!string.IsNullOrEmpty(rec.CurrentStudyRoomName))
        {
            if (rec.IsCurrentRoomAllDayFreeTomorrow)
                statusLine = $"{rec.CurrentStudyRoomName} 明天继续全天无课，无需搬书";
            else if (rec.CurrentRoomTomorrowFirstOccupation is RoomOccupationSlot firstOcc)
                statusLine = $"{rec.CurrentStudyRoomName} 明天 {firstOcc.StartTimeString} 有课，离校前建议搬至：";
        }

        stack.Children.Add(new TextBlock
        {
            Text = statusLine,
            FontSize = 10.5,
            Foreground = statusBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var cand in rec.Candidates.Take(5))
        {
            var r = cand.Room;
            bool reserved = sameCampus && nextRec?.RoomId == r.RoomId;
            var btn = LiquidGlassUI.CreateGlassButton(r.RoomName, prominent: reserved, compact: true);
            btn.Padding = new Thickness(8, 2.5, 8, 2.5);
            btn.Margin = new Thickness(0, 0, 5, 0);
            btn.ToolTip = $"{r.RoomName}（{cand.BadgeText}，点击预约或取消）";
            btn.Click += (_, _) => ToggleTomorrowRoom(r);
            row.Children.Add(btn);
        }
        stack.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = row
        });
        return stack;
    }

    // MARK: - 共享时间刻度头、教室列表与底栏

    private void RenderTimeScaleHeader()
    {
        var grid = new Grid { Margin = new Thickness(34, 2, 34, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });

        var leftLbl = new TextBlock
        {
            Text = "教室与状态",
            FontSize = 10.5,
            FontWeight = FontWeights.Medium,
            Foreground = ThemeManager.Shared.TextMuted
        };
        Grid.SetColumn(leftLbl, 0);
        grid.Children.Add(leftLbl);

        var scale = new DockPanel { Margin = new Thickness(12, 0, 12, 0) };
        var ticks = new Grid();
        var times = new[] { "08:00", "12:00", "16:00", "20:00", "22:00" };
        for (int i = 0; i < times.Length; i++)
        {
            ticks.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = i == times.Length - 1 ? GridLength.Auto : new GridLength(1, GridUnitType.Star)
            });
            var tb = new TextBlock
            {
                Text = times[i],
                FontSize = 10,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Shared.TextMuted
            };
            Grid.SetColumn(tb, i);
            ticks.Children.Add(tb);
        }
        scale.Children.Add(ticks);
        Grid.SetColumn(scale, 1);
        grid.Children.Add(scale);

        _timeScaleHeader.Child = grid;
    }

    private List<DisplayRow> FilteredRows()
    {
        var kw = _searchKeyword.Trim();
        return _allRows.Where(r =>
        {
            if (_selectedBuildingId.HasValue && r.Room.BuildingId != _selectedBuildingId.Value) return false;
            if (_selectedFloor > 0 && r.Room.InferredFloor != _selectedFloor) return false;
            if (!string.IsNullOrEmpty(kw) && !r.Room.RoomName.Contains(kw, StringComparison.OrdinalIgnoreCase)) return false;
            return _statusFilter switch
            {
                1 => r.IsAllDayFree,
                2 => r.IsRestOfDayFree,
                3 => r.IsFreeNow,
                4 => !r.IsFreeNow,
                _ => true
            };
        }).ToList();
    }

    private void RenderRowsAndFooter()
    {
        var filtered = FilteredRows();
        int nowMin = EmptyClassroomService.CurrentMinutesOfDay();
        int? curId = SettingsManager.Shared.CurrentStudyRoom?.RoomId;
        int? nextId = SettingsManager.Shared.NextDayStudyRoom?.RoomId;

        if (_isLoading && _allRows.Count == 0)
        {
            var loading = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            loading.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 160, Height = 5, Margin = new Thickness(0, 0, 0, 12) });
            loading.Children.Add(new TextBlock
            {
                Text = "正在加载空教室数据...",
                FontSize = 13.5,
                Foreground = ThemeManager.Shared.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            var box = LiquidGlassUI.CreateGlassCard(loading, cornerRadius: 18, padding: new Thickness(28));
            box.HorizontalAlignment = HorizontalAlignment.Center;
            box.VerticalAlignment = VerticalAlignment.Center;
            _listHost.Content = box;
        }
        else if (filtered.Count == 0)
        {
            var empty = LiquidGlassUI.CreateEmptyHintCard(
                "\uE80F",
                _allRows.Count == 0 ? "暂无缓存数据，请点击右上角刷新按钮 (Ctrl+R)" : "当前筛选条件下没有匹配教室");
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            _listHost.Content = empty;
        }
        else
        {
            _rowsStack.Children.Clear();
            foreach (var row in filtered)
            {
                bool pinned = IsTomorrow ? (row.Room.RoomId == nextId) : (row.Room.RoomId == curId);
                var card = BuildClassroomCard(row, nowMin, pinned);
                card.Margin = new Thickness(0, 0, 0, 8);
                _rowsStack.Children.Add(card);
            }

            if (_listHost.Content is not ScrollViewer)
            {
                _listHost.Content = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Padding = new Thickness(20, 4, 20, 12),
                    Content = _rowsStack
                };
            }
        }

        RenderFooter(filtered);
    }

    private Border BuildClassroomCard(DisplayRow row, int nowMin, bool isPinned)
    {
        Color statusColor = row.SummaryLevel switch
        {
            RoomFreeLevel.AllDayFree or RoomFreeLevel.RestOfDayFree => ThemeManager.Shared.ColorGreen,
            RoomFreeLevel.PartiallyFree => ThemeManager.Shared.ColorBlue,
            RoomFreeLevel.SoonOccupied => ThemeManager.Shared.ColorOrange,
            _ => ThemeManager.Shared.ColorRed
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });

        // 左列：教室名称与状态
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
        nameRow.Children.Add(new TextBlock
        {
            Text = row.Room.RoomName,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Shared.TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (row.Room.InferredFloor > 0)
        {
            nameRow.Children.Add(new TextBlock
            {
                Text = $"{row.Room.InferredFloor}F",
                FontSize = 10.5,
                Foreground = ThemeManager.Shared.TextMuted,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        if (isPinned)
        {
            var badge = LiquidGlassUI.CreatePillBadge(IsTomorrow ? "明日预约" : "当前自习", ThemeManager.Shared.ColorBlue, fontSize: 10);
            badge.Padding = new Thickness(6, 1, 6, 1);
            badge.Margin = new Thickness(6, 0, 0, 0);
            nameRow.Children.Add(badge);
        }
        left.Children.Add(nameRow);

        var stRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        stRow.Children.Add(new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = LiquidGlassUI.FrozenBrush(statusColor),
            Margin = new Thickness(0, 0, 5, 0)
        });
        stRow.Children.Add(new TextBlock
        {
            Text = row.SummaryText,
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        left.Children.Add(stRow);
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        // 中列：08:00–22:00 时间条（去前缀，按蓝/红/橙着色）
        var timeline = BuildTimelineBar(row.Room.Occupations, nowMin);
        timeline.Margin = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(timeline, 1);
        grid.Children.Add(timeline);

        // 右列：课表 + 自习/预约
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        var scheduleBtn = LiquidGlassUI.CreateGlassButton("课表", prominent: false, compact: true);
        scheduleBtn.Margin = new Thickness(0, 0, 8, 0);
        var roomRef = row.Room;
        scheduleBtn.Click += (_, _) =>
        {
            var win = new ClassroomSemesterScheduleWindow(roomRef);
            win.Show();
        };
        actions.Children.Add(scheduleBtn);

        string actLabel = IsTomorrow ? (isPinned ? "取消" : "预约") : (isPinned ? "取消" : "自习");
        var studyBtn = LiquidGlassUI.CreateGlassButton(actLabel, prominent: isPinned, compact: true);
        studyBtn.Click += (_, _) =>
        {
            if (IsTomorrow) ToggleTomorrowRoom(roomRef);
            else ToggleTodayRoom(roomRef);
        };
        actions.Children.Add(studyBtn);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        Color? tint = isPinned
            ? LiquidGlassUI.WithAlpha(ThemeManager.Shared.ColorBlue, ThemeManager.Shared.IsDarkTheme ? (byte)32 : (byte)20)
            : null;
        return LiquidGlassUI.CreateContentCard(grid, cornerRadius: 12, padding: new Thickness(14, 9, 14, 9), tint: tint);
    }

    private Border BuildTimelineBar(List<RoomOccupationSlot> occupations, int nowMin)
    {
        const double dayStart = 8.0 * 60.0;
        const double daySpan = 14.0 * 60.0;
        var canvas = new Canvas { Height = 22, ClipToBounds = true };

        var track = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = ThemeManager.Shared.PillBackground,
            Height = 22,
            Child = canvas
        };

        void Draw()
        {
            canvas.Children.Clear();
            double w = canvas.ActualWidth;
            if (w <= 4) return;

            foreach (var occ in occupations)
            {
                double s = Math.Max(dayStart, CurrentLessonMetrics.Minute(occ.StartTimeString, 8 * 60));
                double e = Math.Min(dayStart + daySpan, CurrentLessonMetrics.Minute(occ.EndTimeString, 22 * 60));
                if (e <= s) continue;

                double x = ((s - dayStart) / daySpan) * w;
                double barW = Math.Max(16, ((e - s) / daySpan) * w);
                string upper = (occ.ActivityType ?? string.Empty).ToUpperInvariant();
                Color c = upper.Contains("EXAM")
                    ? ThemeManager.Shared.ColorRed
                    : (upper.Contains("BORROW") || upper.Contains("ACTIVITY") || upper.Contains("SELF_STUDY")
                        ? ThemeManager.Shared.ColorOrange
                        : ThemeManager.Shared.ColorBlue);

                var seg = new Border
                {
                    Width = barW,
                    Height = 18,
                    CornerRadius = new CornerRadius(4.5),
                    Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(c, 214)),
                    ToolTip = $"{occ.CauseTitle}：{occ.ActivityName} ({occ.StartTimeString}-{occ.EndTimeString})",
                    Child = new TextBlock
                    {
                        Text = occ.ShortCourseName,
                        FontSize = 9.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.White,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(4, 0, 4, 0),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                Canvas.SetLeft(seg, x);
                Canvas.SetTop(seg, 2);
                canvas.Children.Add(seg);
            }

            if (IsToday && nowMin >= dayStart && nowMin <= dayStart + daySpan)
            {
                double nowX = ((nowMin - dayStart) / daySpan) * w;
                var line = new System.Windows.Shapes.Rectangle
                {
                    Width = 1.5,
                    Height = 22,
                    Fill = LiquidGlassUI.FrozenBrush(ThemeManager.Shared.ColorRed)
                };
                Canvas.SetLeft(line, nowX);
                Canvas.SetTop(line, 0);
                canvas.Children.Add(line);
            }
        }

        canvas.SizeChanged += (_, _) => Draw();
        return track;
    }

    private void RenderFooter(List<DisplayRow> rows)
    {
        int total = rows.Count;
        int allDayFree = rows.Count(r => r.IsAllDayFree);
        int restFree = rows.Count(r => r.IsRestOfDayFree);

        var dock = new DockPanel();

        var legends = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        legends.Children.Add(LegendDot(ThemeManager.Shared.ColorBlue, "上课"));
        legends.Children.Add(LegendDot(ThemeManager.Shared.ColorRed, "考试"));
        legends.Children.Add(LegendDot(ThemeManager.Shared.ColorOrange, "借用"));
        DockPanel.SetDock(legends, Dock.Right);
        dock.Children.Add(legends);

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock
        {
            Text = $"{total} 间 · 全天无课 {allDayFree} · 余下无课 {restFree} · {_lastSyncShort}",
            FontSize = 11,
            Foreground = ThemeManager.Shared.TextSecondary,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!string.IsNullOrEmpty(_diningBadgeText))
        {
            var pill = LiquidGlassUI.CreatePillBadge(_diningBadgeText, ThemeManager.Shared.ColorOrange, fontSize: 10.5);
            pill.Padding = new Thickness(8, 2, 8, 2);
            pill.Margin = new Thickness(10, 0, 0, 0);
            left.Children.Add(pill);
        }
        dock.Children.Add(left);

        _footerBar.Background = LiquidGlassUI.FrozenBrush(
            ThemeManager.Shared.IsDarkTheme
                ? Color.FromArgb(26, 255, 255, 255)
                : Color.FromArgb(10, 0, 0, 0));
        _footerBar.BorderBrush = ThemeManager.Shared.ContentCardBorder;
        _footerBar.BorderThickness = new Thickness(0, 1, 0, 0);
        _footerBar.Padding = new Thickness(20, 8, 20, 8);
        _footerBar.Child = dock;
    }

    private static StackPanel LegendDot(Color color, string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Border
        {
            Width = 7,
            Height = 7,
            CornerRadius = new CornerRadius(2),
            Background = LiquidGlassUI.FrozenBrush(LiquidGlassUI.WithAlpha(color, 215)),
            Margin = new Thickness(0, 0, 4, 0)
        });
        row.Children.Add(new TextBlock { Text = text, FontSize = 10.5, Foreground = ThemeManager.Shared.TextSecondary });
        return row;
    }

    // MARK: - 动作与数据同步

    private void SelectTodayStudyRoom(ClassroomOccupationItem room)
    {
        EmptyClassroomService.Shared.SetCurrentStudyRoom(room, SelectedCampus, room.BuildingCode, room.BuildingName);
        _store.ShowToast($"已设为自习室：{room.RoomName}");
        RebuildFromCache();
    }

    private void ToggleTodayRoom(ClassroomOccupationItem room)
    {
        if (SettingsManager.Shared.CurrentStudyRoom?.RoomId == room.RoomId)
        {
            EmptyClassroomService.Shared.ClearCurrentStudyRoom();
            _store.ShowToast("已取消当前自习室");
        }
        else
        {
            EmptyClassroomService.Shared.SetCurrentStudyRoom(room, SelectedCampus, room.BuildingCode, room.BuildingName);
            _store.ShowToast($"已设为自习室：{room.RoomName}");
        }
        RebuildFromCache();
    }

    private void ToggleTomorrowRoom(ClassroomOccupationItem room)
    {
        if (SettingsManager.Shared.NextDayStudyRoom?.RoomId == room.RoomId)
        {
            EmptyClassroomService.Shared.ClearNextDayStudyRoom();
            _store.ShowToast("已取消明日自习室预约");
        }
        else
        {
            EmptyClassroomService.Shared.SetNextDayStudyRoom(room, SelectedCampus, room.BuildingCode, room.BuildingName, EmptyClassroomService.TomorrowDateString());
            _store.ShowToast($"已预约明日自习室：{room.RoomName}");
        }
        RebuildFromCache();
    }

    private void RebuildFromCache()
    {
        var rooms = EmptyClassroomService.Shared.CachedStudyRooms(SelectedCampus, SelectedDateString);
        RebuildRows(rooms);
    }

    private void RebuildRows(List<ClassroomOccupationItem> rooms)
    {
        var campus = SelectedCampus;
        bool todayFlag = IsToday;
        int nowMin = EmptyClassroomService.CurrentMinutesOfDay();
        int? curId = SettingsManager.Shared.CurrentStudyRoom?.RoomId;
        int? nextId = SettingsManager.Shared.NextDayStudyRoom?.RoomId;
        var preferred = campus.PreferredStudyBuildingNames();

        var effective = !_selectedBuildingId.HasValue
            ? rooms.Where(r =>
                r.RoomId == curId || r.RoomId == nextId ||
                preferred.Length == 0 ||
                preferred.Any(k => r.CleanBuildingName.Contains(k, StringComparison.Ordinal) || r.RoomName.Contains(k, StringComparison.Ordinal)))
                .ToList()
            : rooms;

        _allRows = effective.Select(room =>
        {
            var (text, level) = room.StatusSummary(todayFlag, nowMin);
            return new DisplayRow
            {
                Room = room,
                SummaryText = text,
                SummaryLevel = level,
                IsAllDayFree = room.IsAllDayFree,
                IsRestOfDayFree = room.IsRestOfDayFree(nowMin),
                IsFreeNow = room.IsFree(nowMin, nowMin + 1)
            };
        })
        .OrderBy(r => r.Room.RoomId == curId ? 0 : 1)
        .ThenBy(r => (int)r.SummaryLevel)
        .ThenBy(r => r.Room.RoomName, StringComparer.Ordinal)
        .ToList();

        _lastSyncShort = EmptyClassroomService.Shared.FormattedShortLastSync(campus);
        _isLoading = false;

        RenderRecommendationPanel();
        RenderBuildingChips();
        RenderRowsAndFooter();
    }

    private void LoadCachedAndSync(bool forceRefresh)
    {
        var campus = SelectedCampus;
        var dateStr = SelectedDateString;
        var gen = ++_loadGeneration;
        _isLoading = true;
        RenderRowsAndFooter();

        var service = EmptyClassroomService.Shared;
        service.FetchBuildings((list, _) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                if (gen != _loadGeneration) return;
                if (list != null && list.Count > 0) _buildings = list;

                void UpdateDiningBadge()
                {
                    if (dateStr == EmptyClassroomService.TodayDateString())
                    {
                        var allCampus = service.CachedStudyRooms(campus, dateStr);
                        if (allCampus.Count > 0)
                        {
                            var est = CampusDiningEstimate.Calculate((int)campus, dateStr, allCampus, service.IsCampusSnapshotComplete((int)campus, dateStr));
                            _diningBadgeText = $"食堂：午{est.Lunch.CrowdLabel} · 晚{est.Dinner.CrowdLabel}";
                        }
                        else
                        {
                            _diningBadgeText = string.Empty;
                        }
                    }
                    else
                    {
                        _diningBadgeText = string.Empty;
                    }
                }
                UpdateDiningBadge();

                var isTodayOrTomorrow = dateStr == EmptyClassroomService.TodayDateString() || dateStr == EmptyClassroomService.TomorrowDateString();
                if (isTodayOrTomorrow)
                {
                    var cached = service.CachedStudyRooms(campus, dateStr);
                    if (cached.Count > 0)
                    {
                        RebuildRows(cached);
                        if (!forceRefresh) return;
                    }

                    service.SyncTodayAndTomorrowStudyRooms((int)campus, forceRefresh, (ok, msg) =>
                    {
                        AppEvents.InvokeOnUI(() =>
                        {
                            if (gen != _loadGeneration) return;
                            if (forceRefresh)
                            {
                                _store.IsRefreshingEmptyRooms = false;
                                _store.RaiseStateChanged();
                            }
                            UpdateDiningBadge();
                            var updated = service.CachedStudyRooms(campus, dateStr);
                            RebuildRows(updated);
                            if (forceRefresh)
                            {
                                _store.ShowToast(msg ?? (ok ? "已刷新主力教学楼空教室" : "空教室刷新失败"), isError: !ok);
                            }
                        });
                    });
                }
                else
                {
                    Task.Run(async () =>
                    {
                        List<ClassroomOccupationItem> fetched;
                        try
                        {
                            fetched = await service.FetchRoomsForDateAsync(campus, dateStr, forceRefresh).ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            AppEvents.InvokeOnUI(() =>
                            {
                                if (gen != _loadGeneration) return;
                                if (forceRefresh)
                                {
                                    _store.IsRefreshingEmptyRooms = false;
                                    _store.RaiseStateChanged();
                                    _store.ShowToast($"空教室刷新失败：{ex.Message}", isError: true);
                                }
                                _isLoading = false;
                                RenderRowsAndFooter();
                            });
                            return;
                        }
                        AppEvents.InvokeOnUI(() =>
                        {
                            if (gen != _loadGeneration) return;
                            if (forceRefresh)
                            {
                                _store.IsRefreshingEmptyRooms = false;
                                _store.RaiseStateChanged();
                            }
                            RebuildRows(fetched);
                            if (forceRefresh)
                            {
                                _store.ShowToast($"已刷新 {fetched.Count} 间教室");
                            }
                        });
                    });
                }
            });
        }, forceRefresh: false);
    }
}
