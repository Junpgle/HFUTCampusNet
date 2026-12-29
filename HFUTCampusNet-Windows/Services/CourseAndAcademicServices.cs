using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HFUTCampusNet;

#region 1. 课程表服务 CourseScheduleService

public sealed class CourseScheduleService
{
    public static CourseScheduleService Shared { get; } = new();

    public CourseScheduleData? CurrentSchedule { get; private set; }

    private readonly string _cacheFile;
    private readonly HttpClient _client;
    private readonly object _generationLock = new();
    private int _requestGeneration;

    private CourseScheduleService()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _cacheFile = Path.Combine(appData, "course_schedule.json");

        var handler = new HttpClientHandler
        {
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        _client = new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(15) };

        LoadCache();
    }

    public void TryBackgroundLogin(Action<bool>? callback = null)
    {
        SyncSchedule(callback);
    }

    public void SwitchSemester(string semesterId)
    {
        SettingsManager.Shared.CourseSemesterId = semesterId;
        SettingsManager.Shared.CourseSemesterIdManuallySelected = !string.IsNullOrWhiteSpace(semesterId);
        SettingsManager.Shared.Save();
        SyncSchedule(_ => { });
    }

    public void SwitchSemester(string semesterId, Action<CourseScheduleData?, string?>? callback)
    {
        SettingsManager.Shared.CourseSemesterId = semesterId;
        SettingsManager.Shared.CourseSemesterIdManuallySelected = !string.IsNullOrWhiteSpace(semesterId);
        SettingsManager.Shared.Save();
        SyncSchedule(callback);
    }

    public void SyncSchedule(Action<bool>? callback = null)
    {
        int generation = BeginRequestGeneration();
        Task.Run(async () =>
        {
            try
            {
                var cookie = SettingsManager.Shared.CourseSessionCookie;
                if (!string.IsNullOrEmpty(cookie))
                {
                    var data = await FetchFromEamsAsync(cookie);
                    if (data != null && data.Lessons.Count > 0)
                    {
                        if (!IsCurrentGeneration(generation))
                        {
                            callback?.Invoke(false);
                            return;
                        }
                        CurrentSchedule = data;
                        SaveCache();
                        AppEvents.RaiseCourseScheduleUpdated();
                        callback?.Invoke(true);
                        return;
                    }
                }

                // 尝试 CAS 静默换取 SESSION
                if (!string.IsNullOrEmpty(SettingsManager.Shared.CasTgcCookie))
                {
                    var sessionCookie = await ExchangeCasTicketForEamsSessionAsync(SettingsManager.Shared.CasTgcCookie);
                    if (!string.IsNullOrEmpty(sessionCookie))
                    {
                        if (!IsCurrentGeneration(generation))
                        {
                            callback?.Invoke(false);
                            return;
                        }
                        SettingsManager.Shared.CourseSessionCookie = sessionCookie;
                        SettingsManager.Shared.Save();
                        var data = await FetchFromEamsAsync(sessionCookie);
                        if (data != null)
                        {
                            if (!IsCurrentGeneration(generation))
                            {
                                callback?.Invoke(false);
                                return;
                            }
                            CurrentSchedule = data;
                            SaveCache();
                            AppEvents.RaiseCourseScheduleUpdated();
                            callback?.Invoke(true);
                            return;
                        }
                    }
                }

                callback?.Invoke(false);
            }
            catch
            {
                callback?.Invoke(false);
            }
        });
    }

    /// <summary>
    /// 账号切换时调用：让在途的课表同步失效，防止旧账号课表覆盖新账号缓存
    /// </summary>
    public void CancelPendingRequests()
    {
        lock (_generationLock)
        {
            _requestGeneration++;
        }
    }

    private int BeginRequestGeneration()
    {
        lock (_generationLock)
        {
            return _requestGeneration;
        }
    }

    private bool IsCurrentGeneration(int generation)
    {
        lock (_generationLock)
        {
            return generation == _requestGeneration;
        }
    }

    public void SyncSchedule(Action<CourseScheduleData?, string?> callback)
    {
        SyncSchedule(ok =>
        {
            if (ok) callback(CurrentSchedule, null);
            else callback(null, "课表同步失败，请重新登录");
        });
    }

    public void ClearSchedule()
    {
        CancelPendingRequests();
        CurrentSchedule = null;
        AccountScope.Clear(_cacheFile);
        AppEvents.RaiseCourseScheduleUpdated();
    }

    public void FetchAndApplyFromHTML(string html, Action<bool>? callback = null)
    {
        SyncSchedule(callback);
    }

    public void ApplyCustomSchedule(CourseScheduleData schedule)
    {
        CourseLesson.EnrichLessons(schedule.Lessons);
        CurrentSchedule = schedule;
        SaveCache();
        AppEvents.RaiseCourseScheduleUpdated();
    }

    public CourseScheduleData? ApplyDatumJSONString(string jsonString, string studentId, string semesterId, string bizTypeId)
    {
        try
        {
            var parsedLessons = ParseDatumScheduleJson(jsonString);
            if (parsedLessons.Count == 0) return null;

            CourseLesson.EnrichLessons(parsedLessons);

            if (!string.IsNullOrEmpty(studentId)) SettingsManager.Shared.CourseStudentId = studentId;
            // 用户手动选过学期时，不用网页解析出的学期覆盖用户选择
            if (!string.IsNullOrEmpty(semesterId) && !SettingsManager.Shared.CourseSemesterIdManuallySelected)
                SettingsManager.Shared.CourseSemesterId = semesterId;
            if (!string.IsNullOrEmpty(bizTypeId)) SettingsManager.Shared.CourseBizTypeId = bizTypeId;
            SettingsManager.Shared.Save();

            int.TryParse(semesterId, out int sIdNum);
            var schedule = new CourseScheduleData
            {
                StudentId = !string.IsNullOrEmpty(studentId) ? studentId : SettingsManager.Shared.CourseStudentId,
                SemesterId = !string.IsNullOrEmpty(semesterId) ? semesterId : SettingsManager.Shared.CourseSemesterId,
                SemesterName = CourseCalendarHelper.FormatSemesterName(sIdNum > 0 ? sIdNum : 354),
                BizTypeId = !string.IsNullOrEmpty(bizTypeId) ? bizTypeId : SettingsManager.Shared.CourseBizTypeId,
                LastSyncTime = CourseCalendarHelper.BeijingNow,
                Lessons = parsedLessons
            };

            CurrentSchedule = schedule;
            SaveCache();
            AppEvents.RaiseCourseScheduleUpdated();
            return schedule;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> EnsureSessionAsync(bool forceRefresh = false)
    {
        var cookie = SettingsManager.Shared.CourseSessionCookie;
        if (!forceRefresh && !string.IsNullOrEmpty(cookie))
        {
            return cookie;
        }

        // 尝试通过 CAS TGC 换取
        var tgc = SettingsManager.Shared.CasTgcCookie;
        if (!string.IsNullOrEmpty(tgc))
        {
            var session = await ExchangeCasTicketForEamsSessionAsync(tgc);
            if (!string.IsNullOrEmpty(session))
            {
                return session;
            }
        }

        return null;
    }

    public async Task<string?> ExchangeCasTicketForEamsSessionAsync(string tgc, bool triggerBackgroundSync = false)
    {
        int generation = BeginRequestGeneration();
        try
        {
            var cleanTgc = CampusDiagnosticsRunner.NormalizeTgcValue(tgc);
            if (string.IsNullOrEmpty(cleanTgc)) return null;

            var cookieContainer = new CookieContainer();
            cookieContainer.Add(new Cookie("CASTGC", cleanTgc, "/", "cas.hfut.edu.cn"));
            cookieContainer.Add(new Cookie("TGC", cleanTgc, "/cas", "cas.hfut.edu.cn"));

            var handler = new HttpClientHandler
            {
                CookieContainer = cookieContainer,
                UseCookies = true,
                AllowAutoRedirect = false, // 手动处理跨协议 (https -> http) 与多跳重定向
                AutomaticDecompression = DecompressionMethods.All,
                ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

            // 1. 请求 CAS SSO 并走完完整跨协议多跳重定向链 (cas -> neusoft-sso/login?ticket=... -> /eams5-student/...)
            var ssoUri = new Uri("https://cas.hfut.edu.cn/cas/login?service=http%3A%2F%2Fjxglstu.hfut.edu.cn%2Feams5-student%2Fneusoft-sso%2Flogin");
            var (ssoRes, ssoFinalUri) = await SendFollowingRedirectsAsync(client, ssoUri, maxRedirects: 10).ConfigureAwait(false);
            using (ssoRes)
            {
                if (ssoRes == null
                    || !string.Equals(ssoFinalUri.Host, "jxglstu.hfut.edu.cn", StringComparison.OrdinalIgnoreCase)
                    || ssoFinalUri.AbsolutePath.Contains("/login", StringComparison.OrdinalIgnoreCase)
                    || (!ssoFinalUri.AbsolutePath.Equals("/eams5-student", StringComparison.OrdinalIgnoreCase)
                        && !ssoFinalUri.AbsolutePath.StartsWith("/eams5-student/", StringComparison.OrdinalIgnoreCase)))
                {
                    return null;
                }
            }

            // 2. 用同一会话访问 /for-std/course-table 并跟随重定向，刷新 SESSION/SRVID 并提取 stdId/semId/bizId
            var tableUri = new Uri("http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table");
            var (tableRes, tableFinalUri) = await SendFollowingRedirectsAsync(client, tableUri, maxRedirects: 10).ConfigureAwait(false);
            string tableHtml = string.Empty;
            using (tableRes)
            {
                if (tableRes == null || tableFinalUri.AbsolutePath.Contains("/login", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(tableFinalUri.Host, "cas.hfut.edu.cn", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                if (tableRes.IsSuccessStatusCode)
                {
                    tableHtml = await tableRes.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }

            // 3. 严格从 jxglstu.hfut.edu.cn 域名提取专属 SESSION / SRVID（绝不混入 cas 的同名 SESSION）
            var cookieHeader = ExtractJxglstuCookieHeader(cookieContainer, tableFinalUri, ssoFinalUri);
            if (string.IsNullOrEmpty(cookieHeader)) return null;

            if (!IsCurrentGeneration(generation) ||
                !string.Equals(CampusDiagnosticsRunner.NormalizeTgcValue(SettingsManager.Shared.CasTgcCookie), cleanTgc, StringComparison.Ordinal))
            {
                return null;
            }

            SettingsManager.Shared.CourseSessionCookie = cookieHeader;

            var stdMatch = Regex.Match(tableFinalUri.AbsolutePath, @"/for-std/course-table/info/(\d+)");
            if (!stdMatch.Success && !string.IsNullOrEmpty(tableHtml))
                stdMatch = Regex.Match(tableHtml, @"var\s+studentId\s*=\s*(\d+)");
            if (!stdMatch.Success && !string.IsNullOrEmpty(tableHtml))
                stdMatch = Regex.Match(tableHtml, @"/for-std/course-table/info/(\d+)");
            if (stdMatch.Success)
                SettingsManager.Shared.CourseStudentId = stdMatch.Groups[1].Value;

            if (!string.IsNullOrEmpty(tableHtml))
            {
                var bizMatch = Regex.Match(tableHtml, @"bizTypeId\s*[:=]\s*[""']?(\d+)");
                if (bizMatch.Success)
                {
                    var biz = bizMatch.Groups[1].Value;
                    SettingsManager.Shared.CourseBizTypeId = (string.IsNullOrEmpty(biz) || biz == "2") ? "23" : biz;
                }
                if (!SettingsManager.Shared.CourseSemesterIdManuallySelected)
                {
                    var semMatch = Regex.Match(tableHtml, @"'fileInfoAssoc'\s*:\s*null\s*,\s*'id'\s*:\s*(\d+)");
                    if (!semMatch.Success) semMatch = Regex.Match(tableHtml, @"semesterId\s*[:=]\s*[""']?(\d+)");
                    if (semMatch.Success)
                        SettingsManager.Shared.CourseSemesterId = semMatch.Groups[1].Value;
                }
            }
            SettingsManager.Shared.Save();

            if (triggerBackgroundSync)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await EmptyClassroomService.Shared.EnsureValidTokenAsync(forceRelogin: true);
                        AcademicService.Shared.SyncAll(silent: true);
                        EmptyClassroomService.Shared.SyncTodayAndTomorrowStudyRooms(forceRefresh: true);
                    }
                    catch { }
                });
            }

            return cookieHeader;
        }
        catch { }
        return null;
    }

    internal static async Task<(HttpResponseMessage? Response, Uri FinalUri)> SendFollowingRedirectsAsync(
        HttpClient client,
        Uri initialUri,
        int maxRedirects = 10)
    {
        var currentUri = initialUri;
        for (int i = 0; i <= maxRedirects; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
            var res = await client.SendAsync(req).ConfigureAwait(false);
            if (res.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found
                or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect
                or HttpStatusCode.PermanentRedirect)
            {
                var loc = res.Headers.Location;
                if (loc == null)
                    return (res, currentUri);

                var nextUri = loc.IsAbsoluteUri ? loc : new Uri(currentUri, loc);
                res.Dispose();
                currentUri = nextUri;
                continue;
            }
            return (res, currentUri);
        }
        return (null, currentUri);
    }

    private static string? ExtractJxglstuCookieHeader(CookieContainer container, params Uri[] extraUris)
    {
        string? sess = null;
        string? srv = null;
        var probeUris = new List<Uri>();
        foreach (var u in extraUris)
        {
            if (u != null && string.Equals(u.Host, "jxglstu.hfut.edu.cn", StringComparison.OrdinalIgnoreCase))
                probeUris.Add(u);
        }
        probeUris.Add(new Uri("http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table"));
        probeUris.Add(new Uri("http://jxglstu.hfut.edu.cn/eams5-student/"));
        probeUris.Add(new Uri("http://jxglstu.hfut.edu.cn/"));

        foreach (var uri in probeUris)
        {
            var cookies = container.GetCookies(uri);
            foreach (Cookie c in cookies)
            {
                if (c.Name.Equals("SESSION", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Value))
                    sess = c.Value;
                if (c.Name.Equals("SRVID", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Value))
                    srv = c.Value;
            }
            if (!string.IsNullOrEmpty(sess)) break;
        }

        if (string.IsNullOrEmpty(sess)) return null;
        return !string.IsNullOrEmpty(srv) ? $"SESSION={sess}; SRVID={srv}" : $"SESSION={sess}";
    }

    private async Task<CourseScheduleData?> FetchFromEamsAsync(string sessionCookie)
    {
        try
        {
            var cleanCookie = sessionCookie.Contains("SESSION=", StringComparison.OrdinalIgnoreCase)
                ? sessionCookie
                : $"SESSION={sessionCookie}";
            var semId = (SettingsManager.Shared.CourseSemesterId ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(semId)) semId = CourseCalendarHelper.InferSemesterId().ToString();
            var stdId = (SettingsManager.Shared.CourseStudentId ?? string.Empty).Trim();
            var bizId = (SettingsManager.Shared.CourseBizTypeId ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(bizId) || bizId == "2") bizId = "23";

            // 1. 如果没有真实 stdId 则先请求 /for-std/course-table 自动提取
            if (string.IsNullOrEmpty(stdId) || stdId == "178506")
            {
                using var pageReq = new HttpRequestMessage(HttpMethod.Get, "http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table");
                pageReq.Headers.TryAddWithoutValidation("Cookie", cleanCookie);
                pageReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                using var pageRes = await _client.SendAsync(pageReq);
                var finalPageUrl = pageRes.RequestMessage?.RequestUri?.ToString() ?? string.Empty;
                if (finalPageUrl.Contains("/login", StringComparison.OrdinalIgnoreCase)
                    || finalPageUrl.Contains("cas.hfut.edu.cn", StringComparison.OrdinalIgnoreCase)
                    || pageRes.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    return null;
                }
                var pageHtml = await pageRes.Content.ReadAsStringAsync();

                var stdMatch = Regex.Match(finalPageUrl, @"/for-std/course-table/info/(\d+)");
                if (!stdMatch.Success) stdMatch = Regex.Match(pageHtml, @"/for-std/course-table/info/(\d+)");
                if (!stdMatch.Success) stdMatch = Regex.Match(pageHtml, @"var\s+studentId\s*=\s*(\d+)");
                if (!stdMatch.Success) stdMatch = Regex.Match(pageHtml, @"/for-std/course-table/get-data\?.*dataId=(\d+)");
                if (stdMatch.Success)
                {
                    stdId = stdMatch.Groups[1].Value;
                    SettingsManager.Shared.CourseStudentId = stdId;
                }
                var semMatch = Regex.Match(pageHtml, @"semesterId\s*:\s*(\d+)");
                if (!semMatch.Success) semMatch = Regex.Match(pageHtml, @"'fileInfoAssoc'\s*:\s*null\s*,\s*'id'\s*:\s*(\d+)");
                if (semMatch.Success && !SettingsManager.Shared.CourseSemesterIdManuallySelected)
                {
                    semId = semMatch.Groups[1].Value;
                    SettingsManager.Shared.CourseSemesterId = semId;
                }
                var bizMatch = Regex.Match(pageHtml, @"bizTypeId\s*:\s*(\d+)");
                if (bizMatch.Success)
                {
                    bizId = bizMatch.Groups[1].Value;
                    SettingsManager.Shared.CourseBizTypeId = bizId;
                }
                SettingsManager.Shared.Save();
            }

            if (string.IsNullOrEmpty(stdId)) return null;

            // 2. 第一步：请求 get-data 获取 lessonIds 数组
            var getDataUrl = $"http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table/get-data?bizTypeId={bizId}&semesterId={semId}&dataId={stdId}";
            using var getReq = new HttpRequestMessage(HttpMethod.Get, getDataUrl);
            getReq.Headers.TryAddWithoutValidation("Cookie", cleanCookie);
            getReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            getReq.Headers.TryAddWithoutValidation("Accept", "application/json, text/javascript, */*; q=0.01");
            using var getResp = await _client.SendAsync(getReq);
            var finalGetUrl = getResp.RequestMessage?.RequestUri?.ToString() ?? string.Empty;
            if (finalGetUrl.Contains("/login", StringComparison.OrdinalIgnoreCase)
                || finalGetUrl.Contains("cas.hfut.edu.cn", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            var getJson = await getResp.Content.ReadAsStringAsync();

            var lessonIds = new List<int>();
            using (var doc = SafeParseJson(getJson))
            {
                if (doc != null && doc.RootElement.TryGetProperty("lessonIds", out var idsElem) && idsElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in idsElem.EnumerateArray())
                    {
                        if (item.TryGetInt32(out int idVal))
                            lessonIds.Add(idVal);
                    }
                }
            }

            if (lessonIds.Count == 0) return null;

            // 3. 第二步：请求 ws/schedule-table/datum 获取真实课程与排期
            var datumUrl = "http://jxglstu.hfut.edu.cn/eams5-student/ws/schedule-table/datum";
            using var datumReq = new HttpRequestMessage(HttpMethod.Post, datumUrl);
            datumReq.Headers.TryAddWithoutValidation("Cookie", cleanCookie);
            datumReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            int.TryParse(stdId, out int stdIdInt);
            var datumBody = JsonSerializer.Serialize(new
            {
                lessonIds = lessonIds,
                studentId = stdIdInt,
                weekIndex = ""
            });
            datumReq.Content = new StringContent(datumBody, Encoding.UTF8, "application/json");

            using var datumResp = await _client.SendAsync(datumReq);
            var datumJson = await datumResp.Content.ReadAsStringAsync();

            var lessons = ParseDatumScheduleJson(datumJson);
            if (lessons.Count == 0) return null;

            int.TryParse(semId, out int sIdNum);
            return new CourseScheduleData
            {
                StudentId = stdId,
                SemesterId = semId,
                SemesterName = CourseCalendarHelper.FormatSemesterName(sIdNum > 0 ? sIdNum : 354),
                BizTypeId = bizId,
                LastSyncTime = CourseCalendarHelper.BeijingNow,
                Lessons = lessons
            };
        }
        catch
        {
            return null;
        }
    }

    public static JsonDocument? SafeParseJson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.TrimStart();
        if (!trimmed.StartsWith("{") && !trimmed.StartsWith("[")) return null;
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static List<CourseLesson> ParseDatumScheduleJson(string json)
    {
        var list = new List<CourseLesson>();
        try
        {
            using var doc = SafeParseJson(json);
            if (doc == null || !doc.RootElement.TryGetProperty("result", out var resElem) || resElem.ValueKind != JsonValueKind.Object)
                return list;

            var courseMap = new Dictionary<string, (string Name, string? Code)>();
            if (resElem.TryGetProperty("lessonList", out var lessonArr) && lessonArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in lessonArr.EnumerateArray())
                {
                    var id = item.TryGetProperty("id", out var idElem) ? idElem.ToString() : "";
                    var name = item.TryGetProperty("courseName", out var nameElem) ? nameElem.GetString() ?? "未命名课程" : "未命名课程";
                    var code = item.TryGetProperty("code", out var codeElem) ? codeElem.GetString() : null;
                    if (!string.IsNullOrEmpty(id))
                    {
                        courseMap[id] = (name, code);
                    }
                }
            }

            if (resElem.TryGetProperty("scheduleList", out var schedArr) && schedArr.ValueKind == JsonValueKind.Array)
            {
                int idx = 0;
                foreach (var slot in schedArr.EnumerateArray())
                {
                    int lId = slot.TryGetProperty("lessonId", out var lidElem) && lidElem.ValueKind == JsonValueKind.Number && lidElem.TryGetInt32(out var lidVal) ? lidVal : 0;
                    string lIdStr = lId.ToString();
                    var courseInfo = courseMap.TryGetValue(lIdStr, out var cVal) ? cVal : ($"课程 {lId}", null);

                    string? teacher = slot.TryGetProperty("personName", out var pElem) ? pElem.GetString() : null;
                    string? room = null;
                    if (slot.TryGetProperty("room", out var roomElem) && roomElem.ValueKind == JsonValueKind.Object &&
                        roomElem.TryGetProperty("nameZh", out var rnz))
                    {
                        room = rnz.GetString();
                    }

                    int? weekIndex = slot.TryGetProperty("weekIndex", out var wiElem) && wiElem.ValueKind == JsonValueKind.Number && wiElem.TryGetInt32(out var wiVal) ? wiVal : null;
                    int weekday = slot.TryGetProperty("weekday", out var wdElem) && wdElem.ValueKind == JsonValueKind.Number && wdElem.TryGetInt32(out var wdVal) ? wdVal : 1;
                    int startTime = slot.TryGetProperty("startTime", out var stElem) && stElem.ValueKind == JsonValueKind.Number && stElem.TryGetInt32(out var stVal) ? stVal : 800;
                    int endTime = slot.TryGetProperty("endTime", out var etElem) && etElem.ValueKind == JsonValueKind.Number && etElem.TryGetInt32(out var etVal) ? etVal : 940;
                    string dateStr = slot.TryGetProperty("date", out var dtElem) ? dtElem.GetString() ?? "" : "";

                    list.Add(new CourseLesson
                    {
                        Id = $"{lId}-{dateStr}-{startTime}-{idx++}",
                        LessonId = lId,
                        CourseName = courseInfo.Name,
                        CourseCode = courseInfo.Code,
                        Teacher = teacher,
                        Classroom = room,
                        DateString = dateStr,
                        StartTime = startTime,
                        EndTime = endTime,
                        WeekIndex = weekIndex,
                        Weekday = weekday,
                        StartUnit = CourseLesson.CalculateStartUnit(startTime),
                        EndUnit = CourseLesson.CalculateEndUnit(endTime, CourseLesson.CalculateStartUnit(startTime))
                    });
                }
            }

            CourseLesson.EnrichLessons(list);
        }
        catch { }
        return list;
    }

    private void SaveCache()
    {
        try
        {
            if (CurrentSchedule == null) return;
            var json = JsonSerializer.Serialize(CurrentSchedule, new JsonSerializerOptions { WriteIndented = true });
            AtomicFile.WriteAllText(_cacheFile, json, Encoding.UTF8);
            AccountScope.Stamp(_cacheFile);
        }
        catch { }
    }

    private void LoadCache()
    {
        try
        {
            // 归属校验：切号后不得加载上一账号的课表
            if (!AccountScope.IsOwnedByCurrentAccount(_cacheFile))
                return;

            if (File.Exists(_cacheFile))
            {
                var json = File.ReadAllText(_cacheFile, Encoding.UTF8);
                var cached = JsonSerializer.Deserialize<CourseScheduleData>(json);

                // 学号校验：缓存学号与当前设置不一致时视为脏数据（占位值 178506 不参与比对）
                var currentStudentId = (SettingsManager.Shared.CourseStudentId ?? string.Empty).Trim();
                var cachedStudentId = (cached?.StudentId ?? string.Empty).Trim();
                if (cached != null &&
                    cachedStudentId.Length > 0 && cachedStudentId != "178506" &&
                    currentStudentId.Length > 0 && currentStudentId != "178506" &&
                    !string.Equals(cachedStudentId, currentStudentId, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                CurrentSchedule = cached;
                if (CurrentSchedule?.Lessons != null && CurrentSchedule.Lessons.Count > 0)
                {
                    CourseLesson.EnrichLessons(CurrentSchedule.Lessons);
                }
            }
        }
        catch { }
    }

    public async Task<string?> DiscoverStudentIdAsync(string cookie)
    {
        try
        {
            var cleanCookie = cookie.Contains("SESSION=", StringComparison.OrdinalIgnoreCase) ? cookie : $"SESSION={cookie}";
            using var tableReq = new HttpRequestMessage(HttpMethod.Get, "http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table");
            tableReq.Headers.TryAddWithoutValidation("Cookie", cleanCookie);
            tableReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            using var tableRes = await _client.SendAsync(tableReq);
            var finalUrl = tableRes.RequestMessage?.RequestUri?.ToString() ?? string.Empty;
            if (finalUrl.Contains("/login", StringComparison.OrdinalIgnoreCase)
                || finalUrl.Contains("cas.hfut.edu.cn", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            if (tableRes.IsSuccessStatusCode)
            {
                var html = await tableRes.Content.ReadAsStringAsync();
                var m = Regex.Match(finalUrl, @"/for-std/course-table/info/(\d+)");
                if (!m.Success) m = Regex.Match(html, @"/for-std/course-table/info/(\d+)");
                if (!m.Success) m = Regex.Match(html, @"var\s+studentId\s*=\s*(\d+)");
                if (!m.Success) m = Regex.Match(html, @"/for-std/course-table/get-data\?.*dataId=(\d+)");
                if (m.Success)
                {
                    var stdId = m.Groups[1].Value;
                    SettingsManager.Shared.CourseStudentId = stdId;
                    SettingsManager.Shared.Save();
                    return stdId;
                }
            }
        }
        catch { }
        return null;
    }
}

#endregion

#region 2. 教务与培养方案服务 AcademicService

public sealed class AcademicService
{
    public static AcademicService Shared { get; } = new();

    private const string UniAppBaseUrl = "https://jwglapp.hfut.edu.cn";
    private const string EamsBaseUrl = "http://jxglstu.hfut.edu.cn/eams5-student";

    public AcademicDataSnapshot? LatestData { get; private set; }

    private readonly object _notificationLock = new();
    public int UnreadGradeCount
    {
        get
        {
            lock (_notificationLock)
            {
                return SettingsManager.Shared.UnreadGradeIds.Count;
            }
        }
    }

    private readonly string _cacheFile;
    private readonly HttpClient _client;
    private Timer? _timer;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly object _generationLock = new();
    private int _requestGeneration;

    private AcademicService()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _cacheFile = Path.Combine(appData, "academic_data.json");

        var handler = new HttpClientHandler
        {
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        _client = new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(25) };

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
        Task.Delay(5000).ContinueWith(_ => SyncAll(silent: true));
        RescheduleMonitoringTimer();
    }

    private void RescheduleMonitoringTimer()
    {
        _timer?.Dispose();
        var intervalMs = (int)Math.Round(Math.Max(60.0, PowerSaver.AcademicInterval(SettingsManager.IsOnBatteryPower())) * 1000.0);
        _timer = new Timer(_ => SyncAll(silent: true), null, intervalMs, intervalMs);
    }

    public void StopMonitoring()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void ClearCache()
    {
        CancelPendingRequests();
        LatestData = null;
        AccountScope.Clear(_cacheFile);
        lock (_notificationLock)
        {
            SettingsManager.Shared.NotifiedGradeIds.Clear();
            SettingsManager.Shared.UnreadGradeIds.Clear();
            SettingsManager.Shared.NotifiedExamIds.Clear();
            SettingsManager.Shared.Save();
        }
        AppEvents.RaiseAcademicDataUpdated();
    }

    /// <summary>
    /// 账号切换或清空缓存时调用：让在途的教务同步失效，防止旧账号成绩写入新账号
    /// </summary>
    public void CancelPendingRequests()
    {
        lock (_generationLock)
        {
            _requestGeneration++;
        }
    }

    private int BeginRequestGeneration()
    {
        lock (_generationLock)
        {
            return _requestGeneration;
        }
    }

    private bool IsCurrentGeneration(int generation)
    {
        lock (_generationLock)
        {
            return generation == _requestGeneration;
        }
    }

    public void MarkAllGradesAsRead()
    {
        lock (_notificationLock)
        {
            SettingsManager.Shared.UnreadGradeIds.Clear();
            SettingsManager.Shared.Save();
        }
        AppEvents.RaiseAcademicDataUpdated();
    }

    public void SyncAll(bool silent, Action<bool>? callback = null)
    {
        int generation = BeginRequestGeneration();
        Task.Run(async () =>
        {
            if (!await _syncLock.WaitAsync(0))
            {
                callback?.Invoke(false);
                return;
            }

            try
            {
                // 通道 1：合工大教务移动端 (UniApp JWT 主源)
                var uniAppTask = FetchFromUniAppAsync();

                // 通道 2：树维教务系统网页端 (jxglstu EAMS 5.0 辅源)
                var eamsWebTask = FetchFromEamsWebAsync();

                // 通道 3：学生一张表 (oneform.hfut.edu.cn 专业排名与学年绩点排名)
                var rankTask = OneFormRankService.FetchAsync();

                await Task.WhenAll(uniAppTask, eamsWebTask);

                var (uniGrades, uniExams) = await uniAppTask;
                var (webGrades, webExams, webProgram, webBooks, webSurveys) = await eamsWebTask;

                // 双源合并成绩与考试
                var mergedGrades = MergeGrades(uniGrades, webGrades);
                var mergedExams = MergeExams(uniExams, webExams);

                var prevSnapshot = LatestData;

                // 排名取不到时回退到上次同步结果，避免整列变空
                OneFormRankPayload? rankPayload = null;
                try { rankPayload = await rankTask; } catch { rankPayload = null; }

                var previousRanks = prevSnapshot?.AllGrades
                    .Where(g => !string.IsNullOrEmpty(g.MajorRank))
                    .GroupBy(g => g.Id, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First().MajorRank, StringComparer.Ordinal)
                    ?? new Dictionary<string, string>(StringComparer.Ordinal);
                OneFormRankService.ApplyRanks(rankPayload, mergedGrades, previousRanks);

                // 若网络完全无响应且已有旧缓存，保留旧缓存
                if (mergedGrades.Count == 0 && mergedExams.Count == 0 && webProgram == null && webBooks.Count == 0)
                {
                    if (prevSnapshot != null && prevSnapshot.AllGrades.Count > 0)
                    {
                        bool hasAuthError = !string.IsNullOrEmpty(EmptyClassroomService.Shared.LastAuthError);
                        // 教务授权失效时给出明确原因，而不是静默保留旧数据让人以为已是最新
                        if (hasAuthError)
                        {
                            prevSnapshot.LastErrorMessage = EmptyClassroomService.Shared.LastAuthError;
                            AppEvents.RaiseAcademicDataUpdated();
                        }
                        callback?.Invoke(!hasAuthError);
                        return;
                    }
                }

                var studentId = SettingsManager.Shared.CourseStudentId;
                if (string.IsNullOrEmpty(studentId)) studentId = SettingsManager.Shared.PortalUsername;
                if (string.IsNullOrEmpty(studentId)) studentId = string.Empty;

                var newSnapshot = new AcademicDataSnapshot
                {
                    StudentId = studentId,
                    AllGrades = mergedGrades.Count > 0 ? mergedGrades : (prevSnapshot?.AllGrades ?? new()),
                    Exams = mergedExams.Count > 0 ? mergedExams : (prevSnapshot?.Exams ?? new()),
                    ProgramCompletion = webProgram ?? prevSnapshot?.ProgramCompletion,
                    Textbooks = webBooks.Count > 0 ? webBooks : (prevSnapshot?.Textbooks ?? new()),
                    Surveys = webSurveys.Count > 0 ? webSurveys : (prevSnapshot?.Surveys ?? new()),
                    YearGpaRanks = rankPayload?.YearRanks.Count > 0
                        ? rankPayload.YearRanks
                        : (prevSnapshot?.YearGpaRanks ?? new()),
                    LastGradesSyncTime = CourseCalendarHelper.BeijingNow,
                    LastExamsSyncTime = CourseCalendarHelper.BeijingNow
                };

                // 迟到响应保护：切号/清空缓存后不得写入通知状态或写回数据
                if (!IsCurrentGeneration(generation))
                {
                    callback?.Invoke(false);
                    return;
                }

                // 出分与新考试安排静默检测
                CheckNewGradesNotification(newSnapshot.AllGrades);
                CheckNewExamsNotification(newSnapshot.Exams, prevSnapshot);

                LatestData = newSnapshot;
                SaveCache();
                AppEvents.RaiseAcademicDataUpdated();
                callback?.Invoke(true);
            }
            catch (Exception ex)
            {
                if (LatestData != null) LatestData.LastErrorMessage = ex.Message;
                callback?.Invoke(false);
            }
            finally
            {
                _syncLock.Release();
            }
        });
    }

    // MARK: - 通道 1：UniApp 移动端数据拉取

    private async Task<(List<GradeItem> Grades, List<ExamItem> Exams)> FetchFromUniAppAsync()
    {
        var token = await EmptyClassroomService.Shared.EnsureValidTokenAsync(forceRelogin: false);
        if (string.IsNullOrEmpty(token))
        {
            return (new(), new());
        }

        var (grades, exams, needRetry) = await RequestUniAppDataAsync(token);
        if (needRetry)
        {
            var newToken = await EmptyClassroomService.Shared.EnsureValidTokenAsync(forceRelogin: true);
            if (!string.IsNullOrEmpty(newToken))
            {
                var retried = await RequestUniAppDataAsync(newToken);
                return (retried.Grades, retried.Exams);
            }
        }

        return (grades, exams);
    }

    private async Task<(List<GradeItem> Grades, List<ExamItem> Exams, bool NeedRetry)> RequestUniAppDataAsync(string token)
    {
        var grades = new List<GradeItem>();
        var exams = new List<ExamItem>();
        bool needRetry = false;

        // 1. 请求成绩单
        try
        {
            var gradesUrl = $"{UniAppBaseUrl}/eams-micro-server/api/v1/grade/student/grades";
            using var req = new HttpRequestMessage(HttpMethod.Get, gradesUrl);
            req.Headers.TryAddWithoutValidation("Authorization", token);

            using var res = await _client.SendAsync(req);
            if (res.StatusCode == HttpStatusCode.Unauthorized || res.StatusCode == HttpStatusCode.Forbidden)
            {
                needRetry = true;
            }
            else if (res.IsSuccessStatusCode)
            {
                var json = await res.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in dataArr.EnumerateArray())
                    {
                        var cName = item.TryGetProperty("courseNameZh", out var cn) ? cn.GetString() ?? "" : "";
                        if (string.IsNullOrWhiteSpace(cName)) continue;

                        var cCode = item.TryGetProperty("courseCode", out var cc) ? cc.GetString() ?? "" : "";
                        var lCode = item.TryGetProperty("lessonCode", out var lc) ? lc.GetString() ?? "" : "";
                        double credits = item.TryGetProperty("credits", out var cd) && cd.ValueKind == JsonValueKind.Number ? cd.GetDouble() : 0.0;
                        double? gp = item.TryGetProperty("gp", out var gpProp) && gpProp.ValueKind == JsonValueKind.Number ? gpProp.GetDouble() : null;
                        var finalGrade = item.TryGetProperty("finalGrade", out var fg) ? fg.GetString() ?? "--" : "--";
                        bool passed = !item.TryGetProperty("passed", out var ps) || ps.ValueKind != JsonValueKind.False;

                        var termName = "未知学期";
                        int? semId = null;
                        if (item.TryGetProperty("semester", out var semObj))
                        {
                            if (semObj.TryGetProperty("nameZh", out var nz)) termName = nz.GetString() ?? termName;
                            else if (semObj.TryGetProperty("name", out var n)) termName = n.GetString() ?? termName;
                            if (semObj.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.Number && idProp.TryGetInt32(out var idVal)) semId = idVal;
                        }

                        grades.Add(new GradeItem
                        {
                            Id = $"{termName}|{cCode}|{cName}",
                            TermName = termName,
                            SemesterId = semId,
                            CourseName = cName,
                            CourseCode = cCode,
                            LessonCode = lCode,
                            Credits = credits,
                            Gpa = gp,
                            ScoreText = finalGrade
                        });
                    }
                }
            }
        }
        catch { }

        // 2. 请求考试安排
        try
        {
            var examsUrl = $"{UniAppBaseUrl}/eams-micro-server/api/v1/exam/student/exam";
            using var req = new HttpRequestMessage(HttpMethod.Get, examsUrl);
            req.Headers.TryAddWithoutValidation("Authorization", token);

            using var res = await _client.SendAsync(req);
            if (res.StatusCode == HttpStatusCode.Unauthorized || res.StatusCode == HttpStatusCode.Forbidden)
            {
                needRetry = true;
            }
            else if (res.IsSuccessStatusCode)
            {
                var json = await res.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in dataArr.EnumerateArray())
                    {
                        var cName = item.TryGetProperty("courseNameZh", out var cn) ? cn.GetString()?.Trim() ?? "" : "";
                        if (string.IsNullOrEmpty(cName)) continue;

                        var cCode = item.TryGetProperty("courseCode", out var cc) ? cc.GetString() : null;
                        var examDate = item.TryGetProperty("examDate", out var ed) ? ed.GetString()?.Trim() ?? "" : "";
                        int startInt = item.TryGetProperty("startTime", out var st) && st.ValueKind == JsonValueKind.Number && st.TryGetInt32(out var stVal) ? stVal : 0;
                        int endInt = item.TryGetProperty("endTime", out var et) && et.ValueKind == JsonValueKind.Number && et.TryGetInt32(out var etVal) ? etVal : 0;

                        // 与 macOS 一致：时间戳缺失或越界（非 HHmm 且不在合理时段）时整条跳过，
                        // 否则会产出 "00:00~00:00" 这种假记录，还会污染新考试通知的去重集合。
                        if (!IsValidExamTimeValue(startInt) || !IsValidExamTimeValue(endInt) || endInt < startInt)
                        {
                            continue;
                        }

                        var startStr = $"{startInt / 100:D2}:{startInt % 100:D2}";
                        var endStr = $"{endInt / 100:D2}:{endInt % 100:D2}";
                        var dtStr = $"{examDate} {startStr}~{endStr}";

                        var place = item.TryGetProperty("place", out var pl) ? pl.GetString()?.Trim() : null;
                        var examType = "期末考试";
                        if (item.TryGetProperty("examType", out var typeObj))
                        {
                            if (typeObj.TryGetProperty("nameZh", out var tn)) examType = tn.GetString() ?? examType;
                        }

                        exams.Add(new ExamItem
                        {
                            Id = $"{cName}|{dtStr}",
                            CourseName = cName,
                            CourseCode = cCode,
                            DateTimeString = dtStr,
                            DateString = examDate,
                            StartTimeString = startStr,
                            EndTimeString = endStr,
                            Place = place,
                            ExamType = examType
                        });
                    }
                }
            }
        }
        catch { }

        return (grades, exams, needRetry);
    }

    // MARK: - 通道 2：树维 EAMS 网页端数据拉取（含会话过期自动换票重试）

    private sealed class EamsWebBundle
    {
        public List<GradeItem> Grades { get; init; } = new();
        public List<ExamItem> Exams { get; init; } = new();
        public ProgramCompletionSummary? Program { get; init; }
        public List<CourseTextbookItem> Books { get; init; } = new();
        public List<LessonSurveyItem> Surveys { get; init; } = new();
        public bool SessionExpired { get; init; }
    }

    private static HttpClient CreateNoRedirectEamsClient()
    {
        var handler = new HttpClientHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        return new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(25) };
    }

    private static readonly Lazy<HttpClient> EamsNoRedirectClient = new(CreateNoRedirectEamsClient);

    private static string NormalizeEamsCookieHeader(string rawCookie)
    {
        var trimmed = (rawCookie ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed)) return string.Empty;
        return trimmed.Contains("SESSION=", StringComparison.OrdinalIgnoreCase) ? trimmed : $"SESSION={trimmed}";
    }

    private static async Task<(string? Body, bool SessionExpired)> SendEamsGetAsync(string url, string cookieHeader)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            using var res = await EamsNoRedirectClient.Value.SendAsync(req).ConfigureAwait(false);
            int code = (int)res.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308)
            {
                var loc = res.Headers.Location?.ToString() ?? string.Empty;
                if (loc.Contains("/login", StringComparison.OrdinalIgnoreCase)
                    || loc.Contains("cas.hfut.edu.cn", StringComparison.OrdinalIgnoreCase)
                    || loc.Contains("neusoft-sso", StringComparison.OrdinalIgnoreCase))
                {
                    return (null, true);
                }
                return (null, true);
            }
            if (code is 401 or 403)
                return (null, true);
            if (!res.IsSuccessStatusCode)
                return (null, false);

            var body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (body.Contains("/login", StringComparison.OrdinalIgnoreCase)
                && (body.Contains("name=\"password\"", StringComparison.OrdinalIgnoreCase)
                    || body.Contains("id=\"fm1\"", StringComparison.OrdinalIgnoreCase)))
            {
                return (null, true);
            }
            return (body, false);
        }
        catch
        {
            return (null, false);
        }
    }

    private async Task<(List<GradeItem> Grades, List<ExamItem> Exams, ProgramCompletionSummary? Program, List<CourseTextbookItem> Books, List<LessonSurveyItem> Surveys)> FetchFromEamsWebAsync()
    {
        try
        {
            var cookie = await CourseScheduleService.Shared.EnsureSessionAsync().ConfigureAwait(false);
            var stdId = (SettingsManager.Shared.CourseStudentId ?? string.Empty).Trim();
            var tgc = CampusDiagnosticsRunner.NormalizeTgcValue(SettingsManager.Shared.CasTgcCookie);

            if ((string.IsNullOrEmpty(cookie) || string.IsNullOrEmpty(stdId) || stdId == "178506") && !string.IsNullOrEmpty(tgc))
            {
                cookie = await CourseScheduleService.Shared.ExchangeCasTicketForEamsSessionAsync(tgc, triggerBackgroundSync: false).ConfigureAwait(false);
                stdId = (SettingsManager.Shared.CourseStudentId ?? string.Empty).Trim();
            }

            if (string.IsNullOrEmpty(cookie))
                return (new(), new(), null, new(), new());

            if (string.IsNullOrEmpty(stdId) || stdId == "178506")
            {
                stdId = await CourseScheduleService.Shared.DiscoverStudentIdAsync(cookie).ConfigureAwait(false) ?? stdId;
            }
            if (string.IsNullOrEmpty(stdId))
                return (new(), new(), null, new(), new());

            var bundle = await RequestEamsWebBundleAsync(cookie, stdId).ConfigureAwait(false);

            bool allEmpty = bundle.Grades.Count == 0 && bundle.Exams.Count == 0
                && bundle.Program == null && bundle.Books.Count == 0 && bundle.Surveys.Count == 0;
            if ((bundle.SessionExpired || allEmpty) && !string.IsNullOrEmpty(tgc))
            {
                var freshCookie = await CourseScheduleService.Shared.ExchangeCasTicketForEamsSessionAsync(tgc, triggerBackgroundSync: false).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(freshCookie))
                {
                    var freshStd = (SettingsManager.Shared.CourseStudentId ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(freshStd) || freshStd == "178506")
                        freshStd = await CourseScheduleService.Shared.DiscoverStudentIdAsync(freshCookie).ConfigureAwait(false) ?? stdId;
                    if (!string.IsNullOrEmpty(freshStd))
                        bundle = await RequestEamsWebBundleAsync(freshCookie, freshStd).ConfigureAwait(false);
                }
            }

            return (bundle.Grades, bundle.Exams, bundle.Program, bundle.Books, bundle.Surveys);
        }
        catch
        {
            return (new(), new(), null, new(), new());
        }
    }

    private async Task<EamsWebBundle> RequestEamsWebBundleAsync(string cookie, string stdId)
    {
        var cookieHeader = NormalizeEamsCookieHeader(cookie);
        var semId = (SettingsManager.Shared.CourseSemesterId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(semId)) semId = CourseCalendarHelper.InferSemesterId().ToString();
        var bizId = (SettingsManager.Shared.CourseBizTypeId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(bizId) || bizId == "2") bizId = "23";

        var gTask = FetchGradesHtmlAsync(cookieHeader, stdId);
        var eTask = FetchExamsHtmlAsync(cookieHeader, stdId);
        var pTask = FetchProgramCompletionAsync(cookieHeader, stdId);
        var bTask = FetchTextbooksAsync(cookieHeader, semId, bizId, stdId);
        var sTask = FetchSurveysAsync(cookieHeader, semId, stdId);

        await Task.WhenAll(gTask, eTask, pTask, bTask, sTask).ConfigureAwait(false);

        var (grades, gExp) = await gTask;
        var (exams, eExp) = await eTask;
        var (program, pExp) = await pTask;
        var (books, bExp) = await bTask;
        var (surveys, sExp) = await sTask;

        return new EamsWebBundle
        {
            Grades = grades,
            Exams = exams,
            Program = program,
            Books = books,
            Surveys = surveys,
            SessionExpired = gExp || eExp || pExp || bExp || sExp
        };
    }

    // MARK: - 数据合并算法

    private static List<GradeItem> MergeGrades(List<GradeItem> primary, List<GradeItem> secondary)
    {
        var cleanPrimary = SanitizeGrades(primary);
        var cleanSecondary = SanitizeGrades(secondary);
        if (cleanPrimary.Count == 0) return cleanSecondary;
        if (cleanSecondary.Count == 0) return cleanPrimary;

        var result = new List<GradeItem>(cleanPrimary);
        var existingKeys = new HashSet<string>(cleanPrimary.Select(g => $"{g.TermName}|{g.CourseName}"));

        foreach (var sec in cleanSecondary)
        {
            var key = $"{sec.TermName}|{sec.CourseName}";
            if (!existingKeys.Contains(key))
            {
                result.Add(sec);
                existingKeys.Add(key);
            }
        }

        // 按学期降序排序
        return SanitizeGrades(result);
    }

    public static bool IsValidSemesterName(string? termName)
    {
        var trimmed = (termName ?? string.Empty).Trim();
        if (trimmed.Length == 0) return false;
        return trimmed.Contains("学年", StringComparison.Ordinal)
            || trimmed.Contains("学期", StringComparison.Ordinal)
            || Regex.IsMatch(trimmed, @"\d{4}-\d{4}");
    }

    /// <summary>
    /// 清洗历史脏成绩记录（过滤旧版 ParseGradesHtml 将课程名误写入 TermName 的脏数据），
    /// 并按 TermName|CourseName 去重，优先保留带 SemesterId 或 MajorRank 的更完整记录。
    /// </summary>
    public static List<GradeItem> SanitizeGrades(List<GradeItem> grades)
    {
        if (grades == null || grades.Count == 0) return new List<GradeItem>();

        var valid = grades.Where(g => IsValidSemesterName(g.TermName)).ToList();
        var source = valid.Count > 0 ? valid : grades;

        var byKey = new Dictionary<string, GradeItem>(StringComparer.Ordinal);
        foreach (var g in source)
        {
            var key = $"{g.TermName}|{g.CourseName}";
            if (!byKey.TryGetValue(key, out var existing))
            {
                byKey[key] = g;
                continue;
            }
            int existingScore = (existing.SemesterId.HasValue ? 2 : 0) + (!string.IsNullOrEmpty(existing.MajorRank) ? 1 : 0);
            int candidateScore = (g.SemesterId.HasValue ? 2 : 0) + (!string.IsNullOrEmpty(g.MajorRank) ? 1 : 0);
            if (candidateScore > existingScore)
            {
                byKey[key] = g;
            }
        }

        return byKey.Values
            .OrderByDescending(g => g.SemesterId ?? 0)
            .ThenByDescending(g => g.TermName, StringComparer.Ordinal)
            .ToList();
    }

    private static List<ExamItem> MergeExams(List<ExamItem> uniExams, List<ExamItem> webExams)
    {
        if (uniExams.Count == 0) return webExams;
        if (webExams.Count == 0) return uniExams;

        var result = new List<ExamItem>(uniExams);

        // 如果 Web 端有具体的座位号，补充进结果
        foreach (var item in result)
        {
            var match = webExams.FirstOrDefault(w => w.CourseName == item.CourseName && w.DateString == item.DateString);
            if (match != null && !string.IsNullOrEmpty(match.SeatNumber))
            {
                item.SeatNumber = match.SeatNumber;
            }
            if (match != null && string.IsNullOrEmpty(item.Place) && !string.IsNullOrEmpty(match.Place))
            {
                item.Place = match.Place;
            }
        }

        // 补充 UniApp 未包含的 Web 端排考
        var existingNames = new HashSet<string>(result.Select(e => $"{e.CourseName}_{e.DateString}"));
        foreach (var w in webExams)
        {
            var key = $"{w.CourseName}_{w.DateString}";
            if (!existingNames.Contains(key))
            {
                result.Add(w);
                existingNames.Add(key);
            }
        }

        return result.OrderBy(e => e.DateString).ThenBy(e => e.StartTimeString).ToList();
    }

    private void CheckNewGradesNotification(List<GradeItem> grades)
    {
        var newOnes = new List<GradeItem>();
        lock (_notificationLock)
        {
            var notified = SettingsManager.Shared.NotifiedGradeIds;
            var unread = SettingsManager.Shared.UnreadGradeIds;

            // 首次安装/首次同步全部历史学期成绩时，直接标记为已知，不逐门轰炸
            if (notified.Count == 0 && grades.Count > 0)
            {
                SettingsManager.Shared.NotifiedGradeIds = new HashSet<string>(grades.Select(g => g.Id));
                SettingsManager.Shared.Save();
                return;
            }

            foreach (var g in grades)
            {
                if (notified.Add(g.Id))
                {
                    unread.Add(g.Id);
                    newOnes.Add(g);
                }
            }

            if (newOnes.Count > 0)
            {
                SettingsManager.Shared.NotifiedGradeIds = notified;
                SettingsManager.Shared.UnreadGradeIds = unread;
                SettingsManager.Shared.Save();
            }
        }

        if (newOnes.Count > 0)
        {
            // 发送系统通知（若开启隐藏具体分数，则只提示有新科目出分）
            if (SettingsManager.Shared.HideScoreInNotification)
            {
                NotificationHelper.Send("教务成绩更新提醒", $"检测到 {newOnes.Count} 门科目最新出分，请点击面板查看详情。");
            }
            else
            {
                var names = string.Join("、", newOnes.Take(3).Select(g => $"{g.CourseName} ({g.ScoreText})"));
                NotificationHelper.Send("教务新出分提醒", $"{names} 已录入系统。");
            }
        }
    }

    /// <summary>
    /// 检测新发布的考试安排并提醒（与 macOS detectAndNotifyNewExams 等价）：
    /// 首次全量同步只登记不打扰；已结束的旧考试不再弹窗。
    /// </summary>
    private void CheckNewExamsNotification(List<ExamItem> exams, AcademicDataSnapshot? previous)
    {
        if (exams.Count == 0) return;

        var newOnes = new List<ExamItem>();
        lock (_notificationLock)
        {
            var notified = SettingsManager.Shared.NotifiedExamIds;

            if (notified.Count == 0 && previous == null)
            {
                SettingsManager.Shared.NotifiedExamIds = new HashSet<string>(exams.Select(e => e.Id));
                SettingsManager.Shared.Save();
                return;
            }

            foreach (var exam in exams)
            {
                if (notified.Add(exam.Id))
                {
                    newOnes.Add(exam);
                }
            }

            if (newOnes.Count == 0) return;

            SettingsManager.Shared.NotifiedExamIds = notified;
            SettingsManager.Shared.Save();
        }

        var now = CourseCalendarHelper.BeijingNow;
        var upcoming = newOnes
            .Where(e => !e.IsFinished(now))
            .OrderBy(e => e.ExamStartDate ?? DateTime.MaxValue)
            .ToList();
        if (upcoming.Count == 0) return;

        if (upcoming.Count == 1)
        {
            var exam = upcoming[0];
            NotificationHelper.Send(
                $"📅 发现新的考试安排 · 《{exam.CourseName}》",
                $"{exam.DateTimeString} · {exam.CountdownBadgeText(now)} · 考场：{exam.DisplayLocation}");
        }
        else
        {
            var preview = string.Join("、", upcoming.Take(3).Select(e => $"《{e.CourseName}》{e.CountdownBadgeText(now)}"));
            NotificationHelper.Send(
                $"📅 发现 {upcoming.Count} 门新的考试安排",
                $"{preview}，点击「考试与成绩」查看全部安排。");
        }

        // 与 macOS 一致：除托盘通知外再弹出桌面提醒（静默后台同步时也不至于漏掉）
        NewExamsAlertDialog.Show(upcoming, now);
    }

    public void ApplyWebGradeAndExamHtml(string? gradeHtml, string? examHtml)
    {
        try
        {
            // null = 页面不是成绩表/考试表，此时保留旧值；空列表 = 页面正常但确实没有记录
            var webGrades = !string.IsNullOrWhiteSpace(gradeHtml) ? ParseGradesHtml(gradeHtml) : null;
            var webExams = !string.IsNullOrWhiteSpace(examHtml) ? ParseExamsHtml(examHtml) : null;

            if ((webGrades == null || webGrades.Count == 0) && (webExams == null || webExams.Count == 0)) return;

            var prevSnapshot = LatestData;
            var mergedGrades = webGrades != null && webGrades.Count > 0
                ? MergeGrades(prevSnapshot?.AllGrades ?? new(), webGrades)
                : SanitizeGrades(prevSnapshot?.AllGrades ?? new());
            var mergedExams = webExams != null && webExams.Count > 0
                ? MergeExams(prevSnapshot?.Exams ?? new(), webExams)
                : (prevSnapshot?.Exams ?? new());

            var studentId = SettingsManager.Shared.CourseStudentId;
            if (string.IsNullOrEmpty(studentId)) studentId = SettingsManager.Shared.PortalUsername;
            if (string.IsNullOrEmpty(studentId)) studentId = string.Empty;

            var newSnapshot = new AcademicDataSnapshot
            {
                StudentId = studentId,
                AllGrades = mergedGrades,
                Exams = mergedExams,
                ProgramCompletion = prevSnapshot?.ProgramCompletion,
                Textbooks = prevSnapshot?.Textbooks ?? new(),
                Surveys = prevSnapshot?.Surveys ?? new(),
                YearGpaRanks = prevSnapshot?.YearGpaRanks ?? new(),
                LastGradesSyncTime = CourseCalendarHelper.BeijingNow,
                LastExamsSyncTime = CourseCalendarHelper.BeijingNow
            };

            CheckNewGradesNotification(newSnapshot.AllGrades);
            CheckNewExamsNotification(newSnapshot.Exams, prevSnapshot);
            LatestData = newSnapshot;
            SaveCache();
            AppEvents.RaiseAcademicDataUpdated();
        }
        catch { }
    }

    /// <summary>
    /// 考试时间戳合法性：必须是 HHmm 形式且落在 00:00~23:59（与 macOS isValidExamTimeValue 等价）。
    /// 上游常见脏数据是 0 / 80000 / null，直接格式化会产出 "00:00"、"800:00" 这类假时间。
    /// </summary>
    private static bool IsValidExamTimeValue(int value)
    {
        if (value < 0) return false;
        var hour = value / 100;
        var minute = value % 100;
        return hour >= 0 && hour < 24 && minute >= 0 && minute < 60;
    }

    /// <summary>
    /// 1:1 复刻 macOS AcademicService.parseEamsGradeHTML：
    /// 按 &lt;h3&gt;学期名&lt;/h3&gt; ... &lt;table class="student-grade-table..."&gt; 分块提取成绩。
    /// 返回 null 表示「页面不是成绩表」（登录失效页、错误页、改版页），避免用空结果覆盖已有成绩。
    /// </summary>
    public static List<GradeItem>? ParseGradesHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        bool hasGradeTable = Regex.IsMatch(html, @"<table\b[^>]*\bstudent-grade-table\b", RegexOptions.IgnoreCase);
        if (!hasGradeTable) return null;

        var list = new List<GradeItem>();
        try
        {
            var blockMatches = Regex.Matches(
                html,
                @"<h3>\s*([^<]+?)\s*</h3>[\s\S]*?<table[^>]*student-grade-table[^>]*>([\s\S]*?)</table>",
                RegexOptions.IgnoreCase);

            foreach (Match block in blockMatches)
            {
                var termName = CleanHtml(block.Groups[1].Value);
                if (!IsValidSemesterName(termName)) continue;

                var tableBody = block.Groups[2].Value;
                var trMatches = Regex.Matches(tableBody, @"<tr[^>]*>([\s\S]*?)</tr>", RegexOptions.IgnoreCase);
                foreach (Match tr in trMatches)
                {
                    var tdMatches = Regex.Matches(tr.Groups[1].Value, @"<td[^>]*>([\s\S]*?)</td>", RegexOptions.IgnoreCase);
                    if (tdMatches.Count < 6) continue;

                    var courseName = CleanHtml(tdMatches[0].Groups[1].Value);
                    var courseCode = CleanHtml(tdMatches[1].Groups[1].Value);
                    var lessonCode = CleanHtml(tdMatches[2].Groups[1].Value);
                    double.TryParse(CleanHtml(tdMatches[3].Groups[1].Value), NumberStyles.Float, CultureInfo.InvariantCulture, out double credits);
                    var gpaText = CleanHtml(tdMatches[4].Groups[1].Value);
                    bool hasGpa = double.TryParse(gpaText, NumberStyles.Float, CultureInfo.InvariantCulture, out double gpa);
                    var scoreText = CleanHtml(tdMatches[5].Groups[1].Value);

                    if (string.IsNullOrWhiteSpace(courseName) || courseName == "课程名称") continue;

                    list.Add(new GradeItem
                    {
                        Id = $"{termName}|{courseCode}|{courseName}",
                        TermName = termName,
                        CourseCode = courseCode,
                        LessonCode = lessonCode,
                        CourseName = courseName,
                        Credits = credits,
                        Gpa = hasGpa ? gpa : null,
                        ScoreText = scoreText
                    });
                }
            }
        }
        catch { }
        return list;
    }

    /// <summary>
    /// 解析 EAMS 考试安排页（1:1 对齐 macOS parseEamsExamHTML 5 列格式，并兼容旧版 6 列格式）。
    /// 返回 null 表示页面不是考试表。
    /// </summary>
    public static List<ExamItem>? ParseExamsHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        bool hasExamTable = Regex.IsMatch(html, @"<table\b[^>]*\bid=[""']exams[""']", RegexOptions.IgnoreCase);

        var list = new List<ExamItem>();
        try
        {
            string targetHtml = html;
            var tbodyMatch = Regex.Match(
                html,
                @"<table[^>]*id=[""']exams[""'][^>]*>[\s\S]*?<tbody>([\s\S]*?)</tbody>",
                RegexOptions.IgnoreCase);
            if (tbodyMatch.Success)
                targetHtml = tbodyMatch.Groups[1].Value;

            var trMatches = Regex.Matches(targetHtml, @"<tr[^>]*>([\s\S]*?)</tr>", RegexOptions.IgnoreCase);
            foreach (Match tr in trMatches)
            {
                var tdMatches = Regex.Matches(tr.Groups[1].Value, @"<td[^>]*>([\s\S]*?)</td>", RegexOptions.IgnoreCase);
                if (tdMatches.Count < 3) continue;

                // 优先：EAMS 5.0 / macOS 标准 5 列格式 (课程名 | 日期时间 | 考场 | 教学楼 | 校区)
                var col1 = CleanHtml(tdMatches[1].Groups[1].Value);
                if (Regex.IsMatch(col1, @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}~\d{2}:\d{2}$"))
                {
                    var name = CleanHtml(tdMatches[0].Groups[1].Value);
                    var place = CleanHtml(tdMatches[2].Groups[1].Value);
                    var parts = col1.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (!string.IsNullOrEmpty(name) && parts.Length == 2)
                    {
                        var datePart = parts[0];
                        var times = parts[1].Split('~');
                        list.Add(new ExamItem
                        {
                            Id = $"{name}|{col1}",
                            CourseName = name,
                            ExamType = "教务排考",
                            DateTimeString = col1,
                            DateString = datePart,
                            StartTimeString = times[0],
                            EndTimeString = times.Length > 1 ? times[1] : "",
                            Place = place
                        });
                    }
                    continue;
                }

                // 兼容兜底：旧版 6 列格式
                if (tdMatches.Count >= 6)
                {
                    var name = CleanHtml(tdMatches[1].Groups[1].Value);
                    var type = CleanHtml(tdMatches[2].Groups[1].Value);
                    var dtStr = CleanHtml(tdMatches[3].Groups[1].Value);
                    var place = CleanHtml(tdMatches[4].Groups[1].Value);
                    var seat = CleanHtml(tdMatches[5].Groups[1].Value);

                    if (!string.IsNullOrEmpty(name) && dtStr.Contains('~'))
                    {
                        var parts = dtStr.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        var datePart = parts[0];
                        var times = parts.Length > 1 ? parts[1].Split('~') : new[] { "08:00", "10:00" };

                        list.Add(new ExamItem
                        {
                            Id = $"{name}|{dtStr}",
                            CourseName = name,
                            ExamType = type,
                            DateTimeString = dtStr,
                            DateString = datePart,
                            StartTimeString = times[0],
                            EndTimeString = times.Length > 1 ? times[1] : "",
                            Place = place,
                            SeatNumber = seat
                        });
                    }
                }
            }
        }
        catch { }
        if (list.Count > 0) return list;
        return hasExamTable ? list : null;
    }

    private async Task<(List<GradeItem> Items, bool Expired)> FetchGradesHtmlAsync(string cookie, string stdId)
    {
        var url = $"{EamsBaseUrl}/for-std/grade/sheet/info/{stdId}?semester=";
        var (html, expired) = await SendEamsGetAsync(url, NormalizeEamsCookieHeader(cookie)).ConfigureAwait(false);
        if (expired || string.IsNullOrEmpty(html)) return (new List<GradeItem>(), expired);
        return (ParseGradesHtml(html) ?? new List<GradeItem>(), false);
    }

    private async Task<(List<ExamItem> Items, bool Expired)> FetchExamsHtmlAsync(string cookie, string stdId)
    {
        var url = $"{EamsBaseUrl}/for-std/exam-arrange/info/{stdId}";
        var (html, expired) = await SendEamsGetAsync(url, NormalizeEamsCookieHeader(cookie)).ConfigureAwait(false);
        if (expired || string.IsNullOrEmpty(html)) return (new List<ExamItem>(), expired);
        return (ParseExamsHtml(html) ?? new List<ExamItem>(), false);
    }

    private async Task<(ProgramCompletionSummary? Summary, bool Expired)> FetchProgramCompletionAsync(string cookie, string stdId)
    {
        var url = $"{EamsBaseUrl}/for-std/program-completion-preview/json/{stdId}";
        var (json, expired) = await SendEamsGetAsync(url, NormalizeEamsCookieHeader(cookie)).ConfigureAwait(false);
        if (expired || string.IsNullOrEmpty(json)) return (null, expired);
        return (ParseProgramCompletionJson(json), false);
    }

    public static ProgramCompletionSummary? ParseProgramCompletionJson(string json)
    {
        try
        {
            using var doc = CourseScheduleService.SafeParseJson(json);
            if (doc == null) return null;
            var root = doc.RootElement;
            string progName = "本科专业培养方案";
            string gradeYear = string.Empty;
            if (root.TryGetProperty("program", out var p) && p.ValueKind == JsonValueKind.Object)
            {
                if (p.TryGetProperty("nameZh", out var nz) && nz.ValueKind == JsonValueKind.String)
                    progName = nz.GetString() ?? progName;
                if (p.TryGetProperty("grade", out var gy))
                    gradeYear = gy.ValueKind == JsonValueKind.String ? gy.GetString() ?? "" : gy.ToString();
            }
            string auditDateTime = root.TryGetProperty("auditDateTime", out var ad) && ad.ValueKind == JsonValueKind.String
                ? ad.GetString() ?? "" : "";

            double reqCred = root.TryGetProperty("requireInfo", out var rq) && rq.ValueKind == JsonValueKind.Object
                && rq.TryGetProperty("credits", out var rc) ? ReadJsonDouble(rc) : 0;

            double passCred = 0, takeCred = 0;
            int passCount = 0, takeCount = 0;
            if (root.TryGetProperty("completionSummary", out var cs) && cs.ValueKind == JsonValueKind.Object)
            {
                if (cs.TryGetProperty("passedCredits", out var pc)) passCred = ReadJsonDouble(pc);
                if (cs.TryGetProperty("takingCredits", out var tc)) takeCred = ReadJsonDouble(tc);
                if (cs.TryGetProperty("passedCourseNum", out var pcn) && pcn.TryGetInt32(out int pNum)) passCount = pNum;
                if (cs.TryGetProperty("takingCourseNum", out var tcn) && tcn.TryGetInt32(out int tNum)) takeCount = tNum;
            }

            double outerPass = 0, outerTake = 0;
            if (root.TryGetProperty("outerCompletionSummary", out var ocs) && ocs.ValueKind == JsonValueKind.Object)
            {
                if (ocs.TryGetProperty("passedCredits", out var opc)) outerPass = ReadJsonDouble(opc);
                if (ocs.TryGetProperty("takingCredits", out var otc)) outerTake = ReadJsonDouble(otc);
            }

            var modules = new List<ProgramModuleItem>();
            if (root.TryGetProperty("moduleList", out var ml) && ml.ValueKind == JsonValueKind.Array)
            {
                TraverseModules(ml, 0, modules, string.Empty);
            }

            return new ProgramCompletionSummary
            {
                ProgramName = progName,
                GradeYear = gradeYear,
                AuditDateTime = auditDateTime,
                RequiredCredits = reqCred,
                PassedCredits = passCred,
                TakingCredits = takeCred,
                PassedCourseCount = passCount,
                TakingCourseCount = takeCount,
                OuterPassedCredits = outerPass,
                OuterTakingCredits = outerTake,
                Modules = modules
            };
        }
        catch { return null; }
    }

    private static void TraverseModules(JsonElement arr, int level, List<ProgramModuleItem> list, string parentPath)
    {
        foreach (var mod in arr.EnumerateArray())
        {
            var name = mod.TryGetProperty("nameZh", out var nz) && nz.ValueKind == JsonValueKind.String ? nz.GetString() ?? "课程模块" : "课程模块";
            var path = string.IsNullOrEmpty(parentPath) ? name : $"{parentPath}/{name}";
            double req = mod.TryGetProperty("requireInfo", out var ri) && ri.ValueKind == JsonValueKind.Object
                && ri.TryGetProperty("credits", out var rc) ? ReadJsonDouble(rc) : 0;

            double pass = 0, take = 0;
            int passNum = 0, takeNum = 0;
            if (mod.TryGetProperty("completionSummary", out var cs) && cs.ValueKind == JsonValueKind.Object)
            {
                if (cs.TryGetProperty("passedCredits", out var pc)) pass = ReadJsonDouble(pc);
                if (cs.TryGetProperty("takingCredits", out var tc)) take = ReadJsonDouble(tc);
                if (cs.TryGetProperty("passedCourseNum", out var pcn) && pcn.TryGetInt32(out int pn)) passNum = pn;
                if (cs.TryGetProperty("takingCourseNum", out var tcn) && tcn.TryGetInt32(out int tn)) takeNum = tn;
            }

            var takingNames = new List<string>();
            var unrepairedNames = new List<string>();

            if (mod.TryGetProperty("courseList", out var cl) && cl.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in cl.EnumerateArray())
                {
                    var cName = c.TryGetProperty("nameZh", out var cn) && cn.ValueKind == JsonValueKind.String ? (cn.GetString() ?? "").Trim() : "";
                    if (string.IsNullOrEmpty(cName)) continue;
                    var resType = c.TryGetProperty("resultType", out var rt) && rt.ValueKind == JsonValueKind.String ? rt.GetString() ?? "" : "";
                    double cr = c.TryGetProperty("credits", out var cd) ? ReadJsonDouble(cd) : 0;
                    if (resType == "TAKING") takingNames.Add($"{cName}({cr:G}分)");
                    else if (resType == "UNREPAIRED" && level <= 1) unrepairedNames.Add($"{cName}({cr:G}分)");
                }
            }

            list.Add(new ProgramModuleItem
            {
                Id = path,
                Name = name,
                Level = level,
                RequiredCredits = req,
                PassedCredits = pass,
                TakingCredits = take,
                PassedCourseCount = passNum,
                TakingCourseCount = takeNum,
                TakingCourseNames = takingNames,
                UnrepairedCourseNames = unrepairedNames
            });

            if (mod.TryGetProperty("children", out var ch) && ch.ValueKind == JsonValueKind.Array)
            {
                TraverseModules(ch, level + 1, list, path);
            }
        }
    }

    private async Task<(List<CourseTextbookItem> Items, bool Expired)> FetchTextbooksAsync(string cookie, string semId, string bizId, string stdId)
    {
        var url = $"{EamsBaseUrl}/for-std/lesson-textbook/get-data?bizTypeId={bizId}&semesterId={semId}&dataId={stdId}";
        var (json, expired) = await SendEamsGetAsync(url, NormalizeEamsCookieHeader(cookie)).ConfigureAwait(false);
        if (expired || string.IsNullOrEmpty(json)) return (new List<CourseTextbookItem>(), expired);
        return (ParseTextbooksJson(json), false);
    }

    /// <summary>
    /// 解析 EAMS 5.0 教材清单 JSON（1:1 复刻 macOS AcademicService.parseTextbooksJSON）。
    /// 支持嵌套 lessons[].course + textbookAssignMap[courseId] 真实结构，并保留扁平结构兜底。
    /// </summary>
    public static List<CourseTextbookItem> ParseTextbooksJson(string json)
    {
        var list = new List<CourseTextbookItem>();
        try
        {
            using var doc = CourseScheduleService.SafeParseJson(json);
            if (doc == null || !doc.RootElement.TryGetProperty("lessons", out var lessons) || lessons.ValueKind != JsonValueKind.Array)
                return list;

            JsonElement tbMap = default;
            bool hasTbMap = doc.RootElement.TryGetProperty("textbookAssignMap", out tbMap) && tbMap.ValueKind == JsonValueKind.Object;

            foreach (var l in lessons.EnumerateArray())
            {
                if (l.ValueKind != JsonValueKind.Object) continue;

                // 真实 EAMS 5.0 嵌套结构：lessons[].course
                if (l.TryGetProperty("course", out var course) && course.ValueKind == JsonValueKind.Object)
                {
                    var cName = GetJsonString(course, "nameZh").Trim();
                    if (string.IsNullOrEmpty(cName)) continue;

                    string courseIdStr = string.Empty;
                    if (course.TryGetProperty("id", out var cidProp))
                    {
                        courseIdStr = cidProp.ValueKind == JsonValueKind.Number
                            ? cidProp.GetRawText()
                            : (cidProp.GetString() ?? string.Empty);
                    }

                    var cCode = GetJsonString(course, "code");
                    var lCode = GetJsonString(l, "code");
                    double cred = course.TryGetProperty("credits", out var cr) ? ReadJsonDouble(cr) : 0;

                    var courseType = GetNestedNameZh(course, "courseType");
                    if (string.IsNullOrEmpty(courseType)) courseType = "专业/通识课";

                    var examMode = GetNestedNameZh(l, "examMode");
                    if (string.IsNullOrEmpty(examMode)) examMode = GetNestedNameZh(course, "defaultExamMode");
                    if (string.IsNullOrEmpty(examMode)) examMode = "考试";

                    var dept = GetNestedNameZh(l, "openDepartment");
                    if (string.IsNullOrEmpty(dept)) dept = GetNestedNameZh(course, "defaultOpenDepart");

                    string rawTb = string.Empty;
                    string rawSpecial = string.Empty;
                    if (hasTbMap && !string.IsNullOrEmpty(courseIdStr)
                        && tbMap.TryGetProperty(courseIdStr, out var tbEntry) && tbEntry.ValueKind == JsonValueKind.Object)
                    {
                        rawTb = StripHtml(GetJsonString(tbEntry, "textbook"));
                        rawSpecial = StripHtml(GetJsonString(tbEntry, "specialTextbook"));
                    }

                    string rawSched = string.Empty;
                    if (l.TryGetProperty("scheduleText", out var st) && st.ValueKind == JsonValueKind.Object
                        && st.TryGetProperty("dateTimePlacePersonText", out var dtp) && dtp.ValueKind == JsonValueKind.Object)
                    {
                        rawSched = StripHtml(GetJsonString(dtp, "textZh"));
                    }

                    list.Add(new CourseTextbookItem
                    {
                        Id = $"{cCode}-{lCode}",
                        CourseName = cName,
                        CourseCode = cCode,
                        LessonCode = lCode,
                        Credits = cred,
                        CourseType = courseType,
                        ExamMode = examMode,
                        Department = dept,
                        TextbookName = rawTb,
                        ReferenceBookName = rawSpecial,
                        ScheduleSummary = rawSched
                    });
                }
                else
                {
                    // 扁平字段兜底
                    var cName = GetJsonString(l, "courseName").Trim();
                    if (string.IsNullOrEmpty(cName)) continue;
                    var cCode = GetJsonString(l, "courseCode");
                    var lCode = GetJsonString(l, "lessonCode");
                    double cred = l.TryGetProperty("credits", out var cr) ? ReadJsonDouble(cr) : 0;
                    var type = GetJsonString(l, "courseType");
                    var exam = GetJsonString(l, "examMode");
                    if (string.IsNullOrEmpty(exam)) exam = "考试";
                    var dept = GetJsonString(l, "department");
                    var book = StripHtml(GetJsonString(l, "textbook"));

                    list.Add(new CourseTextbookItem
                    {
                        Id = $"{cCode}-{lCode}",
                        CourseName = cName,
                        CourseCode = cCode,
                        LessonCode = lCode,
                        Credits = cred,
                        CourseType = type,
                        ExamMode = exam,
                        Department = dept,
                        TextbookName = book
                    });
                }
            }
        }
        catch { }
        return list;
    }

    private async Task<(List<LessonSurveyItem> Items, bool Expired)> FetchSurveysAsync(string cookie, string semId, string stdId)
    {
        var url = $"{EamsBaseUrl}/for-std/lesson-survey/{semId}/search/{stdId}";
        var (json, expired) = await SendEamsGetAsync(url, NormalizeEamsCookieHeader(cookie)).ConfigureAwait(false);
        if (expired || string.IsNullOrEmpty(json)) return (new List<LessonSurveyItem>(), expired);
        return (ParseLessonSurveysJson(json), false);
    }

    /// <summary>
    /// 解析 EAMS 5.0 评教任务 JSON（1:1 复刻 macOS AcademicService.parseLessonSurveysJSON）。
    /// </summary>
    public static List<LessonSurveyItem> ParseLessonSurveysJson(string json)
    {
        var list = new List<LessonSurveyItem>();
        try
        {
            using var doc = CourseScheduleService.SafeParseJson(json);
            if (doc == null || !doc.RootElement.TryGetProperty("forStdLessonSurveySearchVms", out var vms) || vms.ValueKind != JsonValueKind.Array)
                return list;

            foreach (var vm in vms.EnumerateArray())
            {
                if (vm.ValueKind != JsonValueKind.Object) continue;

                var lCode = GetJsonString(vm, "code");
                if (string.IsNullOrEmpty(lCode)) lCode = GetJsonString(vm, "lessonCode");

                var cName = GetNestedNameZh(vm, "course");
                if (string.IsNullOrEmpty(cName)) cName = GetJsonString(vm, "courseName");
                if (string.IsNullOrEmpty(cName)) cName = "未命名课程";

                var openEnd = GetJsonString(vm, "openEndTimeContent");
                var pending = new List<string>();
                var completed = new List<string>();

                if (vm.TryGetProperty("lessonSurveyTasks", out var tasks) && tasks.ValueKind == JsonValueKind.Array)
                {
                    foreach (var t in tasks.EnumerateArray())
                    {
                        if (t.ValueKind != JsonValueKind.Object) continue;
                        bool submitted = t.TryGetProperty("submitted", out var sub) && sub.ValueKind == JsonValueKind.True;
                        string tName = "任课教师";
                        if (t.TryGetProperty("teacher", out var teacher) && teacher.ValueKind == JsonValueKind.Object)
                        {
                            var pn = GetNestedNameZh(teacher, "person");
                            if (!string.IsNullOrEmpty(pn)) tName = pn;
                        }
                        if (submitted) completed.Add(tName);
                        else pending.Add(tName);
                    }
                }

                list.Add(new LessonSurveyItem
                {
                    Id = lCode,
                    LessonCode = lCode,
                    CourseName = cName,
                    OpenEndTimeText = openEnd,
                    PendingTeachers = pending,
                    CompletedTeachers = completed
                });
            }
        }
        catch { }
        return list;
    }

    private static string GetJsonString(JsonElement obj, string prop)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var val))
        {
            if (val.ValueKind == JsonValueKind.String) return val.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    private static string GetNestedNameZh(JsonElement obj, string prop)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var nested) && nested.ValueKind == JsonValueKind.Object)
            return GetJsonString(nested, "nameZh");
        return string.Empty;
    }

    private static double ReadJsonDouble(JsonElement elem)
    {
        if (elem.ValueKind == JsonValueKind.Number && elem.TryGetDouble(out var d)) return d;
        if (elem.ValueKind == JsonValueKind.String && double.TryParse(elem.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sd)) return sd;
        return 0.0;
    }

    private static string StripHtml(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var s = Regex.Replace(input, @"<br\s*/?>", " · ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", string.Empty);
        s = System.Net.WebUtility.HtmlDecode(s).Replace('\u00A0', ' ');
        var lines = s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0);
        return string.Join(" ", lines).Trim(' ', '·');
    }

    private static string CleanHtml(string html)
    {
        return StripHtml(html);
    }

    private void SaveCache()
    {
        try
        {
            if (LatestData == null) return;
            var json = JsonSerializer.Serialize(LatestData, new JsonSerializerOptions { WriteIndented = true });
            AtomicFile.WriteAllText(_cacheFile, json, Encoding.UTF8);
            AccountScope.Stamp(_cacheFile);
        }
        catch { }
    }

    private void LoadCache()
    {
        try
        {
            // 归属校验：切号后不得展示上一账号的成绩与考试安排
            if (AccountScope.IsOwnedByCurrentAccount(_cacheFile))
            {
                var json = File.ReadAllText(_cacheFile, Encoding.UTF8);
                LatestData = JsonSerializer.Deserialize<AcademicDataSnapshot>(json);
            }
        }
        catch { }

        // 与 macOS 一致：已缓存的成绩/考试视为已知，避免升级或重启后把历史数据当新出分刷屏
        var snapshot = LatestData;
        if (snapshot == null) return;

        // 自愈清洗旧版 ParseGradesHtml 遗留在缓存中的非学期脏分组记录
        if (snapshot.AllGrades.Count > 0)
        {
            var cleaned = SanitizeGrades(snapshot.AllGrades);
            if (cleaned.Count != snapshot.AllGrades.Count)
            {
                snapshot.AllGrades = cleaned;
                SaveCache();
            }
        }

        lock (_notificationLock)
        {
            if (SettingsManager.Shared.NotifiedGradeIds.Count == 0 && snapshot.AllGrades.Count > 0)
            {
                var notified = new HashSet<string>(snapshot.AllGrades.Select(g => g.Id));
                SettingsManager.Shared.NotifiedGradeIds = notified;
                SettingsManager.Shared.Save();
            }
            if (SettingsManager.Shared.NotifiedExamIds.Count == 0 && snapshot.Exams.Count > 0)
            {
                var notifiedExams = new HashSet<string>(snapshot.Exams.Select(e => e.Id));
                SettingsManager.Shared.NotifiedExamIds = notifiedExams;
                SettingsManager.Shared.Save();
            }
        }
    }
}

#endregion
