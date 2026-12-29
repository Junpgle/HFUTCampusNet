using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace HFUTCampusNet;

/// <summary>
/// 主控制台侧边栏模块枚举（1:1 复刻 macOS 3.0.0 CampusMainSection，不含已下线的校园 AI 助手）。
/// </summary>
public enum CampusMainSection
{
    Dashboard = 0,
    HistoryStats,
    StudentPortrait,
    CourseSchedule,
    Academic,
    EmptyClassroom,
    Library,
    Settings
}

public static class CampusMainSectionExtensions
{
    public static readonly CampusMainSection[] AllCases = Enum.GetValues<CampusMainSection>();

    public static string Title(this CampusMainSection section) => section switch
    {
        CampusMainSection.Dashboard => "总览",
        CampusMainSection.HistoryStats => "用量统计",
        CampusMainSection.StudentPortrait => "综合画像",
        CampusMainSection.CourseSchedule => "课程表",
        CampusMainSection.Academic => "教务学业",
        CampusMainSection.EmptyClassroom => "空教室",
        CampusMainSection.Library => "图书馆",
        CampusMainSection.Settings => "偏好设置",
        _ => "总览"
    };

    public static string Subtitle(this CampusMainSection section) => section switch
    {
        CampusMainSection.Dashboard => "实时状态与校园服务入口",
        CampusMainSection.HistoryStats => "校园网流量 · 宿舍电费 · 一卡通",
        CampusMainSection.StudentPortrait => "餐饮消费 · 学业成就 · 综合素养",
        CampusMainSection.CourseSchedule => "全周课程与时间进度",
        CampusMainSection.Academic => "成绩单 · 排考校历 · 培养方案 · 教材评教",
        CampusMainSection.EmptyClassroom => "自习室空闲查询与推荐",
        CampusMainSection.Library => "借阅管理与馆藏检索",
        CampusMainSection.Settings => "账号配置 · 省电策略 · 应用更新",
        _ => string.Empty
    };

    public static string IconGlyph(this CampusMainSection section) => section switch
    {
        CampusMainSection.Dashboard => "\uE80A",       // ViewAll / Grid
        CampusMainSection.HistoryStats => "\uE9D2",    // BarChart
        CampusMainSection.StudentPortrait => "\uE77B", // Contact
        CampusMainSection.CourseSchedule => "\uE787",  // Calendar
        CampusMainSection.Academic => "\uE7BE",        // Education
        CampusMainSection.EmptyClassroom => "\uE80F",  // Building/Home
        CampusMainSection.Library => "\uE8F1",         // Library
        CampusMainSection.Settings => "\uE713",        // Settings
        _ => "\uE80A"
    };
}

/// <summary>
/// 按域细粒度变更标记，避免高频或无关数据变化打断当前页面的下拉框、输入焦点与滚动位置。
/// </summary>
[Flags]
public enum CampusStoreChangeArea
{
    None = 0,
    Dashboard = 1 << 0,
    HistoryStats = 1 << 1,
    StudentPortrait = 1 << 2,
    CourseSchedule = 1 << 3,
    Academic = 1 << 4,
    EmptyClassroom = 1 << 5,
    Library = 1 << 6,
    Settings = 1 << 7,
    Sidebar = 1 << 8,
    Toolbar = 1 << 9,
    All = Dashboard | HistoryStats | StudentPortrait | CourseSchedule | Academic | EmptyClassroom | Library | Settings | Sidebar | Toolbar
}

/// <summary>
/// 统一主窗口响应式状态中心（1:1 复刻 macOS CampusAppStore.swift）。
/// 连接所有后台服务与 3.0.0 主控制台视图，提供统一的 Loading、Toast、诊断与导航动作。
/// </summary>
public sealed class CampusAppStore
{
    public static CampusAppStore Shared { get; } = new();

    // 导航与子标签状态
    public CampusMainSection SelectedSection { get; set; } = CampusMainSection.Dashboard;
    public int UsageTab { get; set; }
    public int PortraitDomain { get; set; }
    public int AcademicTab { get; set; }
    public int LibraryTab { get; set; }
    public int CourseWeek { get; set; } = CourseScheduleService.Shared.CurrentSchedule?.CurrentWeek() ?? 1;
    public StudyCampus EmptyRoomCampus { get; set; } = EmptyClassroomService.Shared.CurrentPreferredCampus;
    public int EmptyRoomDateMode { get; set; } // 0: 今天, 1: 明天, 2: 自定义
    public DateTime EmptyRoomCustomDate { get; set; } = CourseCalendarHelper.BeijingToday;
    public string EmptyRoomDateString { get; set; } = EmptyClassroomService.TodayDateString();
    public int EmptyRoomRefreshToken { get; set; }
    public bool EmptyRoomSelectTomorrow { get; set; }

    public int MaxCourseWeek => Math.Max(20, CourseSchedule?.AllWeeks.LastOrDefault() ?? 20);

    // 数据快照
    public StudentPortraitEatData? PortraitData { get; set; }
    public CampusNetworkData NetworkData { get; set; } = new();
    public string SpeedCompact { get; set; } = "↓ 0B/s  ↑ 0B/s";
    public double TodayFlowMB { get; set; }
    public ElectricityData? ElectricityData { get; set; }
    public CampusCardData? CampusCardData { get; set; }
    public CourseScheduleData? CourseSchedule { get; set; }
    public AcademicDataSnapshot? AcademicSnapshot { get; set; }
    public StudyCampus PreferredCampus { get; set; } = EmptyClassroomService.Shared.CurrentPreferredCampus;
    public int EmptyRoomsFreeNow { get; set; }
    public int CachedRoomsCount { get; set; }
    public List<CampusBorrowedBook> CurrentLoans { get; set; } = new();
    public List<CampusBorrowedBook> HistoryLoans { get; set; } = new();
    public CampusBorrowedBook? NearestDueBook { get; set; }
    public int TodayCourseBadgeCount { get; set; }
    public int UpcomingExamBadgeCount { get; set; }

    // 异步/交互状态
    public bool IsSyncingPortrait { get; set; }
    public bool IsRefreshing { get; set; }
    public bool IsRefreshingUsage { get; set; }
    public bool IsSyncingCourse { get; set; }
    public bool IsSyncingAcademic { get; set; }
    public bool IsRefreshingEmptyRooms { get; set; }
    public bool IsSyncingLibrary { get; set; }
    public int LibrarySearchRefreshToken { get; set; }
    public bool LibrarySearchHasQuery { get; set; }
    public bool LibraryIsSearching { get; set; }
    public HashSet<string> KickingDeviceSessionIds { get; } = new();

    public List<CampusDiagnosticServiceID> DiagnosticsFocusServices { get; set; } = CampusDiagnosticServiceExtensions.AllCases.ToList();
    public string DiagnosticsScopeTitle { get; set; } = "全部服务";

    public CampusAuthCheckState CasLoginState { get; set; } = CampusAuthCheckState.Unknown;
    public CampusAuthCheckState PortalLoginState { get; set; } = CampusAuthCheckState.Unknown;
    public CampusAuthCheckState SelfServiceLoginState { get; set; } = CampusAuthCheckState.Unknown;
    public bool IsCheckingAuthValidity { get; set; }
    public DateTime? LastAuthCheckTime { get; set; }
    public bool IsSpeedMonitorSleeping { get; set; }
    public bool IsLoggingInPortal { get; set; }
    public bool IsLoggingOutPortal { get; set; }
    public bool WidgetVisible { get; set; }

    public bool IsPortalOnline => PortalLoginState.Kind switch
    {
        CampusAuthCheckKind.Valid => true,
        CampusAuthCheckKind.Expired or CampusAuthCheckKind.NotLoggedIn or CampusAuthCheckKind.Unreachable => false,
        _ => NetworkData.IsLoggedIn
    };

    // Toast 状态
    public string? ToastMessage { get; private set; }
    public bool ToastIsError { get; private set; }

    private DispatcherTimer? _toastTimer;
    private DispatcherTimer? _refreshClearTimer;

    // 解耦事件（由主控制台窗口订阅）
    public event Action? StateChanged;
    public event Action<CampusStoreChangeArea>? StateAreaChanged;
    public event Action? SpeedChanged;
    public event Action? AuthStateChanged;
    public event Action<CampusMainSection>? NavigationRequested;
    public event Action<string?, bool>? ToastChanged;
    public event Action? DiagnosticsRequested;
    public event Action? OnboardingRequested;

    private CampusAppStore()
    {
        SyncAllSnapshots();
        RegisterEvents();
    }

    private void RegisterEvents()
    {
        AppEvents.NetworkDataUpdated += () => AppEvents.InvokeOnUI(() =>
        {
            NetworkData = CampusNetworkClient.Shared.LatestData;
            TodayFlowMB = CampusHistoryManager.Shared.TodayFlowDeltaMB;
            RaiseStateChanged(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.HistoryStats);
        });
        AppEvents.SpeedUpdated += (_, _, compact) => AppEvents.InvokeOnUI(() => UpdateSpeed(compact));
        AppEvents.CourseScheduleUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.CourseSchedule | CampusStoreChangeArea.Sidebar | CampusStoreChangeArea.Toolbar));
        AppEvents.EmptyClassroomUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.EmptyClassroom | CampusStoreChangeArea.Toolbar));
        AppEvents.DormElectricityUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.HistoryStats));
        AppEvents.CampusCardUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.HistoryStats));
        AppEvents.AcademicDataUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.Academic | CampusStoreChangeArea.Sidebar | CampusStoreChangeArea.Toolbar));
        AppEvents.HistoryStatsUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.HistoryStats));
        AppEvents.LibraryDataUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.Library | CampusStoreChangeArea.Toolbar));
        AppEvents.StudentPortraitUpdated += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.StudentPortrait | CampusStoreChangeArea.Toolbar));
        AppEvents.PowerModeConfigChanged += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.Settings));
        AppEvents.PowerSourceChanged += () => AppEvents.InvokeOnUI(() =>
            SyncAllSnapshots(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.Settings));
    }

    public void RaiseStateChanged(CampusStoreChangeArea area = CampusStoreChangeArea.All)
    {
        StateAreaChanged?.Invoke(area);
        StateChanged?.Invoke();
    }

    public void SyncAllSnapshots(CampusStoreChangeArea area = CampusStoreChangeArea.All)
    {
        NetworkData = CampusNetworkClient.Shared.LatestData;
        TodayFlowMB = CampusHistoryManager.Shared.TodayFlowDeltaMB;
        ElectricityData = ElectricityService.Shared.LatestData;
        CampusCardData = CampusCardService.Shared.LatestData;
        CourseSchedule = CourseScheduleService.Shared.CurrentSchedule;
        AcademicSnapshot = AcademicService.Shared.LatestData;
        PreferredCampus = EmptyClassroomService.Shared.CurrentPreferredCampus;
        WidgetVisible = SettingsManager.Shared.ShowDesktopWidget;

        var rooms = EmptyClassroomService.Shared.CachedStudyRooms(PreferredCampus);
        CachedRoomsCount = rooms.Count;
        if (rooms.Count > 0)
        {
            int nowMin = EmptyClassroomService.CurrentMinutesOfDay();
            EmptyRoomsFreeNow = rooms.Count(r => r.IsFree(nowMin, nowMin + 1));
        }
        else
        {
            EmptyRoomsFreeNow = 0;
        }

        CurrentLoans = LibraryBorrowManager.Shared.CurrentLoans;
        HistoryLoans = LibraryBorrowManager.Shared.HistoryLoans;
        NearestDueBook = LibraryBorrowManager.Shared.NearestDueBook;
        PortraitData = StudentPortraitEatService.Shared.LatestData;

        if (SelectedSection == CampusMainSection.CourseSchedule && CourseWeek <= 0 && CourseSchedule?.CurrentWeek() is int wk)
        {
            CourseWeek = wk;
        }

        TodayCourseBadgeCount = CourseSchedule?.TodayLessons().Count ?? 0;
        UpcomingExamBadgeCount = AcademicSnapshot?.Exams.Count(e => !e.IsFinished()) ?? 0;
        IsSpeedMonitorSleeping = SettingsManager.Shared.ShouldHideSpeedNow || !NetworkSpeedMonitor.Shared.IsStarted;

        if (area != CampusStoreChangeArea.None)
        {
            RaiseStateChanged(area);
        }
    }

    public void UpdateNetworkData(CampusNetworkData data)
    {
        NetworkData = data;
        TodayFlowMB = CampusHistoryManager.Shared.TodayFlowDeltaMB;
        RaiseStateChanged(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.HistoryStats);
    }

    public void UpdateSpeed(string compact)
    {
        SpeedCompact = compact;
        bool sleeping = SettingsManager.Shared.ShouldHideSpeedNow || !NetworkSpeedMonitor.Shared.IsStarted;
        bool sleepingChanged = IsSpeedMonitorSleeping != sleeping;
        if (sleepingChanged)
        {
            IsSpeedMonitorSleeping = sleeping;
            RaiseStateChanged(CampusStoreChangeArea.Dashboard | CampusStoreChangeArea.Settings);
            return;
        }
        // 高频网速更新仅通知轻量状态胶囊就地刷新文本，避免重建视图导致下拉框缩回或输入框失焦
        SpeedChanged?.Invoke();
    }

    public void ShowToast(string message, bool isError = false, double durationSeconds = 2.8)
    {
        AppEvents.InvokeOnUI(() =>
        {
            _toastTimer?.Stop();
            ToastMessage = message;
            ToastIsError = isError;
            ToastChanged?.Invoke(ToastMessage, ToastIsError);

            _toastTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(Math.Max(1.0, durationSeconds))
            };
            _toastTimer.Tick += (_, _) =>
            {
                _toastTimer?.Stop();
                ToastMessage = null;
                ToastChanged?.Invoke(null, false);
            };
            _toastTimer.Start();
        });
    }

    private void HandleExportResult(CampusDataExporter.ExportResult result)
    {
        if (result.Cancelled) return;
        ShowToast(result.Message, isError: !result.Success);
    }

    // MARK: - 核心操作

    public void LoginPortal()
    {
        if (IsLoggingInPortal) return;
        IsLoggingInPortal = true;
        RaiseStateChanged();
        ShowToast("正在登录校园网网关...");

        CampusNetworkClient.Shared.ClearManualLogout();
        PortalAuthService.Shared.Login(null, null, (success, message) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                IsLoggingInPortal = false;
                string hint = string.IsNullOrWhiteSpace(message)
                    ? (success ? "校园网网关登录成功" : "校园网网关登录失败")
                    : message;
                ShowToast(hint, isError: !success);
                if (success)
                {
                    CampusNetworkClient.Shared.FetchData();
                    _ = CheckLoginValidityAsync(showToastOnFinish: false);
                }
                RaiseStateChanged();
            });
        });
    }

    public void LogoutPortal()
    {
        if (IsLoggingOutPortal) return;
        IsLoggingOutPortal = true;
        RaiseStateChanged();
        ShowToast("正在注销校园网网关...");

        CampusNetworkClient.Shared.MarkManualLogout();
        PortalAuthService.Shared.Logout((success, message) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                IsLoggingOutPortal = false;
                string hint = string.IsNullOrWhiteSpace(message)
                    ? (success ? "已注销网关认证" : "注销网关失败")
                    : message;
                ShowToast(hint, isError: !success);
                if (success)
                {
                    PortalLoginState = CampusAuthCheckState.Expired("已注销校园网");
                }
                CampusNetworkClient.Shared.FetchData();
                RaiseStateChanged();
            });
        });
    }

    public void OpenUnifiedSSO()
    {
        AppEvents.InvokeOnUI(() => UnifiedLoginWebWindow.Shared.ShowWindow());
    }

    public void OpenOnboarding()
    {
        AppEvents.InvokeOnUI(() => OnboardingRequested?.Invoke());
    }

    public void RefreshAll()
    {
        if (IsRefreshing) return;
        IsRefreshing = true;
        RaiseStateChanged();
        ShowToast("正在刷新校园数据...");

        CampusNetworkClient.Shared.FetchData();
        ElectricityService.Shared.FetchData();
        CampusCardService.Shared.FetchData();
        if (SettingsManager.Shared.CourseTableEnabled)
        {
            CourseScheduleService.Shared.SyncSchedule();
        }
        AcademicService.Shared.SyncAll(silent: true);
        if (SelectedSection == CampusMainSection.StudentPortrait)
        {
            SyncStudentPortrait();
        }
        if (SelectedSection == CampusMainSection.EmptyClassroom)
        {
            EmptyRoomRefreshToken++;
        }
        _ = CheckLoginValidityAsync(showToastOnFinish: false);

        _refreshClearTimer?.Stop();
        _refreshClearTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
        _refreshClearTimer.Tick += (_, _) =>
        {
            _refreshClearTimer?.Stop();
            IsRefreshing = false;
            SyncAllSnapshots();
            ShowToast("校园数据已同步");
        };
        _refreshClearTimer.Start();
    }

    public void ToggleDesktopWidget()
    {
        AppEvents.InvokeOnUI(() =>
        {
            DesktopWidgetWindow.Shared.ToggleWidget();
            WidgetVisible = SettingsManager.Shared.ShowDesktopWidget;
            ShowToast(WidgetVisible ? "已显示桌面小组件" : "已隐藏桌面小组件");
            RaiseStateChanged();
        });
    }

    public void RefreshCurrentUsageTab()
    {
        if (IsRefreshingUsage) return;
        IsRefreshingUsage = true;
        RaiseStateChanged();

        switch (UsageTab)
        {
            case 0:
                ShowToast("正在刷新校园网状态...");
                CampusNetworkClient.Shared.FetchData();
                Task.Delay(1000).ContinueWith(_ => AppEvents.InvokeOnUI(() =>
                {
                    IsRefreshingUsage = false;
                    SyncAllSnapshots();
                    ShowToast("校园网状态已刷新");
                }));
                break;

            case 1:
                ShowToast("正在刷新宿舍电费...");
                ElectricityService.Shared.FetchData((data, err) =>
                {
                    AppEvents.InvokeOnUI(() =>
                    {
                        IsRefreshingUsage = false;
                        SyncAllSnapshots();
                        if (data != null && data.IsSuccess)
                            ShowToast($"电费已更新：{data.DisplayBalance}");
                        else
                            ShowToast($"电费刷新失败：{err ?? "未知错误"}", isError: true);
                    });
                });
                break;

            default:
                ShowToast("正在刷新一卡通流水...");
                CampusCardService.Shared.FetchData((data, err) =>
                {
                    AppEvents.InvokeOnUI(() =>
                    {
                        IsRefreshingUsage = false;
                        SyncAllSnapshots();
                        if (data != null && data.IsSuccess)
                            ShowToast("一卡通数据已更新");
                        else
                            ShowToast($"一卡通刷新失败：{err ?? "未知错误"}", isError: true);
                    });
                });
                break;
        }
    }

    public void ExportCurrentUsageTab(Window? owner = null)
    {
        switch (UsageTab)
        {
            case 0:
                var flowRecords = CampusHistoryManager.Shared.GetPastDaysFlowRecords(days: 365);
                HandleExportResult(CampusDataExporter.ExportFlowHistoryCsv(flowRecords, owner));
                break;
            case 1:
                var elecRecords = CampusHistoryManager.Shared.GetPastDaysElectricityRecords(days: 365);
                HandleExportResult(CampusDataExporter.ExportElectricityHistoryCsv(elecRecords, owner));
                break;
            default:
                var dialog = new CampusCardExportDialog(owner, CampusCardData?.Transactions ?? new List<CampusCardTransaction>(), CampusCardData);
                dialog.Show();
                break;
        }
    }

    public void ExportStudentPortrait(Window? owner = null)
    {
        if (PortraitData == null)
        {
            ShowToast("暂无可导出的综合画像数据", isError: true);
            return;
        }
        HandleExportResult(CampusDataExporter.ExportStudentPortraitJson(PortraitData, owner));
    }

    public void SyncCourseSchedule()
    {
        if (IsSyncingCourse) return;
        IsSyncingCourse = true;
        RaiseStateChanged();
        ShowToast("正在云同步课程表...");

        CourseScheduleService.Shared.SyncSchedule((data, err) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                IsSyncingCourse = false;
                SyncAllSnapshots();
                if (data != null)
                {
                    if (data.CurrentWeek() is int wk) CourseWeek = wk;
                    ShowToast($"课表已同步（{data.Lessons.Count} 节）");
                }
                else
                {
                    ShowToast($"课表同步失败：{err ?? "未知错误"}", isError: true);
                }
            });
        });
    }

    public void ExportCourseSchedule(Window? owner = null)
    {
        if (CourseSchedule == null || CourseSchedule.Lessons.Count == 0)
        {
            ShowToast("暂无可导出的课程记录", isError: true);
            return;
        }
        HandleExportResult(CampusDataExporter.ExportCourseScheduleIcs(CourseSchedule, owner));
    }

    public void SyncAcademic()
    {
        if (IsSyncingAcademic) return;
        IsSyncingAcademic = true;
        RaiseStateChanged();
        ShowToast("正在同步教务数据...");

        AcademicService.Shared.SyncAll(silent: false, ok =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                IsSyncingAcademic = false;
                SyncAllSnapshots();
                if (ok)
                    ShowToast("教务数据已同步");
                else
                    ShowToast($"教务同步失败：{AcademicService.Shared.LatestData?.LastErrorMessage ?? "请先统一认证"}", isError: true);
            });
        });
    }

    public void ExportAcademicGrades(Window? owner = null)
    {
        var grades = AcademicSnapshot?.AllGrades;
        if (grades == null || grades.Count == 0)
        {
            ShowToast("暂无可导出的成绩记录", isError: true);
            return;
        }
        HandleExportResult(CampusDataExporter.ExportGradesCsv(grades, owner));
    }

    public void ExportAcademicExams(Window? owner = null)
    {
        var exams = AcademicSnapshot?.Exams;
        if (exams == null || exams.Count == 0)
        {
            ShowToast("暂无可导出的考试安排", isError: true);
            return;
        }
        HandleExportResult(CampusDataExporter.ExportExamsIcs(exams, owner));
    }

    public void RefreshEmptyClassrooms()
    {
        if (IsRefreshingEmptyRooms) return;
        IsRefreshingEmptyRooms = true;
        EmptyRoomRefreshToken++;
        RaiseStateChanged();
    }

    public void SyncLibraryBorrows()
    {
        if (IsSyncingLibrary) return;
        IsSyncingLibrary = true;
        RaiseStateChanged();
        ShowToast("正在云同步图书馆借阅...");

        Task.Run(async () =>
        {
            var (ok, msg) = await LibraryBorrowManager.Shared.SyncWithRemoteAsync(forceSSO: false).ConfigureAwait(false);
            AppEvents.InvokeOnUI(() =>
            {
                IsSyncingLibrary = false;
                SyncAllSnapshots();
                if (ok)
                    ShowToast($"已同步 {CurrentLoans.Count + HistoryLoans.Count} 条借阅记录");
                else
                    ShowToast($"借阅同步失败：{msg}", isError: true);
            });
        });
    }

    public void SyncStudentPortrait()
    {
        if (string.IsNullOrWhiteSpace(SettingsManager.Shared.CasTgcCookie))
        {
            OpenUnifiedSSO();
            return;
        }
        if (IsSyncingPortrait) return;
        IsSyncingPortrait = true;
        RaiseStateChanged();
        ShowToast("正在同步综合画像...");

        Task.Run(async () =>
        {
            var (ok, data, err) = await StudentPortraitEatService.Shared.SyncAsync().ConfigureAwait(false);
            AppEvents.InvokeOnUI(() =>
            {
                IsSyncingPortrait = false;
                if (ok && data != null)
                {
                    PortraitData = data;
                    ShowToast("综合画像已更新");
                }
                else
                {
                    ShowToast($"画像同步失败：{err ?? "请重新统一认证"}", isError: true);
                }
                RaiseStateChanged();
            });
        });
    }

    public void CheckForUpdates()
    {
        ShowToast("正在检查新版本...");
        UpdateChecker.Shared.CheckForUpdates(manual: true, (release, error) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                if (!string.IsNullOrEmpty(error))
                {
                    ShowToast(error, isError: true);
                }
                else if (release != null)
                {
                    ShowToast($"发现新版本 v{release.Version}，可在偏好设置中查看");
                    if (!string.IsNullOrWhiteSpace(release.HtmlUrl))
                    {
                        var choice = MessageBox.Show(
                            $"发现新版本 v{release.Version}！\n\n{release.Body}\n\n是否打开下载页面？",
                            "软件更新",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information);
                        if (choice == MessageBoxResult.Yes)
                        {
                            try
                            {
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                                {
                                    FileName = release.HtmlUrl,
                                    UseShellExecute = true
                                });
                            }
                            catch { }
                        }
                    }
                }
                else
                {
                    ShowToast($"当前已是最新版本 v{UpdateChecker.Shared.CurrentVersion}");
                }
            });
        });
    }

    public void OpenServiceDiagnostics(bool allServices = false)
    {
        var services = allServices
            ? CampusDiagnosticServiceExtensions.AllCases.ToList()
            : CampusDiagnosticServiceExtensions.ServicesForSection(SelectedSection, UsageTab, AcademicTab);
        DiagnosticsFocusServices = services;
        DiagnosticsScopeTitle = (allServices || SelectedSection is CampusMainSection.Dashboard or CampusMainSection.Settings)
            ? "全部服务"
            : SelectedSection.Title();
        AppEvents.InvokeOnUI(() => DiagnosticsRequested?.Invoke());
    }

    public async Task CheckLoginValidityAsync(bool showToastOnFinish = false)
    {
        if (IsCheckingAuthValidity) return;
        IsCheckingAuthValidity = true;
        CasLoginState = CampusAuthCheckState.Checking;
        PortalLoginState = CampusAuthCheckState.Checking;
        SelfServiceLoginState = CampusAuthCheckState.Checking;
        AppEvents.InvokeOnUI(() =>
        {
            AuthStateChanged?.Invoke();
            RaiseStateChanged(CampusStoreChangeArea.Settings | CampusStoreChangeArea.Toolbar);
        });

        try
        {
            var casTask = CampusDiagnosticsRunner.Shared.VerifyCasLoginAsync();
            var portalTask = PortalAuthService.Shared.CheckStatusAsync();
            var selfTask = CampusDiagnosticsRunner.Shared.DiagnoseAsync(CampusDiagnosticServiceID.CampusSelfService);

            await Task.WhenAll(casTask, portalTask, selfTask).ConfigureAwait(false);

            var (casState, _, _) = casTask.Result;
            var portalStatus = portalTask.Result;
            var selfRes = selfTask.Result;

            AppEvents.InvokeOnUI(() =>
            {
                CasLoginState = casState;
                PortalLoginState = portalStatus.Online
                    ? CampusAuthCheckState.Valid($"已在线 · {portalStatus.Username}")
                    : (PortalAuthService.Shared.LastGatewayReachable
                        ? CampusAuthCheckState.Expired("网关未认证")
                        : CampusAuthCheckState.Unreachable("未连接校园网"));
                SelfServiceLoginState = selfRes.Status switch
                {
                    DiagnosticHealthStatus.Healthy => CampusAuthCheckState.Valid("会话有效"),
                    DiagnosticHealthStatus.Warning => CampusAuthCheckState.Expired(selfRes.Summary),
                    DiagnosticHealthStatus.Failed => CampusAuthCheckState.Unreachable(selfRes.Summary),
                    _ => CampusAuthCheckState.Unknown
                };
                IsCheckingAuthValidity = false;
                LastAuthCheckTime = CourseCalendarHelper.BeijingNow;

                if (showToastOnFinish)
                {
                    bool allOk = CasLoginState.Kind == CampusAuthCheckKind.Valid
                        && PortalLoginState.Kind == CampusAuthCheckKind.Valid;
                    ShowToast(
                        $"CAS：{CasLoginState.ShortLabel} · 网关：{PortalLoginState.ShortLabel} · 自服务：{SelfServiceLoginState.ShortLabel}",
                        isError: !allOk);
                }
                AuthStateChanged?.Invoke();
                RaiseStateChanged(CampusStoreChangeArea.Settings | CampusStoreChangeArea.Toolbar);
            });
        }
        catch (Exception ex)
        {
            AppEvents.InvokeOnUI(() =>
            {
                IsCheckingAuthValidity = false;
                if (showToastOnFinish)
                    ShowToast($"登录状态检测失败：{ex.Message}", isError: true);
                AuthStateChanged?.Invoke();
                RaiseStateChanged(CampusStoreChangeArea.Settings | CampusStoreChangeArea.Toolbar);
            });
        }
    }

    public void KickOnlineDevice(OnlineDeviceSession device)
    {
        var sid = device.SessionId;
        if (!KickingDeviceSessionIds.Add(sid)) return;
        RaiseStateChanged();
        ShowToast($"正在强制下线 {device.Ip}...");

        CampusNetworkClient.Shared.KickOnlineDevice(sid, (success, message) =>
        {
            AppEvents.InvokeOnUI(() =>
            {
                KickingDeviceSessionIds.Remove(sid);
                SyncAllSnapshots();
                ShowToast(message, isError: !success);
            });
        });
    }

    // MARK: - 统一导航入口

    public void Navigate(CampusMainSection section)
    {
        SelectedSection = section;
        if (section == CampusMainSection.Academic)
        {
            AcademicService.Shared.MarkAllGradesAsRead();
        }
        AppEvents.InvokeOnUI(() => NavigationRequested?.Invoke(section));
    }

    public void OpenHistoryStats(int mode = 0)
    {
        if (mode == 3)
        {
            OpenStudentPortrait();
            return;
        }
        UsageTab = Math.Clamp(mode, 0, 2);
        Navigate(CampusMainSection.HistoryStats);
    }

    public void OpenStudentPortrait()
    {
        PortraitData = StudentPortraitEatService.Shared.LatestData;
        Navigate(CampusMainSection.StudentPortrait);
    }

    public void OpenCourseSchedule()
    {
        Navigate(CampusMainSection.CourseSchedule);
    }

    public void OpenAcademic(int mode = 0)
    {
        AcademicTab = Math.Clamp(mode, 0, 3);
        Navigate(CampusMainSection.Academic);
    }

    public void OpenEmptyClassroom(bool selectTomorrow = false)
    {
        EmptyRoomSelectTomorrow = selectTomorrow;
        EmptyRoomDateMode = selectTomorrow ? 1 : 0;
        EmptyRoomDateString = selectTomorrow
            ? EmptyClassroomService.TomorrowDateString()
            : EmptyClassroomService.TodayDateString();
        Navigate(CampusMainSection.EmptyClassroom);
    }

    public void OpenLibrary()
    {
        Navigate(CampusMainSection.Library);
    }

    public void OpenSettings()
    {
        Navigate(CampusMainSection.Settings);
    }
}
