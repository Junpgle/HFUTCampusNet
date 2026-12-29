import Foundation
import WebKit
import AppKit
import LocalAuthentication

// The gateway issues this cookie even on the anonymous landing page.
// Persist it only after login, and verify it again before publishing a session.
// The ticket lives in local preferences instead of the login keychain: ad-hoc
// builds get a new code signature on every rebuild, which made the keychain
// ACL ask for the login keychain password on every launch. Restoring it is
// gated by Touch ID in WebVPNWindow.restoreSession().
private enum WebVPNVault {
    static let ticket = "wengine_vpn_ticketwebvpn_hfut_edu_cn"
    private static let defaultsKey = "campus_webvpn_session_tickets"

    private static func storedTickets() -> [String: String] {
        (UserDefaults.standard.dictionary(forKey: defaultsKey) as? [String: String]) ?? [:]
    }

    static func cookie(_ account: String) -> HTTPCookie? {
        guard !account.isEmpty, let value = storedTickets()[account], !value.isEmpty else { return nil }
        return HTTPCookie(properties: [.domain: WebVPN.gateway, .path: "/", .name: ticket,
            .value: value, .secure: "TRUE", HTTPCookiePropertyKey("HttpOnly"): "TRUE"])
    }

    static func save(_ cookie: HTTPCookie, account: String) {
        guard !account.isEmpty, cookie.name == ticket, !cookie.value.isEmpty else { return }
        var all = storedTickets()
        all[account] = cookie.value
        UserDefaults.standard.set(all, forKey: defaultsKey)
    }

    static func remove(_ account: String) {
        guard !account.isEmpty else { return }
        var all = storedTickets()
        guard all.removeValue(forKey: account) != nil else { return }
        UserDefaults.standard.set(all, forKey: defaultsKey)
    }
}

// Keep WebVPN credentials separate from the normal CAS and URLSession stores.
final class WebVPNWindow: NSObject, WKNavigationDelegate, WKHTTPCookieStoreObserver {
    static let shared = WebVPNWindow()
    private var window: NSWindow?
    private var browser: WKWebView?
    private var store = WKWebsiteDataStore.nonPersistent()

    private var owner: String?
    private var pending: [(Bool) -> Void] = []
    private var attempt = UUID()
    private var nextAttempt = Date.distantPast
    private var target: URL?
    private var responseOK = false
    private var pageID = UUID()
    private var fillRequested = false
    private var loginWindow = false
    private var triedEntry = false
    private var account = ""
    private var savedTicket: String?
    private var restoring = false
    private static let casEntry = URL(string: "https://webvpn.hfut.edu.cn/login?cas_login=true")!

    func restoreSession() {
        let user = SettingsManager.shared.portalUsername
        guard !user.isEmpty else { return }
        let identity = SettingsManager.shared.casTgcCookie
        let initialStore = store
        let saved = WebVPNVault.cookie(user)

        // Touch ID unlock is the fallback: only used after a silent CAS restore fails.
        func unlockSavedTicket() {
            guard let saved else { return }
            let context = LAContext()
            context.localizedCancelTitle = "暂不恢复"
            context.localizedFallbackTitle = "输入密码"
            context.evaluatePolicy(.deviceOwnerAuthentication, localizedReason: "验证身份以恢复合工大 WebVPN 会话") { [weak self] ok, _ in
                DispatchQueue.main.async {
                    guard let self, ok, self.store === initialStore,
                          user == SettingsManager.shared.portalUsername,
                          identity == SettingsManager.shared.casTgcCookie,
                          !WebVPNQuery.shared.hasSession, self.window?.isVisible != true else { return }
                    self.nextAttempt = .distantPast
                    self.restoreTicket(saved)
                }
            }
        }

        if let identity, !identity.isEmpty {
            authorize { ok in
                if !ok { DispatchQueue.main.async { unlockSavedTicket() } }
            }
        } else {
            unlockSavedTicket()
        }
    }

    private func restoreTicket(_ cookie: HTTPCookie) {
        prepare()
        savedTicket = cookie.value
        restoring = true
        let activeStore = store
        activeStore.httpCookieStore.setCookie(cookie) { [weak self] in
            guard let self, self.store === activeStore, self.restoring else { return }
            self.authorize { _ in self.restoring = false }
        }
    }

    // Coalesce background refreshes. A challenge stays in the embedded window
    // until the user explicitly opens it, never interrupting a background timer.
    func authorize(_ url: URL = WebVPN.login, completion: @escaping (Bool) -> Void) {
        if browser != nil && (owner != SettingsManager.shared.casTgcCookie || account != SettingsManager.shared.portalUsername) { clear() }
        if let target {
            if target == url { pending.append(completion) }
            else { pending.append { ok in
                if ok { self.authorize(url, completion: completion) } else { completion(false) }
            } }
            return
        }
        guard window?.isVisible != true, Date() >= nextAttempt,
              restoring || WebVPNQuery.shared.hasSession || !(SettingsManager.shared.casTgcCookie ?? "").isEmpty else {
            completion(false)
            return
        }
        prepare()
        pending.append(completion)
        target = url
        attempt = UUID()
        let id = attempt
        DispatchQueue.main.asyncAfter(deadline: .now() + 15) { [weak self] in
            if self?.attempt == id { self?.finish(false) }
        }
        load(url)
    }

    private func finish(_ ok: Bool) {
        guard target != nil else { return }
        attempt = UUID()
        target = nil
        nextAttempt = ok ? .distantPast : Date().addingTimeInterval(60)
        let callbacks = pending
        pending.removeAll()
        callbacks.forEach { $0(ok) }
    }

    func open(_ url: URL) {
        prepare()
        loginWindow = url == WebVPN.login
        fillRequested = loginWindow
        window?.makeKeyAndOrderFront(nil)
        if target != nil, let browser { fillPortalLogin(browser) }
        if target == nil {
            nextAttempt = .distantPast
            load(url)
        }
    }

    private func load(_ url: URL) {
        guard let browser else { return }
        let group = DispatchGroup()
        if let tgc = owner, !tgc.isEmpty {
            for name in ["CASTGC", "TGC"] {
                guard let cookie = HTTPCookie(properties: [
                    .domain: "cas.hfut.edu.cn", .path: name == "CASTGC" ? "/" : "/cas",
                    .name: name, .value: tgc, .secure: "TRUE", HTTPCookiePropertyKey("HttpOnly"): "TRUE"
                ]) else { continue }
                group.enter()
                store.httpCookieStore.setCookie(cookie) { group.leave() }
            }
        }
        let destination = url == WebVPN.login && !restoring && !WebVPNQuery.shared.hasSession ? Self.casEntry : url
        triedEntry = destination == Self.casEntry
        group.notify(queue: .main) { [weak browser] in browser?.load(URLRequest(url: destination)) }
    }

    private func prepare() {
        if browser != nil && (owner != SettingsManager.shared.casTgcCookie || account != SettingsManager.shared.portalUsername) { clear() }
        owner = SettingsManager.shared.casTgcCookie
        account = SettingsManager.shared.portalUsername
        if window == nil {
            let config = WKWebViewConfiguration()
            config.websiteDataStore = store
            let view = WKWebView(frame: .zero, configuration: config)
            view.navigationDelegate = self
            store.httpCookieStore.add(self)
            let panel = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 980, height: 720),
                                 styleMask: [.titled, .closable, .resizable, .miniaturizable],
                                 backing: .buffered, defer: false)
            panel.isReleasedWhenClosed = false
            panel.contentView = view
            panel.center()
            browser = view
            window = panel
        }
        window?.title = "合工大 WebVPN"
    }

    func clear() {
        WebVPNVault.remove(account)
        savedTicket = nil
        restoring = false
        loginWindow = false
        finish(false)
        fillRequested = false
        owner = nil
        nextAttempt = .distantPast
        store.httpCookieStore.remove(self)
        browser?.stopLoading()
        browser?.navigationDelegate = nil
        window?.close()
        window = nil
        browser = nil
        store = .nonPersistent()
        WebVPNQuery.shared.update([])
    }

    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void) {
        if response.isForMainFrame, let http = response.response as? HTTPURLResponse {
            pageID = UUID()
            responseOK = http.url?.host == WebVPN.gateway && (200..<300).contains(http.statusCode)
            if http.url?.host == WebVPN.gateway && [401, 403].contains(http.statusCode) {
                WebVPNQuery.shared.update([])
            }
        }
        if response.isForMainFrame, let http = response.response as? HTTPURLResponse, http.statusCode >= 400 {
            finish(false)
            WebVPNQuery.shared.status = "访问被拒绝或服务不可用（HTTP \(http.statusCode)），请检查 WebVPN 权限。"
        }
        decisionHandler(.allow)
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        if (error as NSError).code != NSURLErrorCancelled { finish(false) }
    }

    static func isPortalLogin(_ url: URL) -> Bool {
        guard url.scheme == "https", url.port == nil || url.port == 443,
              url.user == nil, url.password == nil else { return false }
        if url.host == "cas.hfut.edu.cn" { return url.path == "/cas/login" }
        guard url.host == WebVPN.gateway else { return false }
        if url.path == "/cas/login" { return true }
        guard let original = WebVPN.convert(url.absoluteString) else { return false }
        // The official HTTPS gateway encodes the upstream CAS hop as /http/.
        // Never fill a direct HTTP page or any other proxied service.
        return ["http", "https"].contains(original.scheme) && original.host == "cas.hfut.edu.cn" &&
            original.port == nil && original.path == "/cas/login"
    }

    private func fillPortalLogin(_ view: WKWebView) {
        guard fillRequested, window?.isVisible == true, let url = view.url,
              Self.isPortalLogin(url) else { return }
        let account = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let secret = SettingsManager.shared.casPassword
        guard !account.isEmpty, !secret.isEmpty else { return }
        // Only the foreground login flow may fill credentials. Keep them out
        // of page scripts, logs, local storage and the gateway URL.
        view.callAsyncJavaScript("""
            for (let i = 0; i < 12; i++) {
                if (location.origin !== expectedOrigin || location.pathname !== expectedPath || window !== window.top) return false;
                const visible = el => !el.disabled && !el.readOnly && el.getClientRects().length;
                const pass = [...document.querySelectorAll('input[type=password]')].find(visible);
                if (pass) {
                    const form = pass.form || document;
                    const user = [...form.querySelectorAll('input')].find(el =>
                        visible(el) && ['text','email','tel','number'].includes(el.type) &&
                        /username|account|学号|账号|用户名|^u$/i.test(el.name + ' ' + el.id + ' ' + el.placeholder));
                    if (!user || pass.value || (user.value && user.value !== account)) return false;
                    if (pass.form && new URL(pass.form.action, location.href).origin !== location.origin) return false;
                    for (const [field, value] of [[user, account], [pass, secret]]) {
                        field.value = value;
                        field.dispatchEvent(new Event('input', {bubbles:true}));
                        field.dispatchEvent(new Event('change', {bubbles:true}));
                    }
                    document.getElementById('capcha')?.focus();
                    return true;
                }
                await new Promise(resolve => setTimeout(resolve, 150));
            }
            return false;
            """, arguments: ["expectedOrigin": "https://" + (url.host ?? ""), "expectedPath": url.path, "account": account, "secret": secret],
            in: nil, in: .defaultClient) { [weak self] result in
                if case .success(let value) = result, value as? Bool == true { self?.fillRequested = false }
            }
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        if let url = webView.url, url.host == WebVPN.gateway, url.path == "/login",
           url.query == nil, (loginWindow || target == WebVPN.login) {
            if restoring {
                WebVPNVault.remove(account)
                savedTicket = nil
                restoring = false
                if !loginWindow && (owner ?? "").isEmpty { finish(false); return }
            }
            if !triedEntry {
                triedEntry = true
                webView.load(URLRequest(url: Self.casEntry))
                return
            }
        }
        if let url = webView.url, Self.isPortalLogin(url) {
            window?.title = "WebVPN · 统一身份认证"
            WebVPNQuery.shared.update([])
            fillPortalLogin(webView)
            finish(false)
            return
        }
        window?.title = "WebVPN · " + (webView.url?.host ?? "")
        guard responseOK, webView.url?.host == WebVPN.gateway else { return }
        inspectPage(webView, id: pageID, remaining: 24)
    }

    // The gateway renders its resource directory after WebKit's didFinish.
    // Recheck the current document until both the directory and ticket exist.
    private func inspectPage(_ view: WKWebView, id: UUID, remaining: Int) {
        guard browser === view, pageID == id, let current = view.url,
              current.host == WebVPN.gateway, responseOK else { return }
        func retry() {
            guard remaining > 0 else {
                if loginWindow { window?.title = "WebVPN · 尚未确认登录，请刷新页面或重新登录" }
                return
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self, weak view] in
                guard let self, let view else { return }
                self.inspectPage(view, id: id, remaining: remaining - 1)
            }
        }
        view.evaluateJavaScript("""
            [document.title, document.body?.innerText || "",
             [...document.querySelectorAll('input[type=password]')].some(el => el.getClientRects().length) ? "password-form" : "",
             document.querySelector('a[href*="logout"]') ? "logout-link" : ""].join(" ")
            """) { [weak self] value, _ in
            guard let self, self.browser === view, self.pageID == id else { return }
            guard let text = value as? String, let url = view.url,
                  WebVPNQuery.authenticatedPage(url, text: text) else {
                if current.path.hasPrefix("/login") || current.path.hasPrefix("/logout") {
                    WebVPNQuery.shared.update([])
                }
                retry()
                return
            }
            self.readCookies(self.store.httpCookieStore, page: id) {
                guard WebVPNQuery.shared.hasSession else { retry(); return }
                self.fillRequested = false
                if self.loginWindow {
                    self.loginWindow = false
                    self.nextAttempt = .distantPast
                    self.window?.orderOut(nil)
                }
                guard let target = self.target else { return }
                if target == WebVPN.login ||
                    WebVPN.convert(url.absoluteString)?.host == WebVPN.convert(target.absoluteString)?.host {
                    self.finish(true)
                }
            }
        }
    }

    func cookiesDidChange(in cookieStore: WKHTTPCookieStore) {
        // Only refresh already verified sessions. A new cookie alone is not proof of login.
        guard WebVPNQuery.shared.hasSession else { return }
        readCookies(cookieStore, verified: false) {}
    }

    private func readCookies(_ cookieStore: WKHTTPCookieStore, verified: Bool = true, page: UUID? = nil, done: @escaping () -> Void) {
        let originStore = store
        cookieStore.getAllCookies { [weak self] cookies in
            guard let self, self.store === originStore, page == nil || page == self.pageID,
                  self.owner == SettingsManager.shared.casTgcCookie,
                  self.account == SettingsManager.shared.portalUsername else { return }
            let values = cookies.filter {
                $0.domain.trimmingCharacters(in: CharacterSet(charactersIn: ".")) == WebVPN.gateway && $0.path == "/"
            }
            guard let ticket = values.first(where: { $0.name == WebVPNVault.ticket && !$0.value.isEmpty }) else {
                WebVPNQuery.shared.update([])
                done()
                return
            }
            guard verified || (WebVPNQuery.shared.hasSession && self.savedTicket == ticket.value) else { return }
            if self.savedTicket != ticket.value {
                WebVPNVault.save(ticket, account: self.account)
                self.savedTicket = ticket.value
            }
            WebVPNQuery.shared.update(values)
            done()
        }
    }
}

private final class GatewayRedirectPolicy: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        // Do not forward gateway cookies or service tokens to login redirects.
        completionHandler(nil)
    }
}

final class WebVPNQuery: ObservableObject {
    static let shared = WebVPNQuery()
    @Published fileprivate(set) var status = "直连失败时将尝试使用统一身份认证登录 WebVPN。"
    @Published private(set) var activeRequests = 0
    @Published private(set) var recentlyUsed = false
    private var hideNotice: DispatchWorkItem?

    // Pair start/end on the main queue so concurrent dashboard sections and
    // long-lived chat streams keep the notice visible until the last one ends.
    func beginActivity() {
        DispatchQueue.main.async {
            self.hideNotice?.cancel()
            self.activeRequests += 1
            self.recentlyUsed = true
        }
    }

    func endActivity() {
        DispatchQueue.main.async {
            self.activeRequests = max(0, self.activeRequests - 1)
            guard self.activeRequests == 0 else { return }
            let hide = DispatchWorkItem { self.recentlyUsed = false }
            self.hideNotice = hide
            DispatchQueue.main.asyncAfter(deadline: .now() + 8, execute: hide)
        }
    }

    private let lock = NSLock()
    private var owner: String?
    private var account = ""
    private var cookies: [HTTPCookie] = []
    private let gateway: URLSession

    init(gateway: URLSession? = nil) {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.urlCache = nil
        config.urlCredentialStorage = nil
        self.gateway = gateway ?? URLSession(configuration: config, delegate: GatewayRedirectPolicy(), delegateQueue: nil)
    }

    static func authenticatedPage(_ url: URL, text: String) -> Bool {
        guard url.scheme == "https", url.host == WebVPN.gateway else { return false }
        let path = url.path.lowercased()
        let page = text.lowercased()
        guard !path.hasPrefix("/login"), !path.hasPrefix("/logout"),
              path != "/cas/login", WebVPN.convert(url.absoluteString)?.host != "cas.hfut.edu.cn",
              !["password-form", "访问被拒绝", "没有权限访问", "请先登录", "统一身份认证登录"].contains(where: page.contains)
        else { return false }
        let directory = page.contains("校内资源") && (page.contains("校内系统") || page.contains("图书馆资源"))
        return directory || path == "/portal" || path.hasPrefix("/portal/") || WebVPN.convert(url.absoluteString) != nil ||
            ["logout-link", "退出登录", "注销登录", "退出系统", "资源列表", "我的收藏"].contains(where: page.contains)
    }

    func checkExpiry() {
        if !hasSession { update([]) }
    }

    func update(_ values: [HTTPCookie]) {
        lock.lock()
        owner = SettingsManager.shared.casTgcCookie
        account = SettingsManager.shared.portalUsername
        cookies = values
        lock.unlock()
        status = values.isEmpty ? "请先在应用内登录 WebVPN。" : "已读取 WebVPN 会话，直连失败时自动尝试。"
    }

    private func header() -> String? {
        lock.lock()
        defer { lock.unlock() }
        guard account == SettingsManager.shared.portalUsername, owner == SettingsManager.shared.casTgcCookie else { return nil }
        guard !cookies.isEmpty, cookies.allSatisfy({ ($0.expiresDate ?? .distantFuture) > Date() }) else { return nil }
        return HTTPCookie.requestHeaderFields(with: cookies)["Cookie"]
    }

    var hasSession: Bool { header() != nil }

    func routed(_ request: URLRequest) -> URLRequest? {
        guard let original = request.url,
              Self.eligible(request) || (original.host == "172.31.243.207" && original.scheme == "http" && original.port == nil),
              let url = WebVPN.convert(original.absoluteString), url.host == WebVPN.gateway,
              let auth = header() else { return nil }
        var retry = request
        retry.url = url
        retry.httpShouldHandleCookies = false
        retry.setValue(nil, forHTTPHeaderField: "Host")
        let service = request.value(forHTTPHeaderField: "Cookie")
        retry.setValue([auth, service].compactMap { $0 }.joined(separator: "; "), forHTTPHeaderField: "Cookie")
        if request.value(forHTTPHeaderField: "Origin") != nil {
            retry.setValue("https://" + WebVPN.gateway, forHTTPHeaderField: "Origin")
        }
        if let ref = request.value(forHTTPHeaderField: "Referer"), URL(string: ref)?.host == original.host {
            retry.setValue(WebVPN.convert(ref)?.absoluteString, forHTTPHeaderField: "Referer")
        }
        return retry
    }

    static func eligible(_ request: URLRequest) -> Bool {
        guard let url = request.url, let host = url.host,
              ["jxglstu.hfut.edu.cn", "jwglapp.hfut.edu.cn", "121.251.19.62",
               "lib.hfut.edu.cn", "ehall.hfut.edu.cn", "oneform.hfut.edu.cn"].contains(host) else { return false }
        if request.httpMethod == "GET" { return true }
        guard request.httpMethod == "POST" else { return false }
        return ["/charge/feeitem/getThirdData", "/eams5-student/ws/schedule-table/datum",
                "/eams-micro-server/api/v1/room/place/rooms", "/svc/circulate/myLibCall/listMyLibStatis",
                "/svc/circulate/collectionSearch/getCollectionSearch"].contains(url.path)
            || url.path.hasPrefix("/api/admin/dataway/xshx/")
    }

    static func unreachable(_ response: URLResponse?, _ error: Error?) -> Bool {
        if let error {
            let ns = error as NSError
            return ns.domain == NSURLErrorDomain && [NSURLErrorTimedOut, NSURLErrorCannotFindHost,
                NSURLErrorCannotConnectToHost, NSURLErrorDNSLookupFailed, NSURLErrorNetworkConnectionLost,
                NSURLErrorNotConnectedToInternet].contains(ns.code)
        }
        return [408, 502, 503, 504].contains((response as? HTTPURLResponse)?.statusCode ?? 0)
    }

    func task(_ session: URLSession, _ request: URLRequest,
              completion: @escaping (Data?, URLResponse?, Error?) -> Void) -> URLSessionDataTask {
        var direct = request
        let identity = SettingsManager.shared.casTgcCookie
        if Self.eligible(request), hasSession || !(identity ?? "").isEmpty {
            direct.timeoutInterval = min(6, request.timeoutInterval)
        }
        return session.dataTask(with: direct) { data, response, error in
            guard Self.unreachable(response, error), Self.eligible(request) else {
                completion(data, response, error)
                return
            }
            func fallback(_ authorized: Bool) {
                guard identity == SettingsManager.shared.casTgcCookie else {
                    completion(nil, nil, URLError(.cancelled))
                    return
                }
                guard authorized else {
                    DispatchQueue.main.async { self.status = "直连失败，请在此登录 WebVPN 后重试。" }
                    completion(data, response, error)
                    return
                }
                guard let retry = self.routed(request) else {
                    completion(data, response, error)
                    return
                }
                self.send(retry, completion: completion)
            }
            if self.hasSession { fallback(true) }
            else {
                DispatchQueue.main.async {
                    WebVPNWindow.shared.authorize(completion: fallback)
                }
            }
        }
    }

    private func send(_ retry: URLRequest, completion: @escaping (Data?, URLResponse?, Error?) -> Void) {
        let identity = SettingsManager.shared.casTgcCookie
        beginActivity()
        self.gateway.dataTask(with: retry) { body, result, failure in
            defer { self.endActivity() }
            guard identity == SettingsManager.shared.casTgcCookie else {
                completion(nil, nil, URLError(.cancelled))
                return
            }
            let code = (result as? HTTPURLResponse)?.statusCode ?? 0
            let html = String(decoding: (body ?? Data()).prefix(8192), as: UTF8.self).lowercased()
            let login = (300..<400).contains(code) || [401, 403].contains(code) ||
                (html.contains("<html") && (html.contains("type=\"password\"") || html.contains("webvpn") && html.contains("登录")))
            DispatchQueue.main.async {
                if login && self.header().map({ retry.value(forHTTPHeaderField: "Cookie")?.hasPrefix($0) == true }) == true {
                    self.update([])
                }
                self.status = login ? "请重新登录 WebVPN 或目标服务。" :
                    (failure == nil && (200..<300).contains(code) ? "最近一次回退已收到 WebVPN 响应。" : "WebVPN 请求失败，请检查网络和授权。")
            }
            if login {
                completion(nil, nil, NSError(domain: "WebVPN", code: code,
                    userInfo: [NSLocalizedDescriptionKey: "请在偏好设置中登录 WebVPN 和目标服务后重试。"]))
            } else {
                completion(body, result, failure)
            }
        }.resume()
    }
}

extension URLSession {
    func campusQuery(with request: URLRequest, completion: @escaping (Data?, URLResponse?, Error?) -> Void) -> URLSessionDataTask {
        WebVPNQuery.shared.task(self, request, completion: completion)
    }
}
