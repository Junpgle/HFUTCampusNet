using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace HFUTCampusNet;

#region 1. 全局应用事件总线 AppEvents

public static class AppEvents
{
    public static event Action? NetworkDataUpdated;
    public static event Action<string, string, string>? SpeedUpdated; // downloadStr, uploadStr, compactStr
    public static event Action? CourseScheduleUpdated;
    public static event Action? EmptyClassroomUpdated;
    public static event Action? DormElectricityUpdated;
    public static event Action? HistoryStatsUpdated;
    public static event Action? CampusCardUpdated;
    public static event Action? AcademicDataUpdated;
    public static event Action? UpdateCheckFinished;
    public static event Action? AuthStatusUpdated;
    public static event Action? LibraryDataUpdated;
    public static event Action? StudentPortraitUpdated;
    public static event Action? PowerModeConfigChanged;
    public static event Action? PowerSourceChanged;

    public static void RaiseNetworkDataUpdated() => NetworkDataUpdated?.Invoke();
    public static void RaiseSpeedUpdated(string d, string u, string c) => SpeedUpdated?.Invoke(d, u, c);
    public static void RaiseCourseScheduleUpdated() => CourseScheduleUpdated?.Invoke();
    public static void RaiseEmptyClassroomUpdated() => EmptyClassroomUpdated?.Invoke();
    public static void RaiseDormElectricityUpdated() => DormElectricityUpdated?.Invoke();
    public static void RaiseHistoryStatsUpdated() => HistoryStatsUpdated?.Invoke();
    public static void RaiseCampusCardUpdated() => CampusCardUpdated?.Invoke();
    public static void RaiseAcademicDataUpdated() => AcademicDataUpdated?.Invoke();
    public static void RaiseUpdateCheckFinished() => UpdateCheckFinished?.Invoke();
    public static void RaiseAuthStatusUpdated() => AuthStatusUpdated?.Invoke();
    public static void RaiseLibraryDataUpdated() => LibraryDataUpdated?.Invoke();
    public static void RaiseStudentPortraitUpdated() => StudentPortraitUpdated?.Invoke();
    public static void RaisePowerModeConfigChanged() => PowerModeConfigChanged?.Invoke();
    public static void RaisePowerSourceChanged() => PowerSourceChanged?.Invoke();

    public static void InvokeOnUI(Action action)
    {
        if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
        {
            Application.Current.Dispatcher.BeginInvoke(action);
        }
        else
        {
            action();
        }
    }
}

#endregion

#region 2. 设置管理器 SettingsManager

public sealed class SettingsManager
{
    private static SettingsManager? _shared;
    public static SettingsManager Shared => _shared ??= Load();

    private static readonly string AppDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "HFUTCampusNet");
    private static readonly string SettingsFile = Path.Combine(AppDataFolder, "settings.json");

    // 配置字段
    public string? SessionCookie { get; set; }
    public double RefreshInterval { get; set; } = 300.0;
    public bool ShowDesktopWidget { get; set; } = true;
    public bool WidgetPinToDesktop { get; set; } = true;
    public double WidgetOpacity { get; set; } = 0.92;
    public double? WidgetX { get; set; }
    public double? WidgetY { get; set; }
    public int MenubarStyle { get; set; } = 0; // 0: 智能轮播, 1: 仅流量余额, 2: 仅网速, 3: 并排
    public double CarouselInterval { get; set; } = 3.5;

    public string PortalUsername { get; set; } = string.Empty;
    public string PortalPassword { get; set; } = string.Empty;
    public string CasPassword { get; set; } = string.Empty;
    public bool AutoLoginPortal { get; set; } = true;

    public string CourseStudentId { get; set; } = string.Empty;
    public string CourseSemesterId { get; set; } = "354";
    /// <summary>用户是否手动选过学期：为 true 时自动同步不得用教务返回的学期覆盖用户选择。</summary>
    public bool CourseSemesterIdManuallySelected { get; set; }
    public string CourseBizTypeId { get; set; } = "23";
    public string? CourseSessionCookie { get; set; }
    public bool CourseTableEnabled { get; set; } = true;
    public bool CourseShowOnWidget { get; set; } = true;

    public string? HuixinAuthToken { get; set; }
    public string? CasTgcCookie { get; set; }
    public string? EhallAuthToken { get; set; }
    /// <summary>学生一张表（oneform.hfut.edu.cn）OAuth access_token，用于专业排名与学年绩点排名。</summary>
    public string? OneFormAuthToken { get; set; }
    public string? LibraryToken { get; set; }
    public string? LibraryUserName { get; set; }
    public int LibraryBorrowCount { get; set; }
    public string? UniAppJwt { get; set; }
    public string? JxglstuDefaultPasswordCache { get; set; }
    public string CasUsername => PortalUsername;

    public string DormCampus { get; set; } = "宣城校区";
    public string DormBuilding { get; set; } = string.Empty;
    public string DormRoom { get; set; } = string.Empty;
    public string DormEndNumber { get; set; } = "11";
    public string DormRoomName { get; set; } = string.Empty;
    public double ElectricityLowWarningThreshold { get; set; } = 10.0;
    public string LastNotifiedLowElectricityDate { get; set; } = string.Empty;

    public double CampusCardLowWarningThreshold { get; set; } = 15.0;
    public string LastNotifiedLowCardBalanceDate { get; set; } = string.Empty;
    public double CampusCardDailyBudget { get; set; } = 30.0;

    // CountDownTodo 账单云同步
    public string CdtAuthToken { get; set; } = string.Empty;
    private string _cdtAccountName = "校园一卡通";
    public string CdtAccountName
    {
        get => string.IsNullOrWhiteSpace(_cdtAccountName) ? "校园一卡通" : _cdtAccountName;
        set => _cdtAccountName = (value ?? string.Empty).Trim();
    }
    public bool CdtAutoSyncCardBills { get; set; } = false;
    public bool CdtSyncBalanceSnapshot { get; set; } = true;
    public long CdtLastSyncTimeUnix { get; set; } = 0L;
    public string CdtLastSyncSummary { get; set; } = string.Empty;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsCountDownTodoConfigured =>
        !string.IsNullOrWhiteSpace(CdtAuthToken);

    public bool HideScoreInNotification { get; set; } = false;
    public bool AutoCheckUpdate { get; set; } = true;

    // 3.0.0 新手引导与智能省电策略（旧配置缺失字段时自动回退默认值）
    public bool HasCompletedOnboarding { get; set; } = false;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFirstLaunchNeedingOnboarding =>
        !HasCompletedOnboarding
        && string.IsNullOrWhiteSpace(SessionCookie)
        && string.IsNullOrWhiteSpace(CasTgcCookie)
        && string.IsNullOrEmpty(PortalPassword)
        && string.IsNullOrEmpty(CasPassword);

    public bool PowerSaverEnabled { get; set; } = true;
    public bool PowerSaverApplyOnAC { get; set; } = false;
    public bool HideSpeedOnBattery { get; set; } = false;
    public bool PowerSaverIncludeHeartbeat { get; set; } = true;
    public int PowerSaverHeartbeatSec { get; set; } = 90;
    public bool PowerSaverIncludeDashboard { get; set; } = true;
    public int PowerSaverDashboardSec { get; set; } = 900;
    public bool PowerSaverIncludeSecondary { get; set; } = true;
    public int PowerSaverSecondaryDivisor { get; set; } = 2;
    public bool PowerSaverIncludeAcademic { get; set; } = true;
    public int PowerSaverAcademicSec { get; set; } = 3600;
    public bool PowerSaverIncludeStudyRoom { get; set; } = true;
    public int PowerSaverStudyRoomSec { get; set; } = 300;
    public bool PowerSaverPauseCarousel { get; set; } = true;
    public bool PowerSaverPauseScreenSleep { get; set; } = true;

    public static bool IsOnBatteryPower()
    {
        try
        {
            return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus
                == System.Windows.Forms.PowerLineStatus.Offline;
        }
        catch
        {
            return false;
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShouldHideSpeedNow =>
        PowerSaverEnabled && HideSpeedOnBattery && (PowerSaverApplyOnAC || IsOnBatteryPower());

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShouldPauseCarouselNow =>
        PowerSaverEnabled && PowerSaverPauseCarousel && (PowerSaverApplyOnAC || IsOnBatteryPower());

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShouldPauseOnScreenSleep =>
        PowerSaverEnabled && PowerSaverPauseScreenSleep;

    public StudyRoomSelectionRecord? CurrentStudyRoom { get; set; }
    public StudyRoomSelectionRecord? NextDayStudyRoom { get; set; }

    public HashSet<string> NotifiedGradeIds { get; set; } = new();
    public HashSet<string> UnreadGradeIds { get; set; } = new();
    /// <summary>已提醒过的考试 ID，避免重启/切号后把旧考试当新安排重复弹窗。</summary>
    public HashSet<string> NotifiedExamIds { get; set; } = new();

    public bool IsDormConfigured => !string.IsNullOrWhiteSpace(DormBuilding) && !string.IsNullOrWhiteSpace(DormRoom);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool AutoStartOnBoot
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false);
                return key?.GetValue("HFUTCampusNet") != null;
            }
            catch { return false; }
        }
        set
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (key == null) return;
                if (value)
                {
                    var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue("HFUTCampusNet", $"\"{exePath}\"");
                    }
                }
                else
                {
                    key.DeleteValue("HFUTCampusNet", false);
                }
            }
            catch { }
        }
    }

    private readonly object _saveLock = new();

    public void Save()
    {
        lock (_saveLock)
        {
            try
            {
                Directory.CreateDirectory(AppDataFolder);
                var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                AtomicFile.WriteAllText(SettingsFile, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SettingsManager] Save failed: {ex.Message}");
            }
        }
    }

    private static SettingsManager Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                var json = File.ReadAllText(SettingsFile, Encoding.UTF8);
                var obj = JsonSerializer.Deserialize<SettingsManager>(json);
                if (obj != null) return obj;
            }
        }
        catch { }
        return new SettingsManager();
    }
}

#endregion

#region 3. 历史统计管理器 CampusHistoryManager

public sealed class CampusHistoryManager
{
    public static CampusHistoryManager Shared { get; } = new();

    private readonly string _historyFile;
    private readonly object _lock = new();

    /// <summary>当前账号的流量历史（对外只暴露这一份）。</summary>
    public List<FlowDailyRecord> FlowRecords { get; private set; } = new();

    /// <summary>当前宿舍的电费历史（对外只暴露这一份）。</summary>
    public List<ElectricityDailyRecord> ElectricityRecords { get; private set; } = new();

    // 按账号 / 宿舍归档的其他分区，切换回来时原样恢复（与 macOS flowRecordsByAccount /
    // archivedElectricityRecords 等价）。原先实现是直接清空，换宿舍或换号一次就永久丢历史。
    private readonly Dictionary<string, List<FlowDailyRecord>> _flowByAccount = new();
    private readonly Dictionary<string, List<ElectricityDailyRecord>> _electricityByDorm = new();
    private string _activeFlowAccountKey = string.Empty;
    private string _activeDormKey = string.Empty;

    private CampusHistoryManager()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _historyFile = Path.Combine(appData, "campus_history_stats.json");
        _activeFlowAccountKey = AccountScope.CurrentKey;
        _activeDormKey = CurrentDormKey();
        Load();
    }

    private static string CurrentDormKey()
    {
        var s = SettingsManager.Shared;
        var campus = (s.DormCampus ?? string.Empty).Trim();
        var building = (s.DormBuilding ?? string.Empty).Trim();
        var room = (s.DormRoom ?? string.Empty).Trim();
        var endNumber = (s.DormEndNumber ?? string.Empty).Trim();
        if (building.Length == 0 && room.Length == 0) return "__legacy_unassigned__";
        return $"{campus}|{building}|{room}|{endNumber}";
    }

    /// <summary>
    /// 账号切换后调用：把当前流量历史存回旧分区，并载入新账号的分区。
    /// </summary>
    public void SwitchFlowAccount()
    {
        bool changed = false;
        lock (_lock)
        {
            var newKey = AccountScope.CurrentKey;
            if (!string.Equals(newKey, _activeFlowAccountKey, StringComparison.Ordinal))
            {
                StashCurrentFlow();
                _activeFlowAccountKey = newKey;
                FlowRecords = _flowByAccount.TryGetValue(newKey, out var restored) && restored.Count > 0
                    ? restored
                    : new List<FlowDailyRecord>();
                Save();
                changed = true;
            }
        }
        if (changed)
        {
            AppEvents.RaiseHistoryStatsUpdated();
        }
    }

    /// <summary>
    /// 宿舍配置变更后调用：把当前电费历史存回旧宿舍分区，并载入新宿舍的分区。
    /// </summary>
    public void ActivateElectricityHistory()
    {
        lock (_lock)
        {
            var newKey = CurrentDormKey();
            if (string.Equals(newKey, _activeDormKey, StringComparison.Ordinal)) return;

            if (ElectricityRecords.Count > 0)
            {
                _electricityByDorm[_activeDormKey] = ElectricityRecords;
            }
            _activeDormKey = newKey;
            ElectricityRecords = _electricityByDorm.TryGetValue(newKey, out var restored) && restored.Count > 0
                ? restored
                : new List<ElectricityDailyRecord>();
            Save();
        }
        AppEvents.RaiseHistoryStatsUpdated();
    }

    private void StashCurrentFlow()
    {
        if (FlowRecords.Count > 0)
        {
            _flowByAccount[_activeFlowAccountKey] = FlowRecords;
        }
    }


    public double TodayFlowDeltaMB
    {
        get
        {
            lock (_lock)
            {
                var today = CourseCalendarHelper.DateString(CourseCalendarHelper.BeijingNow);
                return FlowRecords.FirstOrDefault(r => r.DateString == today)?.DeltaMB ?? 0.0;
            }
        }
    }

    public double Past7DaysFlowTotalMB
    {
        get
        {
            lock (_lock)
            {
                var cutoff = CourseCalendarHelper.BeijingNow.Date.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return FlowRecords.Where(r => string.CompareOrdinal(r.DateString, cutoff) >= 0).Sum(r => r.DeltaMB);
            }
        }
    }

    public double Past7DaysFlowDailyAverageMB
    {
        get
        {
            lock (_lock)
            {
                var cutoff = CourseCalendarHelper.BeijingNow.Date.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var records = FlowRecords.Where(r => string.CompareOrdinal(r.DateString, cutoff) >= 0).ToList();
                return records.Count > 0 ? records.Average(r => r.DeltaMB) : 0.0;
            }
        }
    }

    public double TodayElectricityCostRMB
    {
        get
        {
            lock (_lock)
            {
                var today = CourseCalendarHelper.DateString(CourseCalendarHelper.BeijingNow);
                return ElectricityRecords.FirstOrDefault(r => r.DateString == today)?.CostRMB ?? 0.0;
            }
        }
    }

    public double TodayElectricityUsedKWh => Math.Round(TodayElectricityCostRMB / 0.58, 1);

    public double Past7DaysElectricityDailyAverageRMB
    {
        get
        {
            lock (_lock)
            {
                var cutoff = CourseCalendarHelper.BeijingNow.Date.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var records = ElectricityRecords.Where(r => string.CompareOrdinal(r.DateString, cutoff) >= 0 && r.CostRMB > 0).ToList();
                return records.Count > 0 ? records.Average(r => r.CostRMB) : 1.20;
            }
        }
    }

    public double Past7DaysElectricityDailyAverageCostRMB => Past7DaysElectricityDailyAverageRMB;
    public double CurrentMonthUsedFlowMB
    {
        get
        {
            lock (_lock)
            {
                var today = CourseCalendarHelper.DateString(CourseCalendarHelper.BeijingNow);
                var prefix = today.Substring(0, 7);
                // LatestUsedMB 是门户的「本月累计」计数器，所以直接取本月最近一条记录即可。
                // 早先用日增量求和，会在月中才开始监控时丢掉月初到首个采样点之间的用量。
                return FlowRecords
                    .Where(r => r.DateString.StartsWith(prefix, StringComparison.Ordinal)
                        && string.CompareOrdinal(r.DateString, today) <= 0)
                    .OrderByDescending(r => r.DateString)
                    .FirstOrDefault()?.LatestUsedMB ?? 0.0;
            }
        }
    }
    public string DailyResetCountdownString
    {
        get
        {
            var now = CourseCalendarHelper.BeijingNow;
            var endOfDay = now.Date.AddDays(1);
            var diff = endOfDay - now;
            return $"距重置 {(int)diff.TotalHours}时{diff.Minutes}分";
        }
    }
    public string MonthlyResetCountdownString
    {
        get
        {
            var now = CourseCalendarHelper.BeijingNow;
            var firstOfNextMonth = new DateTime(now.Year, now.Month, 1).AddMonths(1);
            var days = (firstOfNextMonth - now.Date).Days;
            return $"距重置 {days} 天";
        }
    }
    public double? LatestFlowBalanceRMB
    {
        get
        {
            lock (_lock)
            {
                return FlowRecords
                    .OrderByDescending(r => r.DateString, StringComparer.Ordinal)
                    .FirstOrDefault()?.BalanceRMB;
            }
        }
    }

    public int? EstimatedElectricityDaysRemaining
    {
        get
        {
            lock (_lock)
            {
                var latest = ElectricityRecords.OrderByDescending(r => r.DateString).FirstOrDefault();
                if (latest == null || latest.LatestBalanceRMB <= 0) return null;
                var avg = Math.Max(0.5, Past7DaysElectricityDailyAverageRMB);
                return (int)Math.Max(1, Math.Floor(latest.LatestBalanceRMB / avg));
            }
        }
    }

    public ElectricityDailyRecord? LatestElectricityRecord
    {
        get
        {
            lock (_lock)
            {
                return ElectricityRecords.OrderByDescending(r => r.DateString).FirstOrDefault();
            }
        }
    }

    public List<FlowDailyRecord> GetPastDaysFlowRecords(int days = 7)
    {
        lock (_lock)
        {
            var span = Math.Max(1, days) - 1;
            var cutoff = CourseCalendarHelper.BeijingNow.Date.AddDays(-span).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return FlowRecords.Where(r => string.CompareOrdinal(r.DateString, cutoff) >= 0)
                .OrderBy(r => r.DateString)
                .ToList();
        }
    }

    public List<ElectricityDailyRecord> GetPastDaysElectricityRecords(int days = 7)
    {
        lock (_lock)
        {
            var span = Math.Max(1, days) - 1;
            var cutoff = CourseCalendarHelper.BeijingNow.Date.AddDays(-span).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return ElectricityRecords.Where(r => string.CompareOrdinal(r.DateString, cutoff) >= 0)
                .OrderBy(r => r.DateString)
                .ToList();
        }
    }

    public void RecordFlow(double usedMB)
    {
        lock (_lock)
        {
            var now = CourseCalendarHelper.BeijingNow;
            var today = CourseCalendarHelper.DateString(now);
            var record = FlowRecords.FirstOrDefault(r => r.DateString == today);
            if (record == null)
            {
                record = new FlowDailyRecord
                {
                    DateString = today,
                    StartUsedMB = usedMB,
                    LatestUsedMB = usedMB,
                    LastUpdated = now
                };
                FlowRecords.Add(record);
            }
            else
            {
                // 同一天内计数器倒退只可能是门户跨月重置或统计口径变更，
                // 此时把基准一起下移，否则当天增量会被算成 0。
                if (usedMB + 0.5 < record.StartUsedMB) record.StartUsedMB = usedMB;
                record.LatestUsedMB = usedMB;
                record.LastUpdated = now;
            }
            Save();
        }
        AppEvents.RaiseHistoryStatsUpdated();
    }

    public void RecordElectricity(double balanceRMB, double? remainingKWh)
    {
        lock (_lock)
        {
            var now = CourseCalendarHelper.BeijingNow;
            var today = CourseCalendarHelper.DateString(now);

            // 上一条历史记录（用于判断今天是否发生了充值）
            var previousRecord = ElectricityRecords
                .Where(r => string.CompareOrdinal(r.DateString, today) < 0)
                .OrderBy(r => r.DateString, StringComparer.Ordinal)
                .LastOrDefault();

            var record = ElectricityRecords.FirstOrDefault(r => r.DateString == today);
            if (record == null)
            {
                // 余额比上次低 → 只是正常消耗，把基准接到上次的余额上，
                // 这样跨零点的消耗不会丢；余额变高 → 说明充过值，从新余额重新起算。
                var startBalanceRMB = previousRecord != null && balanceRMB <= previousRecord.LatestBalanceRMB
                    ? previousRecord.LatestBalanceRMB
                    : balanceRMB;
                record = new ElectricityDailyRecord
                {
                    DateString = today,
                    StartBalanceRMB = startBalanceRMB,
                    LatestBalanceRMB = balanceRMB,
                    RemainingKWh = remainingKWh,
                    LastUpdated = now
                };
                ElectricityRecords.Add(record);
            }
            else
            {
                var accumulatedCostRMB = record.CostRMB;
                if (balanceRMB > record.LatestBalanceRMB + 0.05)
                {
                    // 当天充值：把基准抬到「新余额 + 已累计花费」，已花掉的钱不会被抹掉
                    record.StartBalanceRMB = balanceRMB + accumulatedCostRMB;
                }
                else if (previousRecord != null
                         && balanceRMB <= previousRecord.LatestBalanceRMB
                         && record.StartBalanceRMB <= previousRecord.LatestBalanceRMB + 0.05)
                {
                    // 当天首次采样晚于零点：以昨天余额为基准，补上跨零点的消耗。
                    // 若今天已经因充值抬高过基准（Start > 昨天余额），这里必须跳过，
                    // 否则充值后再消费到低于昨天余额时，当天花费会被算少。
                    record.StartBalanceRMB = previousRecord.LatestBalanceRMB;
                }
                record.LatestBalanceRMB = balanceRMB;
                record.RemainingKWh = remainingKWh;
                record.LastUpdated = now;
            }
            Save();
        }
        AppEvents.RaiseHistoryStatsUpdated();
    }

    public void ClearElectricityHistory()
    {
        lock (_lock)
        {
            ElectricityRecords.Clear();
            // 连归档分区一起清，否则清空后换个宿舍再切回来旧数据又会冒出来
            _electricityByDorm.Remove(_activeDormKey);
            Save();
        }
        AppEvents.RaiseHistoryStatsUpdated();
    }

    private void Save()
    {
        try
        {
            StashCurrentFlow();
            if (ElectricityRecords.Count > 0)
            {
                _electricityByDorm[_activeDormKey] = ElectricityRecords;
            }

            var data = new
            {
                Flow = FlowRecords,
                Electricity = ElectricityRecords,
                FlowByAccount = _flowByAccount,
                ElectricityByDorm = _electricityByDorm,
                ActiveFlowAccount = _activeFlowAccountKey,
                ActiveDorm = _activeDormKey
            };
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            AtomicFile.WriteAllText(_historyFile, json, Encoding.UTF8);
        }
        catch { }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_historyFile)) return;
            var json = File.ReadAllText(_historyFile, Encoding.UTF8);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            // 旧格式直接写在 Flow / Electricity 里，视为归属当前账号与当前宿舍
            if (root.TryGetProperty("Flow", out var flowProp))
            {
                FlowRecords = JsonSerializer.Deserialize<List<FlowDailyRecord>>(flowProp.GetRawText()) ?? new();
            }
            if (root.TryGetProperty("Electricity", out var elecProp))
            {
                ElectricityRecords = JsonSerializer.Deserialize<List<ElectricityDailyRecord>>(elecProp.GetRawText()) ?? new();
            }

            // 新格式：分区存档与上次激活身份
            bool hasFlowByAccount = root.TryGetProperty("FlowByAccount", out var faProp) && faProp.ValueKind == JsonValueKind.Object;
            if (hasFlowByAccount)
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, List<FlowDailyRecord>>>(faProp.GetRawText());
                if (parsed != null)
                {
                    foreach (var kv in parsed) _flowByAccount[kv.Key] = kv.Value;
                }
            }
            bool hasElecByDorm = root.TryGetProperty("ElectricityByDorm", out var eaProp) && eaProp.ValueKind == JsonValueKind.Object;
            if (hasElecByDorm)
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, List<ElectricityDailyRecord>>>(eaProp.GetRawText());
                if (parsed != null)
                {
                    foreach (var kv in parsed) _electricityByDorm[kv.Key] = kv.Value;
                }
            }

            var savedFlowAccount = root.TryGetProperty("ActiveFlowAccount", out var afaProp) && afaProp.ValueKind == JsonValueKind.String
                ? afaProp.GetString()
                : null;
            var savedDorm = root.TryGetProperty("ActiveDorm", out var adProp) && adProp.ValueKind == JsonValueKind.String
                ? adProp.GetString()
                : null;

            // 只保留当前身份的数据在内存中，其他分区的数据留在字典里等切回时恢复。
            // 仅在旧格式无分区字典，或已保存的激活键与当前身份一致时，才迁移顶层兼容字段，防止跨账号/跨宿舍串写。
            bool canMigrateLegacyFlow = !hasFlowByAccount || string.Equals(savedFlowAccount, _activeFlowAccountKey, StringComparison.Ordinal);
            if (_flowByAccount.TryGetValue(_activeFlowAccountKey, out var ownFlow))
            {
                FlowRecords = ownFlow;
            }
            else if (canMigrateLegacyFlow && FlowRecords.Count > 0)
            {
                _flowByAccount[_activeFlowAccountKey] = FlowRecords;
            }
            else
            {
                FlowRecords = new List<FlowDailyRecord>();
            }

            bool canMigrateLegacyElec = !hasElecByDorm || string.Equals(savedDorm, _activeDormKey, StringComparison.Ordinal);
            if (_electricityByDorm.TryGetValue(_activeDormKey, out var ownElec))
            {
                ElectricityRecords = ownElec;
            }
            else if (canMigrateLegacyElec && ElectricityRecords.Count > 0)
            {
                _electricityByDorm[_activeDormKey] = ElectricityRecords;
            }
            else
            {
                ElectricityRecords = new List<ElectricityDailyRecord>();
            }
        }
        catch { }
    }
}

#endregion

#region 4. 实时网速监控器 NetworkSpeedMonitor

public sealed class NetworkSpeedMonitor
{
    public static NetworkSpeedMonitor Shared { get; } = new();

    private Timer? _timer;
    private long _lastBytesReceived;
    private long _lastBytesSent;
    private DateTime _lastTime = DateTime.Now;
    private readonly object _stateLock = new();
    private bool _started;

    public bool IsStarted
    {
        get
        {
            lock (_stateLock) return _started;
        }
    }

    private NetworkSpeedMonitor() { }

    public void Start()
    {
        lock (_stateLock)
        {
            if (_started) return;
            _started = true;

            GetTotalBytes(out _lastBytesReceived, out _lastBytesSent);
            _lastTime = DateTime.Now;

            _timer = new Timer(OnTick, null, 1000, 1000);
        }
    }

    public void Stop()
    {
        lock (_stateLock)
        {
            _timer?.Dispose();
            _timer = null;
            _started = false;
        }
    }

    public void EvaluateState()
    {
        if (SettingsManager.Shared.ShouldHideSpeedNow)
        {
            Stop();
        }
        else
        {
            Start();
        }
    }

    private void OnTick(object? state)
    {
        try
        {
            GetTotalBytes(out long curRecv, out long curSent);
            var now = DateTime.Now;
            var elapsed = Math.Max(0.5, (now - _lastTime).TotalSeconds);
            _lastTime = now;

            double downBytesPerSec = Math.Max(0, (curRecv - _lastBytesReceived) / elapsed);
            double upBytesPerSec = Math.Max(0, (curSent - _lastBytesSent) / elapsed);

            _lastBytesReceived = curRecv;
            _lastBytesSent = curSent;

            var downStr = FormatSpeed(downBytesPerSec);
            var upStr = FormatSpeed(upBytesPerSec);
            var compactStr = $"↓ {FormatCompactSpeed(downBytesPerSec)}  ↑ {FormatCompactSpeed(upBytesPerSec)}";

            AppEvents.RaiseSpeedUpdated(downStr, upStr, compactStr);
        }
        catch { }
    }

    private static void GetTotalBytes(out long bytesRecv, out long bytesSent)
    {
        bytesRecv = 0;
        bytesSent = 0;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

            var stats = ni.GetIPStatistics();
            bytesRecv += stats.BytesReceived;
            bytesSent += stats.BytesSent;
        }
    }

    private static string FormatSpeed(double bytes)
    {
        if (bytes >= 1024 * 1024 * 1024) return $"{bytes / (1024 * 1024 * 1024):F2} GB/s";
        if (bytes >= 1024 * 1024) return $"{bytes / (1024 * 1024):F1} MB/s";
        if (bytes >= 1024) return $"{bytes / 1024:F0} KB/s";
        return $"{bytes:F0} B/s";
    }

    private static string FormatCompactSpeed(double bytes)
    {
        if (bytes >= 1024 * 1024) return $"{bytes / (1024 * 1024):F1}M/s";
        if (bytes >= 1024) return $"{bytes / 1024:F0}K/s";
        return $"{bytes:F0}B/s";
    }
}

#endregion

#region 5. 原生通知助手 NotificationHelper

public static class NotificationHelper
{
    public static void Send(string title, string body, string? identifier = null)
    {
        AppEvents.InvokeOnUI(() =>
        {
            try
            {
                TrayMenuController.Shared.ShowNotification(title, body);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationHelper] Send failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// 关键状态提示（自动重连等）：走自绘右下角浮窗。
    /// 托盘气球提示会被“通知和操作”关闭、专注助手、资源管理器重启等系统设置静默吞掉，
    /// 且程序拿不到失败回调；自绘浮窗不依赖通知权限，用户一定能看到。
    /// 浮窗异常时退回气球提示。
    /// </summary>
    public static void SendToast(string title, string body)
    {
        AppEvents.InvokeOnUI(() =>
        {
            try
            {
                ToastWindow.Show(title, body);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationHelper] Toast failed: {ex.Message}");
                try { TrayMenuController.Shared.ShowNotification(title, body); } catch { }
            }
        });
    }
}

#endregion

#region 6. 校园网认证与自服务客户端 PortalAuthService & CampusNetworkClient

public sealed class PortalAuthService
{
    public static PortalAuthService Shared { get; } = new();

    private readonly HttpClient _client;

    private PortalAuthService()
    {
        var handler = new HttpClientHandler
        {
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        // 网关是本机 HTTP（172.18.3.3），正常响应在百毫秒级；
        // 超时设短一点，断网时能更快判定“离线”并触发重连，而不是干等 8 秒。
        _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(3) };
    }

    public async Task<(bool Online, string Username, string Ip, double FlowMB, double Fee, int TimeMin)> CheckStatusAsync()
    {
        try
        {
            var resBytes = await _client.GetByteArrayAsync("http://172.18.3.3/");
            var res = DecodeHtml(resBytes);
            LastGatewayReachable = !string.IsNullOrEmpty(res);
            if (string.IsNullOrEmpty(res))
            {
                return (false, "", "", 0, 0, 0);
            }

            if (res.Contains("Dr.COMWebLoginID_1.htm") || res.Contains("DispTFM"))
            {
                // 已认证首页只有部分网关会带 uid，缺失时保留兜底称呼，但不参与学号比对
                var uidOnline = ExtractVar("uid", res) ?? "校园网用户";
                return BuildOnlineStatus(res, uidOnline);
            }

            if (res.Contains("Dr.COMWebLoginID_0.htm") || res.Contains("DDDDD"))
            {
                // 认证登录页：明确未认证
                return (false, "", "", 0, 0, 0);
            }

            // 其他形态：按 uid 是否出现判断登录态（与 macOS 端一致）
            var uid = ExtractVar("uid", res);
            if (!string.IsNullOrWhiteSpace(uid))
            {
                return BuildOnlineStatus(res, uid!.Trim());
            }

            return (false, "", "", 0, 0, 0);
        }
        catch
        {
            LastGatewayReachable = false;
            return (false, "", "", 0, 0, 0);
        }
    }

    /// <summary>
    /// 上一次探测是否能连上校园网网关（172.18.3.3）。
    /// 用它区分“在校园网内但未认证”（可自动重连）与“根本不在校园网/断网”（重试没意义且要等超时）。
    /// </summary>
    public bool LastGatewayReachable { get; private set; }

    private static (bool Online, string Username, string Ip, double FlowMB, double Fee, int TimeMin) BuildOnlineStatus(string res, string uid)
    {
        var v4ip = ExtractVar("v4ip", res) ?? "";
        double.TryParse(ExtractVar("flow", res), NumberStyles.Float, CultureInfo.InvariantCulture, out double flowKB);
        double.TryParse(ExtractVar("fee", res), NumberStyles.Float, CultureInfo.InvariantCulture, out double feeRaw);
        int.TryParse(ExtractVar("time", res), out int timeSec);

        double feeYuan = feeRaw >= 0 ? feeRaw / 10000.0 : 0;
        return (true, uid, v4ip, flowKB / 1024.0, feeYuan, timeSec / 60);
    }

    public async Task<(bool Success, string Message)> LoginAsync(string username, string password)
    {
        try
        {
            // 先自检：若本机已在线且学号严格匹配，直接判定成功，避免重复提交认证请求
            var current = await CheckStatusAsync();
            if (current.Online &&
                !string.IsNullOrWhiteSpace(current.Username) &&
                string.Equals(current.Username.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return (true, $"当前设备已认证在线（学号: {current.Username}），网络通畅！");
            }

            var pid = "2";
            var calg = "12345678";
            var tmpchar = $"{pid}{password}{calg}";
            using var md5 = MD5.Create();
            var hashBytes = md5.ComputeHash(Encoding.UTF8.GetBytes(tmpchar));
            var md5Hex = Convert.ToHexString(hashBytes).ToLowerInvariant();
            var upass = $"{md5Hex}{calg}{pid}";

            var body = $"DDDDD={Uri.EscapeDataString(username)}&upass={Uri.EscapeDataString(upass)}&R1=0&R2=1&para=00&0MKKey=123456&v6ip=";
            using var req = new HttpRequestMessage(HttpMethod.Post, "http://172.18.3.3/");
            req.Headers.TryAddWithoutValidation("Referer", "http://172.18.3.3/0.htm");
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            req.Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded");

            using var resp = await _client.SendAsync(req);
            var respBytes = await resp.Content.ReadAsByteArrayAsync();
            var res = DecodeHtml(respBytes);

            if (res.Contains("Dr.COMWebLoginID_1.htm") || res.Contains("DispTFM"))
            {
                return (true, "校园网认证成功");
            }
            if (res.Contains("msga='"))
            {
                var rawMsg = ExtractVar("msga", res) ?? "";
                if (rawMsg.Contains("userid error")) return (false, "学号或密码错误，请核对后重试");
                if (rawMsg.Contains("ip error")) return (false, "IP 绑定异常或超额在线");
                if (!string.IsNullOrEmpty(rawMsg)) return (false, rawMsg);
            }

            var status = await CheckStatusAsync();
            if (status.Online) return (true, "校园网认证成功");
            return (false, "认证未通过");
        }
        catch (Exception ex)
        {
            return (false, $"连接网关超时: {ex.Message}");
        }
    }

    public async Task LogoutAsync()
    {
        try
        {
            await _client.GetStringAsync("http://172.18.3.3/F.htm");
        }
        catch { }
    }

    public void Login(string? username, string? password, Action<bool, string>? callback = null)
    {
        var u = !string.IsNullOrEmpty(username) ? username : SettingsManager.Shared.PortalUsername;
        var p = !string.IsNullOrEmpty(password) ? password : SettingsManager.Shared.PortalPassword;
        if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p))
        {
            callback?.Invoke(false, "未配置校园网认证账号或密码");
            return;
        }

        Task.Run(async () =>
        {
            var (ok, msg) = await LoginAsync(u, p);
            AppEvents.InvokeOnUI(() => callback?.Invoke(ok, msg));
        });
    }

    public void Logout(Action<bool, string>? callback = null)
    {
        Task.Run(async () =>
        {
            await LogoutAsync();
            AppEvents.InvokeOnUI(() => callback?.Invoke(true, "已发送注销请求"));
        });
    }

    private static string DecodeHtml(byte[] bytes)
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var gbk = Encoding.GetEncoding("GB18030");
            return gbk.GetString(bytes);
        }
        catch
        {
            return Encoding.UTF8.GetString(bytes);
        }
    }

    private static string? ExtractVar(string name, string text)
    {
        var m = Regex.Match(text, $@"\b{Regex.Escape(name)}\s*[:=]\s*(?:['""]([^'""]*)['""]|([0-9]+(?:\.[0-9]+)?))");
        if (!m.Success) return null;
        var val = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        return val.Trim();
    }
}

public sealed class CampusNetworkClient
{
    public static CampusNetworkClient Shared { get; } = new();

    public CampusNetworkData LatestData { get; private set; } = new();

    private Timer? _syncTimer;
    private readonly HttpClient _client;
    private readonly HttpClient _selfServiceClient;
    private int _isFetchingSelfService = 0;
    private readonly object _generationLock = new();
    private int _generation;
    private int _isFetching = 0;

    /// <summary>
    /// 心跳（在线状态检测）间隔；与用户设置的“数据刷新频率”解耦。
    /// 网关探测是本机 HTTP 请求（172.18.3.3），几乎不产生外网流量，所以可以压到十几秒级，
    /// 只为了尽快发现“会话被网关踢掉”这种不会有物理网络事件的情况。
    /// </summary>
    private const int HeartbeatOnlineSeconds = 15;
    /// <summary>掉线且在校园网内：首次快速重试间隔（连续失败会指数退避，最长 60 秒）。</summary>
    private const int HeartbeatOfflineSeconds = 5;
    /// <summary>自动重连连续失败时的退避上限，避免狂刷认证接口把账号打进风控。</summary>
    private const int HeartbeatReconnectMaxSeconds = 60;

    /// <summary>自服务仪表盘（流量/余额/设备）上次拉取时间，按 RefreshInterval 节流。</summary>
    private DateTime _lastDashboardPoll = DateTime.MinValue;
    /// <summary>手动注销时刻：网关会话异步拆除，6 秒内读到的“仍在线”视为过渡态。</summary>
    private DateTime _manualLogoutAt = DateTime.MinValue;
    private bool _wasOffline;

    // —— 即时触发源（对齐 macOS 的 NWPathMonitor + 唤醒监听）——
    private readonly object _netChangeLock = new();
    private DateTime _lastNetChangeAt = DateTime.MinValue;
    private bool _networkHooksInstalled;
    /// <summary>自动重连连续失败次数，用于心跳退避。</summary>
    private int _consecutiveReconnectFailures;
    /// <summary>启动/网络刚恢复时的快速补探次数（网关一时不可达可能只是网卡还在关联）。</summary>
    private int _fastProbeRetries;
    private const int FastProbeMaxRetries = 3;
    private const int FastProbeDelayMs = 2500;
    /// <summary>首次判定掉线的时刻：用来过滤“探测抖动”，避免一次断网弹出好几条恢复提示。</summary>
    private DateTime _offlineSince = DateTime.MinValue;
    /// <summary>
    /// 上一次“网关确认在线”的时刻。掉线通常发生在两次心跳之间，
    /// 所以要衡量“这次真的断了多久”，必须用「本次恢复时间 - 上次确认在线时间」，
    /// 不能用单轮探测耗时：掉线检测和自动重连挤在同一次心跳里时，那只有 1~2 秒，
    /// 会被抖动过滤误判成抖动而吞掉通知（手动注销网关后重连无提示就是这么来的）。
    /// </summary>
    private DateTime _lastOnlineConfirmedAt = DateTime.MinValue;
    /// <summary>上一次弹“已自动重连”的时间，20 秒内不重复打扰。</summary>
    private DateTime _lastRecoveryNotifyAt = DateTime.MinValue;
    /// <summary>
    /// 本次掉线是否属于“网关可达但会话没了”（被踢下线 / 在别处注销）：
    /// 这类掉线是确凿的会话问题，恢复必须告知用户，不能当 Wi-Fi 抖动过滤掉。
    /// </summary>
    private bool _offlineWasSessionKick;

    /// <summary>
    /// 当前界面上「已用/可用流量」所属的月份键（yyyyMM）。跨月时门户计数器归零，
    /// 需要先把界面清成占位符再填新值，否则月初会短暂显示上个月的整月用量。
    /// </summary>
    private int _lastFlowSampleMonthKey = CourseCalendarHelper.BeijingNow.Year * 100 + CourseCalendarHelper.BeijingNow.Month;

    private CampusNetworkClient()
    {
        var handler = new HttpClientHandler
        {
            UseCookies = true,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };

        var selfHandler = new HttpClientHandler
        {
            UseCookies = false,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        _selfServiceClient = new HttpClient(selfHandler) { Timeout = TimeSpan.FromSeconds(10) };

        // 浮窗诊断：把“是否真的弹出来了”写进 network.log，
        // 以后排查“通知没提示”就能区分「没发」和「发了但被系统吞掉」
        ToastWindow.Log = NetLog;
    }

    private bool _powerEventsHooked;

    public void StartMonitoring()
    {
        if (!_powerEventsHooked)
        {
            _powerEventsHooked = true;
            AppEvents.PowerModeConfigChanged += RescheduleHeartbeat;
            AppEvents.PowerSourceChanged += RescheduleHeartbeat;
        }
        _syncTimer?.Dispose();
        _lastDashboardPoll = DateTime.MinValue;
        _wasOffline = false;
        _consecutiveReconnectFailures = 0;
        _fastProbeRetries = 0;
        _lastOnlineConfirmedAt = DateTime.MinValue;
        _offlineSince = DateTime.MinValue;
        InstallNetworkHooks();

        NetLog($"心跳启动：在线 {HeartbeatOnlineSeconds}s / 离线 {HeartbeatOfflineSeconds}s（失败退避至 {HeartbeatReconnectMaxSeconds}s），" +
               $"数据刷新 {SettingsManager.Shared.RefreshInterval:F0}s，自动登录 {SettingsManager.Shared.AutoLoginPortal}，" +
               $"凭据 {(string.IsNullOrEmpty(SettingsManager.Shared.PortalPassword) ? "缺失" : "已保存")}");

        // 打开应用立刻探一次：若已在校园网但未认证，这一步就会完成重连。
        FetchData();

        var intervalMs = HeartbeatIntervalMs();
        _syncTimer = new Timer(_ => FetchData(), null, intervalMs, intervalMs);
    }

    /// <summary>
    /// 注册系统级网络事件。macOS 端靠 NWPathMonitor 做到“Wi-Fi 一断/一上就反应”，
    /// Windows 对应的是 NetworkChange（地址/可用性变化）与 SystemEvents.PowerModeChanged（休眠唤醒）。
    /// 装上以后就不必再靠定时器“猜”网络状态，掉线/恢复都是事件驱动。
    /// </summary>
    private void InstallNetworkHooks()
    {
        if (_networkHooksInstalled) return;
        try
        {
            NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
            NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
            _networkHooksInstalled = true;
            NetLog("已启用网络状态监听（网络可用性 / IP 地址变化 / 系统唤醒）");
        }
        catch (Exception ex)
        {
            NetLog($"网络状态监听注册失败（不影响定时心跳）：{ex.Message}");
        }
    }

    private void RemoveNetworkHooks()
    {
        if (!_networkHooksInstalled) return;
        try { NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged; } catch { }
        try { NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged; } catch { }
        try { Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
        _networkHooksInstalled = false;
    }

    private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable)
        {
            // Wi-Fi 重新关联：立刻探测 + 自动认证，不再等下一个心跳周期
            RequestImmediateCheck("网络已连接", forceDashboard: true);
        }
        else
        {
            // 物理断网：秒级把状态置为离线，别让 UI 继续显示“在线”
            MarkOfflineInstantly("网络连接已断开");
        }
    }

    private void OnNetworkAddressChanged(object? sender, EventArgs e)
    {
        // 换 Wi-Fi、DHCP 续租、从有线切无线都会触发，且常常连发多次 → 内部做合并
        if (!NetworkInterface.GetIsNetworkAvailable())
        {
            MarkOfflineInstantly("网络连接已断开");
            return;
        }
        RequestImmediateCheck("网络地址发生变化");
    }

    private void OnPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode != Microsoft.Win32.PowerModes.Resume) return;
        // 睡眠唤醒后网卡要重新关联，稍等一下再探（与 macOS 的 1.2s 延迟一致）
        RequestImmediateCheck("系统从睡眠唤醒", delayMs: 1200, forceDashboard: true);
    }

    /// <summary>
    /// 请求立即做一次心跳+自动重连。
    /// 地址变化事件在 DHCP 续租/漫游时会连续触发（实测每 2 秒一次），
    /// 所以按状态取不同的合并窗口：已掉线时 2 秒（追求尽快恢复），在线时 8 秒（只是防漫游漏判）。
    /// 只有“网络可用性恢复/系统唤醒”这种真·恢复点才强制刷新自服务仪表盘，
    /// 否则每次地址变化都去拉 TLS 仪表盘，纯属浪费流量。
    /// </summary>
    private void RequestImmediateCheck(string trigger, int delayMs = 0, bool forceDashboard = false)
    {
        // 在线 3 秒 / 离线 2 秒：网关是内网 HTTP（3 秒超时），探测成本极低，
        // 这样 Wi-Fi 掉了能在几秒内判定离线并开始重连，而不是等 15 秒心跳。
        var windowMs = LatestData.IsLoggedIn ? 3000 : 2000;
        lock (_netChangeLock)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastNetChangeAt).TotalMilliseconds < windowMs) return;
            _lastNetChangeAt = now;
        }

        NetLog($"网络事件触发检测：{trigger}（{(delayMs > 0 ? $"{delayMs}ms 后" : "立即")}）");
        _fastProbeRetries = 0;
        Task.Run(async () =>
        {
            try
            {
                if (delayMs > 0) await Task.Delay(delayMs);
                if (forceDashboard) _lastDashboardPoll = DateTime.MinValue;
                FetchData();
            }
            catch { }
        });
    }

    /// <summary>物理断网时立即反映到 UI（macOS 的 markOfflineInstantly 等价物）。</summary>
    private void MarkOfflineInstantly(string reason)
    {
        var wasOnline = LatestData.IsLoggedIn;
        _wasOffline = true;
        // 物理断网（Wi-Fi 掉了/漫游）：不是会话被踢，恢复时按 3 秒抖动阈值判断
        _offlineWasSessionKick = false;
        if (_offlineSince == DateTime.MinValue) _offlineSince = DateTime.Now;
        _consecutiveReconnectFailures = 0;
        LatestData.IsLoggedIn = false;
        LatestData.ErrorMessage = IsManualLogout ? "已手动注销校园网" : reason;
        LatestData.LastUpdated = CourseCalendarHelper.BeijingNow;
        if (wasOnline) NetLog($"网络断开：{reason}");
        RescheduleHeartbeat();
        AppEvents.RaiseNetworkDataUpdated();
    }

    /// <summary>网络状态诊断日志：只在状态变化/重连动作时写，便于排查“掉线是否自动上线”。</summary>
    private static void NetLog(string message)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HFUTCampusNet");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "network.log");
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length > 512 * 1024)
            {
                var lines = File.ReadAllLines(path);
                File.WriteAllLines(path, lines.Skip(lines.Length / 2), Encoding.UTF8);
            }
            File.AppendAllText(path, $"{CourseCalendarHelper.BeijingNow:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch { }
    }

    /// <summary>
    /// 心跳间隔：只用于“网关是否还在线 / 是否需要自动重连”，必须是秒级反应。
    /// 用户设置里的“数据刷新频率”（30s~600s）以前被直接当作心跳，
    /// 设成 5 分钟时掉线后要等 5 分钟才会重连，这就是“下线不自动上线”的根因。
    /// </summary>
    private int HeartbeatIntervalMs()
    {
        if (LatestData.IsLoggedIn)
        {
            var sec = Math.Max(5.0, PowerSaver.HeartbeatInterval(SettingsManager.IsOnBatteryPower()));
            return (int)Math.Round(sec * 1000.0);
        }

        // 在校园网内但已掉线：5 秒起快速重试；连续失败则退避（5→10→20→40→60 秒），
        // 避免密码错误时每 5 秒就提交一次认证，把账号打进风控。
        if (PortalAuthService.Shared.LastGatewayReachable)
        {
            var n = Math.Min(_consecutiveReconnectFailures, 4);
            var sec = Math.Min(HeartbeatOfflineSeconds << n, HeartbeatReconnectMaxSeconds);
            return sec * 1000;
        }

        // 根本连不上网关（校外/未关联 Wi-Fi）：退回 30 秒，别每次空等 3 秒超时；
        // 真回到校园网时，网络事件会立刻把我们唤醒。
        return 30 * 1000;
    }

    private void RescheduleHeartbeat()
    {
        var timer = _syncTimer;
        if (timer == null) return;
        try
        {
            var ms = HeartbeatIntervalMs();
            timer.Change(ms, ms);
        }
        catch (ObjectDisposedException) { }
    }

    /// <summary>自服务数据按“数据刷新频率”节流，心跳不受影响。</summary>
    private bool ShouldPollDashboard()
    {
        var pollSec = Math.Max(30.0, PowerSaver.DashboardInterval(SettingsManager.IsOnBatteryPower()));
        var poll = TimeSpan.FromSeconds(pollSec);
        if (DateTime.UtcNow - _lastDashboardPoll < poll) return false;
        _lastDashboardPoll = DateTime.UtcNow;
        return true;
    }

    public void FetchData()
    {
        Task.Run(async () =>
        {
            // 心跳（在线 15 秒 / 离线 5 秒）与手动刷新可能重叠，串行化避免并发写 LatestData
            if (Interlocked.Exchange(ref _isFetching, 1) == 1) return;

            int generation = CurrentGeneration();
            // 这一轮开始时是否仍处于“刚才掉线”的状态：如果是，说明是网络刚恢复后的首轮探测，
            // 要把自服务仪表盘（流量/余额）一起刷新，否则界面会短暂显示 -- M
            bool wasOfflineAtStart = _wasOffline;
            try
            {
                var (online, uid, ip, flowMB, fee, timeMin) = await PortalAuthService.Shared.CheckStatusAsync();
                if (online)
                {
                    // 手动注销后的 6 秒内，网关会话可能尚未异步拆除完成，
                    // 此时读到的“在线”是过渡态，不能覆盖“已手动注销”的意图
                    if (IsManualLogout)
                    {
                        if (DateTime.Now - _manualLogoutAt < TimeSpan.FromSeconds(6))
                        {
                            LatestData.IsLoggedIn = false;
                            LatestData.ErrorMessage = "已手动注销校园网";
                            return;
                        }
                        IsManualLogout = false;
                    }

                    if (!IsCurrentGeneration(generation)) return;
                    LatestData.IsLoggedIn = true;
                    var portalNow = CourseCalendarHelper.BeijingNow;
                    bool gatewayFlowAccepted = false;
                    // 网关返回的是计费计数器 (上行+下行)/2，统一乘以 2 换算为实际流量
                    var actualFlowMB = flowMB * 2.0;
                    if (actualFlowMB > 0)
                    {
                        // 跨月时网关计数器归零，若不先清屏，「actualFlowMB 变小就不覆盖」的
                        // 单调保护会让界面一直挂着上个月的整月用量。
                        EnsureFlowMonthCurrent(portalNow, "网关");
                        var curMB = LatestData.UsedMB ?? 0.0;
                        if (curMB == 0 || actualFlowMB >= curMB)
                        {
                            LatestData.UsedFlow = actualFlowMB >= 1024 ? $"{actualFlowMB / 1024.0:F2} G" : $"{actualFlowMB:F0} M";
                            LatestData.AvailableFlow = $"{Math.Max(0, 200.0 * 1024.0 - actualFlowMB):F0} M";
                            gatewayFlowAccepted = true;
                        }
                    }
                    // 网关在部分网络状态下会返回 0；不要用它覆盖自服务里的真实余额，
                    // 也不要在自服务同步前把占位值替换成误导性的 0.00 元。
                    if (fee > 0 &&
                        (string.IsNullOrWhiteSpace(LatestData.Balance) || LatestData.Balance == "-- 元"))
                    {
                        LatestData.Balance = $"{fee:F2} 元";
                    }
                    LatestData.LastUpdated = portalNow;
                    LatestData.ErrorMessage = null;
                    _consecutiveReconnectFailures = 0;
                    _fastProbeRetries = 0;

                    if (gatewayFlowAccepted)
                    {
                        SafeRecordFlow(actualFlowMB, generation);
                    }

                    // 在线状态也要定期刷新自服务仪表盘。以前这里仅更新网关数据，
                    // 导致自服务的月流量与余额在在线时一直停留在旧值。
                    // 但自服务是有成本的 TLS 请求，按用户设置的“数据刷新频率”节流，
                    // 心跳（在线 15 秒）只查网关轻量首页。
                    bool pollDashboard = wasOfflineAtStart || ShouldPollDashboard();
                    bool dashboardRefreshed = false;
                    bool hasSelfServiceAuth =
                        !string.IsNullOrWhiteSpace(SettingsManager.Shared.SessionCookie) ||
                        (!string.IsNullOrWhiteSpace(SettingsManager.Shared.PortalUsername) &&
                         !string.IsNullOrWhiteSpace(SettingsManager.Shared.PortalPassword));
                    if (hasSelfServiceAuth && pollDashboard)
                    {
                        try { dashboardRefreshed = await FetchDashboardDataAsync(generation); } catch { }
                    }

                    // 成功解析仪表盘时 ApplyParsedDashboardHTML 已会刷新设备列表；
                    // 解析失败但会话仍有效时，仍单独更新在线设备。
                    if (!dashboardRefreshed && pollDashboard && !string.IsNullOrWhiteSpace(SettingsManager.Shared.SessionCookie))
                    {
                        try { await FetchOnlineDevicesAsync(generation); } catch { }
                    }
                }
                else
                {
                    // 明确置为离线，否则掉线后 IsLoggedIn 会残留 true，
                    // 心跳会按“在线 15 秒”跑，也不会触发重连通知
                    bool firstOffline = !_wasOffline;
                    // 立刻标记掉线：自动重连往往在同一次心跳内完成，
                    // 若等到 finally 才置位，"恢复在线"的提示就永远触发不了（用户看不到重连通知）。
                    _wasOffline = true;
                    if (firstOffline)
                    {
                        // 网关本身可达却没认证 → 会话被踢/在别处注销，不是网络抖动
                        _offlineWasSessionKick = PortalAuthService.Shared.LastGatewayReachable;
                    }
                    if (_offlineSince == DateTime.MinValue) _offlineSince = DateTime.Now;
                    LatestData.IsLoggedIn = false;
                    if (firstOffline)
                    {
                        NetLog($"检测到掉线：网关可达={PortalAuthService.Shared.LastGatewayReachable}，" +
                               $"手动注销={IsManualLogout}");
                    }

                    // 掉线自动重连：与 macOS 一致，手动注销后不再自动上线，
                    // 其余情况只要开启自动登录、密码可用、网关可达，就立即无感重连。
                    if (!IsManualLogout &&
                        PortalAuthService.Shared.LastGatewayReachable &&
                        SettingsManager.Shared.AutoLoginPortal &&
                        !string.IsNullOrEmpty(SettingsManager.Shared.PortalUsername) &&
                        !string.IsNullOrEmpty(SettingsManager.Shared.PortalPassword))
                    {
                        if (firstOffline) NetLog("自动重连：提交 Portal 认证");
                        var (ok, msg) = await PortalAuthService.Shared.LoginAsync(
                            SettingsManager.Shared.PortalUsername,
                            SettingsManager.Shared.PortalPassword);
                        if (ok && IsCurrentGeneration(generation))
                        {
                            // 网关认证成功到真正放行有短暂延迟，稍等再复核一次
                            await Task.Delay(600);
                            var after = await PortalAuthService.Shared.CheckStatusAsync();
                            if (after.Online)
                            {
                                LatestData.IsLoggedIn = true;
                                LatestData.ErrorMessage = null;
                                LatestData.LastUpdated = CourseCalendarHelper.BeijingNow;
                                _lastDashboardPoll = DateTime.MinValue;
                                _consecutiveReconnectFailures = 0;
                                _fastProbeRetries = 0;
                                NetLog("自动重连：认证成功，已恢复在线");
                            }
                            else
                            {
                                _consecutiveReconnectFailures++;
                                if (firstOffline) NetLog("自动重连：认证返回成功但复核仍离线");
                            }
                        }
                        else
                        {
                            _consecutiveReconnectFailures++;
                            // 第一次详细记，之后每 5 次记一次（退避后重试频率已经很低）
                            if (firstOffline || _consecutiveReconnectFailures % 5 == 0)
                            {
                                NetLog($"自动重连：失败（{msg}），连续 {_consecutiveReconnectFailures} 次，" +
                                       $"下次 {HeartbeatIntervalMs() / 1000}s 后重试");
                            }
                        }
                    }
                    else if (firstOffline && !IsManualLogout)
                    {
                        NetLog($"自动重连已跳过：网关可达={PortalAuthService.Shared.LastGatewayReachable}，" +
                               $"开关={SettingsManager.Shared.AutoLoginPortal}，" +
                               $"凭据={(string.IsNullOrEmpty(SettingsManager.Shared.PortalPassword) ? "缺失" : "已保存")}");
                    }

                    // 离线/校外模式下，尝试自服务抓取
                    // 注意：自服务在校外网络也能访问，它成功不代表网关已认证，
                    // 这里先记住网关真实状态，抓完再还原，避免把“离线”误显示成“在线”。
                    bool gatewayOnline = LatestData.IsLoggedIn;
                    bool dashOk = false;
                    try
                    {
                        if (ShouldPollDashboard() &&
                            (!string.IsNullOrEmpty(SettingsManager.Shared.SessionCookie) ||
                             (!string.IsNullOrEmpty(SettingsManager.Shared.PortalUsername) && !string.IsNullOrEmpty(SettingsManager.Shared.PortalPassword))))
                        {
                            dashOk = await FetchDashboardDataAsync(generation);
                        }
                    }
                    catch { }

                    if (!IsCurrentGeneration(generation)) return;
                    if (!gatewayOnline)
                    {
                        LatestData.IsLoggedIn = false;
                    }

                    if (!dashOk)
                    {
                        // Fallback 慧新易校
                        try
                        {
                            var (hxFlowRaw, hxBalance) = await ElectricityService.Shared.FetchSchoolNetInfoFromHuiXinAsync();
                            if (!IsCurrentGeneration(generation)) return;
                            if (!string.IsNullOrEmpty(hxFlowRaw) || !string.IsNullOrEmpty(hxBalance))
                            {
                                // 惠新返回的同样是计费计数器，统一换算成实际流量
                                var hxFlow = CampusNetworkData.ActualTrafficFlow(hxFlowRaw);
                                var hxNow = CourseCalendarHelper.BeijingNow;
                                EnsureFlowMonthCurrent(hxNow, "慧新易校");
                                LatestData.IsLoggedIn = false;
                                if (!string.IsNullOrEmpty(hxFlow) &&
                                    (string.IsNullOrWhiteSpace(LatestData.UsedFlow) || LatestData.UsedFlow == "-- M"))
                                {
                                    LatestData.UsedFlow = hxFlow;
                                }
                                if (!string.IsNullOrEmpty(hxBalance) &&
                                    (string.IsNullOrWhiteSpace(LatestData.Balance) || LatestData.Balance == "-- 元"))
                                {
                                    LatestData.Balance = hxBalance;
                                }
                                LatestData.ErrorMessage = "未处于校园网Wi-Fi (已同步慧新易校数据)";
                                LatestData.LastUpdated = hxNow;

                                var parsedMB = CampusNetworkData.ParseMB(hxFlow);
                                if (parsedMB.HasValue && parsedMB.Value >= 0)
                                {
                                    SafeRecordFlow(parsedMB.Value, generation);
                                }
                            }
                            else
                            {
                                LatestData.IsLoggedIn = false;
                                LatestData.ErrorMessage = "未登录校园网";
                            }
                        }
                        catch
                        {
                            LatestData.IsLoggedIn = false;
                            LatestData.ErrorMessage = "未登录校园网";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LatestData.ErrorMessage = ex.Message;
            }
            finally
            {
                Interlocked.Exchange(ref _isFetching, 0);

                bool onlineNow = LatestData.IsLoggedIn;
                // 本轮之前最后一次确认在线的时刻：用它衡量“真实掉线时长”。
                // 云端掉线往往发生在两次心跳之间，单轮探测耗时只有 1~2 秒，
                // 拿它做抖动过滤会把“掉线→自动重连”秒级完成的提示全部吞掉。
                var lastConfirmedAt = _lastOnlineConfirmedAt;
                if (onlineNow) _lastOnlineConfirmedAt = DateTime.Now;

                if (onlineNow && _wasOffline)
                {
                    // 掉线后自动重连成功：给一次桌面反馈（与 macOS 的横幅一致）
                    _wasOffline = false;
                    LastAutoReconnectAt = DateTime.Now;

                    // 刚恢复时自服务数据可能还没拉回来（占位 -- M / -- 元），
                    // 这种占位值不要写进通知和日志，否则提示看起来像出错了
                    static string? Real(string? text) =>
                        string.IsNullOrWhiteSpace(text) || text.StartsWith("--", StringComparison.Ordinal) ? null : text;
                    var flowText = Real(LatestData.UsedFlow);
                    var balanceText = Real(LatestData.Balance);
                    var detail = string.Join(" · ", new[]
                    {
                        flowText == null ? null : $"已用 {flowText}",
                        balanceText == null ? null : $"余额 {balanceText}"
                    }.Where(x => x != null));

                    NetLog($"恢复在线{(detail.Length > 0 ? "：" + detail : "")}");

                    // 真实掉线时长：上次确认在线 → 本次恢复。
                    // 本次运行还从未确认在线（刚启动就从离线恢复）时退回掉线时刻。
                    var offlineFor = lastConfirmedAt != DateTime.MinValue
                        ? DateTime.Now - lastConfirmedAt
                        : (_offlineSince == DateTime.MinValue ? TimeSpan.Zero : DateTime.Now - _offlineSince);
                    var sinceLastNotify = _lastRecoveryNotifyAt == DateTime.MinValue
                        ? TimeSpan.MaxValue
                        : DateTime.Now - _lastRecoveryNotifyAt;
                    var sessionKick = _offlineWasSessionKick;
                    _offlineSince = DateTime.MinValue;
                    _offlineWasSessionKick = false;

                    // 抖动过滤：只有真正掉线超过 3 秒才弹，避免 Wi-Fi 反复抖动连弹好几条。
                    // 例外：会话被踢（网关可达却没认证，如手动注销/他处踢下线）属确凿掉线，
                    // 恢复必须告知；这种情况去抖窗口也从 20 秒缩到 5 秒。
                    var minOffline = sessionKick ? TimeSpan.Zero : TimeSpan.FromSeconds(3);
                    var minGap = sessionKick ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(20);
                    if (offlineFor >= minOffline && sinceLastNotify >= minGap)
                    {
                        _lastRecoveryNotifyAt = DateTime.Now;
                        var reason = sessionKick ? "会话已失效，已自动重新认证" : "设备重新认证成功";
                        try
                        {
                            // 自绘浮窗：不依赖系统通知权限，避免“日志说发了、用户却什么都没看到”
                            NotificationHelper.SendToast(
                                "合工大校园网已自动重连",
                                detail.Length > 0 ? $"{reason} · {detail}" : reason);
                            NetLog($"已发起恢复通知（离线 {offlineFor.TotalSeconds:F0}s{(sessionKick ? "，会话被踢" : "")}）");
                        }
                        catch (Exception ex)
                        {
                            NetLog($"恢复通知发送失败：{ex.Message}");
                        }
                    }
                    else
                    {
                        var sinceText = sinceLastNotify == TimeSpan.MaxValue ? "首次" : $"{sinceLastNotify.TotalSeconds:F0}s";
                        NetLog($"恢复提示已合并（离线 {(offlineFor == TimeSpan.Zero ? "<1" : offlineFor.TotalSeconds.ToString("F0"))}s，" +
                               $"距上次提示 {sinceText}{(sessionKick ? "，会话被踢" : "")}）");
                    }
                }
                else if (!onlineNow)
                {
                    _wasOffline = true;
                }

                // 启动/网络刚恢复时网卡可能还在关联，网关一时不可达属正常。
                // 以前要等满一个心跳周期（30 秒）才会再探；这里 2.5 秒后补探，最多 3 次。
                if (!onlineNow &&
                    !PortalAuthService.Shared.LastGatewayReachable &&
                    _fastProbeRetries < FastProbeMaxRetries)
                {
                    _fastProbeRetries++;
                    var attempt = _fastProbeRetries;
                    NetLog($"网关暂时不可达，{FastProbeDelayMs}ms 后补探（第 {attempt}/{FastProbeMaxRetries} 次）");
                    Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(FastProbeDelayMs);
                            FetchData();
                        }
                        catch { }
                    });
                }

                // 在线/离线切换后立刻调整心跳节奏：离线 5 秒起快速重试（失败退避），在线 15 秒
                RescheduleHeartbeat();
                AppEvents.RaiseNetworkDataUpdated();
            }
        });
    }

    /// <summary>
    /// 获取当前自服务平台在线设备列表 (dashboard/getOnlineList)
    /// 独立拉取设备，绝不影响或重置已用流量和余额，绝不抛出异常
    /// </summary>
    public void FetchOnlineDevices(Action<bool, string>? callback = null)
    {
        Task.Run(async () =>
        {
            try
            {
                var result = await FetchOnlineDevicesAsync();
                callback?.Invoke(result.Success, result.Message);
            }
            catch (Exception ex)
            {
                callback?.Invoke(false, ex.Message);
            }
        });
    }

    public async Task<(bool Success, string Message, List<OnlineDeviceSession> Devices)> FetchOnlineDevicesAsync(int? expectedGeneration = null)
    {
        var gen = expectedGeneration ?? CurrentGeneration();
        try
        {
            var cookie = SettingsManager.Shared.SessionCookie?.Trim();
            if (string.IsNullOrEmpty(cookie))
            {
                if (!string.IsNullOrEmpty(SettingsManager.Shared.PortalUsername) &&
                    !string.IsNullOrEmpty(SettingsManager.Shared.PortalPassword))
                {
                    var (loginOk, _) = await SilentLoginSelfServiceAndFetchAsync(null, gen);
                    if (loginOk)
                    {
                        cookie = SettingsManager.Shared.SessionCookie?.Trim();
                    }
                }
            }

            if (!IsCurrentGeneration(gen))
            {
                return (false, "账号已切换，已丢弃过期在线设备结果", new());
            }

            if (string.IsNullOrEmpty(cookie))
            {
                return (false, "自服务会话未就绪", new());
            }

            string cleanCookie = cookie.Contains("JSESSIONID=") ? cookie : $"JSESSIONID={cookie}";
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://xywzz.hfut.edu.cn:8443/Self/dashboard/getOnlineList");
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            req.Headers.TryAddWithoutValidation("Referer", "https://xywzz.hfut.edu.cn:8443/Self/dashboard");
            req.Headers.TryAddWithoutValidation("Cookie", cleanCookie);

            using var resp = await _selfServiceClient.SendAsync(req);
            if (!IsCurrentGeneration(gen))
            {
                return (false, "账号已切换，已丢弃过期在线设备结果", new());
            }
            if ((int)resp.StatusCode == 301 || (int)resp.StatusCode == 302)
            {
                SettingsManager.Shared.SessionCookie = null;
                SettingsManager.Shared.Save();
                return (false, "自服务会话已失效", new());
            }

            var text = await resp.Content.ReadAsStringAsync();
            if (!IsCurrentGeneration(gen))
            {
                return (false, "账号已切换，已丢弃过期在线设备结果", new());
            }
            if (string.IsNullOrWhiteSpace(text) || text.Contains("欢迎登录用户自助服务系统") || text.TrimStart().StartsWith("<"))
            {
                SettingsManager.Shared.SessionCookie = null;
                SettingsManager.Shared.Save();
                return (false, "自服务会话已失效", new());
            }

            var list = new List<OnlineDeviceSession>();
            using (var doc = JsonDocument.Parse(text))
            {
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        var sid = item.TryGetProperty("sessionId", out var sidProp) ? sidProp.GetString() ?? "" : "";
                        if (string.IsNullOrEmpty(sid)) continue;

                        var ip = item.TryGetProperty("ip", out var ipProp) ? ipProp.GetString() ?? "--" : "--";
                        var mac = item.TryGetProperty("mac", out var macProp) ? macProp.GetString() ?? "" : "";
                        var loginTime = item.TryGetProperty("loginTime", out var ltProp) ? ltProp.GetString() ?? "--" : "--";

                        int useTimeSec = 0;
                        if (item.TryGetProperty("useTime", out var utProp))
                        {
                            if (utProp.ValueKind == JsonValueKind.Number) useTimeSec = utProp.GetInt32();
                            else if (int.TryParse(utProp.GetString(), out int utVal)) useTimeSec = utVal;
                        }
                        int useMinutes = Math.Max(0, (int)Math.Round(useTimeSec / 60.0));

                        double downKB = 0, upKB = 0;
                        if (item.TryGetProperty("downFlow", out var dfProp))
                        {
                            if (dfProp.ValueKind == JsonValueKind.Number) downKB = dfProp.GetDouble();
                            else if (double.TryParse(dfProp.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double dfVal)) downKB = dfVal;
                        }
                        if (item.TryGetProperty("upFlow", out var ufProp))
                        {
                            if (ufProp.ValueKind == JsonValueKind.Number) upKB = ufProp.GetDouble();
                            else if (double.TryParse(ufProp.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double ufVal)) upKB = ufVal;
                        }
                        double usedMB = (downKB + upKB) / 1024.0;

                        var termType = item.TryGetProperty("terminalType", out var ttProp) ? ttProp.GetString() ?? "在线终端" : "在线终端";
                        if (termType.StartsWith("#")) termType = termType[1..];
                        if (string.IsNullOrWhiteSpace(termType)) termType = "在线终端";

                        var hostName = item.TryGetProperty("hostName", out var hnProp) ? hnProp.GetString() ?? "" : "";

                        list.Add(new OnlineDeviceSession
                        {
                            SessionId = sid,
                            Ip = ip,
                            Mac = mac,
                            LoginTime = loginTime,
                            UseMinutes = useMinutes,
                            UsedFlowMB = usedMB,
                            TerminalType = termType,
                            HostName = hostName
                        });
                    }
                }
            }

            if (!IsCurrentGeneration(gen))
            {
                return (false, "账号已切换，已丢弃过期在线设备结果", new());
            }
            LatestData.OnlineDevices = list;
            AppEvents.RaiseNetworkDataUpdated();
            return (true, $"已获取 {list.Count} 台在线终端设备", list);
        }
        catch (Exception ex)
        {
            return (false, $"获取在线设备失败: {ex.Message}", new());
        }
    }

    /// <summary>
    /// 静默后台登录校园网自服务系统 (xywzz.hfut.edu.cn:8443) 并抓取流量
    /// </summary>
    public async Task<(bool Success, string Message)> SilentLoginSelfServiceAndFetchAsync(DateTime? observedAt = null, int? expectedGeneration = null)
    {
        var gen = expectedGeneration ?? CurrentGeneration();
        var requestAt = observedAt ?? CourseCalendarHelper.BeijingNow;
        var username = SettingsManager.Shared.PortalUsername?.Trim();
        var password = SettingsManager.Shared.PortalPassword?.Trim();
        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            return (false, "请先在偏好设置中配置学号与密码");
        }

        if (Interlocked.CompareExchange(ref _isFetchingSelfService, 1, 0) != 0)
        {
            return (false, "正在进行自服务认证中...");
        }

        try
        {
            // Step 1: GET /Self/login/?302=LI
            using var step1Req = new HttpRequestMessage(HttpMethod.Get, "https://xywzz.hfut.edu.cn:8443/Self/login/?302=LI");
            step1Req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            using var step1Resp = await _selfServiceClient.SendAsync(step1Req);
            var step1Html = await step1Resp.Content.ReadAsStringAsync();

            string? sid = null;
            if (step1Resp.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var sc in setCookies)
                {
                    var m = Regex.Match(sc, @"JSESSIONID=([^;\s,]+)", RegexOptions.IgnoreCase);
                    if (m.Success) { sid = m.Groups[1].Value; break; }
                }
            }
            if (string.IsNullOrEmpty(sid))
            {
                var m = Regex.Match(step1Html, @"jsessionid=([^;\s,&""'<>]+)", RegexOptions.IgnoreCase);
                if (m.Success) sid = m.Groups[1].Value;
            }

            if (string.IsNullOrEmpty(sid))
            {
                return (false, "未能从自服务系统获取会话标识");
            }

            var checkcodeMatch = Regex.Match(step1Html, @"name=""checkcode""\s+value=""([^""]*)""", RegexOptions.IgnoreCase);
            var checkcode = checkcodeMatch.Success ? checkcodeMatch.Groups[1].Value : "";

            string cookieHeader = $"JSESSIONID={sid}";

            // Step 2: randomCode 初始化验证码环境
            var rnd = new Random().NextDouble();
            using var step2Req = new HttpRequestMessage(HttpMethod.Get, $"https://xywzz.hfut.edu.cn:8443/Self/login/randomCode?t={rnd:F4}");
            step2Req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            step2Req.Headers.TryAddWithoutValidation("Referer", "https://xywzz.hfut.edu.cn:8443/Self/login/?302=LI");
            step2Req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
            using var step2Resp = await _selfServiceClient.SendAsync(step2Req);

            // Step 3: POST verify
            using var md5 = MD5.Create();
            var md5Bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(password));
            var md5Password = Convert.ToHexString(md5Bytes).ToLowerInvariant();

            var formBody = $"foo=&bar=&checkcode={Uri.EscapeDataString(checkcode)}&account={Uri.EscapeDataString(username)}&password={Uri.EscapeDataString(md5Password)}&code=";
            using var step3Req = new HttpRequestMessage(HttpMethod.Post, "https://xywzz.hfut.edu.cn:8443/Self/login/verify");
            step3Req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            step3Req.Headers.TryAddWithoutValidation("Referer", "https://xywzz.hfut.edu.cn:8443/Self/login/?302=LI");
            step3Req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
            step3Req.Content = new StringContent(formBody, Encoding.UTF8, "application/x-www-form-urlencoded");

            using var step3Resp = await _selfServiceClient.SendAsync(step3Req);
            var step3Html = await step3Resp.Content.ReadAsStringAsync();

            string finalSid = sid;
            if (step3Resp.Headers.TryGetValues("Set-Cookie", out var verifyCookies))
            {
                foreach (var sc in verifyCookies)
                {
                    var m = Regex.Match(sc, @"JSESSIONID=([^;\s,]+)", RegexOptions.IgnoreCase);
                    if (m.Success) { finalSid = m.Groups[1].Value; break; }
                }
            }

            if (!IsCurrentGeneration(gen))
            {
                return (false, "账号已切换，已丢弃过期自服务会话");
            }

            if (step3Html.Contains("可用流量") || step3Html.Contains("已用流量"))
            {
                if (ApplyParsedDashboardHTML(step3Html, requestAt, gen))
                {
                    SettingsManager.Shared.SessionCookie = $"JSESSIONID={finalSid}";
                    SettingsManager.Shared.Save();
                    return (true, "自服务系统登录成功");
                }
            }

            return (false, "自服务登录未返回仪表盘数据");
        }
        catch (Exception ex)
        {
            return (false, $"自服务登录异常: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _isFetchingSelfService, 0);
        }
    }

    /// <summary>
    /// 抓取自服务仪表盘流量与余额页面（单向拉取，绝不循环递归）
    /// </summary>
    public async Task<bool> FetchDashboardDataAsync(int? expectedGeneration = null)
    {
        var gen = expectedGeneration ?? CurrentGeneration();
        var requestAt = CourseCalendarHelper.BeijingNow;
        var cookie = SettingsManager.Shared.SessionCookie?.Trim();
        if (string.IsNullOrEmpty(cookie))
        {
            var (ok, _) = await SilentLoginSelfServiceAndFetchAsync(requestAt, gen);
            return ok;
        }

        try
        {
            string cleanCookie = cookie.Contains("JSESSIONID=") ? cookie : $"JSESSIONID={cookie}";
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://xywzz.hfut.edu.cn:8443/Self/dashboard");
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            req.Headers.TryAddWithoutValidation("Referer", "https://xywzz.hfut.edu.cn:8443/Self/dashboard");
            req.Headers.TryAddWithoutValidation("Cookie", cleanCookie);

            using var resp = await _selfServiceClient.SendAsync(req);
            if (!IsCurrentGeneration(gen)) return false;
            if ((int)resp.StatusCode == 301 || (int)resp.StatusCode == 302)
            {
                SettingsManager.Shared.SessionCookie = null;
                SettingsManager.Shared.Save();
                var (ok, _) = await SilentLoginSelfServiceAndFetchAsync(requestAt, gen);
                return ok;
            }

            var html = await resp.Content.ReadAsStringAsync();
            if (!IsCurrentGeneration(gen)) return false;
            if (html.Contains("欢迎登录用户自助服务系统") && !html.Contains("已用流量"))
            {
                SettingsManager.Shared.SessionCookie = null;
                SettingsManager.Shared.Save();
                var (ok, _) = await SilentLoginSelfServiceAndFetchAsync(requestAt, gen);
                return ok;
            }

            return ApplyParsedDashboardHTML(html, requestAt, gen);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 强制注销指定在线设备 (dashboard/tooffline?sessionid=xxx)
    /// </summary>
    public void KickDevice(OnlineDeviceSession session, Action<bool, string> callback)
    {
        Task.Run(async () =>
        {
            try
            {
                var cookie = SettingsManager.Shared.SessionCookie?.Trim();
                if (string.IsNullOrEmpty(cookie))
                {
                    callback(false, "自服务会话未就绪，请先登录自服务系统");
                    return;
                }

                string cleanCookie = cookie.Contains("JSESSIONID=") ? cookie : $"JSESSIONID={cookie}";
                var url = $"https://xywzz.hfut.edu.cn:8443/Self/dashboard/tooffline?sessionid={Uri.EscapeDataString(session.SessionId)}";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                req.Headers.TryAddWithoutValidation("Referer", "https://xywzz.hfut.edu.cn:8443/Self/dashboard");
                req.Headers.TryAddWithoutValidation("Cookie", cleanCookie);

                using var res = await _selfServiceClient.SendAsync(req);
                var content = await res.Content.ReadAsStringAsync();
                bool ok = false;
                if (res.IsSuccessStatusCode)
                {
                    var trimmed = content.Trim();
                    if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
                    {
                        try
                        {
                            using var doc = JsonDocument.Parse(trimmed);
                            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                            {
                                if (doc.RootElement.TryGetProperty("success", out var sProp) &&
                                    (sProp.ValueKind == JsonValueKind.True || sProp.ValueKind == JsonValueKind.False))
                                {
                                    ok = sProp.GetBoolean();
                                }
                                else if (doc.RootElement.TryGetProperty("code", out var cProp))
                                {
                                    ok = cProp.ValueKind == JsonValueKind.Number
                                        ? cProp.GetInt32() == 0
                                        : cProp.GetString() == "0";
                                }
                            }
                        }
                        catch
                        {
                            ok = false;
                        }
                    }
                    else
                    {
                        ok = trimmed.Contains("成功", StringComparison.Ordinal);
                    }
                }

                if (ok)
                {
                    LatestData.OnlineDevices.RemoveAll(d => d.SessionId == session.SessionId);
                    AppEvents.RaiseNetworkDataUpdated();
                    _ = Task.Run(async () => { try { await FetchOnlineDevicesAsync(); } catch { } });
                    callback(true, "设备已成功强制下线");
                }
                else
                {
                    callback(false, "下线失败，该设备可能已下线或会话已过期");
                }
            }
            catch (Exception ex)
            {
                callback(false, $"网络请求失败: {ex.Message}");
            }
        });
    }

    public void StopMonitoring()
    {
        _syncTimer?.Dispose();
        _syncTimer = null;
        RemoveNetworkHooks();
    }

    public void KickOnlineDevice(string sessionId, Action<bool, string> callback)
    {
        var session = LatestData.OnlineDevices.FirstOrDefault(d => d.SessionId == sessionId) ?? new OnlineDeviceSession { SessionId = sessionId };
        KickDevice(session, callback);
    }

    /// <summary>最近一次掉线自动重连成功的时刻（null 表示本次运行还没发生过）。</summary>
    public DateTime? LastAutoReconnectAt { get; private set; }

    public bool IsManualLogout { get; set; }

    public void ClearManualLogout()
    {
        IsManualLogout = false;
        _manualLogoutAt = DateTime.MinValue;
        // 用户主动点了认证/重新登录：这是手动上线，不是“自动重连”，
        // 不参与恢复提示（否则会和“认证成功”提示重复弹两条）
        _wasOffline = false;
        _offlineSince = DateTime.MinValue;
        _offlineWasSessionKick = false;
    }

    public void MarkManualLogout()
    {
        IsManualLogout = true;
        _manualLogoutAt = DateTime.Now;
        // 立刻反映到界面，不等下一个心跳。
        // 手动注销是用户主动下线的意图，不算“掉线”，
        // 后续一旦重新在线也不该报“已自动重连”（用户自己知道下线了）。
        LatestData.IsLoggedIn = false;
        LatestData.ErrorMessage = "已手动注销校园网";
        LatestData.LastUpdated = CourseCalendarHelper.BeijingNow;
        _wasOffline = false;
        _offlineSince = DateTime.MinValue;
        _offlineWasSessionKick = false;
        NetLog("手动注销：已停止自动重连，等待用户手动认证");
        RescheduleHeartbeat();
        AppEvents.RaiseNetworkDataUpdated();
    }

    /// <summary>
    /// 账号切换时调用：让在途的校园网/自服务请求结果失效，
    /// 避免上一账号的流量写入新账号的每日历史。
    /// </summary>
    public void CancelPendingRequests()
    {
        lock (_generationLock)
        {
            _generation++;
        }
    }

    private int CurrentGeneration()
    {
        lock (_generationLock)
        {
            return _generation;
        }
    }

    private bool IsCurrentGeneration(int generation)
    {
        lock (_generationLock)
        {
            return generation == _generation;
        }
    }

    /// <summary>记录流量历史前先校验代际，迟到响应不写历史。</summary>
    private void SafeRecordFlow(double usedMB, int generation)
    {
        if (!double.IsFinite(usedMB) || usedMB < 0) return;
        if (!IsCurrentGeneration(generation))
        {
            return;
        }
        CampusHistoryManager.Shared.RecordFlow(usedMB);
    }
    public void UpdateInterval(double seconds)
    {
        // 用户改的是“数据刷新频率”，心跳节奏（掉线检测/自动重连）不受它影响。
        // 重置节流基准后立刻抓一次，让设置生效可见。
        _lastDashboardPoll = DateTime.MinValue;
        RescheduleHeartbeat();
        FetchData();
    }

    /// <summary>
    /// 跨月时把界面上的流量清成占位符（门户累计计数器在月初归零），
    /// 避免月初短暂显示上个月的整月用量。返回是否发生了跨月重置。
    /// </summary>
    private bool EnsureFlowMonthCurrent(DateTime now, string source)
    {
        var monthKey = now.Year * 100 + now.Month;
        if (_lastFlowSampleMonthKey == monthKey) return false;
        _lastFlowSampleMonthKey = monthKey;
        LatestData.UsedFlow = "-- M";
        LatestData.AvailableFlow = "-- M";
        NetLog($"进入新的计费月份 {now:yyyy-MM}，已重置流量显示（{source}）");
        return true;
    }

    /// <param name="observedAt">发起请求的时刻。请求与响应跨越月份时，拿回来的累计流量属于上个月，不能当作本月数据。</param>
    public bool ApplyParsedDashboardHTML(string html, DateTime? observedAt = null, int? expectedGeneration = null)
    {
        var gen = expectedGeneration ?? CurrentGeneration();
        if (!IsCurrentGeneration(gen)) return false;

        var parsed = ParseDashboardHTML(html);
        if (parsed == null) return false;

        // 自助服务给的是计费计数器 (上行+下行)/2，界面统一换算成实际流量；负值/异常值直接丢弃
        var actualUsed = CampusNetworkData.ActualTrafficFlow(parsed.UsedFlow);
        var actualAvailable = CampusNetworkData.ActualTrafficFlow(parsed.AvailableFlow);

        var requestAt = observedAt ?? CourseCalendarHelper.BeijingNow;
        var responseAt = CourseCalendarHelper.BeijingNow;
        EnsureFlowMonthCurrent(responseAt, "仪表盘");
        // 请求在 23:59:59 发出、响应在 00:00:01 到达时，计数器已按新月归零，
        // 但数值是上月的整月累计；这种响应只取余额，流量等下一轮再刷。
        var crossMonth = requestAt.Year != responseAt.Year || requestAt.Month != responseAt.Month;
        if (crossMonth)
        {
            NetLog($"跨月响应已丢弃流量字段：请求 {requestAt:yyyy-MM-dd HH:mm:ss} → 响应 {responseAt:yyyy-MM-dd HH:mm:ss}");
            actualUsed = null;
            actualAvailable = null;
        }

        bool hasRealData = false;
        if (!string.IsNullOrEmpty(actualUsed) && actualUsed != "-- M")
        {
            LatestData.UsedFlow = actualUsed;
            hasRealData = true;
        }
        if (!string.IsNullOrEmpty(actualAvailable) && actualAvailable != "-- M")
        {
            LatestData.AvailableFlow = actualAvailable;
            hasRealData = true;
        }
        if (!string.IsNullOrEmpty(parsed.Balance) && parsed.Balance != "-- 元")
        {
            LatestData.Balance = parsed.Balance;
            hasRealData = true;
        }
        if (!string.IsNullOrEmpty(parsed.FlowProtection) && parsed.FlowProtection != "--")
        {
            LatestData.FlowProtection = parsed.FlowProtection;
        }

        if (!hasRealData) return false;

        LatestData.IsLoggedIn = true;
        LatestData.LastUpdated = responseAt;
        LatestData.ErrorMessage = null;
        AppEvents.RaiseNetworkDataUpdated();

        // 记录历史流量（记实际流量口径）
        var flowVal = CampusNetworkData.ParseMB(actualUsed);
        if (flowVal.HasValue && flowVal.Value >= 0)
        {
            SafeRecordFlow(flowVal.Value, gen);
        }

        // 提取在线设备
        Task.Run(async () => { try { await FetchOnlineDevicesAsync(gen); } catch { } });
        return true;
    }

    public bool ApplyExplicitDashboardData(string? usedFlow, string? availFlow, string? balance, string? protection, int? expectedGeneration = null)
    {
        var gen = expectedGeneration ?? CurrentGeneration();
        if (!IsCurrentGeneration(gen)) return false;

        // 与 ApplyParsedDashboardHTML 同口径：计费计数器 ×2 得到实际流量；负值/异常值直接丢弃
        var actualUsed = CampusNetworkData.ActualTrafficFlow(usedFlow);
        var actualAvail = CampusNetworkData.ActualTrafficFlow(availFlow);

        // 暖色/抓包路径拿到的也可能是跨月之前抓的页面，同样要按月归属
        var now = CourseCalendarHelper.BeijingNow;
        EnsureFlowMonthCurrent(now, "显式数据");

        bool hasRealData = false;
        if (!string.IsNullOrWhiteSpace(actualUsed) && actualUsed != "-- M")
        {
            LatestData.UsedFlow = actualUsed;
            hasRealData = true;
        }
        if (!string.IsNullOrWhiteSpace(actualAvail) && actualAvail != "-- M")
        {
            LatestData.AvailableFlow = actualAvail;
            hasRealData = true;
        }
        if (!string.IsNullOrWhiteSpace(balance) && balance != "-- 元")
        {
            LatestData.Balance = balance;
            hasRealData = true;
        }
        if (!string.IsNullOrWhiteSpace(protection) && protection != "--")
        {
            LatestData.FlowProtection = protection;
        }

        if (!hasRealData) return false;

        LatestData.IsLoggedIn = true;
        LatestData.LastUpdated = now;
        LatestData.ErrorMessage = null;
        AppEvents.RaiseNetworkDataUpdated();

        var flowVal = CampusNetworkData.ParseMB(actualUsed);
        if (flowVal.HasValue && flowVal.Value >= 0)
        {
            SafeRecordFlow(flowVal.Value, gen);
        }

        // 提取在线设备
        Task.Run(async () => { try { await FetchOnlineDevicesAsync(gen); } catch { } });
        return true;
    }

    public static CampusNetworkData? ParseDashboardHTML(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;

        string? usedFlow = null;
        string? availFlow = null;
        string? protection = null;
        string? balance = null;

        var targets = new (string Key, string Label, string FallbackUnit)[]
        {
            ("used", "已用流量", "M"),
            ("avail", "可用流量", "M"),
            ("prot", "消费保护", "元"),
            ("bal", "账户余额", "元")
        };

        foreach (var target in targets)
        {
            var label = target.Label;
            // 1. 优先匹配 <dt>数值</dt><dd>标签</dd> 结构
            var dlPattern1 = $@"<dt[^>]*>((?:(?!</dt>)[\s\S]){{1,1500}}?)</dt>\s*<dd[^>]*>\s*{Regex.Escape(label)}\s*</dd>";
            var dlMatch1 = Regex.Match(html, dlPattern1, RegexOptions.IgnoreCase);
            if (dlMatch1.Success)
            {
                var dtClean = Regex.Replace(dlMatch1.Groups[1].Value, "<[^>]+>", " ");
                dtClean = Regex.Replace(dtClean, @"\s+", " ").Trim();

                var valMatch = Regex.Match(dtClean, @"(-?[0-9]+(?:\.[0-9]+)?)\s*([GMK]B?|M|G|元)?");
                if (valMatch.Success)
                {
                    var num = valMatch.Groups[1].Value;
                    var unit = valMatch.Groups[2].Success && !string.IsNullOrEmpty(valMatch.Groups[2].Value) ? valMatch.Groups[2].Value : target.FallbackUnit;
                    AssignValue(target.Key, $"{num} {unit}".Trim(), ref usedFlow, ref availFlow, ref protection, ref balance);
                    continue;
                }
            }

            // 1.2 匹配反向 <dd>标签</dd><dt>数值</dt> 结构
            var dlPattern2 = $@"<dd[^>]*>\s*{Regex.Escape(label)}\s*</dd>\s*<dt[^>]*>((?:(?!</dt>)[\s\S]){{1,1500}}?)</dt>";
            var dlMatch2 = Regex.Match(html, dlPattern2, RegexOptions.IgnoreCase);
            if (dlMatch2.Success)
            {
                var dtClean = Regex.Replace(dlMatch2.Groups[1].Value, "<[^>]+>", " ");
                dtClean = Regex.Replace(dtClean, @"\s+", " ").Trim();

                var valMatch = Regex.Match(dtClean, @"(-?[0-9]+(?:\.[0-9]+)?)\s*([GMK]B?|M|G|元)?");
                if (valMatch.Success)
                {
                    var num = valMatch.Groups[1].Value;
                    var unit = valMatch.Groups[2].Success && !string.IsNullOrEmpty(valMatch.Groups[2].Value) ? valMatch.Groups[2].Value : target.FallbackUnit;
                    AssignValue(target.Key, $"{num} {unit}".Trim(), ref usedFlow, ref availFlow, ref protection, ref balance);
                    continue;
                }
            }

            // 2. 标签在前 数字在后 (同级或紧随结构，禁止跨越块级元素以防串位)
            var postPattern = $@"{Regex.Escape(label)}\s*[:：]?\s*(?:<(?!/?(?:dd|dt|div|td|tr)\b)[^>]+>|\s){{0,100}}?(-?[0-9]+(?:\.[0-9]+)?)\s*([GMKgmk]B?|元)?(?![A-Za-z])";
            var postMatch = Regex.Match(html, postPattern);
            if (postMatch.Success)
            {
                var num = postMatch.Groups[1].Value;
                var unit = postMatch.Groups[2].Success && !string.IsNullOrEmpty(postMatch.Groups[2].Value) ? postMatch.Groups[2].Value.ToUpperInvariant() : target.FallbackUnit;
                AssignValue(target.Key, $"{num} {unit}".Trim(), ref usedFlow, ref availFlow, ref protection, ref balance);
                continue;
            }
        }

        if (availFlow != null || usedFlow != null || balance != null || protection != null)
        {
            return new CampusNetworkData
            {
                UsedFlow = usedFlow ?? "-- M",
                AvailableFlow = availFlow ?? "-- M",
                FlowProtection = protection ?? "--",
                Balance = balance ?? "-- 元",
                LastUpdated = CourseCalendarHelper.BeijingNow
            };
        }

        return null;
    }

    private static void AssignValue(string key, string val, ref string? used, ref string? avail, ref string? prot, ref string? bal)
    {
        switch (key)
        {
            case "used": used = val; break;
            case "avail": avail = val; break;
            case "prot": prot = val; break;
            case "bal": bal = val; break;
        }
    }
}

#endregion

#region 7. 更新检查器 UpdateChecker

public sealed class UpdateChecker
{
    public static UpdateChecker Shared { get; } = new();

    public string CurrentVersion
    {
        get
        {
            // 从程序集读取，避免 csproj 版本号与代码常量两处漂移
            var asm = typeof(UpdateChecker).Assembly;
            var info = asm.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                var plus = info.IndexOf('+');   // 去掉 "2.4.0+<git sha>" 的构建后缀
                var value = plus > 0 ? info[..plus] : info;
                value = SemanticVersion.Normalize(value);
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            var v = asm.GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(10) };

    private UpdateChecker()
    {
        _client.DefaultRequestHeaders.Add("User-Agent", "HFUTCampusNet-Windows-App");
    }

    public GitHubReleaseInfo? AvailableUpdate { get; private set; }

    // 与 macOS 端 UpdateChecker.repoOwner / repoName 保持一致（即 git remote 的 Junpgle/HFUTCampusNet）
    private const string RepoOwner = "Junpgle";
    private const string RepoName = "HFUTCampusNet";

    public void CheckForUpdates(bool manual, Action<GitHubReleaseInfo?, string?> callback)
    {
        Task.Run(async () =>
        {
            // 与 macOS 端 UpdateChecker.checkForUpdates 一致：
            // 1) 先查 /releases/latest；2) 404 时回退到 /releases 列表取第一条；
            // 3) 其它非 200 状态给出 HTTP 码提示；4) 网络异常给出连接提示。
            var latestUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
            var (status, body) = await GetJsonAsync(latestUrl);

            if (status == 404)
            {
                await CheckReleasesListFallbackAsync(manual, callback);
                return;
            }

            if (status == 0)
            {
                AvailableUpdate = null;
                callback(null, "无法连接到 GitHub 检查更新，请检查网络连接。");
                return;
            }

            if (status != 200)
            {
                AvailableUpdate = null;
                callback(null, $"获取版本信息失败 (HTTP {status})，请稍后再试。");
                return;
            }

            try
            {
                using var doc = JsonDocument.Parse(body);
                var release = ParseRelease(doc.RootElement);
                if (release == null)
                {
                    AvailableUpdate = null;
                    callback(null, $"GitHub API 响应异常 (HTTP {status})");
                    return;
                }

                HandleReleaseResult(release, manual, callback);
            }
            catch (Exception ex)
            {
                AvailableUpdate = null;
                callback(null, $"解析更新信息失败：{ex.Message}");
            }
        });
    }

    private async Task CheckReleasesListFallbackAsync(bool manual, Action<GitHubReleaseInfo?, string?> callback)
    {
        var listUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases?per_page=5";
        var (status, body) = await GetJsonAsync(listUrl);

        if (status != 200 || string.IsNullOrWhiteSpace(body))
        {
            // 仓库尚未发布任何 Release（含仅 Pre-release 的情形），视为当前已是最新
            AvailableUpdate = null;
            callback(null, null);  // 已是最新：由调用方按 manual 决定是否提示
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            {
                AvailableUpdate = null;
                callback(null, null);  // 已是最新：由调用方按 manual 决定是否提示
                return;
            }

            var release = ParseRelease(doc.RootElement[0]);
            if (release == null)
            {
                AvailableUpdate = null;
                callback(null, null);  // 已是最新：由调用方按 manual 决定是否提示
                return;
            }

            HandleReleaseResult(release, manual, callback);
        }
        catch (JsonException)
        {
            AvailableUpdate = null;
            callback(null, null);  // 已是最新：由调用方按 manual 决定是否提示
        }
    }

    private async Task<(int Status, string Body)> GetJsonAsync(string url)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            using var resp = await _client.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            return ((int)resp.StatusCode, text);
        }
        catch (Exception ex)
        {
            return (0, ex.Message);
        }
    }

    private static GitHubReleaseInfo? ParseRelease(JsonElement obj)
    {
        if (obj.ValueKind != JsonValueKind.Object) return null;
        var tag = obj.TryGetProperty("tag_name", out var t) ? t.GetString()?.TrimStart('v', 'V') ?? "" : "";
        if (string.IsNullOrWhiteSpace(tag)) return null;
        return new GitHubReleaseInfo
        {
            TagName = tag,
            Version = tag,
            Name = obj.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            Body = obj.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
            HtmlUrl = obj.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : ""
        };
    }

    private void HandleReleaseResult(GitHubReleaseInfo release, bool manual, Action<GitHubReleaseInfo?, string?> callback)
    {
        if (IsNewerVersion(release.Version, CurrentVersion))
        {
            AvailableUpdate = release;
            callback(release, null);
        }
        else
        {
            AvailableUpdate = null;
            callback(null, null);  // 已是最新：由调用方按 manual 决定是否提示
        }
    }

    private static bool IsNewerVersion(string latest, string current)
    {
        return SemanticVersion.Compare(latest, current) > 0;
    }

    /// <summary>
    /// 语义化版本（SemVer 2.0）解析与比较，与 macOS UpdateChecker.isVersion(_:newerThan:) 等价。
    /// 支持预发布标签（beta / rc / alpha）排序：正式版 &gt; 预发布版，预发布标识符按 SemVer 规则逐段比较。
    /// 核心号非三段数字时回退到 System.Version 再回退到序数比较。
    /// </summary>
    internal readonly struct SemanticVersion
    {
        private readonly int[] _components;
        private readonly string[] _prerelease;

        private SemanticVersion(int[] components, string[] prerelease)
        {
            _components = components;
            _prerelease = prerelease;
        }

        public static string Normalize(string? raw)
        {
            var s = (raw ?? string.Empty).Trim();
            while (s.Length > 0 && (s[0] == 'v' || s[0] == 'V')) s = s[1..];
            return s.Trim();
        }

        public static string NormalizeVersion(string raw) => Normalize(raw);

        /// <summary>返回 &gt;0 表示 a 更新，&lt;0 表示 b 更新，0 表示相等。</summary>
        public static int Compare(string? a, string? b)
        {
            var pa = TryParse(a, out var va);
            var pb = TryParse(b, out var vb);

            if (!pa || !pb) return LegacyCompare(a ?? string.Empty, b ?? string.Empty);

            var len = Math.Min(va._components.Length, vb._components.Length);
            for (int i = 0; i < len; i++)
            {
                var diff = va._components[i].CompareTo(vb._components[i]);
                if (diff != 0) return diff;
            }

            var aPre = va._prerelease;
            var bPre = vb._prerelease;
            if (aPre.Length == 0 && bPre.Length == 0) return 0;
            // 有预发布标签的一方优先级更低
            if (aPre.Length == 0) return 1;
            if (bPre.Length == 0) return -1;

            var plen = Math.Min(aPre.Length, bPre.Length);
            for (int i = 0; i < plen; i++)
            {
                var diff = CompareIdentifier(aPre[i], bPre[i]);
                if (diff != 0) return diff;
            }
            return aPre.Length.CompareTo(bPre.Length);
        }

        private static int CompareIdentifier(string a, string b)
        {
            if (a == b) return 0;
            var aNum = IsAllDigits(a);
            var bNum = IsAllDigits(b);
            if (aNum && bNum)
            {
                if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
                return string.CompareOrdinal(a, b);
            }
            // 数字标识符优先级低于字母标识符
            if (aNum != bNum) return aNum ? -1 : 1;
            return string.CompareOrdinal(a, b);
        }

        private static int LegacyCompare(string a, string b)
        {
            if (System.Version.TryParse(Normalize(a), out var va) && System.Version.TryParse(Normalize(b), out var vb))
            {
                return va.CompareTo(vb);
            }
            return string.CompareOrdinal(a, b);
        }

        private static bool TryParse(string? raw, out SemanticVersion version)
        {
            version = default;
            var normalized = Normalize(raw);
            if (normalized.Length == 0) return false;

            // 去掉构建元数据 +xxx
            var plus = normalized.IndexOf('+');
            var core = plus >= 0 ? normalized[..plus] : normalized;

            string prereleasePart = string.Empty;
            var dash = core.IndexOf('-');
            if (dash >= 0)
            {
                prereleasePart = core[(dash + 1)..];
                core = core[..dash];
            }

            var parts = core.Split('.');
            if (parts.Length != 3) return false;

            var components = new int[3];
            for (int i = 0; i < 3; i++)
            {
                var p = parts[i];
                if (p.Length == 0 || !IsAllDigits(p)) return false;
                // SemVer 不允许数字段带前导零
                if (p.Length > 1 && p[0] == '0') return false;
                if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out components[i])) return false;
            }

            string[] prerelease = Array.Empty<string>();
            if (prereleasePart.Length > 0)
            {
                var ids = prereleasePart.Split('.');
                if (ids.Length == 0 || ids.Any(id => id.Length == 0)) return false;
                prerelease = ids;
            }

            version = new SemanticVersion(components, prerelease);
            return true;
        }

        private static bool IsAllDigits(string value)
        {
            if (value.Length == 0) return false;
            foreach (var c in value)
            {
                if (c < '0' || c > '9') return false;
            }
            return true;
        }
    }
}

#endregion
