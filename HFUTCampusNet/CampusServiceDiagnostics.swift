import Foundation
import AppKit
import SwiftUI

/// 支持连接诊断的全部合工大校园服务清单。
public enum CampusDiagnosticServiceID: String, CaseIterable, Identifiable, Hashable, Sendable {
    case portalGateway
    case campusSelfService
    case casSSO
    case huiXin
    case eamsCourse
    case jwglApp
    case oneForm
    case ehallPortrait
    case library
    case ai4sModels

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .portalGateway: return "校园网网关"
        case .campusSelfService: return "校园网自服务"
        case .casSSO: return "统一身份认证 CAS"
        case .huiXin: return "汇信一卡通与电费"
        case .eamsCourse: return "教务系统 EAMS"
        case .jwglApp: return "教务移动接口"
        case .oneForm: return "一表通排名服务"
        case .ehallPortrait: return "EHALL 综合画像"
        case .library: return "图书馆与 OPAC"
        case .ai4sModels: return "AI4S 科研模型平台"
        }
    }

    public var endpointURL: URL {
        switch self {
        case .portalGateway: return URL(string: "http://172.18.3.3/")!
        case .campusSelfService: return URL(string: "https://xywzz.hfut.edu.cn:8443/Self/dashboard")!
        case .casSSO: return URL(string: "https://cas.hfut.edu.cn/cas/login")!
        case .huiXin: return URL(string: "http://121.251.19.62/berserker-secure/keyboard")!
        case .eamsCourse: return URL(string: "http://jxglstu.hfut.edu.cn/eams5-student/for-std/course-table")!
        case .jwglApp: return URL(string: "https://jwglapp.hfut.edu.cn/")!
        case .oneForm: return URL(string: "https://oneform.hfut.edu.cn/")!
        case .ehallPortrait: return URL(string: "https://ehall.hfut.edu.cn/")!
        case .library: return URL(string: "https://lib.hfut.edu.cn/")!
        case .ai4sModels: return URL(string: "http://172.31.243.207/auth/config")!
        }
    }

    public var hostDisplay: String {
        guard let host = endpointURL.host else { return endpointURL.absoluteString }
        if let port = endpointURL.port {
            return "\(host):\(port)"
        }
        return host
    }

    public var symbolName: String {
        switch self {
        case .portalGateway: return "wifi"
        case .campusSelfService: return "network"
        case .casSSO: return "person.badge.key.fill"
        case .huiXin: return "bolt.fill"
        case .eamsCourse: return "calendar"
        case .jwglApp: return "building.2.fill"
        case .oneForm: return "chart.bar.doc.horizontal"
        case .ehallPortrait: return "person.text.rectangle.fill"
        case .library: return "books.vertical.fill"
        case .ai4sModels: return "cpu"
        }
    }

    public var accentColor: Color {
        switch self {
        case .portalGateway: return .blue
        case .campusSelfService: return .cyan
        case .casSSO: return .indigo
        case .huiXin: return .orange
        case .eamsCourse: return .purple
        case .jwglApp: return .green
        case .oneForm: return .mint
        case .ehallPortrait: return .teal
        case .library: return .brown
        case .ai4sModels: return .mint
        }
    }

    public static func services(
        for section: CampusMainSection,
        usageTab: Int = 0,
        academicTab: Int = 0
    ) -> [CampusDiagnosticServiceID] {
        _ = academicTab
        switch section {
        case .dashboard, .settings:
            return CampusDiagnosticServiceID.allCases
        case .historyStats:
            if usageTab == 0 {
                return [.portalGateway, .campusSelfService]
            }
            return [.huiXin, .casSSO]
        case .studentPortrait:
            return [.ehallPortrait, .casSSO]
        case .courseSchedule:
            return [.eamsCourse, .casSSO]
        case .academic:
            return [.eamsCourse, .jwglApp, .oneForm, .casSSO]
        case .emptyClassroom:
            return [.jwglApp, .eamsCourse, .casSSO]
        case .library:
            return [.library, .casSSO]
        case .ai4sModels:
            return [.ai4sModels, .casSSO]
        }
    }
}

public enum DiagnosticHealthStatus: Equatable, Sendable {
    case idle
    case checking
    case healthy
    case warning
    case failed
    /// 当前网络环境不需要检查该项（例如未连接校园网时的网关与自服务），不计入异常与平均延迟。
    case skipped
}

/// 实时登录有效性状态（用于总览界面与偏好设置）。
public enum CampusAuthCheckState: Equatable, Sendable {
    case unknown
    case checking
    case valid(String)
    case expired(String)
    case notLoggedIn
    case unreachable(String)
    /// 当前网络环境无需检查（例如未连接校园网时的自服务会话）。
    case notApplicable(String)

    public var shortLabel: String {
        switch self {
        case .unknown: return "未检测"
        case .checking: return "检测中…"
        case .valid: return "有效"
        case .expired: return "已失效"
        case .notLoggedIn: return "未登录"
        case .unreachable: return "不可达"
        case .notApplicable: return "无需检查"
        }
    }

    public var detailText: String {
        switch self {
        case .unknown: return "尚未检测会话有效性"
        case .checking: return "正在校验登录状态…"
        case .valid(let msg): return msg
        case .expired(let msg): return msg
        case .notLoggedIn: return "尚未登录"
        case .unreachable(let msg): return msg
        case .notApplicable(let msg): return msg
        }
    }

    public var needsLoginAction: Bool {
        switch self {
        case .expired, .notLoggedIn: return true
        default: return false
        }
    }
}

public enum DiagnosticQuickFix: Equatable, Sendable {
    case none
    case loginPortal
    case refreshSelfService
    case openUnifiedSSO
    case openSettings

    public var buttonTitle: String {
        switch self {
        case .none: return ""
        case .loginPortal: return "一键登录网关"
        case .refreshSelfService: return "刷新自服务"
        case .openUnifiedSSO: return "统一身份认证"
        case .openSettings: return "前往配置"
        }
    }
}

public struct CampusDiagnosticItemResult: Identifiable, Equatable, Sendable {
    public let id: CampusDiagnosticServiceID
    public var status: DiagnosticHealthStatus
    public var latencyMs: Int?
    public var httpStatusCode: Int?
    public var summary: String
    public var checkedAt: Date?
    public var quickFix: DiagnosticQuickFix

    public init(
        id: CampusDiagnosticServiceID,
        status: DiagnosticHealthStatus = .idle,
        latencyMs: Int? = nil,
        httpStatusCode: Int? = nil,
        summary: String = "等待诊断",
        checkedAt: Date? = nil,
        quickFix: DiagnosticQuickFix = .none
    ) {
        self.id = id
        self.status = status
        self.latencyMs = latencyMs
        self.httpStatusCode = httpStatusCode
        self.summary = summary
        self.checkedAt = checkedAt
        self.quickFix = quickFix
    }
}

/// 独立无副作用的校园服务连接探测引擎（不自动跟随重定向，不泄露 Cookie/密码）。
public final class CampusDiagnosticsRunner: NSObject, URLSessionTaskDelegate {
    public static let shared = CampusDiagnosticsRunner()

    private lazy var probeSession: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 6.0
        config.timeoutIntervalForResource = 8.0
        config.requestCachePolicy = .reloadIgnoringLocalCacheData
        config.httpShouldSetCookies = false
        config.httpCookieAcceptPolicy = .never
        return URLSession(configuration: config, delegate: self, delegateQueue: nil)
    }()

    private override init() {
        super.init()
    }

    public func urlSession(
        _ session: URLSession,
        task: URLSessionTask,
        willPerformHTTPRedirection response: HTTPURLResponse,
        newRequest request: URLRequest,
        completionHandler: @escaping (URLRequest?) -> Void
    ) {
        // 捕获 301/302 重定向状态，不跟随进入登录跳转循环。
        completionHandler(nil)
    }

    /// 通过向 CAS 请求已注册的 CAS 2.0 教务 SSO service ticket（不跟随重定向）实时校验当前 TGC/CASTGC 是否有效。
    public func verifyCASLogin(completion: @escaping (CampusAuthCheckState, Int?, Int?) -> Void) {
        let tgc = (SettingsManager.shared.casTgcCookie ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        guard !tgc.isEmpty else {
            DispatchQueue.main.async {
                completion(.notLoggedIn, nil, nil)
            }
            return
        }

        let start = CFAbsoluteTimeGetCurrent()
        let url = URL(string: "https://cas.hfut.edu.cn/cas/login?service=http%3A%2F%2Fjxglstu.hfut.edu.cn%2Feams5-student%2Fneusoft-sso%2Flogin")!
        var request = URLRequest(url: url)
        request.httpMethod = "GET"
        request.timeoutInterval = 6.0
        request.cachePolicy = .reloadIgnoringLocalCacheData
        request.httpShouldHandleCookies = false
        request.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")
        request.setValue("CASTGC=\(tgc); TGC=\(tgc)", forHTTPHeaderField: "Cookie")

        let task = probeSession.dataTask(with: request) { _, response, error in
            let ms = max(1, Int((CFAbsoluteTimeGetCurrent() - start) * 1000))
            let http = response as? HTTPURLResponse
            let statusCode = http?.statusCode
            let location = http?.value(forHTTPHeaderField: "Location") ?? ""

            let state: CampusAuthCheckState
            if let error = error {
                state = .unreachable(Self.friendlyErrorMessage(error))
            } else if let code = statusCode {
                if code >= 500 {
                    state = .unreachable("服务端响应异常（HTTP \(code)）")
                } else if (code == 301 || code == 302) && location.contains("ticket=") {
                    state = .valid("统一认证有效（\(ms) ms）")
                } else if code == 200 {
                    state = .expired("会话已过期，请重新统一认证")
                } else if (301...303).contains(code) {
                    state = .expired("未签发有效票据（HTTP \(code)），请重新登录")
                } else {
                    state = .unreachable("异常响应（HTTP \(code)）")
                }
            } else {
                state = .unreachable("未收到有效响应")
            }

            DispatchQueue.main.async {
                completion(state, statusCode, ms)
            }
        }
        task.resume()
    }

    public func diagnose(
        _ service: CampusDiagnosticServiceID,
        completion: @escaping (CampusDiagnosticItemResult) -> Void
    ) {
        diagnoseAttempt(service, remainingRetries: service == .ai4sModels ? 1 : 0, completion: completion)
    }

    private static func notOnCampusNetResult(for service: CampusDiagnosticServiceID) -> CampusDiagnosticItemResult {
        let summary: String
        switch service {
        case .portalGateway: summary = "未连接校园网，无需检查校园网网关"
        case .campusSelfService: summary = "未连接校园网，无需检查校园网自服务"
        default: summary = "未连接校园网，无需检查"
        }
        return CampusDiagnosticItemResult(
            id: service,
            status: .skipped,
            latencyMs: nil,
            httpStatusCode: nil,
            summary: summary,
            checkedAt: Date(),
            quickFix: .none
        )
    }

    private func diagnoseAttempt(
        _ service: CampusDiagnosticServiceID,
        remainingRetries: Int,
        completion: @escaping (CampusDiagnosticItemResult) -> Void,
        didSkipCampusPrecheck: Bool = false
    ) {
        let start = CFAbsoluteTimeGetCurrent()

        // 校园网自服务仅在连入校园网时检查：先确认网关（172.18.3.3）可达；
        // 校外/热点环境下直接标记为无需检查，不再发起必然超时的探测。
        if service == .campusSelfService && !didSkipCampusPrecheck {
            PortalAuthService.shared.checkStatus { [weak self] status in
                guard let self = self else { return }
                if case .notInCampusNet = status {
                    let result = Self.notOnCampusNetResult(for: service)
                    DispatchQueue.main.async { completion(result) }
                } else {
                    self.diagnoseAttempt(
                        service,
                        remainingRetries: remainingRetries,
                        completion: completion,
                        didSkipCampusPrecheck: true
                    )
                }
            }
            return
        }

        if service == .casSSO {
            let tgc = (SettingsManager.shared.casTgcCookie ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
            if !tgc.isEmpty {
                verifyCASLogin { state, statusCode, ms in
                    let result: CampusDiagnosticItemResult
                    switch state {
                    case .valid(let msg):
                        result = CampusDiagnosticItemResult(
                            id: service,
                            status: .healthy,
                            latencyMs: ms,
                            httpStatusCode: statusCode,
                            summary: msg,
                            checkedAt: Date(),
                            quickFix: .none
                        )
                    case .expired(let msg):
                        result = CampusDiagnosticItemResult(
                            id: service,
                            status: .warning,
                            latencyMs: ms,
                            httpStatusCode: statusCode,
                            summary: msg,
                            checkedAt: Date(),
                            quickFix: .openUnifiedSSO
                        )
                    case .notLoggedIn:
                        result = CampusDiagnosticItemResult(
                            id: service,
                            status: .warning,
                            latencyMs: ms,
                            httpStatusCode: statusCode,
                            summary: "尚未登录统一身份认证",
                            checkedAt: Date(),
                            quickFix: .openUnifiedSSO
                        )
                    case .unreachable(let msg):
                        result = CampusDiagnosticItemResult(
                            id: service,
                            status: .failed,
                            latencyMs: ms,
                            httpStatusCode: statusCode,
                            summary: msg,
                            checkedAt: Date(),
                            quickFix: .none
                        )
                    case .unknown, .checking, .notApplicable:
                        result = CampusDiagnosticItemResult(id: service, status: .idle)
                    }
                    completion(result)
                }
                return
            }
        }

        if service == .portalGateway {
            PortalAuthService.shared.checkStatus { status in
                let ms = max(1, Int((CFAbsoluteTimeGetCurrent() - start) * 1000))
                let result: CampusDiagnosticItemResult
                switch status {
                case .online(let uid, let ip, _, _, _):
                    let detail = ip.isEmpty ? "已认证（\(uid)）" : "已认证（\(uid) · \(ip)）"
                    result = CampusDiagnosticItemResult(
                        id: service,
                        status: .healthy,
                        latencyMs: ms,
                        httpStatusCode: 200,
                        summary: "网关连接正常，\(detail)",
                        checkedAt: Date(),
                        quickFix: .none
                    )
                case .offline(let reason):
                    result = CampusDiagnosticItemResult(
                        id: service,
                        status: .warning,
                        latencyMs: ms,
                        httpStatusCode: 200,
                        summary: "网关可达但未认证：\(reason)",
                        checkedAt: Date(),
                        quickFix: .loginPortal
                    )
                case .notInCampusNet:
                    // 未连接校园网属于"无需检查"，不是连接异常。
                    result = Self.notOnCampusNetResult(for: service)
                }
                DispatchQueue.main.async {
                    completion(result)
                }
            }
            return
        }

        var request = URLRequest(url: service.endpointURL)
        request.httpMethod = "GET"
        request.timeoutInterval = 6.0
        request.cachePolicy = .reloadIgnoringLocalCacheData
        request.httpShouldHandleCookies = false
        request.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")

        if service == .campusSelfService,
           let rawCookie = SettingsManager.shared.sessionCookie?.trimmingCharacters(in: .whitespacesAndNewlines),
           !rawCookie.isEmpty {
            let cookieHeader = rawCookie.contains("JSESSIONID=") ? rawCookie : "JSESSIONID=\(rawCookie)"
            request.setValue(cookieHeader, forHTTPHeaderField: "Cookie")
        } else if service == .eamsCourse,
                  let courseCookie = SettingsManager.shared.courseSessionCookie?.trimmingCharacters(in: .whitespacesAndNewlines),
                  !courseCookie.isEmpty {
            request.setValue(courseCookie, forHTTPHeaderField: "Cookie")
        }

        if service == .ai4sModels && AI4SModelService.shared.usesWebVPN {
            guard let routed = WebVPNQuery.shared.routed(request) else {
                let result = CampusDiagnosticItemResult(id: service, status: .warning, latencyMs: 0,
                    httpStatusCode: nil, summary: "校外请先在偏好设置中登录 WebVPN，再检测 AI4S。",
                    checkedAt: Date(), quickFix: .none)
                DispatchQueue.main.async { completion(result) }
                return
            }
            request = routed
        }
        let viaVPN = request.url?.host == WebVPN.gateway
        if viaVPN { WebVPNQuery.shared.beginActivity() }
        let task = probeSession.dataTask(with: request) { [weak self] data, response, error in
            defer { if viaVPN { WebVPNQuery.shared.endActivity() } }
            let ms = max(1, Int((CFAbsoluteTimeGetCurrent() - start) * 1000))
            let http = response as? HTTPURLResponse
            let statusCode = http?.statusCode
            let bodyPreview: String = {
                guard let data = data, !data.isEmpty else { return "" }
                return String(data: data.prefix(4096), encoding: .utf8) ?? ""
            }()
            let location = http?.value(forHTTPHeaderField: "Location") ?? ""

            let result: CampusDiagnosticItemResult
            if let error = error {
                if service == .ai4sModels && remainingRetries > 0 && AI4SModelService.isRetryableEmptyResponse(error: error, response: http) {
                    DispatchQueue.global(qos: .utility).asyncAfter(deadline: .now() + 0.25) { [weak self] in
                        self?.diagnoseAttempt(service, remainingRetries: remainingRetries - 1, completion: completion)
                    }
                    return
                }
                result = CampusDiagnosticItemResult(
                    id: service,
                    status: .failed,
                    latencyMs: ms,
                    httpStatusCode: statusCode,
                    summary: Self.friendlyErrorMessage(error),
                    checkedAt: Date(),
                    quickFix: .none
                )
            } else if service == .ai4sModels && http?.url?.host == WebVPN.gateway {
                let ok = (200..<300).contains(statusCode ?? 0) && http?.mimeType != "text/html"
                result = CampusDiagnosticItemResult(id: service, status: ok ? .healthy : .warning,
                    latencyMs: ms, httpStatusCode: statusCode,
                    summary: ok ? "通过 WebVPN 可访问 AI4S 配置接口" : "请检查 WebVPN 登录状态和 AI4S 访问权限",
                    checkedAt: Date(), quickFix: .none)
            } else if let code = statusCode {
                result = Self.evaluateHTTPResponse(
                    service: service,
                    statusCode: code,
                    latencyMs: ms,
                    bodyPreview: bodyPreview,
                    location: location
                )
            } else {
                result = CampusDiagnosticItemResult(
                    id: service,
                    status: .failed,
                    latencyMs: ms,
                    httpStatusCode: nil,
                    summary: "未收到有效响应",
                    checkedAt: Date(),
                    quickFix: .none
                )
            }

            DispatchQueue.main.async {
                completion(result)
            }
        }
        task.resume()
    }

    private static func evaluateHTTPResponse(
        service: CampusDiagnosticServiceID,
        statusCode: Int,
        latencyMs: Int,
        bodyPreview: String,
        location: String
    ) -> CampusDiagnosticItemResult {
        if statusCode >= 500 {
            return CampusDiagnosticItemResult(
                id: service,
                status: .failed,
                latencyMs: latencyMs,
                httpStatusCode: statusCode,
                summary: "服务端响应异常（HTTP \(statusCode)）",
                checkedAt: Date(),
                quickFix: .none
            )
        }

        let s = SettingsManager.shared
        let now = Date()

        switch service {
        case .campusSelfService:
            if statusCode == 200 {
                let lower = bodyPreview.lowercased()
                let isLoginPage = lower.contains("randomcode") || lower.contains("self_login")
                if isLoginPage {
                    return CampusDiagnosticItemResult(
                        id: service,
                        status: .warning,
                        latencyMs: latencyMs,
                        httpStatusCode: statusCode,
                        summary: "服务可达，但会话已失效或需重新登录",
                        checkedAt: now,
                        quickFix: .refreshSelfService
                    )
                }
                return CampusDiagnosticItemResult(
                    id: service,
                    status: .healthy,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: "自服务连接与会话均正常",
                    checkedAt: now,
                    quickFix: .none
                )
            } else if statusCode == 301 || statusCode == 302 || statusCode == 401 || statusCode == 403 {
                return CampusDiagnosticItemResult(
                    id: service,
                    status: .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: "服务可达，需要重新建立自服务会话（HTTP \(statusCode)）",
                    checkedAt: now,
                    quickFix: .refreshSelfService
                )
            }

        case .casSSO:
            if (200...399).contains(statusCode) {
                let hasTgc = !(s.casTgcCookie ?? "").isEmpty
                return CampusDiagnosticItemResult(
                    id: service,
                    status: hasTgc ? .healthy : .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: hasTgc ? "CAS 服务可达，已持有统一认证会话" : "CAS 服务可达，但尚未登录统一身份认证",
                    checkedAt: now,
                    quickFix: hasTgc ? .none : .openUnifiedSSO
                )
            }

        case .huiXin:
            if (200...399).contains(statusCode) {
                let hasToken = !(s.huixinAuthToken ?? "").isEmpty
                if !hasToken {
                    return CampusDiagnosticItemResult(
                        id: service,
                        status: .warning,
                        latencyMs: latencyMs,
                        httpStatusCode: statusCode,
                        summary: "汇信服务可达，但尚未获取授权令牌（请重新统一认证）",
                        checkedAt: now,
                        quickFix: .openUnifiedSSO
                    )
                }
                if !s.isDormConfigured {
                    return CampusDiagnosticItemResult(
                        id: service,
                        status: .warning,
                        latencyMs: latencyMs,
                        httpStatusCode: statusCode,
                        summary: "汇信服务与令牌就绪，尚未绑定宿舍电费房间号",
                        checkedAt: now,
                        quickFix: .openSettings
                    )
                }
                return CampusDiagnosticItemResult(
                    id: service,
                    status: .healthy,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: "汇信接口可达，令牌与宿舍配置已就绪",
                    checkedAt: now,
                    quickFix: .none
                )
            }

        case .eamsCourse:
            let lowerLoc = location.lowercased()
            let redirectsToLogin = lowerLoc.contains("cas.hfut.edu.cn") || lowerLoc.contains("/login") || lowerLoc.contains("neusoft-sso")
            let redirectsToCourseInfo = lowerLoc.contains("/for-std/course-table/info/")
            let lowerBody = bodyPreview.lowercased()
            let isLoginBody = lowerBody.contains("name=\"password\"") || lowerBody.contains("id=\"fm1\"")
            if (statusCode == 200 && !isLoginBody)
                || ((statusCode == 301 || statusCode == 302) && redirectsToCourseInfo && !redirectsToLogin) {
                return CampusDiagnosticItemResult(
                    id: service,
                    status: .healthy,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: "教务系统可达，课表会话有效",
                    checkedAt: now,
                    quickFix: .none
                )
            } else if statusCode == 301 || statusCode == 302 || statusCode == 401 || statusCode == 403 || redirectsToLogin || isLoginBody {
                return CampusDiagnosticItemResult(
                    id: service,
                    status: .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: "教务系统可达，当前教务会话已过期（需重新同步或统一认证）",
                    checkedAt: now,
                    quickFix: .openUnifiedSSO
                )
            }

        case .jwglApp:
            if (200...499).contains(statusCode) {
                let hasJwt = !(s.uniAppJwt ?? "").isEmpty
                return CampusDiagnosticItemResult(
                    id: service,
                    status: hasJwt ? .healthy : .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: hasJwt ? "教务移动接口可达，授权凭证已就绪" : "教务移动接口可达，但缺少 JWT 凭证（请统一认证）",
                    checkedAt: now,
                    quickFix: hasJwt ? .none : .openUnifiedSSO
                )
            }

        case .oneForm:
            if (200...499).contains(statusCode) {
                let hasToken = !(s.oneformAuthToken ?? "").isEmpty
                return CampusDiagnosticItemResult(
                    id: service,
                    status: hasToken ? .healthy : .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: hasToken ? "一表通接口可达，授权凭证已就绪" : "一表通接口可达，但尚未获取授权凭证（请统一认证）",
                    checkedAt: now,
                    quickFix: hasToken ? .none : .openUnifiedSSO
                )
            }

        case .ehallPortrait:
            if (200...499).contains(statusCode) {
                let hasAuth = !(s.ehallAuthToken ?? "").isEmpty || !(s.casTgcCookie ?? "").isEmpty
                return CampusDiagnosticItemResult(
                    id: service,
                    status: hasAuth ? .healthy : .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: hasAuth ? "EHALL 服务可达，会话凭证已就绪" : "EHALL 服务可达，但尚未登录统一身份认证",
                    checkedAt: now,
                    quickFix: hasAuth ? .none : .openUnifiedSSO
                )
            }

        case .library:
            if (200...499).contains(statusCode) {
                let hasToken = !(s.libraryToken ?? "").isEmpty
                return CampusDiagnosticItemResult(
                    id: service,
                    status: hasToken ? .healthy : .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: hasToken ? "图书馆服务可达，借阅凭证已就绪" : "图书馆服务可达（馆藏可检索），借阅需先统一认证",
                    checkedAt: now,
                    quickFix: hasToken ? .none : .openUnifiedSSO
                )
            }

        case .ai4sModels:
            if (200...499).contains(statusCode) {
                let hasSession = !(s.ai4sSessionCookie ?? "").isEmpty
                let hasCas = !(s.casTgcCookie ?? "").isEmpty
                if hasSession || hasCas {
                    return CampusDiagnosticItemResult(
                        id: service,
                        status: .healthy,
                        latencyMs: latencyMs,
                        httpStatusCode: statusCode,
                        summary: hasSession ? "AI4S 平台可达，会话凭证已就绪" : "AI4S 平台可达，可通过统一认证自动换票登录",
                        checkedAt: now,
                        quickFix: .none
                    )
                }
                return CampusDiagnosticItemResult(
                    id: service,
                    status: .warning,
                    latencyMs: latencyMs,
                    httpStatusCode: statusCode,
                    summary: "AI4S 平台可达，但尚未登录统一身份认证",
                    checkedAt: now,
                    quickFix: .openUnifiedSSO
                )
            }

        case .portalGateway:
            break
        }

        return CampusDiagnosticItemResult(
            id: service,
            status: (200...399).contains(statusCode) ? .healthy : .warning,
            latencyMs: latencyMs,
            httpStatusCode: statusCode,
            summary: "服务已响应（HTTP \(statusCode)）",
            checkedAt: now,
            quickFix: .none
        )
    }

    private static func friendlyErrorMessage(_ error: Error) -> String {
        let nsError = error as NSError
        if nsError.domain == NSURLErrorDomain {
            switch URLError.Code(rawValue: nsError.code) {
            case .timedOut:
                return "连接超时（请检查网络或校园网/VPN 状态）"
            case .cannotFindHost, .dnsLookupFailed:
                return "DNS 解析失败（无法解析主机域名）"
            case .cannotConnectToHost:
                return "无法连接主机（请确认已连入校园网或 VPN）"
            case .notConnectedToInternet:
                return "当前无网络连接"
            case .serverCertificateUntrusted, .secureConnectionFailed, .serverCertificateHasBadDate, .serverCertificateNotYetValid:
                return "TLS 证书校验失败"
            default:
                return "网络请求失败：\(error.localizedDescription)"
            }
        }
        return "诊断异常：\(error.localizedDescription)"
    }

    /// 生成脱敏后的纯文本诊断报告（不包含任何密码、Cookie 或 Token）。
    public static func buildPlainTextReport(results: [CampusDiagnosticItemResult]) -> String {
        let fmt = DateFormatter()
        fmt.dateFormat = "yyyy-MM-dd HH:mm:ss"
        let osVersion = ProcessInfo.processInfo.operatingSystemVersionString
        var lines: [String] = [
            "HFUT 校园网助手 · 服务连接诊断报告",
            "时间：\(fmt.string(from: Date()))",
            "系统：\(osVersion)",
            "----------------------------------------"
        ]
        for item in results {
            let statusLabel: String
            switch item.status {
            case .idle: statusLabel = "未检测"
            case .checking: statusLabel = "检测中"
            case .healthy: statusLabel = "正常"
            case .warning: statusLabel = "待处理"
            case .failed: statusLabel = "异常"
            case .skipped: statusLabel = "无需检查"
            }
            let codePart = item.httpStatusCode.map { "HTTP \($0)" } ?? "无HTTP响应"
            let latencyPart = item.latencyMs.map { "\($0) ms" } ?? "--"
            lines.append("[\(statusLabel)] \(item.id.displayName) (\(item.id.hostDisplay)) · \(codePart) · \(latencyPart)")
            lines.append("    \(item.summary)")
        }
        return lines.joined(separator: "\n")
    }
}

// MARK: - 诊断结果 Sheet 视图

@available(macOS 13.0, *)
public struct CampusServiceDiagnosticsSheet: View {
    @ObservedObject var store: CampusAppStore
    @Environment(\.dismiss) private var dismiss

    @State private var scopeMode: Int = 0 // 0: 当前模块, 1: 全部服务
    @State private var results: [CampusDiagnosticServiceID: CampusDiagnosticItemResult] = [:]

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var hasFilteredScope: Bool {
        store.diagnosticsFocusServices.count < CampusDiagnosticServiceID.allCases.count
    }

    private var displayedServices: [CampusDiagnosticServiceID] {
        if hasFilteredScope && scopeMode == 0 {
            return store.diagnosticsFocusServices
        }
        return CampusDiagnosticServiceID.allCases
    }

    private var displayedResults: [CampusDiagnosticItemResult] {
        displayedServices.map { id in
            results[id] ?? CampusDiagnosticItemResult(id: id)
        }
    }

    private var healthyCount: Int {
        displayedResults.filter { $0.status == .healthy }.count
    }

    private var warningCount: Int {
        displayedResults.filter { $0.status == .warning }.count
    }

    private var failedCount: Int {
        displayedResults.filter { $0.status == .failed }.count
    }

    private var skippedCount: Int {
        displayedResults.filter { $0.status == .skipped }.count
    }

    private var avgLatencyText: String {
        let vals = displayedResults.compactMap(\.latencyMs)
        guard !vals.isEmpty else { return "--" }
        let avg = vals.reduce(0, +) / vals.count
        return "\(avg) ms"
    }

    private var isAnyChecking: Bool {
        displayedResults.contains { $0.status == .checking }
    }

    public var body: some View {
        ZStack {
            CampusAmbientBackground()

            VStack(spacing: 14) {
                headerBar
                summaryStrip
                serviceList
            }
            .padding(20)
        }
        .frame(width: 700, height: 560)
        .onAppear {
            scopeMode = hasFilteredScope ? 0 : 1
            runDiagnostics(for: displayedServices)
        }
        .onChange(of: scopeMode) { _ in
            let pending = displayedServices.filter { (results[$0]?.status ?? .idle) == .idle }
            if !pending.isEmpty {
                runDiagnostics(for: pending)
            }
        }
    }

    private var headerBar: some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text("服务连接诊断")
                    .font(.system(size: 18, weight: .bold))
                Text(hasFilteredScope && scopeMode == 0 ? "范围：\(store.diagnosticsScopeTitle)相关服务" : "范围：全部 \(CampusDiagnosticServiceID.allCases.count) 项校园服务")
                    .font(.system(size: 11.5))
                    .foregroundStyle(.secondary)
            }

            if hasFilteredScope {
                Picker("", selection: $scopeMode) {
                    Text(store.diagnosticsScopeTitle).tag(0)
                    Text("全部服务 (\(CampusDiagnosticServiceID.allCases.count))").tag(1)
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .fixedSize()
            }

            Spacer()

            Button {
                copyReport()
            } label: {
                Label("复制报告", systemImage: "doc.on.doc")
            }
            .liquidGlassButton(prominent: false)
            .controlSize(.small)

            Button {
                runDiagnostics(for: displayedServices)
            } label: {
                HStack(spacing: 5) {
                    if isAnyChecking {
                        ProgressView().controlSize(.small)
                    } else {
                        Image(systemName: "arrow.clockwise")
                    }
                    Text(isAnyChecking ? "诊断中..." : "重新诊断")
                }
                .padding(.horizontal, 2)
            }
            .liquidGlassButton(prominent: true)
            .controlSize(.small)
            .disabled(isAnyChecking)

            Button("完成") {
                dismiss()
            }
            .liquidGlassButton(prominent: false)
            .controlSize(.small)
            .keyboardShortcut(.cancelAction)
        }
    }

    private var summaryStrip: some View {
        LiquidGlassGroup(spacing: 10) {
            HStack(spacing: 10) {
                kpiBadge(title: "连接正常", value: "\(healthyCount)", color: .green)
                kpiBadge(title: "待认证/配置", value: "\(warningCount)", color: .orange)
                kpiBadge(title: "连接异常", value: "\(failedCount)", color: .red)
                if skippedCount > 0 {
                    kpiBadge(title: "无需检查", value: "\(skippedCount)", color: .gray)
                }
                kpiBadge(title: "平均延迟", value: avgLatencyText, color: .blue)
            }
        }
    }

    private func kpiBadge(title: String, value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title)
                .font(.system(size: 11, weight: .medium))
                .foregroundStyle(.secondary)
            Text(value)
                .font(.system(size: 19, weight: .bold).monospacedDigit())
                .foregroundStyle(color)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 11)
        .frame(maxWidth: .infinity, alignment: .leading)
        .liquidGlassCard(cornerRadius: 14)
    }

    private var serviceList: some View {
        ScrollView {
            LazyVStack(spacing: 9) {
                ForEach(displayedResults) { item in
                    diagnosticRow(item)
                }
            }
            .padding(.bottom, 6)
        }
    }

    private func diagnosticRow(_ item: CampusDiagnosticItemResult) -> some View {
        let statusTint: Color = {
            switch item.status {
            case .healthy: return .green
            case .warning: return .orange
            case .failed: return .red
            case .checking: return .blue
            case .idle: return .secondary
            case .skipped: return .gray
            }
        }()

        let statusText: String = {
            switch item.status {
            case .healthy: return "正常"
            case .warning: return "待处理"
            case .failed: return "异常"
            case .checking: return "检测中"
            case .idle: return "未检测"
            case .skipped: return "无需检查"
            }
        }()

        return VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 12) {
                ZStack {
                    RoundedRectangle(cornerRadius: 9, style: .continuous)
                        .fill(item.id.accentColor.opacity(0.16))
                        .frame(width: 32, height: 32)
                    Image(systemName: item.id.symbolName)
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(item.id.accentColor)
                }

                VStack(alignment: .leading, spacing: 2) {
                    Text(item.id.displayName)
                        .font(.system(size: 13.5, weight: .semibold))
                    Text(item.id.hostDisplay)
                        .font(.system(size: 11, design: .monospaced))
                        .foregroundStyle(.tertiary)
                }

                Spacer(minLength: 8)

                if let code = item.httpStatusCode {
                    Text("HTTP \(code)")
                        .font(.system(size: 10.5, weight: .medium).monospacedDigit())
                        .foregroundStyle(.secondary)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 2.5)
                        .background(Color.primary.opacity(0.06), in: Capsule())
                }

                if let ms = item.latencyMs {
                    Text("\(ms) ms")
                        .font(.system(size: 10.5, weight: .medium).monospacedDigit())
                        .foregroundStyle(.secondary)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 2.5)
                        .background(Color.primary.opacity(0.06), in: Capsule())
                }

                HStack(spacing: 4) {
                    if item.status == .checking {
                        ProgressView().controlSize(.mini)
                    } else {
                        Circle().fill(statusTint).frame(width: 6, height: 6)
                    }
                    Text(statusText)
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(statusTint)
                }
                .padding(.horizontal, 8)
                .padding(.vertical, 3)
                .background(statusTint.opacity(0.12), in: Capsule())

                Button {
                    runDiagnostics(for: [item.id])
                } label: {
                    Image(systemName: "arrow.clockwise")
                        .font(.system(size: 11.5, weight: .medium))
                }
                .buttonStyle(.plain)
                .foregroundStyle(.secondary)
                .disabled(item.status == .checking)
                .help("重新诊断该服务")
            }

            HStack(spacing: 10) {
                Text(item.summary)
                    .font(.system(size: 11.5))
                    .foregroundStyle(item.status == .failed ? Color.red.opacity(0.9) : Color.secondary)
                    .lineLimit(2)

                Spacer(minLength: 8)

                if item.quickFix != .none {
                    Button(item.quickFix.buttonTitle) {
                        performQuickFix(item.quickFix)
                    }
                    .liquidGlassButton(prominent: false)
                    .controlSize(.small)
                }
            }
            .padding(.leading, 44)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 11)
        .contentCardSurface(cornerRadius: 14)
    }

    private func runDiagnostics(for services: [CampusDiagnosticServiceID]) {
        for service in services {
            var item = results[service] ?? CampusDiagnosticItemResult(id: service)
            item.status = .checking
            item.summary = "正在探测连接与会话状态..."
            results[service] = item

            CampusDiagnosticsRunner.shared.diagnose(service) { result in
                results[service] = result
            }
        }
    }

    private func performQuickFix(_ fix: DiagnosticQuickFix) {
        switch fix {
        case .none:
            break
        case .loginPortal:
            store.loginPortal()
        case .refreshSelfService:
            CampusNetworkClient.shared.fetchData()
            store.showToast("正在刷新校园网自服务会话...")
        case .openUnifiedSSO:
            dismiss()
            store.openUnifiedSSO()
        case .openSettings:
            dismiss()
            store.openSettings()
        }
    }

    private func copyReport() {
        let report = CampusDiagnosticsRunner.buildPlainTextReport(results: displayedResults)
        let pb = NSPasteboard.general
        pb.clearContents()
        pb.setString(report, forType: .string)
        store.showToast("已复制脱敏诊断报告到剪贴板")
    }
}
