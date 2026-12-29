import AppKit
import Foundation
import CryptoKit

private struct AccountScopedAI4SCache: Codable {
    let accountKey: String
    let snapshot: AI4SDashboardSnapshot
}

private final class AI4SNoRedirectDelegate: NSObject, URLSessionTaskDelegate {
    func urlSession(
        _ session: URLSession,
        task: URLSessionTask,
        willPerformHTTPRedirection response: HTTPURLResponse,
        newRequest request: URLRequest,
        completionHandler: @escaping (URLRequest?) -> Void
    ) {
        completionHandler(nil)
    }
}

public final class AI4SStreamHandle {
    private var cancelClosure: (() -> Void)?
    private let lock = NSLock()
    private var isCancelled = false

    init(onCancel: @escaping () -> Void) {
        self.cancelClosure = onCancel
    }

    public func cancel() {
        lock.lock()
        if isCancelled {
            lock.unlock()
            return
        }
        isCancelled = true
        let cb = cancelClosure
        cancelClosure = nil
        lock.unlock()
        cb?()
    }
}

private final class AI4SSSEStreamDelegate: NSObject, URLSessionDataDelegate, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }

    private let parser = AI4SSSELineParser()
    private let onDelta: (AI4SSSEEvent) -> Void
    private let onCompletion: (Result<AI4SUsageSummary?, Error>) -> Void
    private let lock = NSLock()
    private var finished = false
    private var httpStatusCode: Int?
    private var errorBody = Data()
    private var finalUsage: AI4SUsageSummary?
    private var didReceiveDone = false
    private var streamErrorMessage: String?

    init(
        onDelta: @escaping (AI4SSSEEvent) -> Void,
        onCompletion: @escaping (Result<AI4SUsageSummary?, Error>) -> Void
    ) {
        self.onDelta = onDelta
        self.onCompletion = onCompletion
    }

    func urlSession(
        _ session: URLSession,
        dataTask: URLSessionDataTask,
        didReceive response: URLResponse,
        completionHandler: @escaping (URLSession.ResponseDisposition) -> Void
    ) {
        if let http = response as? HTTPURLResponse {
            lock.lock()
            httpStatusCode = http.statusCode
            lock.unlock()
        }
        completionHandler(.allow)
    }

    func urlSession(_ session: URLSession, dataTask: URLSessionDataTask, didReceive data: Data) {
        lock.lock()
        let status = httpStatusCode ?? 200
        lock.unlock()

        if !(200..<300).contains(status) {
            lock.lock()
            if errorBody.count < 16_384 {
                errorBody.append(data)
            }
            lock.unlock()
            return
        }

        let events = parser.feed(data)
        for ev in events {
            if let u = ev.usage {
                lock.lock()
                finalUsage = u
                lock.unlock()
            }
            if let msg = ev.errorMessage {
                lock.lock()
                if streamErrorMessage == nil {
                    streamErrorMessage = msg
                }
                lock.unlock()
            }
            if ev.isDone {
                lock.lock()
                didReceiveDone = true
                lock.unlock()
            }
            DispatchQueue.main.async { [onDelta] in
                onDelta(ev)
            }
        }
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        defer { session.finishTasksAndInvalidate() }
        lock.lock()
        if finished {
            lock.unlock()
            return
        }
        finished = true
        let status = httpStatusCode ?? 0
        let errData = errorBody
        let usage = finalUsage
        let gotDone = didReceiveDone
        var errMsg = streamErrorMessage
        lock.unlock()

        if let error = error {
            let ns = error as NSError
            if ns.code == NSURLErrorCancelled {
                DispatchQueue.main.async { [onCompletion] in
                    onCompletion(.failure(error))
                }
                return
            }
            DispatchQueue.main.async { [onCompletion] in
                onCompletion(.failure(AI4SModelService.friendlyError(from: error)))
            }
            return
        }

        let tail = parser.finish()
        var resolvedUsage = usage
        for ev in tail {
            if let u = ev.usage { resolvedUsage = u }
            if let msg = ev.errorMessage, errMsg == nil { errMsg = msg }
            DispatchQueue.main.async { [onDelta] in
                onDelta(ev)
            }
        }

        if let errMsg = errMsg, !errMsg.isEmpty {
            let err = AI4SModelService.makeError(errMsg, code: -3)
            DispatchQueue.main.async { [onCompletion] in
                onCompletion(.failure(err))
            }
            return
        }

        if status > 0 && !(200..<300).contains(status) {
            let err = AI4SModelService.httpError(statusCode: status, data: errData)
            DispatchQueue.main.async { [onCompletion] in
                onCompletion(.failure(err))
            }
            return
        }

        if !gotDone && status == 0 {
            let err = AI4SModelService.makeError("服务端未返回有效响应，请检查校园网连接或重试", code: -1)
            DispatchQueue.main.async { [onCompletion] in
                onCompletion(.failure(err))
            }
            return
        }

        DispatchQueue.main.async { [onCompletion] in
            onCompletion(.success(resolvedUsage))
        }
    }
}

public final class AI4SModelService {
    public static let shared = AI4SModelService()

    public static let baseURLString = AI4SEndpoints.defaultOrigin
    public static let webModelsURL = URL(string: "\(AI4SEndpoints.defaultOrigin)/#/research/models")!
    public static let webTrainingURL = URL(string: "\(AI4SEndpoints.defaultOrigin)/#/research/models?tab=training")!
    private static let casLoginEntryPath = "/auth/cas/login"
    private static let fallbackCASLoginURL = "https://cas.hfut.edu.cn/cas/login?service=http%3A%2F%2F172.31.243.207%2Fauth%2Fcas%2Fcallback"
    private static let cacheFileName = "ai4s_models_cache.json"
    private static let userAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36"

    private let stateLock = NSLock()
    private var campusOnline = false
    private var vpnUntil = Date.distantPast
    var usesWebVPN: Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        return !campusOnline || vpnUntil > Date()
    }

    var canAccessCampus: Bool {
        !usesWebVPN || WebVPNQuery.shared.hasSession || !(SettingsManager.shared.casTgcCookie ?? "").isEmpty
    }

    func openWebsite(_ url: URL) {
        if usesWebVPN, let converted = WebVPN.convert(url.absoluteString) {
            WebVPNWindow.shared.open(converted)
        } else {
            NSWorkspace.shared.open(url)
        }
    }

    private static var vpnRequired: Error {
        makeError("请在偏好设置中登录 WebVPN，并打开 AI4S 完成认证后重试。", code: -2)
    }

    private func authorizeVPN(_ completion: @escaping (Bool) -> Void) {
        DispatchQueue.main.async {
            guard let entry = WebVPN.convert(Self.baseURLString + Self.casLoginEntryPath) else {
                completion(false)
                return
            }
            let login = {
                WebVPNWindow.shared.authorize(entry, completion: completion)
            }
            if WebVPNQuery.shared.hasSession { login() }
            else {
                WebVPNWindow.shared.authorize { ok in
                    if ok { login() } else { completion(false) }
                }
            }
        }
    }

    func setCampusOnline(_ online: Bool) {
        stateLock.lock()
        let changed = campusOnline != online
        campusOnline = online
        if changed { vpnUntil = .distantPast }
        let cancel = changed && !online
        let tasks = cancel ? Array(activeTasks.values) : []
        let streams = cancel ? Array(activeStreamHandles.values) : []
        stateLock.unlock()
        tasks.forEach { $0.cancel() }
        streams.forEach { $0.cancel() }
        if changed {
            DispatchQueue.main.async {
                NotificationCenter.default.post(name: .ai4sModelsDidUpdate, object: nil)
            }
        }
    }

    private static var campusRequired: Error {
        makeError("校外使用 AI4S 请先登录统一身份认证或 WebVPN", code: NSURLErrorNotConnectedToInternet)
    }

    private var accountGeneration: UInt64 = 0
    private var syncGeneration: UInt64 = 0
    private var syncing = false
    private var refreshingQuota = false
    private var pendingSyncCompletions: [(Result<AI4SDashboardSnapshot, Error>) -> Void] = []
    private var pendingQuotaCompletions: [(Result<AI4SBillingQuota, Error>) -> Void] = []
    private var activeTasks: [UUID: URLSessionTask] = [:]
    private var activeStreamHandles: [UUID: AI4SStreamHandle] = [:]
    private var ssoInFlight = false
    private var ssoGeneration: UInt64 = 0
    private var pendingSSOCompletions: [(Result<String, Error>) -> Void] = []

    private var _latestSnapshot: AI4SDashboardSnapshot?
    private var _lastErrorMessage: String?

    public var latestSnapshot: AI4SDashboardSnapshot? {
        get {
            stateLock.lock()
            defer { stateLock.unlock() }
            return _latestSnapshot
        }
        set {
            stateLock.lock()
            _latestSnapshot = newValue
            stateLock.unlock()
        }
    }

    public var lastErrorMessage: String? {
        get {
            stateLock.lock()
            defer { stateLock.unlock() }
            return _lastErrorMessage
        }
        set {
            stateLock.lock()
            _lastErrorMessage = newValue
            stateLock.unlock()
        }
    }

    private let noRedirectDelegate = AI4SNoRedirectDelegate()
    private lazy var httpSession: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 15.0
        config.timeoutIntervalForResource = 30.0
        config.requestCachePolicy = .reloadIgnoringLocalCacheData
        config.httpShouldSetCookies = false
        config.httpCookieAcceptPolicy = .never
        return URLSession(configuration: config, delegate: noRedirectDelegate, delegateQueue: nil)
    }()

    private let cacheURL: URL = {
        let root = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        let directory = root.appendingPathComponent("cn.edu.hfut.campusnet.monitor", isDirectory: true)
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        return directory.appendingPathComponent(AI4SModelService.cacheFileName)
    }()

    private let retryQueue = DispatchQueue(label: "cn.edu.hfut.ai4s.retry", qos: .userInitiated)

    public var isSyncing: Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        return syncing
    }

    private init() {
        loadCachedData()
    }

    // MARK: - Cache & Account Scope

    private static func cacheAccountKey(for username: String) -> String {
        let normalized = username.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        let identity = normalized.isEmpty ? "UNCONFIGURED" : normalized
        let digest = SHA256.hash(data: Data("portal-username:\(identity)".utf8))
        return digest.map { String(format: "%02x", $0) }.joined()
    }

    private func loadCachedData() {
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !username.isEmpty,
              let data = try? Data(contentsOf: cacheURL),
              let cached = try? JSONDecoder().decode(AccountScopedAI4SCache.self, from: data),
              cached.accountKey == Self.cacheAccountKey(for: username) else {
            return
        }
        _latestSnapshot = cached.snapshot
    }

    private func persistSnapshot(_ snapshot: AI4SDashboardSnapshot, expectedAccountGen: UInt64) {
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !username.isEmpty else { return }
        let wrapper = AccountScopedAI4SCache(
            accountKey: Self.cacheAccountKey(for: username),
            snapshot: snapshot
        )
        guard let encoded = try? JSONEncoder().encode(wrapper) else { return }

        stateLock.lock()
        guard accountGeneration == expectedAccountGen else {
            stateLock.unlock()
            return
        }
        _latestSnapshot = snapshot
        _lastErrorMessage = nil
        stateLock.unlock()

        try? encoded.write(to: cacheURL, options: .atomic)
        DispatchQueue.main.async {
            NotificationCenter.default.post(name: .ai4sModelsDidUpdate, object: nil)
        }
    }

    private func updateSnapshotInPlace(expectedAccountGen: UInt64, _ mutate: (inout AI4SDashboardSnapshot) -> Void) {
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        stateLock.lock()
        guard accountGeneration == expectedAccountGen else {
            stateLock.unlock()
            return
        }
        var current = _latestSnapshot ?? AI4SDashboardSnapshot()
        mutate(&current)
        current.lastSyncTime = Date()
        _latestSnapshot = current
        _lastErrorMessage = nil
        let encoded: Data? = username.isEmpty ? nil : (try? JSONEncoder().encode(
            AccountScopedAI4SCache(accountKey: Self.cacheAccountKey(for: username), snapshot: current)
        ))
        stateLock.unlock()

        if let encoded {
            try? encoded.write(to: cacheURL, options: .atomic)
        }
        DispatchQueue.main.async {
            NotificationCenter.default.post(name: .ai4sModelsDidUpdate, object: nil)
        }
    }

    public func clearCache() {
        stateLock.lock()
        accountGeneration &+= 1
        syncGeneration &+= 1
        syncing = false
        refreshingQuota = false
        ssoInFlight = false
        ssoGeneration &+= 1
        _latestSnapshot = nil
        _lastErrorMessage = nil
        let tasks = Array(activeTasks.values)
        activeTasks.removeAll()
        let streams = Array(activeStreamHandles.values)
        activeStreamHandles.removeAll()
        let syncCompletions = pendingSyncCompletions
        pendingSyncCompletions.removeAll()
        let quotaCompletions = pendingQuotaCompletions
        pendingQuotaCompletions.removeAll()
        let ssoCompletions = pendingSSOCompletions
        pendingSSOCompletions.removeAll()
        SettingsManager.shared.ai4sSessionCookie = nil
        try? FileManager.default.removeItem(at: cacheURL)
        stateLock.unlock()

        tasks.forEach { $0.cancel() }
        streams.forEach { $0.cancel() }

        let cancelled = Self.makeError("账号已切换，AI4S 请求已取消", code: NSURLErrorCancelled)
        DispatchQueue.main.async {
            NotificationCenter.default.post(name: .ai4sModelsDidUpdate, object: nil)
            syncCompletions.forEach { $0(.failure(cancelled)) }
            quotaCompletions.forEach { $0(.failure(cancelled)) }
            ssoCompletions.forEach { $0(.failure(cancelled)) }
        }
    }

    private func currentAccountGen() -> UInt64 {
        stateLock.lock()
        defer { stateLock.unlock() }
        return accountGeneration
    }

    private func isAccountCurrent(_ gen: UInt64) -> Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        return accountGeneration == gen
    }

    private func trackTask(_ task: URLSessionTask, id: UUID) {
        stateLock.lock()
        activeTasks[id] = task
        stateLock.unlock()
    }

    private func untrackTask(id: UUID) {
        stateLock.lock()
        activeTasks.removeValue(forKey: id)
        stateLock.unlock()
    }

    // MARK: - Error Helpers

    static func makeError(_ message: String, code: Int) -> NSError {
        NSError(domain: "AI4SModelService", code: code, userInfo: [NSLocalizedDescriptionKey: message])
    }

    static func friendlyError(from error: Error) -> NSError {
        let ns = error as NSError
        if ns.domain == "AI4SModelService" { return ns }
        if ns.domain == NSURLErrorDomain {
            switch URLError.Code(rawValue: ns.code) {
            case .timedOut:
                return makeError("连接 AI4S 平台超时（172.31.243.207），请检查校园网或 WebVPN 会话", code: ns.code)
            case .cannotConnectToHost, .cannotFindHost, .dnsLookupFailed, .notConnectedToInternet:
                return makeError("无法连接 AI4S 平台（172.31.243.207），请检查校园网或 WebVPN 会话", code: ns.code)
            case .networkConnectionLost, .badServerResponse, .zeroByteResource, .cannotParseResponse:
                return makeError("AI4S 服务端提前断开连接（空响应），请稍后重试", code: ns.code)
            case .cancelled:
                return ns
            default:
                return makeError("网络错误：\(error.localizedDescription)", code: ns.code)
            }
        }
        return makeError(error.localizedDescription, code: ns.code)
    }

    static func httpError(statusCode: Int, data: Data?) -> NSError {
        var backendMessage: String?
        if let data = data, !data.isEmpty,
           let obj = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] {
            if let detail = obj["detail"] as? String, !detail.isEmpty {
                backendMessage = detail
            } else if let message = obj["message"] as? String, !message.isEmpty {
                backendMessage = message
            } else if let errObj = obj["error"] as? [String: Any],
                      let errMsg = errObj["message"] as? String, !errMsg.isEmpty {
                backendMessage = errMsg
            } else if let detailArr = obj["detail"] as? [[String: Any]],
                      let firstMsg = detailArr.first?["msg"] as? String, !firstMsg.isEmpty {
                backendMessage = firstMsg
            }
        }
        if statusCode == 401 {
            return makeError(backendMessage ?? "AI4S 会话已过期，请重新登录统一身份认证", code: 401)
        }
        if statusCode == 403 {
            return makeError(backendMessage ?? "无权限执行此操作", code: 403)
        }
        if statusCode == 404 {
            return makeError(backendMessage ?? "接口或资源不存在（HTTP 404）", code: 404)
        }
        if let msg = backendMessage {
            return makeError("\(msg)（HTTP \(statusCode)）", code: statusCode)
        }
        return makeError("请求失败（HTTP \(statusCode)）", code: statusCode)
    }

    static func isRetryableEmptyResponse(error: Error?, response: HTTPURLResponse?) -> Bool {
        if response != nil {
            return false // Once an HTTP status arrived, never treat as empty TCP drop.
        }
        guard let ns = error as NSError?, ns.domain == NSURLErrorDomain else {
            return error == nil
        }
        switch URLError.Code(rawValue: ns.code) {
        case .networkConnectionLost, .badServerResponse, .zeroByteResource, .cannotParseResponse:
            return true
        default:
            return false
        }
    }

    // MARK: - Cookie Utilities

    static func mergeCookieHeader(existing: String, from response: HTTPURLResponse, for url: URL) -> String {
        var map: [String: String] = [:]
        var order: [String] = []

        func put(_ name: String, _ value: String) {
            let trimmedName = name.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !trimmedName.isEmpty else { return }
            if map[trimmedName] == nil { order.append(trimmedName) }
            map[trimmedName] = value.trimmingCharacters(in: .whitespacesAndNewlines)
        }

        for pair in existing.split(separator: ";") {
            let kv = pair.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
            if kv.count == 2 {
                put(String(kv[0]), String(kv[1]))
            }
        }

        var headerFields: [String: String] = [:]
        for (k, v) in response.allHeaderFields {
            if let ks = k as? String, let vs = v as? String {
                headerFields[ks] = vs
            }
        }
        let parsed = HTTPCookie.cookies(withResponseHeaderFields: headerFields, for: url)
        if !parsed.isEmpty {
            for cookie in parsed {
                let lower = cookie.name.uppercased()
                if lower == "CASTGC" || lower == "TGC" { continue }
                if let expires = cookie.expiresDate, expires < Date() {
                    map.removeValue(forKey: cookie.name)
                } else {
                    put(cookie.name, cookie.value)
                }
            }
        } else {
            for (k, v) in response.allHeaderFields {
                if let ks = k as? String, ks.lowercased() == "set-cookie", let raw = v as? String {
                    let firstPart = raw.split(separator: ";", maxSplits: 1).first.map(String.init) ?? ""
                    let kv = firstPart.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
                    if kv.count == 2 {
                        let name = String(kv[0]).trimmingCharacters(in: .whitespacesAndNewlines)
                        let upper = name.uppercased()
                        if upper != "CASTGC" && upper != "TGC" {
                            put(name, String(kv[1]))
                        }
                    }
                }
            }
        }

        return order.compactMap { name in
            guard let val = map[name], !val.isEmpty else { return nil }
            return "\(name)=\(val)"
        }.joined(separator: "; ")
    }

    private func resolveRedirectURL(_ location: String, relativeTo base: URL) -> URL? {
        let trimmed = location.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        return URL(string: trimmed, relativeTo: base)?.absoluteURL
    }

    // MARK: - Low-level Resilient HTTP

    private func executeWithRetry(
        request: URLRequest,
        allowRetry: Bool,
        maxAttempts: Int = 3,
        attempt: Int = 1,
        expectedAccountGen: UInt64,
        completion: @escaping (Data?, HTTPURLResponse?, Error?) -> Void
    ) {
        guard canAccessCampus else {
            completion(nil, nil, Self.campusRequired)
            return
        }
        guard isAccountCurrent(expectedAccountGen) else {
            completion(nil, nil, Self.makeError("账号已切换，请求已取消", code: NSURLErrorCancelled))
            return
        }

        let taskId = UUID()
        let isAI4S = request.url?.host == URL(string: Self.baseURLString)?.host
        let vpn = isAI4S && usesWebVPN
        var outgoing = request
        if vpn {
            guard let routed = WebVPNQuery.shared.routed(request) else {
                completion(nil, nil, Self.vpnRequired)
                return
            }
            outgoing = routed
        }
        if vpn { WebVPNQuery.shared.beginActivity() }
        let task = httpSession.dataTask(with: outgoing) { [weak self] data, response, error in
            defer { if vpn { WebVPNQuery.shared.endActivity() } }
            guard let self else { return }
            self.untrackTask(id: taskId)
            let http = response as? HTTPURLResponse
            let nsErr = error as NSError?
            if nsErr?.code == NSURLErrorCancelled {
                completion(nil, nil, error)
                return
            }
            if isAI4S && !vpn && WebVPNQuery.unreachable(response, error) {
                self.stateLock.lock()
                self.vpnUntil = Date().addingTimeInterval(300)
                self.stateLock.unlock()
                // Only replay reads. A stream or mutation may already have been processed.
                if request.httpMethod == "GET", request.url?.path.hasPrefix("/auth/") != true {
                    self.authorizeVPN { ok in
                        guard ok else { completion(nil, nil, Self.vpnRequired); return }
                        self.executeWithRetry(request: request, allowRetry: false, maxAttempts: 1,
                                              expectedAccountGen: expectedAccountGen, completion: completion)
                    }
                    return
                }
                completion(nil, nil, Self.vpnRequired)
                return
            }
            if vpn, let http {
                let html = http.mimeType == "text/html"
                if (300..<400).contains(http.statusCode) || (html && http.statusCode == 200) {
                    completion(nil, nil, Self.vpnRequired)
                    return
                }
            }
            if allowRetry && attempt < maxAttempts && Self.isRetryableEmptyResponse(error: error, response: http) {
                let delay = 0.25 * Double(attempt)
                self.retryQueue.asyncAfter(deadline: .now() + delay) { [weak self] in
                    self?.executeWithRetry(
                        request: request,
                        allowRetry: allowRetry,
                        maxAttempts: maxAttempts,
                        attempt: attempt + 1,
                        expectedAccountGen: expectedAccountGen,
                        completion: completion
                    )
                }
                return
            }
            completion(data, http, error)
        }
        trackTask(task, id: taskId)
        if attempt == 1, let path = request.url?.path,
           path.hasSuffix("/v1/embeddings") || path.hasSuffix("/v1/rerank") {
            DispatchQueue.main.async {
                NotificationCenter.default.post(name: .campusChatStarted, object: nil)
            }
        }
        task.resume()
    }

    // MARK: - 3-Hop CAS SSO Login

    public func loginViaCASTgc(completion: @escaping (Result<String, Error>) -> Void) {
        stateLock.lock()
        let gen = accountGeneration
        if ssoInFlight {
            pendingSSOCompletions.append(completion)
            stateLock.unlock()
            return
        }
        ssoInFlight = true
        ssoGeneration &+= 1
        let activeSSOGen = ssoGeneration
        pendingSSOCompletions = [completion]
        stateLock.unlock()

        func finishSSO(_ result: Result<String, Error>) {
            stateLock.lock()
            guard ssoGeneration == activeSSOGen && accountGeneration == gen else {
                stateLock.unlock()
                return
            }
            let callbacks = pendingSSOCompletions
            pendingSSOCompletions.removeAll()
            ssoInFlight = false
            stateLock.unlock()
            callbacks.forEach { $0(result) }
        }

        if usesWebVPN {
            // The gateway owns the upstream service session. Never persist its
            // Set-Cookie headers as direct AI4S credentials.
            authorizeVPN { ok in
                if ok { finishSSO(.success("")) } else { finishSSO(.failure(Self.vpnRequired)) }
            }
            return
        }

        guard let tgc = SettingsManager.shared.casTgcCookie?.trimmingCharacters(in: .whitespacesAndNewlines),
              !tgc.isEmpty else {
            finishSSO(.failure(Self.makeError("尚未登录学校统一身份认证 (CAS)，请先点击「统一身份认证」登录", code: 401)))
            return
        }

        // Hop 1: GET http://172.31.243.207/auth/cas/login
        guard let hop1URL = URL(string: Self.baseURLString + Self.casLoginEntryPath) else {
            finishSSO(.failure(Self.makeError("无效的 AI4S 登录地址", code: -1)))
            return
        }
        var hop1Req = URLRequest(url: hop1URL)
        hop1Req.httpMethod = "GET"
        hop1Req.timeoutInterval = 10.0
        hop1Req.httpShouldHandleCookies = false
        hop1Req.setValue(Self.userAgent, forHTTPHeaderField: "User-Agent")

        executeWithRetry(request: hop1Req, allowRetry: true, maxAttempts: 3, expectedAccountGen: gen) { [weak self] _, hop1Resp, hop1Err in
            guard let self else { return }
            guard self.isAccountCurrent(gen) else {
                finishSSO(.failure(Self.makeError("账号已切换，登录已取消", code: NSURLErrorCancelled)))
                return
            }

            if hop1Err != nil && self.usesWebVPN {
                self.authorizeVPN { ok in
                    if ok { finishSSO(.success("")) } else { finishSSO(.failure(Self.vpnRequired)) }
                }
                return
            }
            if let hop1Err = hop1Err, hop1Resp == nil {
                finishSSO(.failure(Self.friendlyError(from: hop1Err)))
                return
            }

            var ai4sCookie = ""
            if let resp = hop1Resp {
                ai4sCookie = Self.mergeCookieHeader(existing: ai4sCookie, from: resp, for: hop1URL)
            }

            let rawCasLocation = hop1Resp?.value(forHTTPHeaderField: "Location")
            let casURL: URL
            if let raw = rawCasLocation, let resolved = self.resolveRedirectURL(raw, relativeTo: hop1URL),
               resolved.scheme?.lowercased() == "https",
               resolved.host?.lowercased() == "cas.hfut.edu.cn" {
                casURL = resolved
            } else if let fallback = URL(string: Self.fallbackCASLoginURL) {
                casURL = fallback
            } else {
                finishSSO(.failure(Self.makeError("无法解析 AI4S 统一认证跳转地址", code: -1)))
                return
            }

            // Hop 2: GET cas.hfut.edu.cn with CASTGC/TGC (never sent to 172.31.243.207)
            var hop2Req = URLRequest(url: casURL)
            hop2Req.httpMethod = "GET"
            hop2Req.timeoutInterval = 12.0
            hop2Req.httpShouldHandleCookies = false
            hop2Req.setValue(Self.userAgent, forHTTPHeaderField: "User-Agent")
            hop2Req.setValue("CASTGC=\(tgc); TGC=\(tgc)", forHTTPHeaderField: "Cookie")

            self.executeWithRetry(request: hop2Req, allowRetry: false, maxAttempts: 1, expectedAccountGen: gen) { [weak self] _, hop2Resp, hop2Err in
                guard let self else { return }
                guard self.isAccountCurrent(gen) else {
                    finishSSO(.failure(Self.makeError("账号已切换，登录已取消", code: NSURLErrorCancelled)))
                    return
                }
                if let hop2Err = hop2Err {
                    finishSSO(.failure(Self.friendlyError(from: hop2Err)))
                    return
                }
                guard let hop2Resp else {
                    finishSSO(.failure(Self.makeError("统一身份认证未返回响应", code: 401)))
                    return
                }
                if hop2Resp.statusCode == 200 {
                    finishSSO(.failure(Self.makeError("统一身份认证会话已过期，请重新登录", code: 401)))
                    return
                }
                guard (301...303).contains(hop2Resp.statusCode),
                      let callbackLoc = hop2Resp.value(forHTTPHeaderField: "Location"),
                      callbackLoc.contains("ticket="),
                      let callbackURL = self.resolveRedirectURL(callbackLoc, relativeTo: casURL) else {
                    finishSSO(.failure(Self.makeError("统一身份认证未签发有效票据，请重新登录", code: 401)))
                    return
                }

                // Hop 3: Follow callback & same-origin redirects on 172.31.243.207
                self.followAI4SCallback(
                    url: callbackURL,
                    cookieHeader: ai4sCookie,
                    remainingHops: 5,
                    expectedAccountGen: gen
                ) { result in
                    switch result {
                    case .success(let finalCookie):
                        guard !finalCookie.isEmpty else {
                            finishSSO(.failure(Self.makeError("AI4S 回调未返回会话 Cookie，请重试", code: 401)))
                            return
                        }
                        if self.isAccountCurrent(gen) {
                            SettingsManager.shared.ai4sSessionCookie = finalCookie
                        }
                        finishSSO(.success(finalCookie))
                    case .failure(let err):
                        finishSSO(.failure(err))
                    }
                }
            }
        }
    }

    private func followAI4SCallback(
        url: URL,
        cookieHeader: String,
        remainingHops: Int,
        expectedAccountGen: UInt64,
        completion: @escaping (Result<String, Error>) -> Void
    ) {
        guard isAccountCurrent(expectedAccountGen) else {
            completion(.failure(Self.makeError("账号已切换，登录已取消", code: NSURLErrorCancelled)))
            return
        }
        guard remainingHops > 0 else {
            completion(.failure(Self.makeError("AI4S 登录重定向次数过多，请重试", code: 401)))
            return
        }

        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.timeoutInterval = 12.0
        req.httpShouldHandleCookies = false
        req.setValue(Self.userAgent, forHTTPHeaderField: "User-Agent")
        if !cookieHeader.isEmpty {
            req.setValue(cookieHeader, forHTTPHeaderField: "Cookie")
        }

        executeWithRetry(request: req, allowRetry: true, maxAttempts: 3, expectedAccountGen: expectedAccountGen) { [weak self] _, resp, err in
            guard let self else { return }
            if let err = err, resp == nil {
                completion(.failure(Self.friendlyError(from: err)))
                return
            }
            guard let resp else {
                completion(.failure(Self.makeError("AI4S 回调无响应", code: -1)))
                return
            }

            let updatedCookie = Self.mergeCookieHeader(existing: cookieHeader, from: resp, for: url)
            if (301...303).contains(resp.statusCode) || resp.statusCode == 307 || resp.statusCode == 308 {
                guard let loc = resp.value(forHTTPHeaderField: "Location"),
                      let nextURL = self.resolveRedirectURL(loc, relativeTo: url),
                      nextURL.scheme?.caseInsensitiveCompare(url.scheme ?? "") == .orderedSame,
                      nextURL.host?.caseInsensitiveCompare(url.host ?? "") == .orderedSame,
                      nextURL.port == url.port else {
                    completion(.failure(Self.makeError("AI4S 票据校验被重定向拒绝，请重新统一身份认证", code: 401)))
                    return
                }
                self.followAI4SCallback(
                    url: nextURL,
                    cookieHeader: updatedCookie,
                    remainingHops: remainingHops - 1,
                    expectedAccountGen: expectedAccountGen,
                    completion: completion
                )
                return
            }

            if (200..<300).contains(resp.statusCode) {
                completion(.success(updatedCookie))
            } else {
                completion(.failure(Self.httpError(statusCode: resp.statusCode, data: nil)))
            }
        }
    }

    // MARK: - Authenticated API Requests

    private func buildRequest(
        path: String,
        method: String = "GET",
        queryItems: [URLQueryItem]? = nil,
        body: Data? = nil,
        cookieOverride: String? = nil,
        bearerAPIKey: String? = nil,
        timeout: TimeInterval = 15.0
    ) -> URLRequest? {
        let fullURLString = path.hasPrefix("http") ? path : (Self.baseURLString + path)
        guard var components = URLComponents(string: fullURLString) else { return nil }
        if let queryItems, !queryItems.isEmpty {
            components.queryItems = queryItems
        }
        guard let url = components.url else { return nil }
        var req = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: timeout)
        req.httpMethod = method
        req.httpShouldHandleCookies = false
        req.setValue(Self.userAgent, forHTTPHeaderField: "User-Agent")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        if let body {
            req.httpBody = body
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        }
        if let apiKey = bearerAPIKey?.trimmingCharacters(in: .whitespacesAndNewlines), !apiKey.isEmpty {
            req.setValue("Bearer \(apiKey)", forHTTPHeaderField: "Authorization")
        } else {
            let cookie = cookieOverride ?? SettingsManager.shared.ai4sSessionCookie ?? ""
            if !cookie.isEmpty {
                req.setValue(cookie, forHTTPHeaderField: "Cookie")
            }
        }
        return req
    }

    private func performAuthenticated(
        path: String,
        method: String = "GET",
        queryItems: [URLQueryItem]? = nil,
        body: Data? = nil,
        isIdempotent: Bool = true,
        allowReauth: Bool = true,
        bearerAPIKey: String? = nil,
        expectedAccountGen: UInt64,
        completion: @escaping (Result<Data, Error>) -> Void
    ) {
        guard let req = buildRequest(
            path: path,
            method: method,
            queryItems: queryItems,
            body: body,
            bearerAPIKey: bearerAPIKey
        ) else {
            completion(.failure(Self.makeError("无效的请求地址：\(path)", code: -1)))
            return
        }

        let maxAttempts = isIdempotent ? 3 : 1
        executeWithRetry(
            request: req,
            allowRetry: isIdempotent,
            maxAttempts: maxAttempts,
            expectedAccountGen: expectedAccountGen
        ) { [weak self] data, response, error in
            guard let self else { return }
            guard self.isAccountCurrent(expectedAccountGen) else {
                completion(.failure(Self.makeError("账号已切换，请求已取消", code: NSURLErrorCancelled)))
                return
            }
            if let error = error, response == nil {
                if self.usesWebVPN, allowReauth, method == "GET", (error as NSError).code == -2 {
                    self.loginViaCASTgc { result in
                        switch result {
                        case .success:
                            self.performAuthenticated(path: path, method: method, queryItems: queryItems,
                                body: body, isIdempotent: isIdempotent, allowReauth: false,
                                bearerAPIKey: bearerAPIKey, expectedAccountGen: expectedAccountGen, completion: completion)
                        case .failure(let loginError): completion(.failure(loginError))
                        }
                    }
                    return
                }
                completion(.failure(Self.friendlyError(from: error)))
                return
            }
            guard let http = response else {
                completion(.failure(Self.makeError("AI4S 平台未返回响应", code: -1)))
                return
            }

            if http.statusCode == 401 && allowReauth && (bearerAPIKey?.isEmpty ?? true) {
                self.loginViaCASTgc { [weak self] ssoResult in
                    guard let self else { return }
                    switch ssoResult {
                    case .success:
                        self.performAuthenticated(
                            path: path,
                            method: method,
                            queryItems: queryItems,
                            body: body,
                            isIdempotent: isIdempotent,
                            allowReauth: false,
                            bearerAPIKey: nil,
                            expectedAccountGen: expectedAccountGen,
                            completion: completion
                        )
                    case .failure(let err):
                        completion(.failure(err))
                    }
                }
                return
            }

            if (200..<300).contains(http.statusCode) {
                completion(.success(data ?? Data()))
            } else {
                completion(.failure(Self.httpError(statusCode: http.statusCode, data: data)))
            }
        }
    }

    private func decodeJSON<T: Decodable>(_ type: T.Type, from data: Data) -> Result<T, Error> {
        do {
            return .success(try JSONDecoder().decode(type, from: data))
        } catch {
            return .failure(Self.makeError("数据解析失败：\(error.localizedDescription)", code: -2))
        }
    }

    // MARK: - Dashboard Full Sync

    public func syncDashboard(forceSSO: Bool = false, completion: ((Result<AI4SDashboardSnapshot, Error>) -> Void)? = nil) {
        guard canAccessCampus else {
            DispatchQueue.main.async { completion?(.failure(Self.campusRequired)) }
            return
        }
        stateLock.lock()
        let gen = accountGeneration
        if syncing {
            if let completion { pendingSyncCompletions.append(completion) }
            stateLock.unlock()
            return
        }
        syncing = true
        syncGeneration &+= 1
        let activeSyncGen = syncGeneration
        pendingSyncCompletions = completion.map { [$0] } ?? []
        stateLock.unlock()

        func finish(_ result: Result<AI4SDashboardSnapshot, Error>) {
            stateLock.lock()
            guard syncGeneration == activeSyncGen else {
                stateLock.unlock()
                return
            }
            syncing = false
            if case .failure(let err) = result {
                _lastErrorMessage = err.localizedDescription
            } else {
                _lastErrorMessage = nil
            }
            let callbacks = pendingSyncCompletions
            pendingSyncCompletions.removeAll()
            stateLock.unlock()

            DispatchQueue.main.async {
                callbacks.forEach { $0(result) }
            }
        }

        let startFetch: () -> Void = { [weak self] in
            guard let self else { return }
            self.performAuthenticated(
                path: "/v2/users/me",
                method: "GET",
                isIdempotent: true,
                allowReauth: true,
                expectedAccountGen: gen
            ) { [weak self] userRes in
                guard let self else { return }
                switch userRes {
                case .failure(let err):
                    finish(.failure(err))
                case .success(let userData):
                    guard let profile = try? JSONDecoder().decode(AI4SUserProfile.self, from: userData) else {
                        finish(.failure(Self.makeError("AI4S 用户信息解析失败，已保留本地缓存", code: -2)))
                        return
                    }
                    self.fetchAllDashboardSections(user: profile, expectedAccountGen: gen) { snapshot, succeededSections in
                        if succeededSections == 0 {
                            finish(.failure(Self.makeError("AI4S 各项数据拉取失败，已保留本地缓存", code: -2)))
                            return
                        }
                        self.persistSnapshot(snapshot, expectedAccountGen: gen)
                        finish(.success(snapshot))
                    }
                }
            }
        }

        let savedCookie = (SettingsManager.shared.ai4sSessionCookie ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let requiresLogin = usesWebVPN
            ? !WebVPNQuery.shared.hasSession || (forceSSO && !(SettingsManager.shared.casTgcCookie ?? "").isEmpty)
            : forceSSO || savedCookie.isEmpty
        if requiresLogin {
            loginViaCASTgc { res in
                switch res {
                case .success:
                    startFetch()
                case .failure(let err):
                    finish(.failure(err))
                }
            }
        } else {
            startFetch()
        }
    }

    private func fetchAllDashboardSections(
        user: AI4SUserProfile?,
        expectedAccountGen: UInt64,
        completion: @escaping (AI4SDashboardSnapshot, Int) -> Void
    ) {
        let lock = NSLock()
        var snapshot = AI4SDashboardSnapshot(user: user, lastSyncTime: Date())
        var succeededSections = 0
        let group = DispatchGroup()

        let startDate = AI4SNumberFormatter.beijingDateString(daysAgo: 29)
        let endDate = AI4SNumberFormatter.beijingDateString(daysAgo: 0)

        // 1. Endpoints
        group.enter()
        performAuthenticated(path: "/endpoints", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let obj = try? JSONDecoder().decode(AI4SEndpoints.self, from: data) {
                lock.lock(); snapshot.endpoints = obj; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 2. Affiliation
        group.enter()
        performAuthenticated(path: "/v2/resource-billing/my-affiliation", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let obj = try? JSONDecoder().decode(AI4SAffiliationResponse.self, from: data) {
                lock.lock(); snapshot.affiliations = obj.groups; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 3. Billing Quota
        group.enter()
        performAuthenticated(path: "/v2/billing/me", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let obj = try? JSONDecoder().decode(AI4SBillingQuota.self, from: data) {
                lock.lock(); snapshot.billing = obj; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 4. 30-day daily usage breakdown
        let dailyPayload: [String: Any] = [
            "start_date": startDate,
            "end_date": endDate,
            "scope": "self",
            "metric": "total_tokens",
            "group_by": ["date"],
            "granularity": "day",
            "filters": [String: Any](),
            "page": -1
        ]
        if let body = try? JSONSerialization.data(withJSONObject: dailyPayload) {
            group.enter()
            performAuthenticated(
                path: "/v2/usage/breakdown",
                method: "POST",
                body: body,
                isIdempotent: true,
                expectedAccountGen: expectedAccountGen
            ) { res in
                if case .success(let data) = res, let obj = try? JSONDecoder().decode(AI4SDailyBreakdownResponse.self, from: data) {
                    lock.lock()
                    snapshot.usageSummary30d = obj.summary
                    snapshot.dailyUsage30d = obj.items.sorted { $0.date < $1.date }
                    succeededSections += 1
                    lock.unlock()
                }
                group.leave()
            }
        }

        // 5. Top 8 route usage breakdown
        let routePayload: [String: Any] = [
            "start_date": startDate,
            "end_date": endDate,
            "scope": "self",
            "metric": "total_tokens",
            "group_by": ["route"],
            "granularity": "day",
            "sort_by": "total_tokens",
            "filters": [String: Any](),
            "page": 1,
            "perPage": 8
        ]
        if let body = try? JSONSerialization.data(withJSONObject: routePayload) {
            group.enter()
            performAuthenticated(
                path: "/v2/usage/breakdown",
                method: "POST",
                body: body,
                isIdempotent: true,
                expectedAccountGen: expectedAccountGen
            ) { res in
                if case .success(let data) = res, let obj = try? JSONDecoder().decode(AI4SRouteBreakdownResponse.self, from: data) {
                    lock.lock(); snapshot.topRouteUsage = obj.items; succeededSections += 1; lock.unlock()
                }
                group.leave()
            }
        }

        // 6. API Keys
        group.enter()
        performAuthenticated(
            path: "/v2/api-keys",
            queryItems: [URLQueryItem(name: "page", value: "1"), URLQueryItem(name: "perPage", value: "100")],
            expectedAccountGen: expectedAccountGen
        ) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SAPIKey>.self, from: data) {
                lock.lock(); snapshot.apiKeys = env.items; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 7. My Models
        group.enter()
        performAuthenticated(
            path: "/v2/my-models",
            queryItems: [URLQueryItem(name: "page", value: "-1")],
            expectedAccountGen: expectedAccountGen
        ) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SModelItem>.self, from: data) {
                lock.lock(); snapshot.myModels = env.items; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 8. Inference Models (/v1/models)
        group.enter()
        performAuthenticated(path: "/v1/models", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SInferenceModelListResponse.self, from: data) {
                lock.lock(); snapshot.inferenceModelIds = env.data.map(\.id); succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 9. Model Access Request Catalog
        group.enter()
        performAuthenticated(path: "/v2/model-access-requests/catalog", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SModelAccessCatalogItem>.self, from: data) {
                lock.lock(); snapshot.accessCatalog = env.items; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 10. My Model Access Requests
        group.enter()
        performAuthenticated(path: "/v2/model-access-requests", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SModelAccessRequestItem>.self, from: data) {
                lock.lock(); snapshot.accessRequests = env.items; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 11. Quota Requests
        group.enter()
        performAuthenticated(path: "/v2/billing/quota-requests", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SQuotaRequestItem>.self, from: data) {
                lock.lock(); snapshot.quotaRequests = env.items; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 12. Payment Groups
        group.enter()
        performAuthenticated(path: "/v2/billing/my-model-payment-groups", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SPaymentGroup>.self, from: data) {
                lock.lock(); snapshot.paymentGroups = env.items; succeededSections += 1; lock.unlock()
            }
            group.leave()
        }

        // 13. Fee Bills (model_call)
        group.enter()
        performAuthenticated(
            path: "/v2/fee-bills",
            queryItems: [
                URLQueryItem(name: "item_type", value: "model_call"),
                URLQueryItem(name: "page", value: "1"),
                URLQueryItem(name: "perPage", value: "15"),
                URLQueryItem(name: "sort_by", value: "-created_at")
            ],
            expectedAccountGen: expectedAccountGen
        ) { res in
            if case .success(let data) = res, let resp = try? JSONDecoder().decode(AI4SFeeBillsResponse.self, from: data) {
                lock.lock()
                snapshot.feeBills = resp.items
                snapshot.feeBillsTotalAmount = resp.summary?.totalAmount
                succeededSections += 1
                lock.unlock()
            }
            group.leave()
        }

        group.notify(queue: .global(qos: .userInitiated)) {
            lock.lock()
            let count = succeededSections
            lock.unlock()
            completion(snapshot, count)
        }
    }

    // MARK: - Lightweight Quota Polling

    /// 轻量刷新 AI4S 每日 Token 配额：若尚无快照则自动执行一次完整同步；否则仅请求 `GET /v2/billing/me`。
    public func refreshQuotaQuick(completion: ((Result<AI4SBillingQuota, Error>) -> Void)? = nil) {
        guard canAccessCampus else {
            DispatchQueue.main.async { completion?(.failure(Self.campusRequired)) }
            return
        }
        let hasCas = !(SettingsManager.shared.casTgcCookie ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        let hasSession = !(SettingsManager.shared.ai4sSessionCookie ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        guard hasCas || hasSession || WebVPNQuery.shared.hasSession else {
            let err = Self.makeError("尚未登录学校统一身份认证 (CAS)", code: 401)
            DispatchQueue.main.async {
                completion?(.failure(err))
            }
            return
        }

        stateLock.lock()
        let gen = accountGeneration
        let needsFullSync = (_latestSnapshot == nil)
        if !needsFullSync && refreshingQuota {
            if let completion {
                pendingQuotaCompletions.append(completion)
            }
            stateLock.unlock()
            return
        }
        if !needsFullSync {
            refreshingQuota = true
            pendingQuotaCompletions = completion.map { [$0] } ?? []
        }
        stateLock.unlock()

        if needsFullSync {
            syncDashboard(forceSSO: false) { res in
                switch res {
                case .success(let snap):
                    if let billing = snap.billing {
                        completion?(.success(billing))
                    } else {
                        completion?(.failure(Self.makeError("AI4S 平台未返回配额信息", code: -2)))
                    }
                case .failure(let err):
                    completion?(.failure(err))
                }
            }
            return
        }

        performAuthenticated(
            path: "/v2/billing/me",
            method: "GET",
            isIdempotent: true,
            allowReauth: true,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            self.stateLock.lock()
            guard self.accountGeneration == gen else {
                self.stateLock.unlock()
                return
            }
            self.refreshingQuota = false
            let completions = self.pendingQuotaCompletions
            self.pendingQuotaCompletions.removeAll()
            self.stateLock.unlock()

            let mapped = res.flatMap { self.decodeJSON(AI4SBillingQuota.self, from: $0) }
            if case .success(let billing) = mapped {
                self.updateSnapshotInPlace(expectedAccountGen: gen) { snap in
                    snap.billing = billing
                }
            }
            DispatchQueue.main.async {
                completions.forEach { $0(mapped) }
            }
        }
    }

    // MARK: - API Key CRUD & Metrics

    public func refreshAPIKeys(completion: ((Result<[AI4SAPIKey], Error>) -> Void)? = nil) {
        let gen = currentAccountGen()
        performAuthenticated(
            path: "/v2/api-keys",
            queryItems: [URLQueryItem(name: "page", value: "1"), URLQueryItem(name: "perPage", value: "100")],
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            let mapped: Result<[AI4SAPIKey], Error> = res.flatMap { data in
                self.decodeJSON(AI4SItemsEnvelope<AI4SAPIKey>.self, from: data).map(\.items)
            }
            if case .success(let keys) = mapped {
                self.updateSnapshotInPlace(expectedAccountGen: gen) { snap in
                    snap.apiKeys = keys
                }
            }
            DispatchQueue.main.async {
                completion?(mapped)
            }
        }
    }

    public func createAPIKey(
        _ payload: AI4SAPIKeyCreateRequest,
        completion: @escaping (Result<AI4SAPIKeyCreatedResponse, Error>) -> Void
    ) {
        let gen = currentAccountGen()
        let body: Data
        do {
            body = try JSONEncoder().encode(payload)
        } catch {
            completion(.failure(Self.makeError("无法编码 API Key 参数：\(error.localizedDescription)", code: -1)))
            return
        }

        performAuthenticated(
            path: "/v2/api-keys",
            method: "POST",
            body: body,
            isIdempotent: false,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            let mapped = res.flatMap { self.decodeJSON(AI4SAPIKeyCreatedResponse.self, from: $0) }
            if case .success = mapped {
                self.refreshAPIKeys(completion: nil)
            }
            DispatchQueue.main.async {
                completion(mapped)
            }
        }
    }

    public func updateAPIKey(
        id: Int,
        payload: AI4SAPIKeyUpdateRequest,
        completion: @escaping (Result<Void, Error>) -> Void
    ) {
        let gen = currentAccountGen()
        let body: Data
        do {
            body = try JSONEncoder().encode(payload)
        } catch {
            completion(.failure(Self.makeError("无法编码更新参数：\(error.localizedDescription)", code: -1)))
            return
        }

        performAuthenticated(
            path: "/v2/api-keys/\(id)",
            method: "PUT",
            body: body,
            isIdempotent: false,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            switch res {
            case .success:
                self.refreshAPIKeys(completion: nil)
                DispatchQueue.main.async { completion(.success(())) }
            case .failure(let err):
                DispatchQueue.main.async { completion(.failure(err)) }
            }
        }
    }

    public func deleteAPIKey(id: Int, completion: @escaping (Result<Void, Error>) -> Void) {
        let gen = currentAccountGen()
        performAuthenticated(
            path: "/v2/api-keys/\(id)",
            method: "DELETE",
            isIdempotent: false,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            switch res {
            case .success:
                self.refreshAPIKeys(completion: nil)
                DispatchQueue.main.async { completion(.success(())) }
            case .failure(let err):
                DispatchQueue.main.async { completion(.failure(err)) }
            }
        }
    }

    public func revealAPIKey(id: Int, completion: @escaping (Result<String, Error>) -> Void) {
        let gen = currentAccountGen()
        performAuthenticated(
            path: "/v2/api-keys/\(id)/reveal",
            method: "POST",
            isIdempotent: true,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            let mapped = res.flatMap { self.decodeJSON(AI4SAPIKeyRevealResponse.self, from: $0).map(\.value) }
            DispatchQueue.main.async {
                completion(mapped)
            }
        }
    }

    public func fetchAPIKeyMetrics(id: Int, completion: @escaping (Result<AI4SAPIKeyMetrics, Error>) -> Void) {
        let gen = currentAccountGen()
        performAuthenticated(
            path: "/v2/api-keys/\(id)/metrics",
            method: "GET",
            isIdempotent: true,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            let mapped = res.flatMap { self.decodeJSON(AI4SAPIKeyMetrics.self, from: $0) }
            DispatchQueue.main.async {
                completion(mapped)
            }
        }
    }

    // MARK: - Model Access Requests & Quota Requests

    public func submitModelAccessRequest(
        routeId: Int,
        reason: String?,
        completion: @escaping (Result<Void, Error>) -> Void
    ) {
        let gen = currentAccountGen()
        var payload: [String: Any] = ["route_id": routeId]
        if let r = reason?.trimmingCharacters(in: .whitespacesAndNewlines), !r.isEmpty {
            payload["reason"] = r
        }
        guard let body = try? JSONSerialization.data(withJSONObject: payload) else {
            completion(.failure(Self.makeError("无法编码模型申请参数", code: -1)))
            return
        }

        performAuthenticated(
            path: "/v2/model-access-requests",
            method: "POST",
            body: body,
            isIdempotent: false,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            switch res {
            case .success:
                self.refreshModelAccessState(expectedAccountGen: gen)
                DispatchQueue.main.async { completion(.success(())) }
            case .failure(let err):
                DispatchQueue.main.async { completion(.failure(err)) }
            }
        }
    }

    private func refreshModelAccessState(expectedAccountGen: UInt64) {
        let group = DispatchGroup()
        var catalog: [AI4SModelAccessCatalogItem]?
        var requests: [AI4SModelAccessRequestItem]?
        let lock = NSLock()

        group.enter()
        performAuthenticated(path: "/v2/model-access-requests/catalog", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SModelAccessCatalogItem>.self, from: data) {
                lock.lock(); catalog = env.items; lock.unlock()
            }
            group.leave()
        }

        group.enter()
        performAuthenticated(path: "/v2/model-access-requests", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SModelAccessRequestItem>.self, from: data) {
                lock.lock(); requests = env.items; lock.unlock()
            }
            group.leave()
        }

        group.notify(queue: .global(qos: .userInitiated)) { [weak self] in
            self?.updateSnapshotInPlace(expectedAccountGen: expectedAccountGen) { snap in
                if let catalog { snap.accessCatalog = catalog }
                if let requests { snap.accessRequests = requests }
            }
        }
    }

    public func submitQuotaRequest(
        _ payload: AI4SQuotaRequestPayload,
        completion: @escaping (Result<Void, Error>) -> Void
    ) {
        let gen = currentAccountGen()
        let body: Data
        do {
            body = try JSONEncoder().encode(payload)
        } catch {
            completion(.failure(Self.makeError("无法编码调额申请参数：\(error.localizedDescription)", code: -1)))
            return
        }

        performAuthenticated(
            path: "/v2/billing/quota-requests",
            method: "POST",
            body: body,
            isIdempotent: false,
            expectedAccountGen: gen
        ) { [weak self] res in
            guard let self else { return }
            switch res {
            case .success:
                self.refreshQuotaState(expectedAccountGen: gen)
                DispatchQueue.main.async { completion(.success(())) }
            case .failure(let err):
                DispatchQueue.main.async { completion(.failure(err)) }
            }
        }
    }

    private func refreshQuotaState(expectedAccountGen: UInt64) {
        let group = DispatchGroup()
        var billing: AI4SBillingQuota?
        var quotaReqs: [AI4SQuotaRequestItem]?
        let lock = NSLock()

        group.enter()
        performAuthenticated(path: "/v2/billing/me", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let obj = try? JSONDecoder().decode(AI4SBillingQuota.self, from: data) {
                lock.lock(); billing = obj; lock.unlock()
            }
            group.leave()
        }

        group.enter()
        performAuthenticated(path: "/v2/billing/quota-requests", expectedAccountGen: expectedAccountGen) { res in
            if case .success(let data) = res, let env = try? JSONDecoder().decode(AI4SItemsEnvelope<AI4SQuotaRequestItem>.self, from: data) {
                lock.lock(); quotaReqs = env.items; lock.unlock()
            }
            group.leave()
        }

        group.notify(queue: .global(qos: .userInitiated)) { [weak self] in
            self?.updateSnapshotInPlace(expectedAccountGen: expectedAccountGen) { snap in
                if let billing { snap.billing = billing }
                if let quotaReqs { snap.quotaRequests = quotaReqs }
            }
        }
    }

    // MARK: - Playground (Streaming Chat / Embedding / Rerank)

    @discardableResult
    public func streamChatCompletion(
        model: String,
        messages: [AI4SPlaygroundMessage],
        temperature: Double = 0.7,
        topP: Double = 0.9,
        maxTokens: Int = 4096,
        disableThinking: Bool = false,
        apiKeyOverride: String? = nil,
        onDelta: @escaping (AI4SSSEEvent) -> Void,
        onCompletion: @escaping (Result<AI4SUsageSummary?, Error>) -> Void
    ) -> AI4SStreamHandle {
        guard canAccessCampus else {
            DispatchQueue.main.async { onCompletion(.failure(Self.campusRequired)) }
            return AI4SStreamHandle(onCancel: {})
        }
        var payloadMessages: [[String: String]] = []
        for msg in messages {
            let trimmed = msg.content.trimmingCharacters(in: .whitespacesAndNewlines)
            if trimmed.isEmpty { continue }
            payloadMessages.append(["role": msg.role.rawValue, "content": msg.content])
        }

        var bodyDict: [String: Any] = [
            "model": model,
            "messages": payloadMessages,
            "temperature": temperature,
            "top_p": topP,
            "max_tokens": maxTokens,
            "stream": true,
            "stream_options": ["include_usage": true]
        ]
        if disableThinking {
            bodyDict["chat_template_kwargs"] = ["enable_thinking": false]
        }

        guard let body = try? JSONSerialization.data(withJSONObject: bodyDict),
              var req = buildRequest(
                path: "/v1/chat/completions",
                method: "POST",
                body: body,
                bearerAPIKey: apiKeyOverride,
                timeout: 120.0
              ) else {
            let err = Self.makeError("无法构建对话请求", code: -1)
            DispatchQueue.main.async { onCompletion(.failure(err)) }
            return AI4SStreamHandle(onCancel: {})
        }
        req.setValue("text/event-stream", forHTTPHeaderField: "Accept")
        if usesWebVPN {
            guard let routed = WebVPNQuery.shared.routed(req) else {
                DispatchQueue.main.async { onCompletion(.failure(Self.vpnRequired)) }
                return AI4SStreamHandle(onCancel: {})
            }
            req = routed
        }

        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 60.0
        config.timeoutIntervalForResource = 300.0
        config.httpShouldSetCookies = false
        config.httpCookieAcceptPolicy = .never

        let viaVPN = req.url?.host == WebVPN.gateway
        if viaVPN { WebVPNQuery.shared.beginActivity() }
        let streamId = UUID()
        final class StreamCleanupBox: @unchecked Sendable {
            let lock = NSLock()
            var session: URLSession?
            var finished = false
        }
        let cleanupBox = StreamCleanupBox()
        let finishCleanup: (Bool) -> Void = { [weak self] invalidateImmediately in
            cleanupBox.lock.lock()
            let alreadyDone = cleanupBox.finished
            cleanupBox.finished = true
            let sess = cleanupBox.session
            cleanupBox.session = nil
            cleanupBox.lock.unlock()

            if let self {
                self.stateLock.lock()
                self.activeStreamHandles.removeValue(forKey: streamId)
                self.stateLock.unlock()
            }
            if !alreadyDone && viaVPN { WebVPNQuery.shared.endActivity() }
            if !alreadyDone, let sess {
                if invalidateImmediately {
                    sess.invalidateAndCancel()
                } else {
                    sess.finishTasksAndInvalidate()
                }
            }
        }

        let delegate = AI4SSSEStreamDelegate(
            onDelta: onDelta,
            onCompletion: { result in
                finishCleanup(false)
                onCompletion(result)
            }
        )
        let session = URLSession(configuration: config, delegate: delegate, delegateQueue: nil)
        cleanupBox.lock.lock()
        cleanupBox.session = session
        cleanupBox.lock.unlock()
        let task = session.dataTask(with: req)
        let handle = AI4SStreamHandle {
            task.cancel()
            finishCleanup(true)
        }
        stateLock.lock()
        activeStreamHandles[streamId] = handle
        stateLock.unlock()
        DispatchQueue.main.async {
            NotificationCenter.default.post(name: .campusChatStarted, object: nil)
        }
        task.resume()
        return handle
    }

    public func runEmbedding(
        model: String,
        input: String,
        apiKeyOverride: String? = nil,
        completion: @escaping (Result<AI4SEmbeddingResult, Error>) -> Void
    ) {
        let gen = currentAccountGen()
        let payload: [String: Any] = ["model": model, "input": input]
        guard let body = try? JSONSerialization.data(withJSONObject: payload) else {
            completion(.failure(Self.makeError("无法编码向量请求", code: -1)))
            return
        }

        performAuthenticated(
            path: "/v1/embeddings",
            method: "POST",
            body: body,
            isIdempotent: true,
            bearerAPIKey: apiKeyOverride,
            expectedAccountGen: gen
        ) { res in
            let mapped: Result<AI4SEmbeddingResult, Error> = res.flatMap { data in
                guard let dict = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
                      let dataArr = dict["data"] as? [[String: Any]],
                      let first = dataArr.first,
                      let embAny = first["embedding"] as? [NSNumber] else {
                    return .failure(Self.makeError("向量响应格式无法识别", code: -2))
                }
                let vec = embAny.map(\.doubleValue)
                let usage = dict["usage"] as? [String: Any]
                let tokens = (usage?["total_tokens"] as? NSNumber)?.int64Value
                let resolvedModel = (dict["model"] as? String) ?? model
                return .success(AI4SEmbeddingResult(model: resolvedModel, vector: vec, totalTokens: tokens))
            }
            DispatchQueue.main.async {
                completion(mapped)
            }
        }
    }

    public func runRerank(
        model: String,
        query: String,
        documents: [String],
        topN: Int? = nil,
        apiKeyOverride: String? = nil,
        completion: @escaping (Result<[AI4SRerankResultItem], Error>) -> Void
    ) {
        let gen = currentAccountGen()
        var payload: [String: Any] = [
            "model": model,
            "query": query,
            "documents": documents
        ]
        if let topN, topN > 0 {
            payload["top_n"] = topN
        }
        guard let body = try? JSONSerialization.data(withJSONObject: payload) else {
            completion(.failure(Self.makeError("无法编码重排请求", code: -1)))
            return
        }

        performAuthenticated(
            path: "/v1/rerank",
            method: "POST",
            body: body,
            isIdempotent: true,
            bearerAPIKey: apiKeyOverride,
            expectedAccountGen: gen
        ) { res in
            let mapped: Result<[AI4SRerankResultItem], Error> = res.flatMap { data in
                guard let dict = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
                      let results = dict["results"] as? [[String: Any]] else {
                    return .failure(Self.makeError("重排响应格式无法识别", code: -2))
                }
                let items: [AI4SRerankResultItem] = results.compactMap { row in
                    let idx = (row["index"] as? NSNumber)?.intValue ?? 0
                    let score = (row["relevance_score"] as? NSNumber)?.doubleValue ?? 0
                    let docText: String = {
                        if let docObj = row["document"] as? [String: Any], let t = docObj["text"] as? String {
                            return t
                        }
                        if let s = row["document"] as? String {
                            return s
                        }
                        return (0..<documents.count).contains(idx) ? documents[idx] : ""
                    }()
                    return AI4SRerankResultItem(index: idx, document: docText, relevanceScore: score)
                }.sorted { $0.relevanceScore > $1.relevanceScore }
                return .success(items)
            }
            DispatchQueue.main.async {
                completion(mapped)
            }
        }
    }
}
