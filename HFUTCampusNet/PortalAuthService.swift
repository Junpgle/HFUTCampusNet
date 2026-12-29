import Foundation
import CryptoKit

public enum PortalStatus {
    case online(username: String, ip: String, flowMB: Double, fee: Double, timeMin: Int)
    case offline(reason: String)
    case notInCampusNet
}

public class PortalAuthService: NSObject, URLSessionDelegate {
    public static let shared = PortalAuthService()

    private let portalURL = URL(string: "http://172.18.3.3/")!
    private let logoutURL = URL(string: "http://172.18.3.3/F.htm")!
    private let loginStateLock = NSLock()
    private var loginGeneration: UInt64 = 0
    private var activeLoginTask: URLSessionDataTask?

    private lazy var session: URLSession = {
        let config = URLSessionConfiguration.default
        config.timeoutIntervalForRequest = 4.0
        config.timeoutIntervalForResource = 6.0
        return URLSession(configuration: config, delegate: self, delegateQueue: .main)
    }()

    private override init() {
        super.init()
    }

    private func beginLoginAttempt() -> UInt64 {
        loginStateLock.lock()
        loginGeneration &+= 1
        let generation = loginGeneration
        let previousTask = activeLoginTask
        activeLoginTask = nil
        loginStateLock.unlock()
        previousTask?.cancel()
        return generation
    }

    public func cancelPendingLogin() {
        loginStateLock.lock()
        loginGeneration &+= 1
        let task = activeLoginTask
        activeLoginTask = nil
        loginStateLock.unlock()
        task?.cancel()
    }

    private func isCurrentLoginAttempt(_ generation: UInt64) -> Bool {
        loginStateLock.lock()
        defer { loginStateLock.unlock() }
        return loginGeneration == generation
    }

    private func attachLoginTask(_ task: URLSessionDataTask, generation: UInt64) -> Bool {
        loginStateLock.lock()
        defer { loginStateLock.unlock() }
        guard loginGeneration == generation else { return false }
        activeLoginTask = task
        return true
    }

    private func detachLoginTask(generation: UInt64) {
        loginStateLock.lock()
        if loginGeneration == generation {
            activeLoginTask = nil
        }
        loginStateLock.unlock()
    }

    /// 高容错多编码解码
    public static func decodeHTMLString(from data: Data) -> String {
        let gbkEncoding = CFStringConvertEncodingToNSStringEncoding(CFStringEncoding(CFStringEncodings.GB_18030_2000.rawValue))
        if let str = String(data: data, encoding: String.Encoding(rawValue: gbkEncoding)) {
            return str
        }
        if let str = String(data: data, encoding: .utf8) {
            return str
        }
        if let str = String(data: data, encoding: .isoLatin1) {
            return str
        }
        return ""
    }

    /// 检查 172.18.3.3 当前的认证在线状态
    public func checkStatus(completion: @escaping (PortalStatus) -> Void) {
        var request = URLRequest(url: portalURL)
        request.httpMethod = "GET"
        request.cachePolicy = .reloadIgnoringLocalCacheData
        request.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")

        let task = session.dataTask(with: request) { data, response, error in
            if let error = error {
                if let urlError = error as? URLError {
                    switch urlError.code {
                    case .timedOut, .cannotConnectToHost, .cannotFindHost, .networkConnectionLost, .notConnectedToInternet, .dnsLookupFailed, .resourceUnavailable:
                        completion(.notInCampusNet)
                        return
                    default:
                        break
                    }
                }
                completion(.offline(reason: error.localizedDescription))
                return
            }

            guard let data = data else {
                completion(.notInCampusNet)
                return
            }

            let html = PortalAuthService.decodeHTMLString(from: data)
            if html.isEmpty {
                completion(.notInCampusNet)
                return
            }

            if html.contains("Dr.COMWebLoginID_1.htm") || html.contains("DispTFM") {
                let uid = self.extractVariable(name: "uid", from: html) ?? "校园网用户"
                let v4ip = self.extractVariable(name: "v4ip", from: html) ?? ""
                let timeStr = self.extractVariable(name: "time", from: html) ?? "0"
                let timeRaw = max(0, Int(timeStr.trimmingCharacters(in: .whitespaces)) ?? 0)

                let flowMB: Double
                if let flowStr = self.extractVariable(name: "flow", from: html),
                   let flowRaw = Double(flowStr.trimmingCharacters(in: .whitespaces)),
                   flowRaw >= 0 {
                    flowMB = flowRaw / 1024.0
                } else {
                    flowMB = -1.0
                }

                let feeYuan: Double
                if let feeStr = self.extractVariable(name: "fee", from: html),
                   let feeRaw = Double(feeStr.trimmingCharacters(in: .whitespaces)),
                   feeRaw >= 0 {
                    feeYuan = feeRaw / 10000.0
                } else {
                    feeYuan = -1.0
                }

                completion(.online(username: uid, ip: v4ip, flowMB: flowMB, fee: feeYuan, timeMin: timeRaw))
            } else if html.contains("Dr.COMWebLoginID_0.htm") || html.contains("DDDDD") {
                completion(.offline(reason: "校园网未认证"))
            } else {
                if let uid = self.extractVariable(name: "uid", from: html), !uid.isEmpty {
                    let v4ip = self.extractVariable(name: "v4ip", from: html) ?? ""
                    let timeRaw = max(0, Int(self.extractVariable(name: "time", from: html) ?? "") ?? 0)
                    let flowMB: Double
                    if let flowStr = self.extractVariable(name: "flow", from: html),
                       let flowRaw = Double(flowStr.trimmingCharacters(in: .whitespaces)),
                       flowRaw >= 0 {
                        flowMB = flowRaw / 1024.0
                    } else {
                        flowMB = -1.0
                    }
                    let feeYuan: Double
                    if let feeStr = self.extractVariable(name: "fee", from: html),
                       let feeRaw = Double(feeStr.trimmingCharacters(in: .whitespaces)),
                       feeRaw >= 0 {
                        feeYuan = feeRaw / 10000.0
                    } else {
                        feeYuan = -1.0
                    }
                    completion(.online(username: uid, ip: v4ip, flowMB: flowMB, fee: feeYuan, timeMin: timeRaw))
                } else {
                    completion(.offline(reason: "未检测到登录态"))
                }
            }
        }
        task.resume()
    }

    /// 执行校园网自动登录
    public func login(username: String? = nil, password: String? = nil, completion: @escaping (Bool, String) -> Void) {
        let generation = beginLoginAttempt()
        let user = (username ?? SettingsManager.shared.portalUsername).trimmingCharacters(in: .whitespacesAndNewlines)
        let pass = (password ?? SettingsManager.shared.portalPassword).trimmingCharacters(in: .whitespacesAndNewlines)
        let tracksSavedCredentials =
            SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines) == user &&
            SettingsManager.shared.portalPassword.trimmingCharacters(in: .whitespacesAndNewlines) == pass
        func credentialsAreStillCurrent() -> Bool {
            !tracksSavedCredentials || (
                SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines) == user &&
                SettingsManager.shared.portalPassword.trimmingCharacters(in: .whitespacesAndNewlines) == pass
            )
        }

        guard !user.isEmpty else {
            completion(false, "学号/账号不能为空")
            return
        }
        guard !pass.isEmpty else {
            completion(false, "校园网密码不能为空")
            return
        }

        // 先自检：如果当前已经在在线状态且学号匹配，直接返回成功！
        self.checkStatus { status in
            guard self.isCurrentLoginAttempt(generation) else {
                completion(false, "账号已切换，本次登录已取消")
                return
            }
            guard credentialsAreStillCurrent() else {
                completion(false, "账号或密码已更改，本次登录已取消")
                return
            }
            if case .online(let uid, _, _, _, _) = status,
               uid == user {
                CampusNetworkClient.shared.clearManualLogout()
                completion(true, "当前设备已认证在线（学号: \(uid)），网络通畅！")
                return
            }

            // 执行 POST 认证请求
            self.doPostLogin(
                user: user,
                pass: pass,
                validateSavedCredentials: tracksSavedCredentials,
                generation: generation,
                completion: completion)
        }
    }

    private func doPostLogin(
        user: String,
        pass: String,
        validateSavedCredentials: Bool,
        generation: UInt64,
        completion: @escaping (Bool, String) -> Void
    ) {
        let pid = "2"
        let calg = "12345678"
        let tmpchar = "\(pid)\(pass)\(calg)"
        let md5Hash = calculateMD5(tmpchar)
        let upass = "\(md5Hash)\(calg)\(pid)"

        var components = URLComponents()
        components.queryItems = [
            URLQueryItem(name: "DDDDD", value: user),
            URLQueryItem(name: "upass", value: upass),
            URLQueryItem(name: "R1", value: "0"),
            URLQueryItem(name: "R2", value: "1"),
            URLQueryItem(name: "para", value: "00"),
            URLQueryItem(name: "0MKKey", value: "123456"),
            URLQueryItem(name: "v6ip", value: "")
        ]

        let postString = components.percentEncodedQuery ?? ""
        guard let postData = postString.data(using: .utf8) else {
            completion(false, "参数编码异常")
            return
        }

        var request = URLRequest(url: portalURL)
        request.httpMethod = "POST"
        request.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        request.setValue("http://172.18.3.3/0.htm", forHTTPHeaderField: "Referer")
        request.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")
        request.httpBody = postData

        let task = session.dataTask(with: request) { data, response, error in
            self.detachLoginTask(generation: generation)
            guard self.isCurrentLoginAttempt(generation) else {
                completion(false, "账号已切换，本次登录已取消")
                return
            }
            if validateSavedCredentials,
               (SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines) != user ||
                SettingsManager.shared.portalPassword.trimmingCharacters(in: .whitespacesAndNewlines) != pass) {
                completion(false, "账号或密码已更改，本次登录已取消")
                return
            }
            if let error = error {
                completion(false, "网络请求错误: \(error.localizedDescription)")
                return
            }

            guard let data = data else {
                completion(false, "网关未返回数据，请检查 Wi-Fi 连接")
                return
            }

            let html = PortalAuthService.decodeHTMLString(from: data)
            if html.contains("Dr.COMWebLoginID_1.htm") || html.contains("DispTFM") {
                let onlineUid = (self.extractVariable(name: "uid", from: html) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
                if !onlineUid.isEmpty && onlineUid != user {
                    completion(false, "当前网关在线账号为 \(onlineUid)，与提交学号 \(user) 不一致")
                } else {
                    CampusNetworkClient.shared.clearManualLogout()
                    completion(true, "登录成功！设备已认证上线")
                }
            } else if html.contains("msga='") {
                let rawMsg = self.extractVariable(name: "msga", from: html) ?? ""
                let friendlyMsg: String
                if rawMsg.contains("userid error") {
                    friendlyMsg = "学号或密码错误，请核对后重试"
                } else if rawMsg.contains("ip error") {
                    friendlyMsg = "IP 绑定异常或超额在线"
                } else if !rawMsg.isEmpty {
                    friendlyMsg = rawMsg
                } else {
                    friendlyMsg = "认证未通过"
                }
                completion(false, friendlyMsg)
            } else {
                // 延时再次确认当前状态
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) {
                    guard self.isCurrentLoginAttempt(generation) else {
                        completion(false, "账号已切换，本次登录已取消")
                        return
                    }
                    self.checkStatus { status in
                        guard self.isCurrentLoginAttempt(generation) else {
                            completion(false, "账号已切换，本次登录已取消")
                            return
                        }
                        if validateSavedCredentials,
                           (SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines) != user ||
                            SettingsManager.shared.portalPassword.trimmingCharacters(in: .whitespacesAndNewlines) != pass) {
                            completion(false, "账号或密码已更改，本次登录已取消")
                            return
                        }
                        switch status {
                        case .online(let onlineUid, _, _, _, _):
                            let trimmedUid = onlineUid.trimmingCharacters(in: .whitespacesAndNewlines)
                            if !trimmedUid.isEmpty && trimmedUid != user {
                                completion(false, "当前网关在线账号为 \(trimmedUid)，与提交学号 \(user) 不一致")
                            } else {
                                CampusNetworkClient.shared.clearManualLogout()
                                completion(true, "登录成功！网络已连通")
                            }
                        case .offline(let reason):
                            completion(false, "登录未成功: \(reason)")
                        case .notInCampusNet:
                            completion(false, "未检测到校园网网关")
                        }
                    }
                }
            }
        }
        guard attachLoginTask(task, generation: generation) else {
            completion(false, "账号已切换，本次登录已取消")
            return
        }
        task.resume()
    }

    /// 注销当前校园网连接
    public func logout(completion: @escaping (Bool, String) -> Void) {
        cancelPendingLogin()
        CampusNetworkClient.shared.markManualLogout()
        var request = URLRequest(url: logoutURL)
        request.httpMethod = "GET"
        request.cachePolicy = .reloadIgnoringLocalCacheData
        request.setValue("http://172.18.3.3/", forHTTPHeaderField: "Referer")
        request.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")

        let task = session.dataTask(with: request) { _, response, error in
            if let error = error {
                CampusNetworkClient.shared.markManualLogoutFailed()
                completion(false, "注销失败: \(error.localizedDescription)")
                return
            }
            let status = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard (200..<300).contains(status) else {
                CampusNetworkClient.shared.markManualLogoutFailed()
                completion(false, "注销失败（HTTP \(status)）")
                return
            }
            completion(true, "已成功注销校园网设备")
        }
        task.resume()
    }

    private func extractVariable(name: String, from text: String) -> String? {
        let escaped = NSRegularExpression.escapedPattern(for: name)
        let pattern = "\\b\(escaped)\\s*=\\s*(?:['\"]([^'\"]*)['\"]|([0-9]+(?:\\.[0-9]+)?))"
        guard let regex = try? NSRegularExpression(pattern: pattern),
              let match = regex.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)) else {
            return nil
        }
        if let r1 = Range(match.range(at: 1), in: text) {
            return String(text[r1]).trimmingCharacters(in: .whitespaces)
        }
        if let r2 = Range(match.range(at: 2), in: text) {
            return String(text[r2]).trimmingCharacters(in: .whitespaces)
        }
        return nil
    }

    private func calculateMD5(_ string: String) -> String {
        let digest = Insecure.MD5.hash(data: Data(string.utf8))
        return digest.map { String(format: "%02hhx", $0) }.joined()
    }
}
