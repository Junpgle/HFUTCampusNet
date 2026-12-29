using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace HFUTCampusNet;

/// <summary>单科专业排名（oneform 一张表 kccjList），与 macOS OneFormCourseRank 等价。</summary>
public sealed class OneFormCourseRank
{
    public string TermName { get; set; } = string.Empty;
    public string CourseName { get; set; } = string.Empty;
    public string AcademicYear { get; set; } = string.Empty;
    public int MajorRank { get; set; }
}

/// <summary>学年绩点专业排名（oneform 一张表 jdpmList），与 macOS AcademicYearGpaRank 等价。</summary>
public sealed class AcademicYearGpaRank
{
    public string AcademicYear { get; set; } = string.Empty;
    public string TotalGpaPoints { get; set; } = string.Empty;
    public int MajorRank { get; set; }

    public string DisplayText => $"{AcademicYear} 专业第 {MajorRank} 名";
}

/// <summary>oneform 排名数据包，与 macOS OneFormRankPayload 等价。</summary>
public sealed class OneFormRankPayload
{
    public List<OneFormCourseRank> CourseRanks { get; set; } = new();
    public List<AcademicYearGpaRank> YearRanks { get; set; } = new();
}

/// <summary>
/// 学生一张表（oneform.hfut.edu.cn）专业排名通道，与 macOS AcademicService 通道 3 等价。
/// 先用 CAS TGC 走 OAuth2 换 access_token，再拉 getStucgml 汇总课程排名与学年绩点排名。
/// </summary>
public static class OneFormRankService
{
    private const string BaseURL = "https://oneform.hfut.edu.cn";
    private const string RedirectURL = "https://oneform.hfut.edu.cn/studentform/TablePortal/DynamicReport";
    private const string RefererURL =
        "https://oneform.hfut.edu.cn/studentform/TablePortal/DynamicReport?groupCode=studentformgrcg&reportId=65b4ff7cad144a25936f85a21dfb0a77&collegeType=generalform-stu";
    private const string ClientId = "BsHfutEduForm";
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
    private const string CasAuthorizeURL = "https://cas.hfut.edu.cn/cas/oauth2.0/authorize";
    private const string DataEndpoint =
        "/api/generalform-stu/grcg/cgml/getStucgml?cgType=&type=2&startNd=&endNd=";

    private static bool IsSameAccountContext(string expectedAccountKey, string expectedTgc) =>
        string.Equals(AccountScope.CurrentKey, expectedAccountKey, StringComparison.Ordinal) &&
        (string.IsNullOrEmpty(expectedTgc) ||
         string.Equals(CampusDiagnosticsRunner.NormalizeTgcValue(SettingsManager.Shared.CasTgcCookie), expectedTgc, StringComparison.Ordinal));

    /// <summary>拉取排名数据；无 TGC 或鉴权失败返回 null（调用方保留旧排名即可）。</summary>
    public static async Task<OneFormRankPayload?> FetchAsync()
    {
        var expectedAccountKey = AccountScope.CurrentKey;
        var expectedTgc = CampusDiagnosticsRunner.NormalizeTgcValue(SettingsManager.Shared.CasTgcCookie);
        var cached = SettingsManager.Shared.OneFormAuthToken?.Trim();
        if (!string.IsNullOrEmpty(cached))
        {
            var payload = await RequestDataAsync(cached!, allowRetry: true, expectedAccountKey, expectedTgc).ConfigureAwait(false);
            if (payload != null) return payload;
        }

        var token = await ObtainTokenAsync(expectedAccountKey, expectedTgc).ConfigureAwait(false);
        if (string.IsNullOrEmpty(token)) return null;
        if (!IsSameAccountContext(expectedAccountKey, expectedTgc)) return null;

        SettingsManager.Shared.OneFormAuthToken = token;
        SettingsManager.Shared.Save();
        return await RequestDataAsync(token!, allowRetry: false, expectedAccountKey, expectedTgc).ConfigureAwait(false);
    }

    private static HttpClient CreateClient(bool withCookies = false)
    {
        var handler = new HttpClientHandler
        {
            UseCookies = withCookies,
            CookieContainer = new CookieContainer(),
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        return new HttpClient(new WebVPNQueryHandler(handler)) { Timeout = TimeSpan.FromSeconds(20) };
    }

    private static async Task<OneFormRankPayload?> RequestDataAsync(string token, bool allowRetry, string expectedAccountKey, string expectedTgc)
    {
        var raw = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? token.Substring(7)
            : token;

        try
        {
            using var client = CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Get, BaseURL + DataEndpoint);
            req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {raw}");
            req.Headers.TryAddWithoutValidation("Cookie", $"TOKEN={raw}");
            req.Headers.TryAddWithoutValidation("Referer", RefererURL);
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);

            using var resp = await client.SendAsync(req).ConfigureAwait(false);
            if (!IsSameAccountContext(expectedAccountKey, expectedTgc)) return null;
            var status = (int)resp.StatusCode;

            if (status == 401 || status == 403 || status != 200)
            {
                if (!allowRetry) return null;
                SettingsManager.Shared.OneFormAuthToken = null;
                var newToken = await ObtainTokenAsync(expectedAccountKey, expectedTgc).ConfigureAwait(false);
                if (!IsSameAccountContext(expectedAccountKey, expectedTgc)) return null;
                if (string.IsNullOrEmpty(newToken))
                {
                    SettingsManager.Shared.Save();
                    return null;
                }
                SettingsManager.Shared.OneFormAuthToken = newToken;
                SettingsManager.Shared.Save();
                return await RequestDataAsync(newToken!, allowRetry: false, expectedAccountKey, expectedTgc).ConfigureAwait(false);
            }

            var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!IsSameAccountContext(expectedAccountKey, expectedTgc)) return null;
            var payload = ParseRankJson(text);
            if (payload != null) return payload;

            if (!allowRetry) return null;
            SettingsManager.Shared.OneFormAuthToken = null;
            var retryToken = await ObtainTokenAsync(expectedAccountKey, expectedTgc).ConfigureAwait(false);
            if (!IsSameAccountContext(expectedAccountKey, expectedTgc)) return null;
            if (string.IsNullOrEmpty(retryToken))
            {
                SettingsManager.Shared.Save();
                return null;
            }
            SettingsManager.Shared.OneFormAuthToken = retryToken;
            SettingsManager.Shared.Save();
            return await RequestDataAsync(retryToken!, allowRetry: false, expectedAccountKey, expectedTgc).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>用 CAS TGC 走 OAuth2 授权码流程换 oneform access_token。</summary>
    private static async Task<string?> ObtainTokenAsync(string expectedAccountKey, string expectedTgc)
    {
        var tgc = CampusDiagnosticsRunner.NormalizeTgcValue(SettingsManager.Shared.CasTgcCookie);
        if (string.IsNullOrEmpty(tgc)) return null;

        var authUrl =
            $"{CasAuthorizeURL}?response_type=code&client_id={ClientId}&redirect_uri={Uri.EscapeDataString(RedirectURL)}";

        try
        {
            var cookies = new CookieContainer();
            cookies.Add(new Cookie("CASTGC", tgc, "/", "cas.hfut.edu.cn"));
            cookies.Add(new Cookie("TGC", tgc, "/cas", "cas.hfut.edu.cn"));

            var handler = new HttpClientHandler
            {
                UseCookies = true,
                CookieContainer = cookies,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 20,
                ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
            };

            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            using var req = new HttpRequestMessage(HttpMethod.Get, authUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);

            using var resp = await client.SendAsync(req).ConfigureAwait(false);
            var finalUrl = resp.RequestMessage?.RequestUri?.ToString() ?? "";
            var code = ExtractCode(finalUrl);

            if (string.IsNullOrEmpty(code))
            {
                // CAS OAuth2 首次授权确认页：同一 session 再请求一次即完成确认
                using var confirm = new HttpRequestMessage(HttpMethod.Get, authUrl);
                confirm.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                using var second = await client.SendAsync(confirm).ConfigureAwait(false);
                var secondUrl = second.RequestMessage?.RequestUri?.ToString() ?? "";
                code = ExtractCode(secondUrl);
                if (string.IsNullOrEmpty(code))
                {
                    if (secondUrl.Contains("/login", StringComparison.OrdinalIgnoreCase) &&
                        IsSameAccountContext(expectedAccountKey, expectedTgc))
                    {
                        SettingsManager.Shared.CasTgcCookie = null;
                        SettingsManager.Shared.Save();
                    }
                    return null;
                }
            }

            return await ExchangeCodeAsync(client, code!).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static string? ExtractCode(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var code = query["code"];
        return string.IsNullOrWhiteSpace(code) ? null : code;
    }

    private static async Task<string?> ExchangeCodeAsync(HttpClient client, string code)
    {
        var url =
            $"{BaseURL}/api/auth/oauth/getToken?type=form&redirect={Uri.EscapeDataString(RedirectURL)}&code={Uri.EscapeDataString(code)}";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);

            using var resp = await client.SendAsync(req).ConfigureAwait(false);
            if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300) return null;

            var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("code", out var codeElem)) return null;
            if (codeElem.ValueKind != JsonValueKind.Number || !codeElem.TryGetInt32(out var codeVal) || codeVal != 1) return null;
            if (!root.TryGetProperty("data", out var dataElem) || dataElem.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var key in new[] { "access_token", "token" })
            {
                if (dataElem.TryGetProperty(key, out var tokenElem) &&
                    tokenElem.ValueKind == JsonValueKind.String)
                {
                    var token = tokenElem.GetString();
                    if (!string.IsNullOrEmpty(token)) return token;
                }
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>解析 getStucgml 返回，与 macOS parseOneFormRankJSON 等价。</summary>
    public static OneFormRankPayload? ParseRankJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("code", out var codeElem) ||
                codeElem.ValueKind != JsonValueKind.Number ||
                !codeElem.TryGetInt32(out var codeVal) || codeVal != 1)
            {
                return null;
            }
            if (!root.TryGetProperty("data", out var dataElem) || dataElem.ValueKind != JsonValueKind.Object)
                return null;

            var payload = new OneFormRankPayload();

            if (dataElem.TryGetProperty("kccjList", out var kccj) && kccj.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in kccj.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var courseName = GetString(item, "KCMC")?.Trim();
                    var termName = GetString(item, "XQ")?.Trim();
                    var rank = ParseRankInt(item, "ZYPM");
                    if (string.IsNullOrEmpty(courseName) || string.IsNullOrEmpty(termName) || rank == null)
                        continue;

                    payload.CourseRanks.Add(new OneFormCourseRank
                    {
                        TermName = termName!,
                        CourseName = courseName!,
                        AcademicYear = GetString(item, "XN")?.Trim() ?? string.Empty,
                        MajorRank = rank.Value
                    });
                }
            }

            if (dataElem.TryGetProperty("jdpmList", out var jdpm) && jdpm.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in jdpm.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var year = GetString(item, "XN")?.Trim();
                    var rank = ParseRankInt(item, "ZYPM");
                    if (string.IsNullOrEmpty(year) || rank == null) continue;

                    payload.YearRanks.Add(new AcademicYearGpaRank
                    {
                        AcademicYear = year!,
                        TotalGpaPoints = FormatGpaPoints(item),
                        MajorRank = rank.Value
                    });
                }
            }

            payload.YearRanks = payload.YearRanks
                .OrderByDescending(r => r.AcademicYear, StringComparer.Ordinal)
                .ToList();

            return payload;
        }
        catch
        {
            return null;
        }
    }

    private static string? GetString(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            _ => null
        };
    }

    private static int? ParseRankInt(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value)) return null;
        switch (value.ValueKind)
        {
            case JsonValueKind.Number when value.TryGetInt32(out var num) && num > 0:
                return num;
            case JsonValueKind.String:
                var trimmed = (value.GetString() ?? string.Empty).Trim();
                if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                    return parsed;
                return null;
            default:
                return null;
        }
    }

    private static string FormatGpaPoints(JsonElement item)
    {
        if (!item.TryGetProperty("ZJD", out var value)) return "--";
        return value.ValueKind switch
        {
            JsonValueKind.String => (value.GetString() ?? "--").Trim(),
            JsonValueKind.Number => value.TryGetDouble(out var d)
                ? d.ToString("F1", CultureInfo.InvariantCulture)
                : "--",
            _ => "--"
        };
    }

    /// <summary>
    /// 把排名写回成绩列表，与 macOS applyOneFormRanks 等价：
    /// 先按「学期+课程名」精确匹配，其次同课程名唯一候选，最后回退上次同步的旧排名。
    /// </summary>
    public static void ApplyRanks(
        OneFormRankPayload? payload,
        IReadOnlyList<GradeItem> grades,
        IReadOnlyDictionary<string, string>? previousRanks = null)
    {
        if (grades.Count == 0) return;

        var byTermAndCourse = new Dictionary<string, int>(StringComparer.Ordinal);
        var candidatesByCourse = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        if (payload != null)
        {
            foreach (var cr in payload.CourseRanks)
            {
                var normalized = NormalizeCourse(cr.CourseName);
                byTermAndCourse[$"{cr.TermName}|{normalized}"] = cr.MajorRank;
                if (!candidatesByCourse.TryGetValue(normalized, out var list))
                {
                    list = new List<int>();
                    candidatesByCourse[normalized] = list;
                }
                list.Add(cr.MajorRank);
            }
        }

        foreach (var grade in grades)
        {
            var normalized = NormalizeCourse(grade.CourseName);
            var key = $"{grade.TermName}|{normalized}";

            if (byTermAndCourse.TryGetValue(key, out var rank))
            {
                grade.MajorRank = rank.ToString(CultureInfo.InvariantCulture);
                continue;
            }

            if (candidatesByCourse.TryGetValue(normalized, out var candidates) && candidates.Count == 1)
            {
                grade.MajorRank = candidates[0].ToString(CultureInfo.InvariantCulture);
                continue;
            }

            if (string.IsNullOrEmpty(grade.MajorRank) && previousRanks != null &&
                previousRanks.TryGetValue(grade.Id, out var previous))
            {
                grade.MajorRank = previous;
            }
        }
    }

    private static string NormalizeCourse(string name) =>
        (name ?? string.Empty)
            .Trim()
            .Replace("（", "(")
            .Replace("）", ")")
            .Replace(" ", "")
            .ToUpperInvariant();
}
