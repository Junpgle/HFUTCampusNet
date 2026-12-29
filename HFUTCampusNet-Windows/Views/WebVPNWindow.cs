using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Wpf;

namespace HFUTCampusNet;

internal sealed class WebVPNWindow : Window
{
    private static WebVPNWindow? current;
    private bool fillRequested;
    private bool loginWindow;
    private ulong navigationId;
    private bool restoring;
    private const string TicketName = "wengine_vpn_ticketwebvpn_hfut_edu_cn";
    private const string CasEntry = WebVPN.Login + "login?cas_login=true";
    private readonly string account = SettingsManager.Shared.PortalUsername ?? "";
    private static readonly string TicketFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HFUTCampusNet", "webvpn.bin");

    internal static void RestoreSession()
    {
        if (File.Exists(TicketFile)) Open(WebVPN.Login, silent: true);
    }

    private string? ReadTicket()
    {
        if (account.Length == 0 || !File.Exists(TicketFile)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TicketFile),
                Encoding.UTF8.GetBytes(account), DataProtectionScope.CurrentUser));
        }
        catch (Exception) { return null; }
    }

    private void SaveTicket(string ticket)
    {
        if (account.Length == 0 || string.IsNullOrEmpty(ticket)) return;
        try
        {
            File.WriteAllBytes(TicketFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(ticket),
                Encoding.UTF8.GetBytes(account), DataProtectionScope.CurrentUser));
        }
        catch (Exception) { Title = "WebVPN · 仅本次运行有效"; }
    }

    private static void ForgetTicket()
    {
        try { File.Delete(TicketFile); }
        catch (Exception) { /* In-memory state is still cleared. */ }
    }
    private static volatile string? currentCookie;
    private static DateTime expires = DateTime.MaxValue;
    internal static event Action? SessionChanged;
    private static string? cookie
    {
        get => currentCookie;
        set { currentCookie = value; SessionChanged?.Invoke(); }
    }
    internal static void Invalidate(string session)
    {
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            if (Session == session) cookie = null;
        });
    }
    private static volatile string? owner;
    internal static string? Session => owner == SettingsManager.Shared.CasTgcCookie && current?.account == SettingsManager.Shared.PortalUsername && DateTime.UtcNow < expires ? cookie : null;
    private readonly WebView2 browser = new()
    {
        CreationProperties = new CoreWebView2CreationProperties
        {
            UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                          "HFUTCampusNet", "WebVPN"),
            IsInPrivateModeEnabled = true
        }
    };

    private static TaskCompletionSource<string?>? pending;
    private static DateTime retryAfter;

    internal static Task<string?> AuthorizeAsync()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null || string.IsNullOrWhiteSpace(SettingsManager.Shared.CasTgcCookie))
            return Task.FromResult<string?>(null);
        return dispatcher.InvokeAsync(() =>
        {
            if (Session != null || current?.IsVisible == true || DateTime.UtcNow < retryAfter)
                return Task.FromResult(Session);
            if (pending != null) return pending.Task;
            if (owner != SettingsManager.Shared.CasTgcCookie) ClearSession();
            owner = SettingsManager.Shared.CasTgcCookie;
            var attempt = pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Open(WebVPN.Login, silent: true);
            _ = ExpireAsync(attempt);
            return attempt.Task;
        }).Task.Unwrap();
    }

    private static async Task ExpireAsync(TaskCompletionSource<string?> attempt)
    {
        await Task.Delay(10000);
        if (attempt != pending) return;
        retryAfter = DateTime.UtcNow.AddMinutes(1);
        pending = null;
        attempt.TrySetResult(null);
    }

    internal static void ClearSession()
    {
        ForgetTicket();
        cookie = null;
        pending?.TrySetResult(null);
        pending = null;
        retryAfter = DateTime.MinValue;
        var old = current;
        current = null;
        old?.Close();
        old?.browser.Dispose();
    }

    internal static async void Open(string address, bool silent = false)
    {
        if (!address.StartsWith(WebVPN.Login, StringComparison.Ordinal)) return;
        var tgc = SettingsManager.Shared.CasTgcCookie;
        if (current != null && (owner != tgc || current.account != SettingsManager.Shared.PortalUsername)) ClearSession();
        owner = tgc;
        var window = current ??= new WebVPNWindow();
        if (!silent)
        {
            window.loginWindow = window.fillRequested = address == WebVPN.Login;
            window.Show();
            window.Activate();
            if (pending != null) { await window.FillPortalLoginAsync(); return; }
        }
        try
        {
            if (silent) new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            var view = window.browser;
            await view.EnsureCoreWebView2Async();
            if (window != current) return;
            var manager = view.CoreWebView2.CookieManager;
            if (!string.IsNullOrWhiteSpace(tgc))
            {
                foreach (var name in new[] { "CASTGC", "TGC" })
                {
                    var ticket = manager.CreateCookie(name, tgc, "cas.hfut.edu.cn", name == "CASTGC" ? "/" : "/cas");
                    ticket.IsSecure = ticket.IsHttpOnly = true;
                    manager.AddOrUpdateCookie(ticket);
                }
            }
            if (address == WebVPN.Login && Session == null)
            {
                var saved = window.ReadTicket();
                window.restoring = !string.IsNullOrEmpty(saved);
                if (window.restoring)
                {
                    var vpn = manager.CreateCookie(TicketName, saved!, "webvpn.hfut.edu.cn", "/");
                    vpn.IsSecure = vpn.IsHttpOnly = true;
                    manager.AddOrUpdateCookie(vpn);
                }
                else address = CasEntry;
            }
            view.CoreWebView2.Navigate(address);
        }
        catch (Exception e) { window.Title = "WebVPN 登录失败 · " + e.Message; }
    }

    private static bool IsPortalLogin(Uri url)
    {
        if (url.Scheme != "https" || !url.IsDefaultPort || url.UserInfo.Length > 0) return false;
        if (url.Host == "cas.hfut.edu.cn") return url.AbsolutePath == "/cas/login";
        if (url.Host != "webvpn.hfut.edu.cn") return false;
        if (url.AbsolutePath == "/cas/login") return true;
        return Uri.TryCreate(WebVPN.ConvertAddress(url.AbsoluteUri), UriKind.Absolute, out var target)
            && target.Scheme is "http" or "https" && target.IsDefaultPort
            && target.Host == "cas.hfut.edu.cn" && target.AbsolutePath == "/cas/login";
    }

    private async Task FillPortalLoginAsync()
    {
        if (!fillRequested || !IsVisible || browser.Source is not Uri address || !IsPortalLogin(address)) return;
        var account = SettingsManager.Shared.PortalUsername?.Trim();
        var secret = SettingsManager.Shared.CasPassword;
        if (string.IsNullOrEmpty(account) || string.IsNullOrEmpty(secret)) return;
        var filled = await browser.ExecuteScriptAsync($$"""
            (() => {
                if (location.href !== {{JsonSerializer.Serialize(address.AbsoluteUri)}} || window !== window.top) return false;
                const visible = el => !el.disabled && !el.readOnly && el.getClientRects().length;
                const pass = [...document.querySelectorAll('input[type=password]')].find(visible);
                if (!pass || pass.value || (pass.form && new URL(pass.form.action, location.href).origin !== location.origin)) return false;
                const user = [...(pass.form || document).querySelectorAll('input')].find(el =>
                    visible(el) && ['text','email','tel','number'].includes(el.type) &&
                    /username|account|学号|账号|用户名/i.test(el.name + ' ' + el.id + ' ' + el.placeholder));
                const account = {{JsonSerializer.Serialize(account)}};
                if (!user || (user.value && user.value !== account)) return false;
                for (const [field, value] of [[user, account], [pass, {{JsonSerializer.Serialize(secret)}}]]) {
                    field.value = value;
                    field.dispatchEvent(new Event('input', {bubbles:true}));
                    field.dispatchEvent(new Event('change', {bubbles:true}));
                }
                document.getElementById("capcha")?.focus();
                return true;
            })()
            """);
        if (filled == "true") fillRequested = false;
    }

    private WebVPNWindow()
    {
        Title = "合工大 WebVPN";
        Width = 980;
        Height = 720;
        Content = browser;
        Closing += (_, e) => { if (current == this) { e.Cancel = true; Hide(); } };
        browser.NavigationStarting += (_, e) => navigationId = e.NavigationId;
        browser.NavigationCompleted += async (_, e) =>
        {
            try
            {
                if (e.IsSuccess && e.HttpStatusCode < 400) await FillPortalLoginAsync();
                if (browser.Source?.Host != "webvpn.hfut.edu.cn") return;
                if (!e.IsSuccess || e.HttpStatusCode >= 400)
                {
                    cookie = null;
                    pending?.TrySetResult(null);
                    pending = null;
                    retryAfter = DateTime.UtcNow.AddMinutes(1);
                    Title = $"WebVPN 访问失败（HTTP {e.HttpStatusCode}）";
                    return;
                }
                var address = browser.Source;
                var path = address.AbsolutePath.ToLowerInvariant();
                if (restoring && path == "/login")
                {
                    restoring = false;
                    ForgetTicket();
                    if (loginWindow) browser.CoreWebView2.Navigate(CasEntry);
                    return;
                }
                for (var attempt = 0; attempt < 24; attempt++)
                {
                    if (attempt > 0) await Task.Delay(500);
                    if (current != this || navigationId != e.NavigationId) return;
                    var valid = await browser.ExecuteScriptAsync("""
                        (() => {
                            const text = document.title + " " + (document.body?.innerText || "");
                            if ([...document.querySelectorAll('input[type=password]')].some(el => el.getClientRects().length) ||
                                /访问被拒绝|没有权限访问|请先登录|统一身份认证登录/.test(text)) return false;
                            return (text.includes('校内资源') && /校内系统|图书馆资源/.test(text)) || /^\/(portal(\/|$)|https?(-[0-9]+)?\/[a-f0-9]{34,})/.test(location.pathname)
                                || !!document.querySelector('a[href*="logout"]')
                                || /退出登录|注销登录|退出系统|资源列表|我的收藏/.test(text);
                        })()
                        """);
                    if (current != this || browser.Source != address || navigationId != e.NavigationId) return;
                    var list = await browser.CoreWebView2.CookieManager.GetCookiesAsync(WebVPN.Login);
                    if (current != this || navigationId != e.NavigationId) return;
                    var header = string.Join("; ", list.Where(c => c.Domain.TrimStart('.') == "webvpn.hfut.edu.cn")
                        .Select(c => c.Name + "=" + c.Value));
                    expires = list.Where(c => !c.IsSession && c.Domain.TrimStart('.') == "webvpn.hfut.edu.cn")
                        .Select(c => c.Expires.ToUniversalTime()).DefaultIfEmpty(DateTime.MaxValue).Min();
                    var ticket = list.FirstOrDefault(c => c.Name == TicketName && c.Domain.TrimStart('.') == "webvpn.hfut.edu.cn");
                    cookie = ticket == null || ticket.Value.Length == 0 || header.Length == 0 || (path != "/" && IsPortalLogin(address)) || address.Scheme != "https" || path.StartsWith("/login") ||
                        path.StartsWith("/logout") || valid != "true" ? null : header;
                    if (cookie != null)
                    {
                        restoring = false;
                        SaveTicket(ticket!.Value);
                        if (loginWindow) Hide();
                        loginWindow = fillRequested = false;
                        pending?.TrySetResult(cookie);
                        pending = null;
                        break;
                    }
                    if (IsPortalLogin(address) || path.StartsWith("/login") || path.StartsWith("/logout")) break;
                }
                Title = "WebVPN · " + browser.Source?.Host;
            }
            catch (Exception) { if (current == this) cookie = null; }
        };
    }
}
