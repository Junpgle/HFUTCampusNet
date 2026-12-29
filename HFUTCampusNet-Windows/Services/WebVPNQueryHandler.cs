using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace HFUTCampusNet;

internal sealed class WebVPNQueryHandler : DelegatingHandler
{
    private static readonly HttpMessageInvoker Gateway = new(new HttpClientHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = System.Net.DecompressionMethods.All
    });

    private static int active;
    internal static bool IsActive => Volatile.Read(ref active) > 0;
    internal static event Action? ActivityChanged;

    private readonly HttpMessageInvoker gateway;
    internal WebVPNQueryHandler(HttpMessageHandler direct, HttpMessageInvoker? gateway = null) : base(direct)
    {
        this.gateway = gateway ?? Gateway;
    }

    internal static bool Eligible(HttpRequestMessage request)
    {
        var uri = request.RequestUri;
        if (uri == null || uri.Host is not ("jxglstu.hfut.edu.cn" or "jwglapp.hfut.edu.cn" or
            "121.251.19.62" or "lib.hfut.edu.cn" or "ehall.hfut.edu.cn" or "oneform.hfut.edu.cn")) return false;
        var path = uri.AbsolutePath;
        if (request.Method == HttpMethod.Get)
            return !path.Contains("/auth/") && !path.Contains("/login") && !path.Contains("/keyboard");
        return request.Method == HttpMethod.Post && (path is "/charge/feeitem/getThirdData"
            or "/eams5-student/ws/schedule-table/datum" or "/eams-micro-server/api/v1/room/place/rooms"
            or "/svc/circulate/myLibCall/listMyLibStatis" or "/svc/circulate/collectionSearch/getCollectionSearch"
            || path.StartsWith("/api/admin/dataway/xshx/", StringComparison.Ordinal));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (!Eligible(request)) return await base.SendAsync(request, token).ConfigureAwait(false);
        var original = request.RequestUri!;
        var session = WebVPNWindow.Session;
        var owner = SettingsManager.Shared.CasTgcCookie;
        if (session == null && string.IsNullOrWhiteSpace(owner))
            return await base.SendAsync(request, token).ConfigureAwait(false);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        // Snapshot before the direct handler can follow redirects or modify headers.
        using var retry = new HttpRequestMessage(request.Method, WebVPN.ConvertAddress(original.AbsoluteUri)!);
        foreach (var h in request.Headers)
            if (!h.Key.Equals("Host", StringComparison.OrdinalIgnoreCase))
                retry.Headers.TryAddWithoutValidation(h.Key, h.Value);
        if (request.Content != null)
        {
            retry.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            foreach (var h in request.Content.Headers) retry.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
        }
        try
        {
            var response = await base.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if ((int)response.StatusCode is not (408 or 502 or 503 or 504)) return response;
            response.Dispose();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && timeout.IsCancellationRequested) { }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.NameResolutionError
            or HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded) { }

        token.ThrowIfCancellationRequested();
        if (owner != SettingsManager.Shared.CasTgcCookie) throw new HttpRequestException("账号已切换，请重试。");
        session ??= await WebVPNWindow.AuthorizeAsync().WaitAsync(token).ConfigureAwait(false);
        if (session == null) throw new HttpRequestException("直连失败，请在偏好设置中登录 WebVPN。");
        if (session != WebVPNWindow.Session || owner != SettingsManager.Shared.CasTgcCookie)
            throw new HttpRequestException("WebVPN 会话已变更，请重试。");
        var service = retry.Headers.TryGetValues("Cookie", out var values) ? "; " + string.Join("; ", values) : "";
        retry.Headers.Remove("Cookie");
        retry.Headers.TryAddWithoutValidation("Cookie", session + service);
        if (retry.Headers.Remove("Origin")) retry.Headers.TryAddWithoutValidation("Origin", WebVPN.Login.TrimEnd('/'));
        if (retry.Headers.Referrer is Uri referer && referer.Host == original.Host)
            retry.Headers.Referrer = new Uri(WebVPN.ConvertAddress(referer.AbsoluteUri)!);
        HttpResponseMessage result;
        Interlocked.Increment(ref active);
        ActivityChanged?.Invoke();
        try
        {
            result = await gateway.SendAsync(retry, token).ConfigureAwait(false);
            try { await result.Content.LoadIntoBufferAsync().WaitAsync(token).ConfigureAwait(false); }
            catch { result.Dispose(); throw; }
        }
        finally
        {
            Interlocked.Decrement(ref active);
            ActivityChanged?.Invoke();
        }
        if (owner != SettingsManager.Shared.CasTgcCookie)
        {
            result.Dispose();
            throw new HttpRequestException("账号已切换，请重试。");
        }
        if ((int)result.StatusCode is >= 300 and < 400 or 401 or 403)
        {
            result.Dispose();
            WebVPNWindow.Invalidate(session);
            throw new HttpRequestException("请在偏好设置中重新登录 WebVPN 或对应服务。");
        }
        return result;
    }
}
