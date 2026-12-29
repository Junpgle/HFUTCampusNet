using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HFUTCampusNet;

public sealed class EmptyClassroomService
{
    public static EmptyClassroomService Shared { get; } = new();

    private const string UniAppBaseUrl = "https://jwglapp.hfut.edu.cn";
    private const string RsaPublicKeyBase64 = "MIGfMA0GCSqGSIb3DQEBAQUAA4GNADCBiQKBgQCFY5N+9UX+0BF+xz1svFguI4CIDvmQTfINkOZ1HOO3ltBNHGQTUirUPQTyEph/+q/l8b16YYw3I2fyTH6y15s3tHf5jMei+R/20jFRGo5udwVJUwq/RozKQIRzCtPYkXG4YWBnHKhXalZ5K2fhd5i/QtB016nVugH/7eiBDWbKVwIDAQAB";

    private readonly string _cacheFile;
    private readonly HttpClient _client;
    private Timer? _timer;
    private readonly object _cacheLock = new();
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private int _authGeneration;
    private readonly ConcurrentDictionary<string, bool> _campusSnapshotCompleteness = new();
    private List<CampusBuildingOption> _buildingCatalog = new();

    public List<ClassroomOccupationItem> CachedRooms { get; private set; } = new();
    public bool IsSyncing { get; private set; }

    /// <summary>账号切换时调用：使在途的认证/课表/密码推导请求失效，并清空教室课表缓存。</summary>
    public void CancelPendingRequests()
    {
        Interlocked.Increment(ref _authGeneration);
        _roomScheduleCache.Clear();
    }

    private int CurrentAuthGeneration() => Volatile.Read(ref _authGeneration);
    private bool IsCurrentAuthGeneration(int gen) => gen == Volatile.Read(ref _authGeneration);

    private static string? ReadJsonString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static int ReadJsonInt(JsonElement obj, string prop, int fallback = 0) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v) ? v : fallback;

    private static int? ReadJsonNullableInt(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v) ? v : null;

    /// <summary>最近一次同步的鉴权失败原因（教务移动端 JWT 取不到时填写），供 UI 直白提示。</summary>
    public string? LastAuthError { get; private set; }
    public DateTime? LastSyncTime { get; private set; }
    public string FormattedLastSync()
    {
        if (!LastSyncTime.HasValue) return "上次刷新：暂未同步";
        var diff = CourseCalendarHelper.BeijingNow - LastSyncTime.Value;
        if (diff.TotalMinutes < 1) return $"上次刷新 {LastSyncTime.Value:HH:mm} (刚刚)";
        if (diff.TotalHours < 1) return $"上次刷新 {LastSyncTime.Value:HH:mm} ({(int)diff.TotalMinutes}分钟前)";
        return $"上次刷新 {LastSyncTime.Value:HH:mm}";
    }

    public string FormattedShortLastSync(StudyCampus campus)
    {
        _ = campus;
        if (!LastSyncTime.HasValue) return "未同步";
        var diff = CourseCalendarHelper.BeijingNow - LastSyncTime.Value;
        if (diff.TotalMinutes < 1) return $"上次刷新 {LastSyncTime.Value:HH:mm} (刚刚)";
        if (diff.TotalHours < 1) return $"上次刷新 {LastSyncTime.Value:HH:mm} ({(int)diff.TotalMinutes}分钟前)";
        return $"上次刷新 {LastSyncTime.Value:HH:mm}";
    }

    public bool IsCampusSnapshotComplete(int campusId, string dateString) =>
        _campusSnapshotCompleteness.TryGetValue($"{campusId}|{dateString}", out var isComplete) && isComplete;

    public static List<CampusBuildingOption> AllBuildings =>
        Shared._buildingCatalog.Count > 0 ? Shared._buildingCatalog : DefaultBuildings;

    public static readonly List<int> AvailableSemesters = new() { 354, 334, 314 };
    public static string SemesterTitle(int code) => CourseCalendarHelper.FormatSemesterName(code);

    // 默认校区与教学楼预设
    public static readonly List<CampusBuildingOption> DefaultBuildings = new()
    {
        // 宣城校区
        new() { CampusId = 6, BuildingId = 601, BuildingName = "新安学堂", Code = "601" },
        new() { CampusId = 6, BuildingId = 602, BuildingName = "敬亭学堂", Code = "602" },
        // 翡翠湖校区
        new() { CampusId = 3, BuildingId = 301, BuildingName = "翠一教", Code = "301" },
        new() { CampusId = 3, BuildingId = 302, BuildingName = "翠二教", Code = "302" },
        new() { CampusId = 3, BuildingId = 303, BuildingName = "翠三教", Code = "303" },
        new() { CampusId = 3, BuildingId = 304, BuildingName = "翠四教", Code = "304" },
        new() { CampusId = 3, BuildingId = 305, BuildingName = "翠五教", Code = "305" },
        new() { CampusId = 3, BuildingId = 306, BuildingName = "翠六教", Code = "306" },
        new() { CampusId = 3, BuildingId = 307, BuildingName = "翠七教", Code = "307" },
        new() { CampusId = 3, BuildingId = 308, BuildingName = "翠八教", Code = "308" },
        new() { CampusId = 3, BuildingId = 309, BuildingName = "翠九教", Code = "309" },
        new() { CampusId = 3, BuildingId = 310, BuildingName = "翠十教", Code = "310" },
        new() { CampusId = 3, BuildingId = 311, BuildingName = "翠十一教", Code = "311" },
        new() { CampusId = 3, BuildingId = 312, BuildingName = "翠十二教", Code = "312" },
        new() { CampusId = 3, BuildingId = 313, BuildingName = "翡翠科教楼", Code = "313" },
        // 屯溪路校区
        new() { CampusId = 2, BuildingId = 201, BuildingName = "主楼", Code = "201" },
        new() { CampusId = 2, BuildingId = 202, BuildingName = "东楼", Code = "202" },
        new() { CampusId = 2, BuildingId = 203, BuildingName = "西楼", Code = "203" },
        new() { CampusId = 2, BuildingId = 204, BuildingName = "西二楼", Code = "204" },
        new() { CampusId = 2, BuildingId = 205, BuildingName = "逸夫楼", Code = "205" }
    };

    private EmptyClassroomService()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _cacheFile = Path.Combine(appData, "empty_classrooms_cache.json");

        var handler = new HttpClientHandler
        {
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        _client = new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(35) };

        LoadCache();
    }

    private bool _powerEventsHooked;

    public void StartMonitoring()
    {
        if (!_powerEventsHooked)
        {
            _powerEventsHooked = true;
            AppEvents.PowerModeConfigChanged += RescheduleMonitoringTimer;
            AppEvents.PowerSourceChanged += RescheduleMonitoringTimer;
        }
        SyncTodayAndTomorrowStudyRooms(forceRefresh: false, _ => { });
        RescheduleMonitoringTimer();
    }

    private void RescheduleMonitoringTimer()
    {
        _timer?.Dispose();
        var intervalMs = (int)Math.Round(Math.Max(60.0, PowerSaver.StudyRoomInterval(SettingsManager.IsOnBatteryPower())) * 1000.0);
        _timer = new Timer(_ => SyncTodayAndTomorrowStudyRooms(forceRefresh: false, _ => { }), null, intervalMs, intervalMs);
    }

    public void StopMonitoring()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public static string TodayDateString() => CourseCalendarHelper.DateString(CourseCalendarHelper.BeijingNow);
    public static string TomorrowDateString() => CourseCalendarHelper.DateString(CourseCalendarHelper.BeijingNow.AddDays(1));

    public static int CurrentMinutesOfDay(DateTime? dt = null)
    {
        var now = CourseCalendarHelper.ToBeijingTime(dt ?? CourseCalendarHelper.BeijingNow);
        return now.Hour * 60 + now.Minute;
    }

    public StudyRoomSelectionRecord? CurrentStudyRoomItem() => SettingsManager.Shared.CurrentStudyRoom;

    public void SetCurrentStudyRoom(ClassroomOccupationItem room, StudyCampus? campus = null, string? buildingCode = null, string? buildingName = null)
    {
        SettingsManager.Shared.CurrentStudyRoom = new StudyRoomSelectionRecord
        {
            RoomId = room.RoomId,
            RoomName = room.RoomName,
            CampusId = (int)(campus ?? (StudyCampus)room.CampusId),
            BuildingName = buildingName ?? room.BuildingName,
            BuildingCode = buildingCode ?? room.BuildingCode,
            DateString = room.DateString
        };
        SettingsManager.Shared.Save();
        AppEvents.RaiseEmptyClassroomUpdated();
    }

    public void ClearCurrentStudyRoom()
    {
        SettingsManager.Shared.CurrentStudyRoom = null;
        SettingsManager.Shared.Save();
        AppEvents.RaiseEmptyClassroomUpdated();
    }

    public void SetNextDayStudyRoom(ClassroomOccupationItem room)
    {
        SetNextDayStudyRoom(room, (StudyCampus?)null);
    }

    public void SetNextDayStudyRoom(ClassroomOccupationItem room, StudyCampus? campus = null, string? buildingCode = null, string? buildingName = null, string? dateString = null)
    {
        SettingsManager.Shared.NextDayStudyRoom = new StudyRoomSelectionRecord
        {
            RoomId = room.RoomId,
            RoomName = room.RoomName,
            CampusId = (int)(campus ?? (StudyCampus)room.CampusId),
            BuildingName = string.IsNullOrWhiteSpace(buildingName) ? room.BuildingName : buildingName,
            BuildingCode = string.IsNullOrWhiteSpace(buildingCode) ? room.BuildingCode : buildingCode,
            DateString = string.IsNullOrWhiteSpace(dateString) ? room.DateString : dateString
        };
        SettingsManager.Shared.Save();
        AppEvents.RaiseEmptyClassroomUpdated();
    }

    public void ClearNextDayStudyRoom()
    {
        SettingsManager.Shared.NextDayStudyRoom = null;
        SettingsManager.Shared.Save();
        AppEvents.RaiseEmptyClassroomUpdated();
    }

    public List<ClassroomOccupationItem> RecommendedTodayAllDayFreeRooms(int limit = 6)
    {
        var today = TodayDateString();
        return CachedRooms
            .Where(r => r.DateString == today && r.IsAllDayFree)
            .Take(limit)
            .ToList();
    }

    public List<ClassroomOccupationItem> RecommendedTodayAllDayFreeRooms(StudyCampus campus, int limit = 6)
    {
        var today = TodayDateString();
        var preferred = campus.PreferredStudyBuildingNames();
        return CachedRooms
            .Where(r => r.DateString == today && r.CampusId == (int)campus && r.IsAllDayFree)
            .Where(r => preferred.Length == 0 || preferred.Any(k => r.CleanBuildingName.Contains(k, StringComparison.Ordinal) || r.RoomName.Contains(k, StringComparison.Ordinal)))
            .OrderBy(r => campus.BuildingSortRank(r.CleanBuildingName))
            .ThenBy(r => r.InferredFloor)
            .ThenBy(r => r.RoomName, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
    }

    public (RoomOccupationSlot? Conflict, bool IsOngoing, int? MinsUntil, List<ClassroomNearbyRecommendation> Recs) NearbySwitchRecommendations(
        ClassroomOccupationItem room, StudyCampus campus, int limit = 3)
    {
        var nowMin = CurrentMinutesOfDay();
        var today = TodayDateString();
        var curMeta = ClassroomOccupationItem.ExtractMetadata(room.RoomName, room.RoomId, room.Floor > 0 ? room.Floor : null);
        var preferred = campus.PreferredStudyBuildingNames();

        var recs = CachedRooms
            .Where(r => r.CampusId == (int)campus
                && r.DateString == today
                && r.RoomId != room.RoomId
                && (r.IsAllDayFree || r.IsFree(nowMin, 22 * 60)))
            .Select(r =>
            {
                var meta = ClassroomOccupationItem.ExtractMetadata(r.RoomName, r.RoomId, r.Floor > 0 ? r.Floor : null);
                bool sameBuilding = string.Equals(r.CleanBuildingName, room.CleanBuildingName, StringComparison.Ordinal);
                int floorDiff = Math.Abs(meta.Floor - curMeta.Floor);
                int numDiff = Math.Abs(meta.RoomNum - curMeta.RoomNum);
                bool isPreferred = preferred.Any(k => r.CleanBuildingName.Contains(k, StringComparison.Ordinal));
                int tier = sameBuilding ? (floorDiff == 0 ? 0 : 1) : (isPreferred ? 2 : 3);
                string badge = sameBuilding
                    ? (floorDiff == 0
                        ? (numDiff <= 2 ? "同楼层 · 隔壁" : "同楼层")
                        : $"{meta.Floor}F")
                    : r.CleanBuildingName;
                return (Room: r, Tier: tier, FloorDiff: floorDiff, NumDiff: numDiff, Badge: badge);
            })
            .OrderBy(x => x.Tier)
            .ThenBy(x => x.FloorDiff)
            .ThenBy(x => x.NumDiff)
            .ThenBy(x => x.Room.RoomName, StringComparer.Ordinal)
            .Take(limit)
            .Select(x => new ClassroomNearbyRecommendation
            {
                Room = x.Room,
                Proximity = new ClassroomProximity { BadgeText = x.Badge }
            })
            .ToList();

        var occ = room.CurrentOccupation(nowMin);
        if (occ != null)
        {
            return (occ, true, null, recs);
        }
        var next = room.NextOccupation(nowMin);
        if (next != null)
        {
            var diff = room.MinutesUntilNextOccupation(nowMin);
            return (next, false, diff, recs);
        }
        return (null, false, null, recs);
    }

    public (RoomOccupationSlot? Conflict, bool IsOngoing, int? MinsUntil, List<ClassroomNearbyRecommendation> Recs) NearbySwitchRecommendations(
        StudyRoomSelectionRecord studyRoom, int limit = 2)
    {
        var nowMin = CurrentMinutesOfDay();
        var today = TodayDateString();
        var room = CachedRooms.FirstOrDefault(r => r.RoomId == studyRoom.RoomId && r.DateString == today);
        if (room == null)
        {
            return (null, false, null, new());
        }
        return NearbySwitchRecommendations(room, limit);
    }

    public (RoomOccupationSlot? Conflict, bool IsOngoing, int? MinsUntil, List<ClassroomNearbyRecommendation> Recs) NearbySwitchRecommendations(
        ClassroomOccupationItem room, int limit = 2)
    {
        var nowMin = CurrentMinutesOfDay();
        var today = TodayDateString();
        var recs = CachedRooms
            .Where(r => r.BuildingName == room.BuildingName && r.RoomId != room.RoomId && r.DateString == today && r.IsAllDayFree)
            .Take(limit)
            .Select(r => new ClassroomNearbyRecommendation { Room = r, Proximity = new ClassroomProximity { BadgeText = r.Floor == room.Floor ? "同楼层" : $"{r.Floor}楼" } })
            .ToList();

        var occ = room.CurrentOccupation(nowMin);
        if (occ != null)
        {
            return (occ, true, null, recs);
        }
        var next = room.NextOccupation(nowMin);
        if (next != null)
        {
            var diff = room.MinutesUntilNextOccupation(nowMin);
            if (diff.HasValue && diff.Value <= 40)
            {
                return (next, false, diff.Value, recs);
            }
        }
        return (null, false, null, recs);
    }

    public List<ClassroomOccupationItem> NearbySwitchRecommendations(
        ClassroomOccupationItem room, int startUnit, int nowMin, int limit = 4)
    {
        var today = TodayDateString();
        return CachedRooms
            .Where(r => r.BuildingName == room.BuildingName && r.RoomId != room.RoomId && r.DateString == today && !r.IsOccupiedAtPeriod(startUnit))
            .Take(limit)
            .ToList();
    }

    public List<ClassroomOccupationItem> NearbySwitchRecommendations(
        StudyRoomSelectionRecord studyRoom, int startUnit, int nowMin, int limit = 4)
    {
        var today = TodayDateString();
        var room = CachedRooms.FirstOrDefault(r => r.RoomId == studyRoom.RoomId && r.DateString == today);
        if (room == null) return new();
        return NearbySwitchRecommendations(room, startUnit, nowMin, limit);
    }

    public StudyCampus CurrentPreferredCampus
    {
        get
        {
            var campus = SettingsManager.Shared.DormCampus ?? string.Empty;
            if (campus.Contains("屯溪路", StringComparison.Ordinal)) return StudyCampus.Tunxilu;
            if (campus.Contains("翡翠湖", StringComparison.Ordinal) || campus.Contains("合肥", StringComparison.Ordinal)) return StudyCampus.Feicuihu;
            return StudyCampus.Xuancheng;
        }
    }

    public List<ClassroomOccupationItem> CachedStudyRooms(StudyCampus campus) =>
        CachedStudyRooms(campus, TodayDateString());

    public List<ClassroomOccupationItem> CachedStudyRooms(StudyCampus campus, string dateString)
    {
        return CachedRooms.Where(r => r.DateString == dateString && r.CampusId == (int)campus).ToList();
    }

    public List<ClassroomOccupationItem> CachedBuildingRooms(string buildingCode, string dateString)
    {
        return CachedRooms
            .Where(r => r.DateString == dateString && r.BuildingCode == buildingCode)
            .ToList();
    }

    public List<ClassroomOccupationItem> CachedBuildingRooms(CampusBuildingOption building, string dateString)
    {
        var buildingCode = !string.IsNullOrWhiteSpace(building.Code)
            ? building.Code
            : building.BuildingId.ToString(CultureInfo.InvariantCulture);

        return CachedRooms
            .Where(r => r.DateString == dateString
                && r.CampusId == building.CampusId
                && (r.BuildingCode == buildingCode || r.BuildingName == building.BuildingName))
            .ToList();
    }

    public List<ClassroomOccupationItem> CachedBuildingRooms(StudyCampus campus, string buildingName, string dateString)
    {
        return CachedRooms.Where(r => r.DateString == dateString && r.CampusId == (int)campus && (string.IsNullOrEmpty(buildingName) || r.BuildingName == buildingName)).ToList();
    }

    public void FetchBuildings(Action<List<CampusBuildingOption>?, string?> callback, bool forceRefresh = false)
    {
        if (!forceRefresh && _buildingCatalog.Count > 0)
        {
            callback(_buildingCatalog, null);
            return;
        }

        Task.Run(async () =>
        {
            var token = await EnsureValidTokenAsync(forceRelogin: false);
            if (string.IsNullOrWhiteSpace(token))
            {
                callback(null, "无法获取教务系统登录凭据");
                return;
            }

            var buildings = await RequestBuildingsWithTokenAsync(token);
            if (buildings == null)
            {
                var refreshedToken = await EnsureValidTokenAsync(forceRelogin: true, failedToken: token);
                if (!string.IsNullOrWhiteSpace(refreshedToken))
                {
                    buildings = await RequestBuildingsWithTokenAsync(refreshedToken);
                }
            }

            if (buildings == null || buildings.Count == 0)
            {
                callback(null, "拉取教学楼列表失败");
                return;
            }

            _buildingCatalog = buildings;
            callback(_buildingCatalog, null);
        });
    }

    private async Task<List<CampusBuildingOption>?> RequestBuildingsWithTokenAsync(string token)
    {
        try
        {
            var url = $"{UniAppBaseUrl}/eams-micro-server/api/v1/room/place/building?campusAssoc=";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Authorization", token);

            using var res = await _client.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                return null;
            }

            var respJson = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(respJson);
            if (!doc.RootElement.TryGetProperty("data", out var buildingList) || buildingList.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var validCampuses = StudyCampusExtensions.AllCases.Select(c => (int)c).ToHashSet();
            return buildingList.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object)
                .Select(item =>
                {
                    var id = ReadJsonInt(item, "id");
                    var name = ReadJsonString(item, "nameZh") ?? string.Empty;
                    var campusId = ReadJsonInt(item, "campusAssoc");
                    name = name.Replace("（宣城）", string.Empty).Replace("(宣)", string.Empty).Trim();

                    return new CampusBuildingOption
                    {
                        CampusId = campusId,
                        BuildingId = id,
                        BuildingName = name,
                        Code = id.ToString(CultureInfo.InvariantCulture)
                    };
                })
                .Where(b => b.BuildingId > 0 && !string.IsNullOrWhiteSpace(b.BuildingName) && validCampuses.Contains(b.CampusId))
                .GroupBy(b => b.BuildingId)
                .Select(g => g.First())
                .OrderBy(b => b.CampusId)
                .ThenBy(b => b.BuildingName, StringComparer.Ordinal)
                .ToList();
        }
        catch
        {
            return null;
        }
    }

    public void FetchRooms(CampusBuildingOption building, string dateString, bool forceRefresh, Action<List<ClassroomOccupationItem>?, string?> callback)
    {
        SyncTodayAndTomorrowStudyRooms(building.CampusId, forceRefresh, (_, _) =>
        {
            var rooms = CachedBuildingRooms(building, dateString);
            callback(rooms, null);
        });
    }

    private readonly ConcurrentDictionary<string, CourseScheduleData> _roomScheduleCache = new();

    public void FetchClassroomSemesterSchedule(int roomId, Action<CourseScheduleData?> callback)
    {
        Task.Run(async () =>
        {
            var sched = await FetchClassroomSemesterScheduleAsync(roomId, CourseCalendarHelper.InferSemesterId());
            callback(sched);
        });
    }

    public void FetchClassroomSemesterSchedule(ClassroomOccupationItem room, int semesterCode, bool forceRefresh, Action<CourseScheduleData?, string?> callback)
    {
        Task.Run(async () =>
        {
            var sched = await FetchClassroomSemesterScheduleAsync(room.RoomId, semesterCode, forceRefresh, room.RoomName);
            callback(sched, sched == null ? "获取教室排课失败" : null);
        });
    }

    public StudyCampus InferCampus(ClassroomOccupationItem room) => (StudyCampus)room.CampusId;

    public List<ClassroomOccupationItem> BuildTomorrowRecommendation(StudyCampus campus)
    {
        var tomorrow = TomorrowDateString();
        return CachedRooms.Where(r => r.CampusId == (int)campus && r.DateString == tomorrow && r.IsAllDayFree).Take(5).ToList();
    }

    public TomorrowStudyRecommendation? BuildTomorrowRecommendation(int limit = 3)
    {
        var tomorrow = TomorrowDateString();
        var rooms = CachedRooms.Where(r => r.DateString == tomorrow && r.IsAllDayFree).Take(limit).ToList();
        if (rooms.Count == 0) return null;
        return new TomorrowStudyRecommendation
        {
            Reason = "精选明日全天空闲自习室",
            RecommendedRooms = rooms,
            TargetBuildingCode = rooms.FirstOrDefault()?.BuildingCode ?? string.Empty,
            TargetBuildingName = rooms.FirstOrDefault()?.BuildingName ?? string.Empty,
            DateString = tomorrow,
            Candidates = rooms.Select(r => new TomorrowStudyCandidate { Room = r, BadgeText = "明日全天无课" }).ToList()
        };
    }

    public TomorrowStudyRecommendation? BuildTomorrowRecommendation(StudyCampus campus, int limit = 5)
    {
        var today = TodayDateString();
        var tomorrow = TomorrowDateString();
        var tomorrowRooms = CachedRooms.Where(r => r.CampusId == (int)campus && r.DateString == tomorrow).ToList();
        if (tomorrowRooms.Count == 0) return null;

        var todayById = CachedRooms
            .Where(r => r.CampusId == (int)campus && r.DateString == today)
            .GroupBy(r => r.RoomId)
            .ToDictionary(g => g.Key, g => g.First());

        var curRecord = SettingsManager.Shared.CurrentStudyRoom;
        string? curName = null;
        bool curFreeTomorrow = false;
        RoomOccupationSlot? curFirstOcc = null;
        int? curRoomId = null;

        if (curRecord != null && curRecord.CampusId == (int)campus)
        {
            curName = curRecord.RoomName;
            curRoomId = curRecord.RoomId;
            var curTomorrow = tomorrowRooms.FirstOrDefault(r => r.RoomId == curRecord.RoomId);
            if (curTomorrow != null)
            {
                curFreeTomorrow = curTomorrow.IsAllDayFree;
                curFirstOcc = curTomorrow.Occupations
                    .OrderBy(o => CurrentLessonMetrics.Minute(o.StartTimeString, 8 * 60))
                    .FirstOrDefault();
            }
        }

        var preferred = campus.PreferredStudyBuildingNames();
        var ranked = tomorrowRooms
            .Where(r => r.IsAllDayFree && r.RoomId != curRoomId)
            .Where(r => preferred.Length == 0 || preferred.Any(k => r.CleanBuildingName.Contains(k, StringComparison.Ordinal) || r.RoomName.Contains(k, StringComparison.Ordinal)))
            .Select(r =>
            {
                bool freeTonight = todayById.TryGetValue(r.RoomId, out var todayItem) && todayItem.IsFree(18 * 60, 22 * 60);
                int buildingRank = campus.BuildingSortRank(r.CleanBuildingName);
                return (Room: r, FreeTonight: freeTonight, Rank: buildingRank);
            })
            .OrderByDescending(x => x.FreeTonight)
            .ThenBy(x => x.Rank)
            .ThenBy(x => x.Room.InferredFloor)
            .ThenBy(x => x.Room.RoomName, StringComparer.Ordinal)
            .Take(limit)
            .ToList();

        var candidates = ranked.Select(x => new TomorrowStudyCandidate
        {
            Room = x.Room,
            BadgeText = x.FreeTonight ? "今晚空闲 · 明日全天无课" : "明日全天无课"
        }).ToList();

        return new TomorrowStudyRecommendation
        {
            Reason = curFreeTomorrow ? "当前自习室明日继续全天无课" : "精选明日全天空闲自习室",
            RecommendedRooms = candidates.Select(c => c.Room).ToList(),
            TargetBuildingCode = candidates.FirstOrDefault()?.Room.BuildingCode ?? string.Empty,
            TargetBuildingName = candidates.FirstOrDefault()?.Room.BuildingName ?? string.Empty,
            DateString = tomorrow,
            CurrentStudyRoomName = curName,
            IsCurrentRoomAllDayFreeTomorrow = curFreeTomorrow,
            CurrentRoomTomorrowFirstOccupation = curFirstOcc,
            Candidates = candidates
        };
    }

    public async Task<List<ClassroomOccupationItem>> FetchRoomsForDateAsync(StudyCampus campus, string dateStr, bool forceRefresh = false)
    {
        if (!forceRefresh)
        {
            var cached = CachedStudyRooms(campus, dateStr);
            if (cached.Count > 0) return cached;
        }

        var fetched = await FetchCampusRoomsAsync((int)campus, dateStr, forceRefresh).ConfigureAwait(false);
        if (fetched.Count > 0)
        {
            lock (_cacheLock)
            {
                var others = CachedRooms
                    .Where(r => !(r.CampusId == (int)campus && r.DateString == dateStr))
                    .ToList();
                others.AddRange(fetched);
                CachedRooms = DedupeRooms(others);
                LastSyncTime = CourseCalendarHelper.BeijingNow;
                SaveCache();
            }
            AppEvents.RaiseEmptyClassroomUpdated();
            return fetched;
        }
        return CachedStudyRooms(campus, dateStr);
    }

    // MARK: - RSA 加密与 UniApp 身份认证

    public static string? RsaEncrypt(string plainText, string publicKeyBase64)
    {
        try
        {
            var keyBytes = Convert.FromBase64String(publicKeyBase64);
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(keyBytes, out _);
            var plainBytes = Encoding.UTF8.GetBytes(plainText);
            var cipherBytes = rsa.Encrypt(plainBytes, RSAEncryptionPadding.Pkcs1);
            return Convert.ToBase64String(cipherBytes);
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> EnsureValidTokenAsync(bool forceRelogin = false, string? failedToken = null)
    {
        int gen = CurrentAuthGeneration();
        await _tokenLock.WaitAsync();
        try
        {
            if (!IsCurrentAuthGeneration(gen))
            {
                return null;
            }

            var savedJwt = SettingsManager.Shared.UniAppJwt?.Trim();
            if (!forceRelogin)
            {
                if (!string.IsNullOrEmpty(savedJwt))
                {
                    return savedJwt;
                }
            }
            else if (!string.IsNullOrEmpty(savedJwt) &&
                     !string.IsNullOrEmpty(failedToken) &&
                     !string.Equals(savedJwt, failedToken.Trim(), StringComparison.Ordinal))
            {
                // 另一并发请求已经刷新了新的 Token，直接复用，避免重复登录
                return savedJwt;
            }

            var username = SettingsManager.Shared.PortalUsername?.Trim();
            if (string.IsNullOrEmpty(username)) username = SettingsManager.Shared.CasUsername?.Trim();
            if (string.IsNullOrEmpty(username)) username = SettingsManager.Shared.CourseStudentId?.Trim();

            if (string.IsNullOrEmpty(username))
            {
                return null;
            }

            var candidatePasswords = await ResolveCandidatePasswordsAsync(gen);
            if (!IsCurrentAuthGeneration(gen) || candidatePasswords.Count == 0)
            {
                return null;
            }

            foreach (var rawPwd in candidatePasswords)
            {
                var encryptedPwd = RsaEncrypt(rawPwd, RsaPublicKeyBase64);
                if (string.IsNullOrEmpty(encryptedPwd)) continue;

                var loginUrl = $"{UniAppBaseUrl}/token/password/passwordLogin?username={Uri.EscapeDataString(username)}&password={Uri.EscapeDataString(encryptedPwd)}&appId=APP_ID&deviceId=DEVICE_ID";
                using var req = new HttpRequestMessage(HttpMethod.Post, loginUrl);
                req.Content = new ByteArrayContent(Array.Empty<byte>()); // 必须空 Body

                try
                {
                    using var res = await _client.SendAsync(req);
                    if (res.IsSuccessStatusCode)
                    {
                        var json = await res.Content.ReadAsStringAsync();
                        using var doc = JsonDocument.Parse(json);
                        if (doc.RootElement.TryGetProperty("data", out var dataObj) &&
                            dataObj.TryGetProperty("idToken", out var idTokenProp))
                        {
                            var token = idTokenProp.ValueKind == JsonValueKind.String ? idTokenProp.GetString() : null;
                            if (!string.IsNullOrEmpty(token))
                            {
                                if (!IsCurrentAuthGeneration(gen))
                                {
                                    return null;
                                }
                                SettingsManager.Shared.UniAppJwt = token;
                                // 校正默认密码缓存：成功后统一存成带前缀的完整形式
                                if (rawPwd.StartsWith("Hfut@#$%", StringComparison.Ordinal) &&
                                    !string.Equals(SettingsManager.Shared.JxglstuDefaultPasswordCache, rawPwd, StringComparison.Ordinal))
                                {
                                    SettingsManager.Shared.JxglstuDefaultPasswordCache = rawPwd;
                                }
                                SettingsManager.Shared.Save();
                                return token;
                            }
                        }
                    }
                }
                catch { }
            }

            return null;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private async Task<List<string>> ResolveCandidatePasswordsAsync(int expectedAuthGen)
    {
        var list = new List<string>();

        // 1. 教务 UniApp 密码主源为统一身份认证 CAS 密码
        var casPwd = SettingsManager.Shared.CasPassword?.Trim();
        if (!string.IsNullOrEmpty(casPwd) && !list.Contains(casPwd))
        {
            list.Add(casPwd);
        }

        // 2. 辅源：门户/校园网密码
        var portalPwd = SettingsManager.Shared.PortalPassword?.Trim();
        if (!string.IsNullOrEmpty(portalPwd) && !list.Contains(portalPwd))
        {
            list.Add(portalPwd);
        }

        // 3. 兜底备选：若之前缓存过教务默认密码
        if (!string.IsNullOrEmpty(SettingsManager.Shared.JxglstuDefaultPasswordCache))
        {
            var cached = SettingsManager.Shared.JxglstuDefaultPasswordCache.Trim();

            // 兼容历史版本只缓存了身份证后 6 位、缺少「Hfut@#$%」前缀的情况。
            // 教务移动端真实默认密码是 Hfut@#$% + 后 6 位，裸 6 位会一直 401 Bad credentials。
            if (cached.Length == 6 && cached.All(char.IsDigit))
            {
                var prefixed = "Hfut@#$%" + cached;
                if (!list.Contains(prefixed))
                {
                    // 优先尝试带前缀的正确形式
                    list.Insert(0, prefixed);
                }
            }
            else if (cached.StartsWith("Hfut@#$%", StringComparison.Ordinal))
            {
                if (!list.Contains(cached))
                {
                    list.Add(cached);
                }
            }

            if (!list.Contains(cached))
            {
                list.Add(cached);
            }
        }
        else
        {
            // 若尚未推导过且前序密码可能未设置，尝试从教务网页端推导默认密码兜底
            var derived = await FetchJxglstuDefaultPasswordAsync(expectedAuthGen);
            if (!string.IsNullOrEmpty(derived) && IsCurrentAuthGeneration(expectedAuthGen))
            {
                SettingsManager.Shared.JxglstuDefaultPasswordCache = derived;
                SettingsManager.Shared.Save();
                if (!list.Contains(derived))
                {
                    list.Add(derived);
                }
            }
        }

        return list;
    }

    private async Task<string?> FetchJxglstuDefaultPasswordAsync(int expectedAuthGen)
    {
        try
        {
            if (!IsCurrentAuthGeneration(expectedAuthGen)) return null;
            var stdId = SettingsManager.Shared.CourseStudentId?.Trim();
            var cookie = await CourseScheduleService.Shared.EnsureSessionAsync();
            if (string.IsNullOrEmpty(cookie) || !IsCurrentAuthGeneration(expectedAuthGen))
            {
                return null;
            }

            var cleanCookie = cookie.Contains("SESSION=") ? cookie : $"SESSION={cookie}";

            // 1. 若当前 stdId 为空或为默认值，先从 /for-std/course-table 自动发现真实 stdId
            if (string.IsNullOrEmpty(stdId) || stdId == "178506")
            {
                try
                {
                    using var tableReq = new HttpRequestMessage(HttpMethod.Get, "http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table");
                    tableReq.Headers.TryAddWithoutValidation("Cookie", cleanCookie);
                    tableReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                    using var tableRes = await _client.SendAsync(tableReq);
                    if (tableRes.IsSuccessStatusCode && IsCurrentAuthGeneration(expectedAuthGen))
                    {
                        var tHtml = await tableRes.Content.ReadAsStringAsync();
                        var m = Regex.Match(tHtml, @"/for-std/course-table/info/(\d+)");
                        if (m.Success && IsCurrentAuthGeneration(expectedAuthGen))
                        {
                            stdId = m.Groups[1].Value;
                            SettingsManager.Shared.CourseStudentId = stdId;
                            SettingsManager.Shared.Save();
                        }
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(stdId) || !IsCurrentAuthGeneration(expectedAuthGen)) return null;

            var derived = await RequestDefaultPasswordFromInfoAsync(stdId, cleanCookie);
            if (!string.IsNullOrEmpty(derived))
            {
                return derived;
            }

            // 若第一次解析失败可能是 session 过期，强制刷新 session 重试一次
            var refreshedCookie = await CourseScheduleService.Shared.EnsureSessionAsync(forceRefresh: true);
            if (!string.IsNullOrEmpty(refreshedCookie) && refreshedCookie != cookie)
            {
                var cleanRefreshed = refreshedCookie.Contains("SESSION=") ? refreshedCookie : $"SESSION={refreshedCookie}";
                return await RequestDefaultPasswordFromInfoAsync(stdId, cleanRefreshed);
            }
        }
        catch { }

        return null;
    }

    private async Task<string?> RequestDefaultPasswordFromInfoAsync(string stdId, string cookie)
    {
        try
        {
            var url = $"http://jxglstu.hfut.edu.cn/eams5-student/for-std/student-info/info/{stdId}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Cookie", cookie);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

            using var res = await _client.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;

            var html = await res.Content.ReadAsStringAsync();
            var match = Regex.Match(html, @"证件[号|码][\s\S]{0,200}?<span[^>]*>\s*([0-9Xx]{15,18})\s*</span>");
            if (!match.Success)
            {
                match = Regex.Match(html, @"[1-9]\d{5}(?:19|20)\d{2}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])\d{3}[\dXx]");
            }
            if (match.Success)
            {
                var idCard = (match.Groups.Count > 1 && match.Groups[1].Success ? match.Groups[1].Value : match.Value).Trim();
                if (idCard.Length >= 6)
                {
                    var last6 = idCard[^6..];
                    return "Hfut@#$%" + last6;
                }
            }
        }
        catch { }
        return null;
    }

    // MARK: - 空教室查询核心方法

    public void SyncTodayAndTomorrowStudyRooms(bool forceRefresh = false, Action<bool>? callback = null)
    {
        SyncTodayAndTomorrowStudyRooms(null, forceRefresh, (ok, _) => callback?.Invoke(ok));
    }

    public void SyncTodayAndTomorrowStudyRooms(int? targetCampusId, bool forceRefresh, Action<bool, string?>? callback = null)
    {
        Task.Run(async () =>
        {
            if (!await _syncLock.WaitAsync(0))
            {
                callback?.Invoke(false, "正在同步中，请稍候...");
                return;
            }

            IsSyncing = true;
            AppEvents.RaiseEmptyClassroomUpdated();

            try
            {
                var today = TodayDateString();
                var tomorrow = TomorrowDateString();

                // 若未指定校区，优先同步当前自习室所在校区（宣城 6 / 翡翠湖 3 / 屯溪路 2）
                var activeCampusId = targetCampusId ?? (int)CurrentPreferredCampus;
                var campusesToSync = targetCampusId.HasValue ? new[] { targetCampusId.Value } : new[] { activeCampusId };

                var allResults = new List<ClassroomOccupationItem>();

                foreach (var campusId in campusesToSync)
                {
                    // 先记下「拉取之前」的完整性状态：FetchCampusRoomsAsync 一进来就会把它重置为 false，
                    // 之后就没法判断旧缓存到底可不可信了。
                    var todayKey = $"{campusId}|{today}";
                    var tomorrowKey = $"{campusId}|{tomorrow}";
                    bool todayWasComplete = _campusSnapshotCompleteness.TryGetValue(todayKey, out var tc) && tc;
                    bool tomorrowWasComplete = _campusSnapshotCompleteness.TryGetValue(tomorrowKey, out var mc) && mc;

                    // 并发拉取当前校区的今日与明日数据
                    var todayTask = FetchCampusRoomsAsync(campusId, today, forceRefresh);
                    var tomorrowTask = FetchCampusRoomsAsync(campusId, tomorrow, forceRefresh);

                    await Task.WhenAll(todayTask, tomorrowTask);

                    AddSnapshotOrKeepCache(campusId, today, await todayTask, allResults, todayWasComplete);
                    AddSnapshotOrKeepCache(campusId, tomorrow, await tomorrowTask, allResults, tomorrowWasComplete);
                }

                if (allResults.Count > 0)
                {
                    // 将新拉取校区的今日/明日数据合并进 CachedRooms，保留其他校区及其他日期（如用户手选日期）
                    lock (_cacheLock)
                    {
                        var merged = CachedRooms
                            .Where(r => !(campusesToSync.Contains(r.CampusId) && (r.DateString == today || r.DateString == tomorrow)))
                            .ToList();
                        merged.AddRange(allResults);
                        CachedRooms = DedupeRooms(merged);
                        LastSyncTime = CourseCalendarHelper.BeijingNow;
                        SaveCache();
                    }
                    AppEvents.RaiseEmptyClassroomUpdated();
                    var incompleteCount = campusesToSync.Sum(campusId =>
                        (IsCampusSnapshotComplete(campusId, today) ? 0 : 1) +
                        (IsCampusSnapshotComplete(campusId, tomorrow) ? 0 : 1));
                    callback?.Invoke(true, incompleteCount == 0
                        ? $"成功同步 {allResults.Count} 间教室！"
                        : $"已更新 {allResults.Count} 间教室；部分分页数据未完整，食堂拥挤估算暂不可用");
                    return;
                }

                if (CachedRooms.Count > 0)
                {
                    callback?.Invoke(true, LastAuthError == null
                        ? "已加载本地缓存数据"
                        : $"已加载本地缓存数据（{LastAuthError}）");
                    return;
                }

                // 兜底生成默认空教室
                var fallback = new List<ClassroomOccupationItem>();
                foreach (var c in campusesToSync)
                {
                    fallback.AddRange(GenerateDefaultClassroomCatalog(c, today));
                    fallback.AddRange(GenerateDefaultClassroomCatalog(c, tomorrow));
                }
                lock (_cacheLock)
                {
                    CachedRooms = fallback;
                    LastSyncTime = CourseCalendarHelper.BeijingNow;
                    SaveCache();
                }
                AppEvents.RaiseEmptyClassroomUpdated();
                callback?.Invoke(false, LastAuthError ?? "未从教务获取到排课，已加载基础教室列表");
            }
            catch (Exception ex)
            {
                callback?.Invoke(false, ex.Message);
            }
            finally
            {
                IsSyncing = false;
                _syncLock.Release();
                AppEvents.RaiseEmptyClassroomUpdated();
            }
        });
    }

    private void AddSnapshotOrKeepCache(int campusId, string dateString, List<ClassroomOccupationItem> fetched,
        List<ClassroomOccupationItem> destination, bool cachedWasComplete)
    {
        // 新快照完整 → 直接采用；新快照不完整 → 只有「从来没有过这份缓存」时才勉强用。
        // cached.Count == 0 也可能意味着「上次确实是完整拉取、该校该日就是没有可查教室」，
        // 这种已知完整的空快照不能被一次残缺分页覆盖成“有教室但数据不全”。
        if (IsCampusSnapshotComplete(campusId, dateString) || (fetched.Count == 0 && cachedWasComplete))
        {
            destination.AddRange(fetched);
            return;
        }

        var cachedForSlot = CachedRooms
            .Where(room => room.CampusId == campusId && room.DateString == dateString)
            .ToList();

        if (cachedForSlot.Count == 0)
        {
            destination.AddRange(fetched);
            return;
        }

        destination.AddRange(cachedForSlot);
    }

    public async Task<List<ClassroomOccupationItem>> FetchCampusRoomsAsync(int campusId, string dateStr, bool forceRefresh = false)
    {
        const int pageSize = 350;
        const int maxPages = 50;
        var cacheKey = $"{campusId}|{dateStr}";
        // 记住上一次的完整性判定：本轮如果完全没拿到数据（鉴权失败/网络错误），
        // 不能把已知完整的缓存降级成“不完整”，否则食堂拥挤估算会无故消失。
        bool? previousCompleteness = _campusSnapshotCompleteness.TryGetValue(cacheKey, out var prevComplete)
            ? prevComplete
            : null;
        _campusSnapshotCompleteness[cacheKey] = false;
        var rooms = new List<ClassroomOccupationItem>();
        var seenRoomIds = new HashSet<int>();
        var isComplete = false;

        for (var page = 1; page <= maxPages; page++)
        {
            var token = await EnsureValidTokenAsync(forceRelogin: false);
            if (string.IsNullOrEmpty(token))
            {
                LastAuthError = "教务移动端授权失败：账号密码均无法换取 Token。请在「设置 → 账号与认证」更新统一身份认证密码后重试。";
                break;
            }

            LastAuthError = null;
            var pageResult = await RequestRoomsWithTokenAsync(token, campusId, dateStr, page);
            if (pageResult == null)
            {
                var newToken = await EnsureValidTokenAsync(forceRelogin: true, failedToken: token);
                if (!string.IsNullOrEmpty(newToken))
                    pageResult = await RequestRoomsWithTokenAsync(newToken, campusId, dateStr, page);
            }

            if (pageResult == null) break;
            var (pageRooms, rawCount) = pageResult.Value;
            var freshRooms = pageRooms.Where(room => seenRoomIds.Add(room.RoomId)).ToList();
            rooms.AddRange(freshRooms);

            if (rawCount < pageSize)
            {
                isComplete = true;
                break;
            }
            if (freshRooms.Count == 0 || page == maxPages) break;
        }

        // 本轮一条都没拉到 → 保留上一次的判定；拿到了但不完整 → 如实标为不完整
        _campusSnapshotCompleteness[cacheKey] = isComplete || (rooms.Count == 0 && previousCompleteness == true);

        // 楼栋排序：先按校区主力教学楼权重（翠一教→翠二教→…→翠十二教），再按楼层与房间号自然顺序
        var campus = (StudyCampus)campusId;
        rooms.Sort((x, y) =>
        {
            int cmp = campus.CompareBuildingNames(x.CleanBuildingName, y.CleanBuildingName);
            if (cmp != 0) return cmp;
            cmp = x.InferredFloor.CompareTo(y.InferredFloor);
            if (cmp != 0) return cmp;
            return StudyCampusExtensions.NaturalCompare(x.RoomName ?? string.Empty, y.RoomName ?? string.Empty);
        });
        return rooms;
    }

    private async Task<(List<ClassroomOccupationItem> Rooms, int RawCount)?> RequestRoomsWithTokenAsync(string token, int campusId, string dateStr, int currentPage)
    {
        try
        {
            var url = $"{UniAppBaseUrl}/eams-micro-server/api/v1/room/place/rooms";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.TryAddWithoutValidation("Authorization", token);

            var bodyObj = new
            {
                currentPage,
                date = dateStr,
                campusAssoc = campusId,
                pageSize = 350
            };
            var jsonPayload = JsonSerializer.Serialize(bodyObj);
            req.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

            using var res = await _client.SendAsync(req);
            if (res.StatusCode == HttpStatusCode.Unauthorized || res.StatusCode == HttpStatusCode.Forbidden)
            {
                return null;
            }

            if (!res.IsSuccessStatusCode)
            {
                return null;
            }

            var respJson = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(respJson);
            if (!doc.RootElement.TryGetProperty("data", out var dataWrapper) ||
                dataWrapper.ValueKind != JsonValueKind.Object ||
                !dataWrapper.TryGetProperty("data", out var roomList) ||
                roomList.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            int rawCount = roomList.GetArrayLength();
            var list = new List<ClassroomOccupationItem>();

            foreach (var item in roomList.EnumerateArray())
            {
                // 无效记录直接丢弃：缺 id、id 非数字、id <= 0 的条目一旦入库，
                // 会以 RoomId=0 混进缓存（去重后只留一条），并在界面上显示成"幽灵教室"
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("id", out var idProp) ||
                    idProp.ValueKind != JsonValueKind.Number ||
                    !idProp.TryGetInt32(out var rid) || rid <= 0)
                {
                    continue;
                }
                var rname = ReadJsonString(item, "nameZh") ?? "";
                var code = ReadJsonString(item, "code") ?? "";
                var buildingId = ReadJsonInt(item, "buildingId", 0);
                var floor = ReadJsonInt(item, "floor", 1);
                var seats = ReadJsonInt(item, "seatsForLesson", 60);

                // 解析教学楼名称
                var buildingName = ResolveBuildingName(rname, buildingId, campusId);

                // 解析占用条目
                var occupations = new List<RoomOccupationSlot>();
                if (item.TryGetProperty("roomOccupationInfoVms", out var occArr) && occArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var occ in occArr.EnumerateArray())
                    {
                        if (occ.ValueKind != JsonValueKind.Object) continue;
                        var startStr = ReadJsonString(occ, "startTimeString") ?? "";
                        var endStr = ReadJsonString(occ, "endTimeString") ?? "";
                        var actType = ReadJsonString(occ, "activityType") ?? "";
                        var actName = ReadJsonString(occ, "activityName") ?? "";
                        var teacher = ReadJsonString(occ, "teacherName") ?? "";
                        int? activityId = ReadJsonNullableInt(occ, "activityId");

                        var causeTitle = actType switch
                        {
                            "Lesson" => "课程占用",
                            "Exam" => "考试占用",
                            "Borrow" => "教室借用",
                            _ => "其他占用"
                        };

                        if (!string.IsNullOrEmpty(startStr) && !string.IsNullOrEmpty(endStr))
                        {
                            occupations.Add(new RoomOccupationSlot
                            {
                                CourseName = CleanActivityName(actName, causeTitle),
                                Teacher = teacher,
                                CauseTitle = causeTitle,
                                ActivityId = activityId,
                                ActivityType = actType,
                                ActivityName = actName,
                                StartTimeString = startStr,
                                EndTimeString = endStr,
                                TimeString = $"{startStr}~{endStr}",
                                PeriodStart = ParseTimeToPeriod(startStr, isStart: true),
                                PeriodEnd = ParseTimeToPeriod(endStr, isStart: false)
                            });
                        }
                    }
                }

                list.Add(new ClassroomOccupationItem
                {
                    RoomId = rid,
                    RoomName = rname,
                    CampusId = campusId,
                    BuildingName = buildingName,
                    BuildingCode = buildingId.ToString(),
                    Floor = floor,
                    Seats = seats,
                    DateString = dateStr,
                    Occupations = occupations
                });
            }

            // 整页解析不出任何有效教室：说明接口返回的是错误占位结构而不是真实分页，
            // 按失败处理（返回 null 让上层重试/保留旧缓存），不能当成“最后一页”标记为完整。
            if (list.Count == 0 && rawCount > 0)
            {
                return null;
            }

            // 排序：先按教学楼，再按楼层，再按房间号
            var sorted = list.OrderBy(r => r.BuildingName)
                       .ThenBy(r => r.Floor)
                       .ThenBy(r => r.RoomName)
                       .ToList();
            return (sorted, rawCount);
        }
        catch
        {
            return null;
        }
    }

    public async Task<CourseScheduleData?> FetchClassroomSemesterScheduleAsync(int roomId, int semesterId, bool forceRefresh = false, string roomName = "")
    {
        string cacheKey = $"{roomId}_{semesterId}";
        if (!forceRefresh && _roomScheduleCache.TryGetValue(cacheKey, out var cachedData) && cachedData != null)
        {
            return cachedData;
        }

        try
        {
            var token = await EnsureValidTokenAsync(forceRelogin: false);
            if (string.IsNullOrEmpty(token)) return null;

            var result = await RequestClassroomSemesterScheduleWithTokenAsync(token, roomId, semesterId, roomName);
            if (result != null)
            {
                _roomScheduleCache[cacheKey] = result;
                return result;
            }

            // 若首次失败，强制重新登录刷新 Token 再试一次（对齐 macOS 逻辑）
            var refreshedToken = await EnsureValidTokenAsync(forceRelogin: true, failedToken: token);
            if (!string.IsNullOrEmpty(refreshedToken) && refreshedToken != token)
            {
                result = await RequestClassroomSemesterScheduleWithTokenAsync(refreshedToken, roomId, semesterId, roomName);
                if (result != null)
                {
                    _roomScheduleCache[cacheKey] = result;
                    return result;
                }
            }
        }
        catch { }

        return null;
    }

    private async Task<CourseScheduleData?> RequestClassroomSemesterScheduleWithTokenAsync(string token, int roomId, int semesterId, string roomName)
    {
        try
        {
            var url = $"{UniAppBaseUrl}/eams-micro-server/api/v1/lesson/room/getLessons?semesterAssoc={semesterId}&roomAssoc={roomId}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Authorization", token);

            using var res = await _client.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;

            var json = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var dataArr) || dataArr.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            static int ReadInt(JsonElement obj, string prop, int fallback = 0) =>
                obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v) ? v : fallback;
            static int? ReadNullableInt(JsonElement obj, string prop) =>
                obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v) ? v : null;

            var lessons = new List<CourseLesson>();
            foreach (var dto in dataArr.EnumerateArray())
            {
                if (dto.ValueKind != JsonValueKind.Object) continue;
                int lessonId = ReadInt(dto, "id");
                string? rawCourseName = null;
                string? rawCourseCode = null;

                if (dto.TryGetProperty("course", out var courseObj) && courseObj.ValueKind == JsonValueKind.Object)
                {
                    rawCourseName = ReadJsonString(courseObj, "nameZh");
                    rawCourseCode = ReadJsonString(courseObj, "code");
                }

                if (string.IsNullOrWhiteSpace(rawCourseName))
                {
                    rawCourseName = ReadJsonString(dto, "nameZh");
                }
                if (string.IsNullOrWhiteSpace(rawCourseCode))
                {
                    rawCourseCode = ReadJsonString(dto, "code");
                }

                string courseName = !string.IsNullOrWhiteSpace(rawCourseName) ? rawCourseName.Trim() : "未知课程";
                string classTitle = ReadJsonString(dto, "nameZh")?.Trim() ?? "";
                int stdCount = ReadInt(dto, "stdCount");
                string stdCountText = stdCount > 0 ? $"{stdCount}人" : "";

                string classSummary;
                if (!string.IsNullOrEmpty(classTitle) && !string.IsNullOrEmpty(stdCountText))
                    classSummary = $"{classTitle} ({stdCountText})";
                else if (!string.IsNullOrEmpty(classTitle))
                    classSummary = classTitle;
                else if (!string.IsNullOrEmpty(stdCountText))
                    classSummary = stdCountText;
                else
                    classSummary = !string.IsNullOrWhiteSpace(roomName) ? roomName : "教学班";

                string fallbackTeacher = "";
                if (dto.TryGetProperty("teacherAssignmentList", out var tList) && tList.ValueKind == JsonValueKind.Array)
                {
                    var names = new List<string>();
                    foreach (var t in tList.EnumerateArray())
                    {
                        if (t.ValueKind != JsonValueKind.String) continue;
                        var ts = t.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(ts)) names.Add(ts);
                    }
                    fallbackTeacher = string.Join(",", names);
                }

                // 判断是否有 nested schedules 数组
                if (dto.TryGetProperty("schedules", out var schedArr) && schedArr.ValueKind == JsonValueKind.Array)
                {
                    int schedIdx = 0;
                    foreach (var sched in schedArr.EnumerateArray())
                    {
                        if (sched.ValueKind != JsonValueKind.Object) continue;
                        schedIdx++;
                        // 过滤非本教室的安排
                        if (sched.TryGetProperty("room", out var rObj) && rObj.ValueKind == JsonValueKind.Object)
                        {
                            int rId = ReadInt(rObj, "id");
                            if (rId != 0 && rId != roomId)
                            {
                                continue;
                            }
                        }

                        string dateStr = ReadJsonString(sched, "date") ?? "";
                        int sTime = ReadInt(sched, "startTime", 800);
                        int eTime = ReadInt(sched, "endTime", 950);
                        int? weekIndex = ReadNullableInt(sched, "weekIndex");
                        int wDay = ReadInt(sched, "weekday", 1);

                        if (wDay <= 0 && !string.IsNullOrEmpty(dateStr) && DateTime.TryParse(dateStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
                        {
                            wDay = ((int)parsedDate.DayOfWeek == 0) ? 7 : (int)parsedDate.DayOfWeek;
                        }

                        string teacherStr = ReadJsonString(sched, "teacherName")?.Trim() ?? "";
                        if (string.IsNullOrEmpty(teacherStr)) teacherStr = fallbackTeacher;

                        int calcStart = CourseLesson.CalculateStartUnit(sTime);
                        int calcEnd = CourseLesson.CalculateEndUnit(eTime, calcStart);

                        lessons.Add(new CourseLesson
                        {
                            Id = $"room-{roomId}-{lessonId}-{dateStr}-{sTime}-{schedIdx}",
                            LessonId = lessonId,
                            CourseName = courseName,
                            CourseCode = rawCourseCode,
                            Teacher = teacherStr,
                            Classroom = classSummary,
                            AdminClassText = classSummary,
                            DateString = dateStr,
                            StartTime = sTime,
                            EndTime = eTime,
                            StartUnit = calcStart,
                            EndUnit = calcEnd,
                            WeekIndex = weekIndex,
                            Weekday = wDay
                        });
                    }
                }
                else
                {
                    // 兼容旧格式或扁平结构
                    var cName = ReadJsonString(dto, "courseNameZh") ?? courseName;
                    var tName = ReadJsonString(dto, "teacherNameZh") ?? fallbackTeacher;
                    var rName = ReadJsonString(dto, "roomNameZh") ?? classSummary;
                    var weekday = ReadInt(dto, "weekday", 1);
                    var startUnit = ReadInt(dto, "startUnit", 1);
                    var endUnit = ReadInt(dto, "endUnit", 2);

                    int sTime = startUnit switch
                    {
                        1 => 800, 2 => 855, 3 => 1010, 4 => 1105, 5 => 1400,
                        6 => 1455, 7 => 1600, 8 => 1655, 9 => 1900, 10 => 1955, _ => 800
                    };
                    int eTime = endUnit switch
                    {
                        1 => 845, 2 => 940, 3 => 1055, 4 => 1150, 5 => 1445,
                        6 => 1540, 7 => 1645, 8 => 1740, 9 => 1945, 10 => 2040, _ => 940
                    };

                    lessons.Add(new CourseLesson
                    {
                        Id = $"room-{roomId}-{lessonId}-{weekday}-{startUnit}",
                        LessonId = lessonId,
                        CourseName = cName,
                        Teacher = tName,
                        Classroom = rName,
                        AdminClassText = rName,
                        Weekday = weekday,
                        StartUnit = startUnit,
                        EndUnit = endUnit,
                        StartTime = sTime,
                        EndTime = eTime
                    });
                }
            }

            // 计算周次汇总信息
            CourseLesson.EnrichLessons(lessons);

            return new CourseScheduleData
            {
                StudentId = $"room_{roomId}",
                SemesterId = semesterId.ToString(),
                SemesterName = SemesterTitle(semesterId),
                BizTypeId = "room",
                RoomName = !string.IsNullOrWhiteSpace(roomName) ? roomName : $"教室 {roomId}",
                LastSyncTime = CourseCalendarHelper.BeijingNow,
                Lessons = lessons
            };
        }
        catch
        {
            return null;
        }
    }

    private static string ResolveBuildingName(string roomName, int buildingId, int campusId)
    {
        if (roomName.Contains("新安学堂")) return "新安学堂";
        if (roomName.Contains("敬亭学堂")) return "敬亭学堂";

        string[] fcPref = { "翠一教", "翠二教", "翠三教", "翠四教", "翠五教", "翠六教", "翠七教", "翠八教", "翠九教", "翠十教", "翠十一教", "翠十二教", "翡翠科教楼" };
        foreach (var b in fcPref)
        {
            if (roomName.Contains(b)) return b;
        }

        string[] txPref = { "东楼", "西楼", "主楼", "西二", "逸夫楼" };
        foreach (var b in txPref)
        {
            if (roomName.Contains(b)) return b;
        }

        if (buildingId > 0)
        {
            var match = AllBuildings.FirstOrDefault(b => b.CampusId == campusId && b.BuildingId == buildingId);
            if (match != null) return match.BuildingName;
        }

        var meta = ClassroomOccupationItem.ExtractMetadata(roomName, 0, null);
        if (!string.IsNullOrWhiteSpace(meta.Prefix))
        {
            return meta.Prefix;
        }

        return campusId switch
        {
            6 => "新安学堂",
            3 => "翠一教",
            2 => "主楼",
            _ => "教学楼"
        };
    }

    private static string CleanActivityName(string raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var text = raw;
        var prefixes = new[] { "课程：", "课程:", "考试：", "考试:", "活动名称：", "活动名称:", "借用：", "借用:", "教室借用：", "教室借用:" };
        foreach (var p in prefixes)
        {
            text = text.Replace(p, "");
        }
        text = text.Trim();
        var parenIdx = text.IndexOfAny(new[] { '(', '（', '，', ';', '；' });
        if (parenIdx > 0)
        {
            text = text[..parenIdx].Trim();
        }
        return string.IsNullOrEmpty(text) ? fallback : text;
    }

    private static int ParseTimeToPeriod(string timeStr, bool isStart)
    {
        var parts = timeStr.Split(':');
        if (parts.Length == 2 && int.TryParse(parts[0], out int h) && int.TryParse(parts[1], out int m))
        {
            int totalM = h * 60 + m;
            if (totalM <= 8 * 60 + 50) return 1;
            if (totalM <= 9 * 60 + 45) return 2;
            if (totalM <= 10 * 60 + 55) return 3;
            if (totalM <= 12 * 60) return 4;
            if (totalM <= 14 * 60 + 50) return 5;
            if (totalM <= 15 * 60 + 45) return 6;
            if (totalM <= 16 * 60 + 50) return 7;
            if (totalM <= 18 * 60) return 8;
            if (totalM <= 19 * 60 + 50) return 9;
            if (totalM <= 20 * 60 + 45) return 10;
            return 11;
        }
        return isStart ? 1 : 2;
    }

    private static List<ClassroomOccupationItem> GenerateDefaultClassroomCatalog(int campusId, string dateStr)
    {
        var list = new List<ClassroomOccupationItem>();
        var buildings = AllBuildings.Where(b => b.CampusId == campusId).ToList();
        if (buildings.Count == 0) buildings = DefaultBuildings.Take(2).ToList();

        int id = campusId * 1000;
        foreach (var b in buildings)
        {
            for (int floor = 1; floor <= 4; floor++)
            {
                for (int roomNum = 1; roomNum <= 6; roomNum++)
                {
                    var rname = $"{b.BuildingName} {floor:D1}{roomNum:D2}";
                    list.Add(new ClassroomOccupationItem
                    {
                        RoomId = id++,
                        RoomName = rname,
                        CampusId = campusId,
                        BuildingName = b.BuildingName,
                        BuildingCode = b.BuildingId.ToString(),
                        Floor = floor,
                        Seats = 80,
                        DateString = dateStr,
                        Occupations = new List<RoomOccupationSlot>()
                    });
                }
            }
        }
        return list;
    }

    /// <summary>
    /// 空教室缓存信封：带版本号，便于后续格式升级时安全跳过旧缓存（与 macOS StudyRoomsCacheEnvelope 对齐）
    /// </summary>
    private sealed class RoomsCacheEnvelope
    {
        public const int CurrentVersion = 2;

        public int Version { get; set; } = CurrentVersion;
        public DateTime SavedAt { get; set; } = CourseCalendarHelper.BeijingNow;
        public List<ClassroomOccupationItem> Rooms { get; set; } = new();

        /// <summary>
        /// 每个校区/日期分页拉取是否完整（键 "campusId|yyyy-MM-dd"）。
        /// 必须随缓存一起持久化：否则重启后完整性标记全部丢失，界面会把一份完整快照
        /// 误判成「分页数据未完整」，食堂拥挤估算直接不可用。
        /// </summary>
        public Dictionary<string, bool> SnapshotCompleteness { get; set; } = new();
    }

    /// <summary>
    /// 按 (CampusId, DateString, RoomId) 去重，避免分页重叠产生重复行，同时保留同一教室不同日期的缓存。
    /// </summary>
    private static List<ClassroomOccupationItem> DedupeRooms(IEnumerable<ClassroomOccupationItem> rooms)
    {
        var seen = new HashSet<(int CampusId, string DateString, int RoomId)>();
        var result = new List<ClassroomOccupationItem>();
        foreach (var room in rooms)
        {
            if (room == null) continue;
            if (seen.Add((room.CampusId, room.DateString ?? string.Empty, room.RoomId)))
            {
                result.Add(room);
            }
        }
        return result;
    }

    private void SaveCache()
    {
        try
        {
            var rooms = DedupeRooms(CachedRooms ?? new List<ClassroomOccupationItem>());
            var envelope = new RoomsCacheEnvelope
            {
                Version = RoomsCacheEnvelope.CurrentVersion,
                SavedAt = CourseCalendarHelper.BeijingNow,
                Rooms = rooms,
                SnapshotCompleteness = _campusSnapshotCompleteness.ToDictionary(kv => kv.Key, kv => kv.Value)
            };
            var json = JsonSerializer.Serialize(envelope, new JsonSerializerOptions { WriteIndented = true });
            AtomicFile.WriteAllText(_cacheFile, json, Encoding.UTF8);
        }
        catch { }
    }

    /// <summary>
    /// 属性名不区分大小写地查找（缓存文件用默认 PascalCase 序列化，容错读取）
    /// </summary>
    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value))
        {
            return true;
        }
        foreach (var prop in element.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private void LoadCache()
    {
        try
        {
            if (!File.Exists(_cacheFile))
            {
                return;
            }

            var json = File.ReadAllText(_cacheFile, Encoding.UTF8);
            List<ClassroomOccupationItem>? rooms = null;

            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    // 兼容旧版裸数组缓存
                    rooms = JsonSerializer.Deserialize<List<ClassroomOccupationItem>>(json);
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                         TryGetPropertyIgnoreCase(doc.RootElement, "version", out var verElem))
                {
                    int ver = verElem.ValueKind == JsonValueKind.Number && verElem.TryGetInt32(out var parsedVer) ? parsedVer : 0;
                    // v1 只有 Rooms，没有完整性标记；按“未知”读入即可，不必丢弃整份缓存
                    if (ver >= 1 && ver <= RoomsCacheEnvelope.CurrentVersion)
                    {
                        var envelope = JsonSerializer.Deserialize<RoomsCacheEnvelope>(json, new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });
                        rooms = envelope?.Rooms;
                        if (envelope?.SnapshotCompleteness != null)
                        {
                            foreach (var kv in envelope.SnapshotCompleteness)
                            {
                                _campusSnapshotCompleteness[kv.Key] = kv.Value;
                            }
                        }
                    }
                }
            }
            catch
            {
                rooms = null;
            }

            if (rooms == null)
            {
                return;
            }

            CachedRooms = DedupeRooms(rooms);
            foreach (var r in CachedRooms)
            {
                r.Floor = r.InferredFloor;
                r.BuildingName = r.CleanBuildingName;
            }
        }
        catch { }
    }
}
