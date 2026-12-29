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
using System.Threading.Tasks;

namespace HFUTCampusNet;

/// <summary>
/// 合工大 EHALL 学生画像服务（独立 CAS OAuth 授权与 19 个 Dataway API 数据汇聚）
/// </summary>
public sealed class StudentPortraitEatService
{
    public static StudentPortraitEatService Shared { get; } = new();

    private const string BaseURL = "https://ehall.hfut.edu.cn/";
    private const string Referer = "https://ehall.hfut.edu.cn/studentPortrait";
    private const string AuthorizationURL = "https://cas.hfut.edu.cn/cas/oauth2.0/authorize";
    private const string CacheFileName = "student_portrait_eat.json";

    public StudentPortraitEatData? LatestData { get; private set; }
    public string? LastErrorMessage { get; private set; }
    public bool IsSyncing { get; private set; }

    private readonly string _cacheFilePath;
    private readonly object _lock = new();
    private int _requestGeneration;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    private StudentPortraitEatService()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HFUTCampusNet");
        Directory.CreateDirectory(appData);
        _cacheFilePath = Path.Combine(appData, CacheFileName);
        LoadCachedData();
    }

    public void ClearCache()
    {
        CancelPendingRequests();
        lock (_lock)
        {
            LatestData = null;
            SettingsManager.Shared.EhallAuthToken = null;
            SettingsManager.Shared.Save();
            AccountScope.Clear(_cacheFilePath);
        }
        AppEvents.InvokeOnUI(AppEvents.RaiseStudentPortraitUpdated);
    }

    /// <summary>
    /// 账号切换时调用：让在途的画像请求失效，防止旧账号数据写入新账号
    /// </summary>
    public void CancelPendingRequests()
    {
        lock (_lock)
        {
            _requestGeneration++;
        }
    }

    private int BeginRequestGeneration()
    {
        lock (_lock)
        {
            return _requestGeneration;
        }
    }

    private bool IsCurrentGeneration(int generation)
    {
        lock (_lock)
        {
            return generation == _requestGeneration;
        }
    }

    public async Task<(bool Success, StudentPortraitEatData? Data, string? ErrorMessage)> SyncAsync()
    {
        int generation = BeginRequestGeneration();
        lock (_lock)
        {
            if (IsSyncing) return (true, LatestData, null);
            IsSyncing = true;
        }

        try
        {
            var token = SettingsManager.Shared.EhallAuthToken?.Trim();
            if (!string.IsNullOrWhiteSpace(token))
            {
                var (ok, data, err) = await FetchReportAsync(token!);
                if (ok && data != null)
                {
                    if (!IsCurrentGeneration(generation))
                        return (false, null, null);
                    SaveData(data);
                    return (true, data, null);
                }
                if (!IsCurrentGeneration(generation))
                    return (false, null, null);
                SettingsManager.Shared.EhallAuthToken = null;
            }

            // 重新通过 CAS TGC 执行 OAuth 授权
            var (authOk, newToken, authErr) = await ObtainEhallTokenAsync(generation);
            if (!authOk || string.IsNullOrEmpty(newToken))
            {
                LastErrorMessage = authErr;
                return (false, null, authErr ?? "EHALL 学生画像授权失败");
            }

            if (!IsCurrentGeneration(generation))
                return (false, null, null);

            SettingsManager.Shared.EhallAuthToken = newToken;
            SettingsManager.Shared.Save();

            var (finalOk, finalData, finalErr) = await FetchReportAsync(newToken!);
            if (finalOk && finalData != null)
            {
                if (!IsCurrentGeneration(generation))
                    return (false, null, null);
                SaveData(finalData);
                return (true, finalData, null);
            }

            LastErrorMessage = finalErr;
            return (false, null, finalErr ?? "学生画像数据拉取失败");
        }
        catch (Exception ex)
        {
            LastErrorMessage = ex.Message;
            return (false, null, ex.Message);
        }
        finally
        {
            lock (_lock)
            {
                IsSyncing = false;
            }
        }
    }

    private void SaveData(StudentPortraitEatData data)
    {
        lock (_lock)
        {
            LatestData = data;
            LastErrorMessage = null;
            try
            {
                var json = JsonSerializer.Serialize(data, JsonOptions);
                AtomicFile.WriteAllText(_cacheFilePath, json, Encoding.UTF8);
                AccountScope.Stamp(_cacheFilePath);
            }
            catch { }
        }
        AppEvents.InvokeOnUI(AppEvents.RaiseStudentPortraitUpdated);
    }

    private void LoadCachedData()
    {
        try
        {
            // 归属校验：EHALL 画像绑定学号，切号后不得展示上一账号的消费与学业数据
            if (AccountScope.IsOwnedByCurrentAccount(_cacheFilePath))
            {
                var json = File.ReadAllText(_cacheFilePath, Encoding.UTF8);
                var data = JsonSerializer.Deserialize<StudentPortraitEatData>(json, JsonOptions);
                if (data != null) LatestData = data;
            }
        }
        catch { }
    }

    private async Task<(bool Success, string? Token, string? Error)> ObtainEhallTokenAsync(int generation)
    {
        var tgc = CampusDiagnosticsRunner.NormalizeTgcValue(SettingsManager.Shared.CasTgcCookie);

        try
        {
            var cookieContainer = new CookieContainer();
            if (!string.IsNullOrWhiteSpace(tgc))
            {
                cookieContainer.Add(new Uri("https://cas.hfut.edu.cn"), new Cookie("CASTGC", tgc, "/", "cas.hfut.edu.cn"));
                cookieContainer.Add(new Uri("https://cas.hfut.edu.cn"), new Cookie("TGC", tgc, "/cas", "cas.hfut.edu.cn"));
            }

            // 与 macOS 端一致：由 HTTP 客户端自动跟随整条重定向链
            // （CAS 的正常链路第一跳必然是 /cas/login?service=…callbackAuthorize，不能据此判定失效），
            // 只检查“最终落地页”是否仍停在登录页、以及最终 URL 是否带回 code。
            var handler = new HttpClientHandler
            {
                CookieContainer = cookieContainer,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 20,
                ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
            };

            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

            var authUrl = $"{AuthorizationURL}?client_id=BsHfutEduEhall&redirect_uri={Uri.EscapeDataString(Referer)}&response_type=code";

            // 首次可能停在「是否授权该应用」确认页（200、无 code）。CAS 会在该页下发 SESSION Cookie，
            // 用同一 session 再请求一次授权地址即自动放行，与 macOS 的二次请求一致。
            var (code, finalUrl) = await TryFetchAuthorizeCodeAsync(client, authUrl);

            // TGC 缺失或已过期时，用已保存的统一身份认证账号密码静默登录一次再重试，
            // 避免“画像必须手动重登”这种可自愈的失败。
            if (string.IsNullOrEmpty(code) && await TrySilentCasLoginAsync(cookieContainer, authUrl, generation))
            {
                (code, finalUrl) = await TryFetchAuthorizeCodeAsync(client, authUrl);
            }

            if (string.IsNullOrEmpty(code))
            {
                // 只有“最终停留在登录页”才说明 TGC 已失效；停在别的页面则是授权未返回 code
                if (finalUrl.Contains("/login", StringComparison.OrdinalIgnoreCase))
                {
                    return (false, null, "统一身份认证已失效，请在「设置 → 账号与认证」重新统一身份认证登录");
                }
                return (false, null, "EHALL OAuth 未返回授权码，请先重新统一登录");
            }

            // 换取 Token: api/auth/oauth/getToken
            var tokenUrl = $"{BaseURL}api/auth/oauth/getToken?type=ehall&redirect={Uri.EscapeDataString(Referer)}&code={Uri.EscapeDataString(code)}";
            using var tokenReq = new HttpRequestMessage(HttpMethod.Get, tokenUrl);
            tokenReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
            using var tokenResp = await client.SendAsync(tokenReq);
            var tokenJson = await tokenResp.Content.ReadAsStringAsync();
            if (!tokenResp.IsSuccessStatusCode)
            {
                return (false, null, $"EHALL Token 交换失败（HTTP {(int)tokenResp.StatusCode}）");
            }

            using var doc = JsonDocument.Parse(tokenJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("data", out var dataElem) && dataElem.ValueKind == JsonValueKind.Object)
            {
                string? token = null;
                if (dataElem.TryGetProperty("access_token", out var atProp)) token = atProp.GetString();
                if (string.IsNullOrEmpty(token) && dataElem.TryGetProperty("token", out var tProp)) token = tProp.GetString();

                if (!string.IsNullOrEmpty(token))
                {
                    // 与 macOS 一致：仍需确认业务层返回成功，避免拿到空/失效 token 后连环 401
                    var okMsg = root.TryGetProperty("msg", out var okProp) ? (okProp.GetString() ?? "").ToLowerInvariant().Contains("success") : false;
                    var okCode = root.TryGetProperty("code", out var codeProp) && codeProp.TryGetInt32(out var cv) && cv == 1;
                    if (okMsg || okCode)
                    {
                        return (true, token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}", null);
                    }
                }
            }

            var msg = root.TryGetProperty("msg", out var mProp) ? mProp.GetString() : "EHALL Token 交换失败";
            return (false, null, string.IsNullOrWhiteSpace(msg) ? "EHALL Token 交换失败" : msg);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    /// <summary>
    /// 从最终落地 URL 中提取 OAuth 授权码（与 macOS extractCode 等价：只认 query 里的 code 参数）。
    /// </summary>
    private static async Task<(string? Code, string FinalUrl)> TryFetchAuthorizeCodeAsync(HttpClient client, string authUrl)
    {
        string? code = null;
        var finalUrl = authUrl;
        for (int attempt = 0; attempt < 2 && string.IsNullOrEmpty(code); attempt++)
        {
            using var resp = await client.GetAsync(authUrl);
            finalUrl = resp.RequestMessage?.RequestUri?.AbsoluteUri ?? authUrl;
            code = ExtractCodeFromUrl(finalUrl);
        }
        return (code, finalUrl);
    }

    /// <summary>
    /// 后台静默执行一次 CAS 表单登录（username/password/execution），用于 TGC 过期后的自愈。
    /// Cookie 写入传入的容器，后续授权请求即可直接复用同一会话。
    /// </summary>
    private async Task<bool> TrySilentCasLoginAsync(CookieContainer jar, string serviceUrl, int generation)
    {
        var user = SettingsManager.Shared.PortalUsername?.Trim();
        var pwd = SettingsManager.Shared.CasPassword?.Trim();
        if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pwd))
        {
            return false;
        }

        try
        {
            var handler = new HttpClientHandler
            {
                CookieContainer = jar,
                AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
            };

            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

            var loginUrl = $"https://cas.hfut.edu.cn/cas/login?service={Uri.EscapeDataString(serviceUrl)}";
            using var pageResp = await client.GetAsync(loginUrl);
            var html = await pageResp.Content.ReadAsStringAsync();
            if (string.IsNullOrEmpty(html)) return false;

            var execMatch = Regex.Match(html, "name=\"execution\"\\s+value=\"([^\"]+)\"");
            if (!execMatch.Success) return false;

            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = user,
                ["password"] = pwd,
                ["execution"] = execMatch.Groups[1].Value,
                ["_eventId"] = "submit",
                ["geolocation"] = ""
            });

            using var loginResp = await client.PostAsync(loginUrl, form);
            var status = (int)loginResp.StatusCode;
            var body = await loginResp.Content.ReadAsStringAsync();

            // 成功判据：3xx 跳转，或落地页已不再是登录表单
            bool stillLoginForm = status == 200 && body.Contains("name=\"execution\"", StringComparison.Ordinal);
            if (stillLoginForm)
            {
                return false;
            }

            // CAS 若下发 TGC 则顺手保存，后续可直接复用
            var castgc = jar.GetCookies(new Uri("https://cas.hfut.edu.cn"))["CASTGC"]?.Value;
            if (!string.IsNullOrWhiteSpace(castgc) && IsCurrentGeneration(generation))
            {
                SettingsManager.Shared.CasTgcCookie = castgc;
                SettingsManager.Shared.Save();
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ExtractCodeFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var code = query["code"];
        return string.IsNullOrWhiteSpace(code) ? null : code;
    }

    private async Task<(bool Success, StudentPortraitEatData? Data, string? Error)> FetchReportAsync(string token)
    {
        var normalizedToken = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}";
        var enrollmentYear = ResolveEnrollmentYear();

        var commonBody = new { year = "all", env = "prod" };
        var annualBody = enrollmentYear.HasValue
            ? (object)new { year = (string?)null, env = "prod", nj = enrollmentYear.Value, xdnx = "4" }
            : new { year = (string?)null, env = "prod" };
        var yearStr = enrollmentYear?.ToString() ?? "2024";
        var yearBody = new { year = yearStr, env = "prod" };

        var endpoints = new (string Key, string Path, object Body, bool IsCritical)[]
        {
            ("top3", "api/admin/dataway/xshx/eat/top3", commonBody, true),
            ("annual", "api/admin/dataway/xshx/eat/nianxiaofeiqingkuang", annualBody, false),
            ("frequency", "api/admin/dataway/xshx/eat/jydd", commonBody, false),
            ("oneDay", "api/admin/dataway/xshx/eat/oneday", commonBody, true),
            ("average", "api/admin/dataway/xshx/eat/average", commonBody, true),
            ("gpa", "api/admin/dataway/xshx/xue/jidianqushitu", new { env = "prod" }, false),
            ("progress", "api/admin/dataway/xshx/xue/xueyejinzhan", new { env = "prod" }, false),
            ("extremes", "api/admin/dataway/xshx/xue/zgzdf", new { env = "prod" }, false),
            ("secondClass", "api/admin/dataway/xshx/xue/dierketang", new { env = "prod" }, false),
            ("secondClassAnalysis", "api/admin/dataway/xshx/xue/dierketangfenxi", new { env = "prod" }, false),
            ("courseTypeStats", "api/admin/dataway/xshx/xue/kccjdb", new { env = "prod" }, false),
            ("welfareTime", "api/admin/dataway/xshx/virtue/welfareTime", yearBody, false),
            ("virtueCompare", "api/admin/dataway/xshx/virtue/compare", yearBody, false),
            ("virtueTotal", "api/admin/dataway/xshx/virtue/total", yearBody, false),
            ("healthTest", "api/admin/dataway/xshx/health/test", yearBody, false),
            ("awardTotal", "api/admin/dataway/xshx/xue/huojianggeshu", yearBody, false),
            ("awardList", "api/admin/dataway/xshx/xue/huojiangtongji", yearBody, false),
            ("libraryStudy", "api/admin/dataway/xshx/read/xuexishichang", yearBody, false),
            ("libraryBorrow", "api/admin/dataway/xshx/read/tushujieyuequjian", yearBody, false)
        };

        var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate };
        using var client = new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
        client.DefaultRequestHeaders.TryAddWithoutValidation("authorization", normalizedToken);

        var values = new Dictionary<string, JsonElement>();
        string? criticalError = null;

        var tasks = endpoints.Select(async ep =>
        {
            try
            {
                var url = $"{BaseURL}{ep.Path}";
                var jsonStr = JsonSerializer.Serialize(ep.Body);
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(jsonStr, Encoding.UTF8, "application/json")
                };

                using var resp = await client.SendAsync(req);
                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                {
                    if (ep.IsCritical)
                    {
                        lock (values)
                        {
                            criticalError ??= "EHALL 学生画像授权已失效 (401)";
                        }
                    }
                    return;
                }

                var text = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(text);
                // Dataway 统一响应 { success, code, message, value }，业务数据在 value 里（不是 data）。
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("value", out var dataElem))
                {
                    lock (values)
                    {
                        values[ep.Key] = dataElem.Clone();
                    }
                }
            }
            catch (Exception ex)
            {
                if (ep.IsCritical)
                {
                    lock (values)
                    {
                        criticalError ??= ex.Message;
                    }
                }
            }
        });

        await Task.WhenAll(tasks);

        if (!string.IsNullOrEmpty(criticalError))
        {
            return (false, null, criticalError);
        }

        try
        {
            var data = ParseDatawayResults(values, enrollmentYear);
            if (data.Annual.Count > 0)
            {
                data.YearAverages = await FetchYearAveragesAsync(client, data.Annual);
            }
            return (true, data, null);
        }
        catch (Exception ex)
        {
            return (false, null, $"解析画像数据异常: {ex.Message}");
        }
    }

    private StudentPortraitEatData ParseDatawayResults(Dictionary<string, JsonElement> values, int? enrollmentYear)
    {
        var result = new StudentPortraitEatData
        {
            EnrollmentYear = enrollmentYear,
            LastSyncTime = CourseCalendarHelper.BeijingNow
        };

        string Str(JsonElement elem, string prop)
        {
            if (!elem.TryGetProperty(prop, out var p)) return "";
            var s = p.ValueKind switch
            {
                JsonValueKind.String => p.GetString() ?? "",
                JsonValueKind.Number => p.ToString(),
                _ => ""
            };
            return Unquote(s);
        }
        double Dbl(JsonElement elem, string prop)
        {
            if (!elem.TryGetProperty(prop, out var p)) return 0.0;
            if (p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var v)) return v;
            if (p.ValueKind == JsonValueKind.String && double.TryParse(p.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sv)) return sv;
            return 0.0;
        }
        int IntVal(JsonElement elem, string prop)
        {
            if (!elem.TryGetProperty(prop, out var p)) return 0;
            if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v)) return v;
            if (p.ValueKind == JsonValueKind.String && int.TryParse(p.GetString(), out var sv)) return sv;
            return 0;
        }

        // top3 餐饮地点（顶层对象含 myData / allData 两个数组，金额字段为 jyze）
        if (values.TryGetValue("top3", out var topElem) && topElem.ValueKind == JsonValueKind.Object)
        {
            if (topElem.TryGetProperty("myData", out var myTop) && myTop.ValueKind == JsonValueKind.Array)
            {
                result.TopMine = myTop.EnumerateArray()
                    .Select(x => new StudentPortraitEatPlace { Place = Str(x, "jydd"), AmountRMB = Dbl(x, "jyze") })
                    .Where(x => !string.IsNullOrEmpty(x.Place))
                    .ToList();
            }
            if (topElem.TryGetProperty("allData", out var allTop) && allTop.ValueKind == JsonValueKind.Array)
            {
                result.TopCampus = allTop.EnumerateArray()
                    .Select(x => new StudentPortraitEatPlace { Place = Str(x, "jydd"), AmountRMB = Dbl(x, "jyze") })
                    .Where(x => !string.IsNullOrEmpty(x.Place))
                    .ToList();
            }
        }

        // annual 年度消费
        if (values.TryGetValue("annual", out var annElem) && annElem.ValueKind == JsonValueKind.Array)
        {
            result.Annual = annElem.EnumerateArray()
                .Select(x => new StudentPortraitAnnualSpend
                {
                    AcademicYear = Str(x, "xn"),
                    PersonalRMB = Dbl(x, "myze"),
                    CampusAverageRMB = Dbl(x, "avgze")
                })
                .Where(x => !string.IsNullOrEmpty(x.AcademicYear))
                .ToList();
        }

        // frequency 消费频次（键名为 my / all，次数字段统一叫 count）
        if (values.TryGetValue("frequency", out var freqElem) && freqElem.ValueKind == JsonValueKind.Object)
        {
            if (freqElem.TryGetProperty("my", out var myFreq) && myFreq.ValueKind == JsonValueKind.Array)
            {
                result.FrequencyMine = myFreq.EnumerateArray()
                    .Select(x => new StudentPortraitEatFrequency { Place = Str(x, "jydd"), Count = IntVal(x, "count") })
                    .Where(x => !string.IsNullOrEmpty(x.Place))
                    .ToList();
            }
            if (freqElem.TryGetProperty("all", out var allFreq) && allFreq.ValueKind == JsonValueKind.Array)
            {
                result.FrequencyCampus = allFreq.EnumerateArray()
                    .Select(x => new StudentPortraitEatFrequency { Place = Str(x, "jydd"), Count = IntVal(x, "count") })
                    .Where(x => !string.IsNullOrEmpty(x.Place))
                    .ToList();
            }
        }

        // oneDay 典型一日（扁平字段，不嵌套 my / all）
        if (values.TryGetValue("oneDay", out var oneDayElem) && oneDayElem.ValueKind == JsonValueKind.Object)
        {
            result.OneDay = new StudentPortraitEatDaySummary
            {
                PersonalFirstTime = Str(oneDayElem, "myFirstJysj"),
                PersonalFirstPlace = Str(oneDayElem, "myFirstJydd"),
                PersonalMealCount = IntVal(oneDayElem, "myJycs"),
                CampusFirstTime = Str(oneDayElem, "allFirstJysj"),
                CampusFirstPlace = Str(oneDayElem, "allFirstJydd"),
                CampusMealCount = IntVal(oneDayElem, "allJycs")
            };
        }

        // average 均值对比（yearAvgMy / yearAvgAll / monthAvgMy / monthAvgAll / dayAvgMy / dayAvgAll）
        if (values.TryGetValue("average", out var avgElem) && avgElem.ValueKind == JsonValueKind.Object)
        {
            result.Average = ParseAverage(avgElem);
        }

        // gpa GPA 趋势
        if (values.TryGetValue("gpa", out var gpaElem) && gpaElem.ValueKind == JsonValueKind.Array)
        {
            result.GpaHistory = gpaElem.EnumerateArray()
                .Select(x => new StudentPortraitGPAPoint
                {
                    Semester = Str(x, "xq"),
                    Gpa = Dbl(x, "jd"),
                    AverageGPA = Dbl(x, "avgJd"),
                    Credits = Dbl(x, "xf"),
                    TotalCredits = Dbl(x, "totalFx")
                })
                .Where(x => !string.IsNullOrEmpty(x.Semester))
                .ToList();
        }

        // extremes 最高最低分
        if (values.TryGetValue("extremes", out var extElem) && extElem.ValueKind == JsonValueKind.Object)
        {
            result.CourseExtremes = new StudentPortraitCourseExtremes
            {
                HighestScore = Dbl(extElem, "zgf"),
                HighestCourseName = Str(extElem, "zgkcmc"),
                LowestScore = Dbl(extElem, "zdf"),
                LowestCourseName = Str(extElem, "zdkcmc")
            };
        }

        // courseTypeStats 课程类别对比
        if (values.TryGetValue("courseTypeStats", out var ctElem) && ctElem.ValueKind == JsonValueKind.Array)
        {
            result.CourseTypeStats = ctElem.EnumerateArray()
                .Select(x => new StudentPortraitCourseTypeStat
                {
                    CategoryName = Str(x, "mc"),
                    AverageScore = Dbl(x, "pjf"),
                    HighestScore = Dbl(x, "zgf"),
                    LowestScore = Dbl(x, "zdf"),
                    HighestCourse = Str(x, "zgkcmc"),
                    LowestCourse = Str(x, "zdkcmc")
                })
                .Where(x => !string.IsNullOrEmpty(x.CategoryName))
                .ToList();
        }

        // secondClass 第二课堂
        if (values.TryGetValue("secondClass", out var scElem) && scElem.ValueKind == JsonValueKind.Object)
        {
            int reqLvl = 0, eleLvl = 0;
            if (values.TryGetValue("secondClassAnalysis", out var scaElem) && scaElem.ValueKind == JsonValueKind.Object)
            {
                reqLvl = IntVal(scaElem, "bxdj");
                eleLvl = IntVal(scaElem, "xxdj");
            }

            result.SecondClass = new StudentPortraitSecondClass
            {
                TechInnovationStars = IntVal(scElem, "kjcxxj"),
                SportsFitnessStars = IntVal(scElem, "tyjsxj"),
                LaborPracticeStars = IntVal(scElem, "ldsjxj"),
                PublicWelfareStars = IntVal(scElem, "gyfwxj"),
                SocialPracticeStars = IntVal(scElem, "shsjxj"),
                ArtsCultureStars = IntVal(scElem, "wyhdxj"),
                SkillsProjectStars = IntVal(scElem, "jnxmxj"),
                IdeologicalStars = IntVal(scElem, "szxxxj"),
                RequiredLevel = reqLvl,
                ElectiveLevel = eleLvl
            };
        }

        // progress 学分进展
        if (values.TryGetValue("progress", out var prElem) && prElem.ValueKind == JsonValueKind.Object)
        {
            result.CompletedCredits = Dbl(prElem, "xf");
            result.TotalRequiredCredits = Dbl(prElem, "totalFx");
        }

        // welfareTime 志愿服务组织与工时
        if (values.TryGetValue("welfareTime", out var wfElem) && wfElem.ValueKind == JsonValueKind.Array)
        {
            result.VolunteerWelfare = wfElem.EnumerateArray()
                .Select(x => new StudentPortraitVirtueWelfare
                {
                    Organization = Str(x, "zzmc"),
                    Hours = Dbl(x, "myfwsc")
                })
                .Where(x => !string.IsNullOrEmpty(x.Organization))
                .ToList();
        }

        // virtueCompare 德育对比
        if (values.TryGetValue("virtueCompare", out var vcElem) && vcElem.ValueKind == JsonValueKind.Object)
        {
            var d1 = vcElem.TryGetProperty("data1", out var v1) ? v1 : default;
            var d3 = vcElem.TryGetProperty("data3", out var v3) ? v3 : default;
            var d4 = vcElem.TryGetProperty("data4", out var v4) ? v4 : default;
            result.VolunteerCompare = new StudentPortraitVirtueCompare
            {
                MyTotalHours = d3.ValueKind == JsonValueKind.Object ? Dbl(d3, "myFwsc") : 0,
                AvgTotalHours = d3.ValueKind == JsonValueKind.Object ? Dbl(d3, "avgFwsc") : 0,
                MyTimes = d4.ValueKind == JsonValueKind.Object ? IntVal(d4, "myCs") : 0,
                AvgTimes = d4.ValueKind == JsonValueKind.Object ? Dbl(d4, "avgCs") : 0,
                TopOrganization = d1.ValueKind == JsonValueKind.Object ? Str(d1, "zzmc") : "",
                TopOrgHours = d1.ValueKind == JsonValueKind.Object ? Dbl(d1, "fwsc") : 0
            };
        }

        // virtueTotal 德育分类积分
        if (values.TryGetValue("virtueTotal", out var vtElem) && vtElem.ValueKind == JsonValueKind.Array)
        {
            result.VirtueScores = vtElem.EnumerateArray()
                .Select(x => new StudentPortraitVirtueScore
                {
                    Name = Str(x, "xmlxmc"),
                    MyScore = Dbl(x, "myJf"),
                    AvgScore = Dbl(x, "avgJf")
                })
                .Where(x => !string.IsNullOrEmpty(x.Name))
                .ToList();
        }

        // healthTest 体质测试
        if (values.TryGetValue("healthTest", out var htElem) && htElem.ValueKind == JsonValueKind.Array)
        {
            result.HealthTests = htElem.EnumerateArray()
                .Select(x => new StudentPortraitHealthTest
                {
                    Year = IntVal(x, "year"),
                    MyScore = Dbl(x, "myScore"),
                    AvgScore = Dbl(x, "avgScore")
                })
                .Where(x => x.Year > 0)
                .ToList();
        }

        // awardTotal 奖项总额
        if (values.TryGetValue("awardTotal", out var atElem) && atElem.ValueKind == JsonValueKind.Object)
        {
            result.AwardSummary = new StudentPortraitAwardSummary
            {
                TotalCount = IntVal(atElem, "num"),
                TotalMoney = Dbl(atElem, "totalMoney")
            };
        }

        // awardList 获奖列表
        if (values.TryGetValue("awardList", out var alElem) && alElem.ValueKind == JsonValueKind.Array)
        {
            result.AwardList = alElem.EnumerateArray()
                .Select(x => new StudentPortraitAwardItem
                {
                    Code = IntVal(x, "code"),
                    Name = Str(x, "name"),
                    Count = IntVal(x, "num"),
                    TotalMoney = Dbl(x, "totalMoney")
                })
                .Where(x => !string.IsNullOrEmpty(x.Name))
                .ToList();
        }

        // libraryBorrow 图书借阅区间分布
        if (values.TryGetValue("libraryBorrow", out var lbElem) && lbElem.ValueKind == JsonValueKind.Array)
        {
            result.LibraryBorrowRanges = lbElem.EnumerateArray()
                .Select(x => new StudentPortraitLibraryBorrowRange
                {
                    Range = Str(x, "jyqj"),
                    StudentCount = IntVal(x, "rs")
                })
                .Where(x => !string.IsNullOrEmpty(x.Range))
                .ToList();
        }

        // libraryStudy 图书馆学习时长
        if (values.TryGetValue("libraryStudy", out var lsElem) && lsElem.ValueKind == JsonValueKind.Object)
        {
            var all = lsElem.TryGetProperty("all", out var a) ? a : default;
            var bzy = lsElem.TryGetProperty("bzy", out var b) ? b : default;
            result.LibraryStudyTime = new StudentPortraitLibraryStudyTime
            {
                CampusHours = all.ValueKind == JsonValueKind.Object ? Dbl(all, "xs") : 0,
                CampusCount = all.ValueKind == JsonValueKind.Object ? Dbl(all, "cs") : 0,
                CampusPeriod = all.ValueKind == JsonValueKind.Object ? Str(all, "sd") : "",
                MajorHours = bzy.ValueKind == JsonValueKind.Object ? Dbl(bzy, "xs") : 0,
                MajorCount = bzy.ValueKind == JsonValueKind.Object ? Dbl(bzy, "cs") : 0,
                MajorPeriod = bzy.ValueKind == JsonValueKind.Object ? Str(bzy, "sd") : ""
            };
        }

        return result;
    }

    /// <summary>
    /// EHALL Dataway 部分文本字段是 SQL 字面量，形如 '2024-2025-1'、'合肥黄山大厦餐饮'。
    /// 展示与后续年份解析前需剥掉首尾成对的单引号。
    /// </summary>
    private static string Unquote(string value)
    {
        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'')
        {
            return value.Substring(1, value.Length - 2);
        }
        return value;
    }

    /// <summary>
    /// 与 macOS average(_:) 等价：把 yearAvgMy / yearAvgAll / monthAvg* / dayAvg* 映射为「我 vs 全校」对比结构。
    /// </summary>
    private static StudentPortraitEatAverage ParseAverage(JsonElement elem)
    {
        double Num(string prop)
        {
            if (!elem.TryGetProperty(prop, out var p)) return 0.0;
            if (p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var v)) return v;
            if (p.ValueKind == JsonValueKind.String &&
                double.TryParse(p.GetString(), System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out var sv)) return sv;
            return 0.0;
        }

        return new StudentPortraitEatAverage
        {
            PersonalYearRMB = Num("yearAvgMy"),
            CampusYearRMB = Num("yearAvgAll"),
            PersonalMonthRMB = Num("monthAvgMy"),
            CampusMonthRMB = Num("monthAvgAll"),
            PersonalDayRMB = Num("dayAvgMy"),
            CampusDayRMB = Num("dayAvgAll")
        };
    }

    /// <summary>
    /// 与 macOS fetchYearAverages 等价：取年度列表里最近的 8 个学年，回查该学年 average，供年度趋势图使用。
    /// 单个学年失败只丢该年，不影响整体。
    /// </summary>
    private static async Task<List<StudentPortraitYearAverage>> FetchYearAveragesAsync(
        HttpClient client, List<StudentPortraitAnnualSpend> annual)
    {
        var years = annual
            .Select(x => Unquote(x.AcademicYear))
            .Select(x => x.Length >= 4 ? x.Substring(0, 4) : string.Empty)
            .Where(y => y.Length == 4 && int.TryParse(y, out _))
            .Distinct()
            .OrderBy(y => y, StringComparer.Ordinal)
            .ToList();
        if (years.Count == 0) return new List<StudentPortraitYearAverage>();

        var requested = years.Skip(Math.Max(0, years.Count - 8)).ToList();
        var results = new Dictionary<string, StudentPortraitEatAverage>();
        var gate = new object();

        var tasks = requested.Select(async year =>
        {
            try
            {
                var body = JsonSerializer.Serialize(new { year, env = "prod" });
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseURL}api/admin/dataway/xshx/eat/average")
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                using var resp = await client.SendAsync(req);
                if (!resp.IsSuccessStatusCode) return;

                var text = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
                if (!doc.RootElement.TryGetProperty("value", out var value) ||
                    value.ValueKind != JsonValueKind.Object) return;

                var parsed = ParseAverage(value);
                lock (gate) { results[year] = parsed; }
            }
            catch
            {
                // 单个学年失败不影响整体趋势
            }
        });

        await Task.WhenAll(tasks);

        lock (gate)
        {
            return requested
                .Where(results.ContainsKey)
                .Select(y => new StudentPortraitYearAverage { AcademicYear = y, Average = results[y] })
                .ToList();
        }
    }

    private static int? ResolveEnrollmentYear()
    {
        // 与 macOS 端一致：学号 → 一卡通卡号 → 慧新 Token(JWT) 三级回退
        var year = EnrollmentYearFromStudentId(SettingsManager.Shared.PortalUsername);
        if (year.HasValue) return year;

        year = EnrollmentYearFromStudentId(CampusCardService.Shared.LatestData?.CardAccount);
        if (year.HasValue) return year;

        return EnrollmentYearFromJwt(SettingsManager.Shared.HuixinAuthToken);
    }

    private static int? EnrollmentYearFromStudentId(string? studentId)
    {
        var text = studentId?.Trim() ?? "";
        if (text.Length < 4) return null;
        if (!int.TryParse(text.Substring(0, 4), out var y)) return null;
        return y >= 2000 && y <= CourseCalendarHelper.BeijingNow.Year ? y : null;
    }

    private static int? EnrollmentYearFromJwt(string? jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt)) return null;
        var parts = jwt.Split('.');
        if (parts.Length < 2) return null;

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        while (payload.Length % 4 != 0) payload += "=";

        try
        {
            var bytes = Convert.FromBase64String(payload);
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            string? sno = null;
            if (root.TryGetProperty("sno", out var snoProp) && snoProp.ValueKind == JsonValueKind.String)
                sno = snoProp.GetString();
            else if (root.TryGetProperty("account", out var accProp) && accProp.ValueKind == JsonValueKind.String)
                sno = accProp.GetString();
            return EnrollmentYearFromStudentId(sno);
        }
        catch
        {
            return null;
        }
    }
}
