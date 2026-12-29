using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading.Tasks;

namespace HFUTCampusNet;

/// <summary>
/// 支持连接诊断的全部合工大校园服务清单（1:1 复刻 macOS CampusDiagnosticServiceID）。
/// </summary>
public enum CampusDiagnosticServiceID
{
    PortalGateway,
    CampusSelfService,
    CasSSO,
    HuiXin,
    EamsCourse,
    JwglApp,
    OneForm,
    EhallPortrait,
    Library
}

public static class CampusDiagnosticServiceExtensions
{
    public static readonly CampusDiagnosticServiceID[] AllCases = Enum.GetValues<CampusDiagnosticServiceID>();

    public static string DisplayName(this CampusDiagnosticServiceID id) => id switch
    {
        CampusDiagnosticServiceID.PortalGateway => "校园网网关",
        CampusDiagnosticServiceID.CampusSelfService => "校园网自服务",
        CampusDiagnosticServiceID.CasSSO => "统一身份认证 CAS",
        CampusDiagnosticServiceID.HuiXin => "汇信一卡通与电费",
        CampusDiagnosticServiceID.EamsCourse => "教务系统 EAMS",
        CampusDiagnosticServiceID.JwglApp => "教务移动接口",
        CampusDiagnosticServiceID.OneForm => "一表通排名服务",
        CampusDiagnosticServiceID.EhallPortrait => "EHALL 综合画像",
        CampusDiagnosticServiceID.Library => "图书馆与 OPAC",
        _ => id.ToString()
    };

    public static string EndpointUrl(this CampusDiagnosticServiceID id) => id switch
    {
        CampusDiagnosticServiceID.PortalGateway => "http://172.18.3.3/",
        CampusDiagnosticServiceID.CampusSelfService => "https://xywzz.hfut.edu.cn:8443/Self/dashboard",
        CampusDiagnosticServiceID.CasSSO => "https://cas.hfut.edu.cn/cas/login",
        CampusDiagnosticServiceID.HuiXin => "http://121.251.19.62/berserker-secure/keyboard",
        CampusDiagnosticServiceID.EamsCourse => "http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table",
        CampusDiagnosticServiceID.JwglApp => "https://jwglapp.hfut.edu.cn/",
        CampusDiagnosticServiceID.OneForm => "https://oneform.hfut.edu.cn/",
        CampusDiagnosticServiceID.EhallPortrait => "https://ehall.hfut.edu.cn/",
        CampusDiagnosticServiceID.Library => "https://lib.hfut.edu.cn/",
        _ => "https://www.hfut.edu.cn/"
    };

    public static string HostDisplay(this CampusDiagnosticServiceID id)
    {
        if (Uri.TryCreate(id.EndpointUrl(), UriKind.Absolute, out var uri))
        {
            return uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
        }
        return id.EndpointUrl();
    }

    public static string IconGlyph(this CampusDiagnosticServiceID id) => id switch
    {
        CampusDiagnosticServiceID.PortalGateway => "\uE701",     // Wifi
        CampusDiagnosticServiceID.CampusSelfService => "\uE774", // Globe
        CampusDiagnosticServiceID.CasSSO => "\uE8D7",            // Permissions/Key
        CampusDiagnosticServiceID.HuiXin => "\uE945",            // LightningBolt
        CampusDiagnosticServiceID.EamsCourse => "\uE787",        // Calendar
        CampusDiagnosticServiceID.JwglApp => "\uE80F",           // Building/Home
        CampusDiagnosticServiceID.OneForm => "\uE9D2",           // BarChart
        CampusDiagnosticServiceID.EhallPortrait => "\uE77B",     // Contact
        CampusDiagnosticServiceID.Library => "\uE8F1",           // Library
        _ => "\uE9CE"
    };

    public static Color AccentColor(this CampusDiagnosticServiceID id) => id switch
    {
        CampusDiagnosticServiceID.PortalGateway => Color.FromRgb(10, 132, 255),
        CampusDiagnosticServiceID.CampusSelfService => Color.FromRgb(50, 173, 230),
        CampusDiagnosticServiceID.CasSSO => Color.FromRgb(88, 86, 214),
        CampusDiagnosticServiceID.HuiXin => Color.FromRgb(255, 149, 0),
        CampusDiagnosticServiceID.EamsCourse => Color.FromRgb(175, 82, 222),
        CampusDiagnosticServiceID.JwglApp => Color.FromRgb(52, 199, 89),
        CampusDiagnosticServiceID.OneForm => Color.FromRgb(0, 199, 190),
        CampusDiagnosticServiceID.EhallPortrait => Color.FromRgb(48, 176, 199),
        CampusDiagnosticServiceID.Library => Color.FromRgb(162, 132, 94),
        _ => Color.FromRgb(10, 132, 255)
    };

    public static List<CampusDiagnosticServiceID> ServicesForSection(
        CampusMainSection section,
        int usageTab = 0,
        int academicTab = 0)
    {
        _ = academicTab;
        return section switch
        {
            CampusMainSection.Dashboard or CampusMainSection.Settings => AllCases.ToList(),
            CampusMainSection.HistoryStats => usageTab == 0
                ? new() { CampusDiagnosticServiceID.PortalGateway, CampusDiagnosticServiceID.CampusSelfService }
                : new() { CampusDiagnosticServiceID.HuiXin, CampusDiagnosticServiceID.CasSSO },
            CampusMainSection.StudentPortrait => new() { CampusDiagnosticServiceID.EhallPortrait, CampusDiagnosticServiceID.CasSSO },
            CampusMainSection.CourseSchedule => new() { CampusDiagnosticServiceID.EamsCourse, CampusDiagnosticServiceID.CasSSO },
            CampusMainSection.Academic => new() { CampusDiagnosticServiceID.EamsCourse, CampusDiagnosticServiceID.JwglApp, CampusDiagnosticServiceID.OneForm, CampusDiagnosticServiceID.CasSSO },
            CampusMainSection.EmptyClassroom => new() { CampusDiagnosticServiceID.JwglApp, CampusDiagnosticServiceID.EamsCourse, CampusDiagnosticServiceID.CasSSO },
            CampusMainSection.Library => new() { CampusDiagnosticServiceID.Library, CampusDiagnosticServiceID.CasSSO },
            _ => AllCases.ToList()
        };
    }
}

public enum DiagnosticHealthStatus
{
    Idle,
    Checking,
    Healthy,
    Warning,
    Failed
}

public enum CampusAuthCheckKind
{
    Unknown,
    Checking,
    Valid,
    Expired,
    NotLoggedIn,
    Unreachable
}

public sealed record CampusAuthCheckState(CampusAuthCheckKind Kind, string Message = "")
{
    public static CampusAuthCheckState Unknown { get; } = new(CampusAuthCheckKind.Unknown);
    public static CampusAuthCheckState Checking { get; } = new(CampusAuthCheckKind.Checking);
    public static CampusAuthCheckState NotLoggedIn { get; } = new(CampusAuthCheckKind.NotLoggedIn);
    public static CampusAuthCheckState Valid(string msg) => new(CampusAuthCheckKind.Valid, msg);
    public static CampusAuthCheckState Expired(string msg) => new(CampusAuthCheckKind.Expired, msg);
    public static CampusAuthCheckState Unreachable(string msg) => new(CampusAuthCheckKind.Unreachable, msg);

    public string ShortLabel => Kind switch
    {
        CampusAuthCheckKind.Unknown => "未检测",
        CampusAuthCheckKind.Checking => "检测中…",
        CampusAuthCheckKind.Valid => "有效",
        CampusAuthCheckKind.Expired => "已失效",
        CampusAuthCheckKind.NotLoggedIn => "未登录",
        CampusAuthCheckKind.Unreachable => "不可达",
        _ => "未检测"
    };

    public string DetailText => Kind switch
    {
        CampusAuthCheckKind.Unknown => "尚未检测会话有效性",
        CampusAuthCheckKind.Checking => "正在校验登录状态…",
        CampusAuthCheckKind.NotLoggedIn => "尚未登录",
        _ => Message
    };

    public bool NeedsLoginAction => Kind is CampusAuthCheckKind.Expired or CampusAuthCheckKind.NotLoggedIn;
}

public enum DiagnosticQuickFix
{
    None,
    LoginPortal,
    RefreshSelfService,
    OpenUnifiedSSO,
    OpenSettings
}

public static class DiagnosticQuickFixExtensions
{
    public static string ButtonTitle(this DiagnosticQuickFix fix) => fix switch
    {
        DiagnosticQuickFix.LoginPortal => "一键登录网关",
        DiagnosticQuickFix.RefreshSelfService => "刷新自服务",
        DiagnosticQuickFix.OpenUnifiedSSO => "统一身份认证",
        DiagnosticQuickFix.OpenSettings => "前往配置",
        _ => string.Empty
    };
}

public sealed class CampusDiagnosticItemResult
{
    public CampusDiagnosticServiceID Id { get; set; }
    public DiagnosticHealthStatus Status { get; set; } = DiagnosticHealthStatus.Idle;
    public int? LatencyMs { get; set; }
    public int? HttpStatusCode { get; set; }
    public string Summary { get; set; } = "等待诊断";
    public DateTime? CheckedAt { get; set; }
    public DiagnosticQuickFix QuickFix { get; set; } = DiagnosticQuickFix.None;
}

/// <summary>
/// 独立无副作用的校园服务连接探测引擎（不自动跟随重定向，不泄露 Cookie/密码）。
/// </summary>
public sealed class CampusDiagnosticsRunner
{
    public static CampusDiagnosticsRunner Shared { get; } = new();

    private readonly HttpClient _probeClient;

    private CampusDiagnosticsRunner()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ServerCertificateCustomValidationCallback = CampusHttp.ValidateCertificate
        };
        _probeClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(6)
        };
    }

    public static string NormalizeTgcValue(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();
        if (value.StartsWith("CASTGC=", StringComparison.OrdinalIgnoreCase))
            value = value["CASTGC=".Length..].Trim();
        else if (value.StartsWith("TGC=", StringComparison.OrdinalIgnoreCase))
            value = value["TGC=".Length..].Trim();
        return value;
    }

    public async Task<(CampusAuthCheckState State, int? StatusCode, int? LatencyMs)> VerifyCasLoginAsync()
    {
        var tgc = NormalizeTgcValue(SettingsManager.Shared.CasTgcCookie);
        if (string.IsNullOrEmpty(tgc))
        {
            return (CampusAuthCheckState.NotLoggedIn, null, null);
        }

        var sw = Stopwatch.StartNew();
        try
        {
            const string url = "https://cas.hfut.edu.cn/cas/login?service=http%3A%2F%2Fjxglstu.hfut.edu.cn%2Feams5-student%2Fneusoft-sso%2Flogin";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            req.Headers.TryAddWithoutValidation("Cookie", $"CASTGC={tgc}; TGC={tgc}");
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };

            using var resp = await _probeClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            sw.Stop();
            int ms = Math.Max(1, (int)sw.ElapsedMilliseconds);
            int code = (int)resp.StatusCode;
            string location = resp.Headers.Location?.ToString() ?? string.Empty;

            if (code >= 500)
                return (CampusAuthCheckState.Unreachable($"服务端响应异常（HTTP {code}）"), code, ms);
            if ((code == 301 || code == 302) && location.Contains("ticket=", StringComparison.OrdinalIgnoreCase))
                return (CampusAuthCheckState.Valid($"统一认证有效（{ms} ms）"), code, ms);
            if (code == 200)
                return (CampusAuthCheckState.Expired("会话已过期，请重新统一认证"), code, ms);
            if (code is >= 301 and <= 303)
                return (CampusAuthCheckState.Expired($"未签发有效票据（HTTP {code}），请重新登录"), code, ms);

            return (CampusAuthCheckState.Unreachable($"异常响应（HTTP {code}）"), code, ms);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return (CampusAuthCheckState.Unreachable(FriendlyErrorMessage(ex)), null, Math.Max(1, (int)sw.ElapsedMilliseconds));
        }
    }

    public async Task<CampusDiagnosticItemResult> DiagnoseAsync(CampusDiagnosticServiceID service)
    {
        var sw = Stopwatch.StartNew();

        if (service == CampusDiagnosticServiceID.CasSSO)
        {
            var tgc = (SettingsManager.Shared.CasTgcCookie ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(tgc))
            {
                var (state, code, ms) = await VerifyCasLoginAsync().ConfigureAwait(false);
                return state.Kind switch
                {
                    CampusAuthCheckKind.Valid => new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Healthy, LatencyMs = ms,
                        HttpStatusCode = code, Summary = state.DetailText, CheckedAt = CourseCalendarHelper.BeijingNow
                    },
                    CampusAuthCheckKind.Expired => new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = ms,
                        HttpStatusCode = code, Summary = state.DetailText, CheckedAt = CourseCalendarHelper.BeijingNow,
                        QuickFix = DiagnosticQuickFix.OpenUnifiedSSO
                    },
                    CampusAuthCheckKind.NotLoggedIn => new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = ms,
                        HttpStatusCode = code, Summary = "尚未登录统一身份认证", CheckedAt = CourseCalendarHelper.BeijingNow,
                        QuickFix = DiagnosticQuickFix.OpenUnifiedSSO
                    },
                    _ => new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Failed, LatencyMs = ms,
                        HttpStatusCode = code, Summary = state.DetailText, CheckedAt = CourseCalendarHelper.BeijingNow
                    }
                };
            }
        }

        if (service == CampusDiagnosticServiceID.PortalGateway)
        {
            var status = await PortalAuthService.Shared.CheckStatusAsync().ConfigureAwait(false);
            sw.Stop();
            int ms = Math.Max(1, (int)sw.ElapsedMilliseconds);
            var now = CourseCalendarHelper.BeijingNow;

            if (status.Online)
            {
                string detail = string.IsNullOrEmpty(status.Ip)
                    ? $"已认证（{status.Username}）"
                    : $"已认证（{status.Username} · {status.Ip}）";
                return new CampusDiagnosticItemResult
                {
                    Id = service, Status = DiagnosticHealthStatus.Healthy, LatencyMs = ms,
                    HttpStatusCode = 200, Summary = $"网关连接正常，{detail}", CheckedAt = now
                };
            }

            if (PortalAuthService.Shared.LastGatewayReachable)
            {
                return new CampusDiagnosticItemResult
                {
                    Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = ms,
                    HttpStatusCode = 200, Summary = "网关可达但未认证", CheckedAt = now,
                    QuickFix = DiagnosticQuickFix.LoginPortal
                };
            }

            return new CampusDiagnosticItemResult
            {
                Id = service, Status = DiagnosticHealthStatus.Failed, LatencyMs = ms,
                HttpStatusCode = null, Summary = "未连接校园网或网关不可达（172.18.3.3）", CheckedAt = now
            };
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, service.EndpointUrl());
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };

            if (service == CampusDiagnosticServiceID.CampusSelfService)
            {
                var rawCookie = (SettingsManager.Shared.SessionCookie ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(rawCookie))
                {
                    var cookieHeader = rawCookie.Contains("JSESSIONID=", StringComparison.OrdinalIgnoreCase)
                        ? rawCookie
                        : $"JSESSIONID={rawCookie}";
                    req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
                }
            }
            else if (service == CampusDiagnosticServiceID.EamsCourse)
            {
                var courseCookie = (SettingsManager.Shared.CourseSessionCookie ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(courseCookie))
                {
                    var cookieHeader = courseCookie.Contains("SESSION=", StringComparison.OrdinalIgnoreCase)
                        ? courseCookie
                        : $"SESSION={courseCookie}";
                    req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
                }
            }

            using var resp = await _probeClient.SendAsync(req).ConfigureAwait(false);
            sw.Stop();
            int ms = Math.Max(1, (int)sw.ElapsedMilliseconds);
            int code = (int)resp.StatusCode;
            string location = resp.Headers.Location?.ToString() ?? string.Empty;
            string bodyPreview = string.Empty;
            try
            {
                var bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if (bytes.Length > 0)
                {
                    bodyPreview = Encoding.UTF8.GetString(bytes, 0, Math.Min(65536, bytes.Length));
                }
            }
            catch { }

            return EvaluateHttpResponse(service, code, ms, bodyPreview, location);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new CampusDiagnosticItemResult
            {
                Id = service,
                Status = DiagnosticHealthStatus.Failed,
                LatencyMs = Math.Max(1, (int)sw.ElapsedMilliseconds),
                HttpStatusCode = null,
                Summary = FriendlyErrorMessage(ex),
                CheckedAt = CourseCalendarHelper.BeijingNow
            };
        }
    }

    private static CampusDiagnosticItemResult EvaluateHttpResponse(
        CampusDiagnosticServiceID service,
        int statusCode,
        int latencyMs,
        string bodyPreview,
        string location)
    {
        var now = CourseCalendarHelper.BeijingNow;
        if (statusCode >= 500)
        {
            return new CampusDiagnosticItemResult
            {
                Id = service, Status = DiagnosticHealthStatus.Failed, LatencyMs = latencyMs,
                HttpStatusCode = statusCode, Summary = $"服务端响应异常（HTTP {statusCode}）", CheckedAt = now
            };
        }

        var s = SettingsManager.Shared;
        switch (service)
        {
            case CampusDiagnosticServiceID.CampusSelfService:
                if (statusCode == 200)
                {
                    var lower = bodyPreview.ToLowerInvariant();
                    if (lower.Contains("randomcode") || lower.Contains("self_login"))
                    {
                        return new CampusDiagnosticItemResult
                        {
                            Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = latencyMs,
                            HttpStatusCode = statusCode, Summary = "服务可达，但会话已失效或需重新登录",
                            CheckedAt = now, QuickFix = DiagnosticQuickFix.RefreshSelfService
                        };
                    }
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Healthy, LatencyMs = latencyMs,
                        HttpStatusCode = statusCode, Summary = "自服务连接与会话均正常", CheckedAt = now
                    };
                }
                if (statusCode is 301 or 302 or 401 or 403)
                {
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = latencyMs,
                        HttpStatusCode = statusCode, Summary = $"服务可达，需要重新建立自服务会话（HTTP {statusCode}）",
                        CheckedAt = now, QuickFix = DiagnosticQuickFix.RefreshSelfService
                    };
                }
                break;

            case CampusDiagnosticServiceID.CasSSO:
                if (statusCode is >= 200 and <= 399)
                {
                    bool hasTgc = !string.IsNullOrEmpty(s.CasTgcCookie);
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = hasTgc ? DiagnosticHealthStatus.Healthy : DiagnosticHealthStatus.Warning,
                        LatencyMs = latencyMs, HttpStatusCode = statusCode,
                        Summary = hasTgc ? "CAS 服务可达，已持有统一认证会话" : "CAS 服务可达，但尚未登录统一身份认证",
                        CheckedAt = now, QuickFix = hasTgc ? DiagnosticQuickFix.None : DiagnosticQuickFix.OpenUnifiedSSO
                    };
                }
                break;

            case CampusDiagnosticServiceID.HuiXin:
                if (statusCode is >= 200 and <= 399)
                {
                    if (string.IsNullOrEmpty(s.HuixinAuthToken))
                    {
                        return new CampusDiagnosticItemResult
                        {
                            Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = latencyMs,
                            HttpStatusCode = statusCode, Summary = "汇信服务可达，但尚未获取授权令牌（请重新统一认证）",
                            CheckedAt = now, QuickFix = DiagnosticQuickFix.OpenUnifiedSSO
                        };
                    }
                    if (!s.IsDormConfigured)
                    {
                        return new CampusDiagnosticItemResult
                        {
                            Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = latencyMs,
                            HttpStatusCode = statusCode, Summary = "汇信服务与令牌就绪，尚未绑定宿舍电费房间号",
                            CheckedAt = now, QuickFix = DiagnosticQuickFix.OpenSettings
                        };
                    }
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Healthy, LatencyMs = latencyMs,
                        HttpStatusCode = statusCode, Summary = "汇信接口可达，令牌与宿舍配置已就绪", CheckedAt = now
                    };
                }
                break;

            case CampusDiagnosticServiceID.EamsCourse:
            {
                var lowerLoc = location.ToLowerInvariant();
                bool redirectsToLogin = lowerLoc.Contains("cas.hfut.edu.cn") || lowerLoc.Contains("/login") || lowerLoc.Contains("neusoft-sso");
                bool redirectsToCourseInfo = lowerLoc.Contains("/for-std/course-table/info/");
                var lowerBody = bodyPreview.ToLowerInvariant();
                bool isLoginBody = lowerBody.Contains("name=\"password\"") || lowerBody.Contains("id=\"fm1\"");
                if ((statusCode == 200 && !isLoginBody)
                    || ((statusCode is 301 or 302) && redirectsToCourseInfo && !redirectsToLogin))
                {
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Healthy, LatencyMs = latencyMs,
                        HttpStatusCode = statusCode, Summary = "教务系统可达，课表会话有效", CheckedAt = now
                    };
                }
                if (statusCode is 301 or 302 or 401 or 403 || redirectsToLogin || isLoginBody)
                {
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = DiagnosticHealthStatus.Warning, LatencyMs = latencyMs,
                        HttpStatusCode = statusCode, Summary = "教务系统可达，当前教务会话已过期（需重新同步或统一认证）",
                        CheckedAt = now, QuickFix = DiagnosticQuickFix.OpenUnifiedSSO
                    };
                }
                break;
            }

            case CampusDiagnosticServiceID.JwglApp:
                if (statusCode is >= 200 and <= 499)
                {
                    bool hasJwt = !string.IsNullOrEmpty(s.UniAppJwt);
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = hasJwt ? DiagnosticHealthStatus.Healthy : DiagnosticHealthStatus.Warning,
                        LatencyMs = latencyMs, HttpStatusCode = statusCode,
                        Summary = hasJwt ? "教务移动接口可达，授权凭证已就绪" : "教务移动接口可达，但缺少 JWT 凭证（请统一认证）",
                        CheckedAt = now, QuickFix = hasJwt ? DiagnosticQuickFix.None : DiagnosticQuickFix.OpenUnifiedSSO
                    };
                }
                break;

            case CampusDiagnosticServiceID.OneForm:
                if (statusCode is >= 200 and <= 499)
                {
                    bool hasToken = !string.IsNullOrEmpty(s.OneFormAuthToken);
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = hasToken ? DiagnosticHealthStatus.Healthy : DiagnosticHealthStatus.Warning,
                        LatencyMs = latencyMs, HttpStatusCode = statusCode,
                        Summary = hasToken ? "一表通接口可达，授权凭证已就绪" : "一表通接口可达，但尚未获取授权凭证（请统一认证）",
                        CheckedAt = now, QuickFix = hasToken ? DiagnosticQuickFix.None : DiagnosticQuickFix.OpenUnifiedSSO
                    };
                }
                break;

            case CampusDiagnosticServiceID.EhallPortrait:
                if (statusCode is >= 200 and <= 499)
                {
                    bool hasAuth = !string.IsNullOrEmpty(s.EhallAuthToken) || !string.IsNullOrEmpty(s.CasTgcCookie);
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = hasAuth ? DiagnosticHealthStatus.Healthy : DiagnosticHealthStatus.Warning,
                        LatencyMs = latencyMs, HttpStatusCode = statusCode,
                        Summary = hasAuth ? "EHALL 服务可达，会话凭证已就绪" : "EHALL 服务可达，但尚未登录统一身份认证",
                        CheckedAt = now, QuickFix = hasAuth ? DiagnosticQuickFix.None : DiagnosticQuickFix.OpenUnifiedSSO
                    };
                }
                break;

            case CampusDiagnosticServiceID.Library:
                if (statusCode is >= 200 and <= 499)
                {
                    bool hasToken = !string.IsNullOrEmpty(s.LibraryToken);
                    return new CampusDiagnosticItemResult
                    {
                        Id = service, Status = hasToken ? DiagnosticHealthStatus.Healthy : DiagnosticHealthStatus.Warning,
                        LatencyMs = latencyMs, HttpStatusCode = statusCode,
                        Summary = hasToken ? "图书馆服务可达，借阅凭证已就绪" : "图书馆服务可达（馆藏可检索），借阅需先统一认证",
                        CheckedAt = now, QuickFix = hasToken ? DiagnosticQuickFix.None : DiagnosticQuickFix.OpenUnifiedSSO
                    };
                }
                break;
        }

        return new CampusDiagnosticItemResult
        {
            Id = service,
            Status = statusCode is >= 200 and <= 399 ? DiagnosticHealthStatus.Healthy : DiagnosticHealthStatus.Warning,
            LatencyMs = latencyMs,
            HttpStatusCode = statusCode,
            Summary = $"服务已响应（HTTP {statusCode}）",
            CheckedAt = now
        };
    }

    public static string FriendlyErrorMessage(Exception ex)
    {
        if (ex is TaskCanceledException)
            return "连接超时（请检查网络或校园网/VPN 状态）";
        if (ex is AuthenticationException || ex.InnerException is AuthenticationException)
            return "TLS 证书校验失败";
        if (ex is HttpRequestException hre)
        {
            if (hre.InnerException is SocketException se)
            {
                return se.SocketErrorCode switch
                {
                    SocketError.HostNotFound or SocketError.TryAgain => "DNS 解析失败（无法解析主机域名）",
                    SocketError.ConnectionRefused or SocketError.NetworkUnreachable or SocketError.HostUnreachable
                        => "无法连接主机（请确认已连入校园网或 VPN）",
                    SocketError.TimedOut => "连接超时（请检查网络或校园网/VPN 状态）",
                    _ => $"网络请求失败：{hre.Message}"
                };
            }
            if (hre.InnerException is AuthenticationException)
                return "TLS 证书校验失败";
            return $"网络请求失败：{hre.Message}";
        }
        return $"诊断异常：{ex.Message}";
    }

    public static string BuildPlainTextReport(IEnumerable<CampusDiagnosticItemResult> results)
    {
        var sb = new StringBuilder();
        sb.AppendLine("HFUT 校园网助手 · 服务连接诊断报告");
        sb.AppendLine($"时间：{CourseCalendarHelper.BeijingNow:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"系统：{Environment.OSVersion.VersionString}");
        sb.AppendLine("----------------------------------------");

        foreach (var item in results)
        {
            string statusLabel = item.Status switch
            {
                DiagnosticHealthStatus.Healthy => "正常",
                DiagnosticHealthStatus.Warning => "待处理",
                DiagnosticHealthStatus.Failed => "异常",
                DiagnosticHealthStatus.Checking => "检测中",
                _ => "未检测"
            };
            string codePart = item.HttpStatusCode.HasValue ? $"HTTP {item.HttpStatusCode.Value}" : "无HTTP响应";
            string latencyPart = item.LatencyMs.HasValue ? $"{item.LatencyMs.Value} ms" : "--";
            sb.AppendLine($"[{statusLabel}] {item.Id.DisplayName()} ({item.Id.HostDisplay()}) · {codePart} · {latencyPart}");
            sb.AppendLine($"    {item.Summary}");
        }
        return sb.ToString().TrimEnd();
    }
}
