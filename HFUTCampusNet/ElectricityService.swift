import Foundation
import AppKit

private struct HuiXinSecureKeyboard: Decodable {
    let uuid: String
    let numberKeyboard: String
}

private struct HuiXinSecureKeyboardResponse: Decodable {
    let data: HuiXinSecureKeyboard
}

public class ElectricityService {
    public static let shared = ElectricityService()

    private var _latestData: ElectricityData?
    public var latestData: ElectricityData? {
        stateLock.lock()
        defer { stateLock.unlock() }
        return _latestData
    }
    private let stateLock = NSLock()
    private var requestGeneration = 0
    private var isFetching = false
    private var pendingCompletions: [(Result<ElectricityData, Error>) -> Void] = []

    private let cacheURL: URL = {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        let dir = appSupport.appendingPathComponent("cn.edu.hfut.campusnet.monitor", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true, attributes: nil)
        return dir.appendingPathComponent("dorm_electricity.json")
    }()

    private init() {
        loadCachedData()
    }

    private func loadCachedData() {
        guard SettingsManager.shared.isDormConfigured,
              let data = try? Data(contentsOf: cacheURL),
              let cached = try? JSONDecoder().decode(ElectricityData.self, from: data) else {
            return
        }
        // 若配置与缓存宿舍不一致（校区、楼栋、房间号或端口变化），丢弃旧缓存
        if cached.campus != SettingsManager.shared.dormCampus ||
           cached.building != SettingsManager.shared.dormBuilding ||
           cached.room != SettingsManager.shared.dormRoom ||
           cached.endNumber != SettingsManager.shared.dormEndNumber {
            return
        }
        stateLock.lock()
        _latestData = cached
        stateLock.unlock()
    }

    public func cancelPendingRequests() {
        stateLock.lock()
        requestGeneration &+= 1
        isFetching = false
        let completions = pendingCompletions
        pendingCompletions.removeAll()
        stateLock.unlock()
        let err = Self.cancelledRequestError()
        DispatchQueue.main.async {
            completions.forEach { $0(.failure(err)) }
        }
    }

    private func isCurrentGeneration(_ generation: Int) -> Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        return requestGeneration == generation
    }

    private func clearToken(failedToken: String, generation: Int) -> Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        guard requestGeneration == generation else { return false }
        let current = SettingsManager.shared.huixinAuthToken.map { Self.synjonesAuthHeaderValue(for: $0) }
        let failed = Self.synjonesAuthHeaderValue(for: failedToken)
        if current == nil || current == failed {
            SettingsManager.shared.huixinAuthToken = nil
        }
        return true
    }

    private func saveCachedData(_ data: ElectricityData, generation: Int) -> Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        guard requestGeneration == generation,
              data.campus == SettingsManager.shared.dormCampus,
              data.building == SettingsManager.shared.dormBuilding,
              data.room == SettingsManager.shared.dormRoom,
              data.endNumber == SettingsManager.shared.dormEndNumber else {
            return false
        }
        _latestData = data
        if let encoded = try? JSONEncoder().encode(data) {
            try? encoded.write(to: cacheURL, options: .atomic)
        }
        return true
    }

    private static func cancelledRequestError() -> NSError {
        NSError(domain: "cn.edu.hfut.electricity", code: NSURLErrorCancelled,
                userInfo: [NSLocalizedDescriptionKey: "宿舍配置或电费请求已更新，本次旧请求已取消"])
    }

    /// 新版慧新易校要求 synjones-auth 头直接传令牌，不再带 Bearer 前缀。
    public static func synjonesAuthHeaderValue(for token: String) -> String {
        let trimmed = token.trimmingCharacters(in: .whitespacesAndNewlines)
        guard trimmed.lowercased().hasPrefix("bearer ") else { return trimmed }
        return String(trimmed.dropFirst("bearer ".count)).trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// 当用户修改宿舍校区/楼栋/房间号/端口时，清理余额缓存并切换到对应历史分区。
    public func invalidateCacheIfDormChanged() {
        SettingsManager.shared.lastNotifiedLowElectricityDate = ""
        stateLock.lock()
        if let cached = _latestData,
           SettingsManager.shared.isDormConfigured,
           cached.campus == SettingsManager.shared.dormCampus,
           cached.building == SettingsManager.shared.dormBuilding,
           cached.room == SettingsManager.shared.dormRoom,
           cached.endNumber == SettingsManager.shared.dormEndNumber {
            stateLock.unlock()
            return
        }
        requestGeneration &+= 1
        isFetching = false
        let completions = pendingCompletions
        pendingCompletions.removeAll()
        let hadDataOrCache = (_latestData != nil) || FileManager.default.fileExists(atPath: cacheURL.path)
        _latestData = nil
        try? FileManager.default.removeItem(at: cacheURL)
        stateLock.unlock()
        let cancelledErr = Self.cancelledRequestError()
        DispatchQueue.main.async {
            completions.forEach { $0(.failure(cancelledErr)) }
        }
        CampusHistoryManager.shared.activateElectricityHistory(
            campus: SettingsManager.shared.dormCampus,
            building: SettingsManager.shared.dormBuilding,
            room: SettingsManager.shared.dormRoom,
            endNumber: SettingsManager.shared.dormEndNumber
        )
        if hadDataOrCache {
            NotificationCenter.default.post(name: .dormElectricityDidUpdate, object: nil)
        }
    }

    private static let formFieldAllowedCharacters: CharacterSet = {
        var cs = CharacterSet.urlQueryAllowed
        cs.remove(charactersIn: "+&=%#")
        return cs
    }()

    private static func oauthErrorCode(from data: Data?) -> String? {
        guard let data,
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return nil
        }
        return json["error"] as? String
    }

    private static func oauthErrorDescription(from data: Data?) -> String? {
        guard let data,
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return nil
        }
        for key in ["error_description", "message", "msg"] {
            if let value = json[key] as? String {
                let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
                if !trimmed.isEmpty { return trimmed }
            }
        }
        return nil
    }

    private static func oauthFailureMessage(statusCode: Int, errorCode: String?, serverMessage: String?) -> String {
        let detail = serverMessage.map { "：\($0)" } ?? ""
        switch errorCode {
        case "invalid_grant":
            return "慧新易校拒绝了学号或校园卡密码 (invalid_grant)\(detail)"
        case "invalid_client":
            return "慧新易校拒绝了应用认证 (invalid_client)，授权配置可能已变更\(detail)"
        case "unauthorized_client":
            return "慧新易校不允许当前应用使用此授权方式 (unauthorized_client)\(detail)"
        case "unsupported_grant_type":
            return "慧新易校不再接受当前密码授权方式 (unsupported_grant_type)\(detail)"
        case "invalid_request":
            return "慧新易校拒绝了授权请求参数 (invalid_request)\(detail)"
        case let code?:
            return "慧新易校授权请求失败 (HTTP \(statusCode), \(code))\(detail)"
        default:
            return "慧新易校授权请求失败 (HTTP \(statusCode))\(detail)"
        }
    }

    private func finishFetch(_ result: Result<ElectricityData, Error>, generation: Int) {
        stateLock.lock()
        guard requestGeneration == generation else {
            stateLock.unlock()
            return
        }
        isFetching = false
        let completions = pendingCompletions
        pendingCompletions.removeAll()
        stateLock.unlock()
        DispatchQueue.main.async {
            completions.forEach { $0(result) }
        }
    }

    /// 查询宿舍电费信息（支持静默自动登录，并发请求自动合并）
    public func fetchData(completion: ((Result<ElectricityData, Error>) -> Void)? = nil) {
        guard SettingsManager.shared.isDormConfigured else {
            let err = NSError(domain: "cn.edu.hfut.electricity", code: 400, userInfo: [NSLocalizedDescriptionKey: "尚未配置宿舍楼栋与房间号，请在「设置」中填写您的宿舍信息"])
            DispatchQueue.main.async {
                completion?(.failure(err))
            }
            return
        }

        stateLock.lock()
        if let completion {
            pendingCompletions.append(completion)
        }
        if isFetching {
            stateLock.unlock()
            return
        }
        isFetching = true
        let generation = requestGeneration
        stateLock.unlock()

        let done: (Result<ElectricityData, Error>) -> Void = { [weak self] result in
            self?.finishFetch(result, generation: generation)
        }

        if let token = SettingsManager.shared.huixinAuthToken, !token.isEmpty {
            self.executeFeeQuery(token: token, generation: generation) { [weak self] result in
                guard let self, self.isCurrentGeneration(generation) else {
                    return
                }
                switch result {
                case .success(let data):
                    done(.success(data))
                case .failure(let firstErr):
                    // 只有认证失败才刷新 Token；业务异常（例如未知异常/房间查询失败）不应触发重复登录和重复查询。
                    guard (firstErr as NSError).code == 401 else {
                        done(.failure(firstErr))
                        return
                    }
                    self.loginHuiXinAndRetry(generation: generation, completion: done)
                }
            }
        } else {
            // 没有 Token，直接尝试通过已保存学号密码静默登录
            self.loginHuiXinAndRetry(generation: generation, completion: done)
        }
    }

    /// 静默调用慧新易校 OAuth 登录获取 Token（使用六位校园卡密码与服务端安全键盘映射）
    public func obtainHuiXinToken(completion: @escaping (Result<String, Error>) -> Void) {
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let portalPwd = SettingsManager.shared.portalPassword.trimmingCharacters(in: .whitespacesAndNewlines)
        let casPwd = SettingsManager.shared.casPassword.trimmingCharacters(in: .whitespacesAndNewlines)

        let candidates = [portalPwd, casPwd].filter { password in
            password.count == 6 && password.allSatisfy { $0 >= "0" && $0 <= "9" }
        }.reduce(into: [String]()) { result, password in
            if !result.contains(password) { result.append(password) }
        }

        guard !username.isEmpty else {
            let err = NSError(domain: "cn.edu.hfut.electricity", code: 401, userInfo: [NSLocalizedDescriptionKey: "尚未配置慧新易校学号"])
            DispatchQueue.main.async {
                completion(.failure(err))
            }
            return
        }
        guard !candidates.isEmpty else {
            let err = NSError(domain: "cn.edu.hfut.electricity", code: 401, userInfo: [NSLocalizedDescriptionKey: "慧新易校已改为安全键盘登录，需要 6 位数字的校园卡密码；请在设置中提供该密码"])
            DispatchQueue.main.async {
                completion(.failure(err))
            }
            return
        }

        func tryCandidate(at index: Int) {
            let password = candidates[index]
            fetchHuiXinSecureKeyboard { keyboardResult in
                switch keyboardResult {
                case .failure(let error):
                    DispatchQueue.main.async { completion(.failure(error)) }
                case .success(let keyboard):
                    guard let mappedPassword = Self.mapHuiXinCardPassword(password, keyboard: keyboard) else {
                        let err = NSError(domain: "cn.edu.hfut.electricity", code: 400, userInfo: [NSLocalizedDescriptionKey: "慧新易校安全键盘数据无效"])
                        DispatchQueue.main.async { completion(.failure(err)) }
                        return
                    }

                    let url = URL(string: "http://121.251.19.62/berserker-auth/oauth/token")!
                    var request = URLRequest(url: url)
                    request.httpMethod = "POST"
                    request.timeoutInterval = 10.0
                    let oauthClientCredentials = "mobile_service_platform:mobile_service_platform_secret"
                    let basicAuthorization = Data(oauthClientCredentials.utf8).base64EncodedString()
                    request.setValue("Basic \(basicAuthorization)", forHTTPHeaderField: "Authorization")
                    request.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")

                    let encUser = username.addingPercentEncoding(withAllowedCharacters: Self.formFieldAllowedCharacters) ?? username
                    let encPass = mappedPassword.addingPercentEncoding(withAllowedCharacters: Self.formFieldAllowedCharacters) ?? mappedPassword
                    let body = "username=\(encUser)&password=\(encPass)&grant_type=password&logintype=snoNew"
                    request.httpBody = body.data(using: .utf8)

                    URLSession.shared.dataTask(with: request) { data, response, error in
                        if let error = error {
                            DispatchQueue.main.async { completion(.failure(error)) }
                            return
                        }

                        let httpStatus = (response as? HTTPURLResponse)?.statusCode ?? 200
                        guard (200..<300).contains(httpStatus) else {
                            let oauthErrorCode = Self.oauthErrorCode(from: data)
                            var serverMessage = Self.oauthErrorDescription(from: data)
                            serverMessage = serverMessage?
                                .replacingOccurrences(of: username, with: "[账号]")
                                .replacingOccurrences(of: password, with: "[密码]")
                            if let message = serverMessage, message.count > 120 {
                                serverMessage = String(message.prefix(120))
                            }
                            if index + 1 < candidates.count,
                               oauthErrorCode == nil || oauthErrorCode == "invalid_grant" {
                                tryCandidate(at: index + 1)
                            } else {
                                let err = NSError(
                                    domain: "cn.edu.hfut.electricity",
                                    code: httpStatus,
                                    userInfo: [NSLocalizedDescriptionKey: Self.oauthFailureMessage(
                                        statusCode: httpStatus,
                                        errorCode: oauthErrorCode,
                                        serverMessage: serverMessage
                                    )]
                                )
                                DispatchQueue.main.async { completion(.failure(err)) }
                            }
                            return
                        }

                        if let data = data,
                           let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                           let token = json["access_token"] as? String, !token.isEmpty {
                            DispatchQueue.main.async {
                                let currentUsername = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
                                guard currentUsername == username else {
                                    completion(.failure(NSError(
                                        domain: "cn.edu.hfut.electricity",
                                        code: NSURLErrorCancelled,
                                        userInfo: [NSLocalizedDescriptionKey: "账号已切换，已取消旧的慧新易校授权"]
                                    )))
                                    return
                                }
                                let normalizedToken = Self.synjonesAuthHeaderValue(for: token)
                                SettingsManager.shared.huixinAuthToken = normalizedToken
                                completion(.success(normalizedToken))
                            }
                        } else {
                            let err = NSError(domain: "cn.edu.hfut.electricity", code: 401, userInfo: [NSLocalizedDescriptionKey: "慧新易校授权失败，请核对学号与 6 位校园卡密码"])
                            DispatchQueue.main.async { completion(.failure(err)) }
                        }
                    }.resume()
                }
            }
        }

        tryCandidate(at: 0)
    }

    private func fetchHuiXinSecureKeyboard(completion: @escaping (Result<HuiXinSecureKeyboard, Error>) -> Void) {
        var components = URLComponents(string: "http://121.251.19.62/berserker-secure/keyboard")!
        components.queryItems = [URLQueryItem(name: "order", value: "0")]
        var request = URLRequest(url: components.url!, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 10.0)
        request.httpMethod = "GET"

        URLSession.shared.dataTask(with: request) { data, response, error in
            if let error {
                completion(.failure(error))
                return
            }
            let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 200
            guard (200..<300).contains(statusCode), let data,
                  let response = try? JSONDecoder().decode(HuiXinSecureKeyboardResponse.self, from: data),
                  !response.data.uuid.isEmpty,
                  response.data.numberKeyboard.count >= 10 else {
                completion(.failure(NSError(
                    domain: "cn.edu.hfut.electricity",
                    code: statusCode,
                    userInfo: [NSLocalizedDescriptionKey: "获取慧新易校安全键盘失败 (HTTP \(statusCode))"]
                )))
                return
            }
            completion(.success(response.data))
        }.resume()
    }

    private static func mapHuiXinCardPassword(_ password: String, keyboard: HuiXinSecureKeyboard) -> String? {
        let digits = Array(password)
        let keys = Array(keyboard.numberKeyboard)
        guard digits.count == 6,
              digits.allSatisfy({ $0 >= "0" && $0 <= "9" }),
              keys.count >= 10 else {
            return nil
        }
        let mappedDigits = digits.compactMap { digit -> Character? in
            guard let index = digit.wholeNumberValue, index < keys.count else { return nil }
            return keys[index]
        }
        guard mappedDigits.count == digits.count else { return nil }
        return String(mappedDigits) + "$1$" + keyboard.uuid
    }

    private func loginHuiXinAndRetry(
        generation: Int,
        completion: ((Result<ElectricityData, Error>) -> Void)? = nil
    ) {
        guard isCurrentGeneration(generation) else {
            completion?(.failure(Self.cancelledRequestError()))
            return
        }
        obtainHuiXinToken { [weak self] result in
            guard let self, self.isCurrentGeneration(generation) else {
                completion?(.failure(Self.cancelledRequestError()))
                return
            }
            switch result {
            case .success(let token):
                self.executeFeeQuery(token: token, generation: generation, completion: completion)
            case .failure(let err):
                completion?(.failure(err))
            }
        }
    }

    /// 执行电费接口查询
    private func executeFeeQuery(
        token: String,
        generation: Int,
        completion: ((Result<ElectricityData, Error>) -> Void)? = nil
    ) {
        guard isCurrentGeneration(generation) else {
            completion?(.failure(Self.cancelledRequestError()))
            return
        }
        let campus = SettingsManager.shared.dormCampus
        let building = SettingsManager.shared.dormBuilding
        let room = SettingsManager.shared.dormRoom
        let endNumber = SettingsManager.shared.dormEndNumber
        var requestedRoomCode: String?

        let url = URL(string: "http://121.251.19.62/charge/feeitem/getThirdData")!
        var request = URLRequest(url: url)
        request.httpMethod = "POST"
        request.timeoutInterval = 10.0
        let authHeader = Self.synjonesAuthHeaderValue(for: token)
        request.setValue(authHeader, forHTTPHeaderField: "synjones-auth")
        request.setValue("application/x-www-form-urlencoded; charset=UTF-8", forHTTPHeaderField: "Content-Type")
        request.setValue("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15", forHTTPHeaderField: "User-Agent")

        var formParams: [String: String] = [:]
        if campus.contains("宣城") {
            // 宣城校区
            formParams["feeitemid"] = "414"
            formParams["type"] = "IEC"
            let cleanBuilding = building.filter { $0.isNumber }
            let cleanRoom = room.filter { $0.isNumber }
            let cleanEnd = endNumber.filter { $0.isNumber }
            let roomCode: String
            if cleanRoom.hasPrefix("30") && cleanRoom.count == 9 {
                // 用户直接输入了 9 位标准代码 (例如 300731511)
                roomCode = cleanRoom
            } else {
                // 宣城房间编码使用设置页中的端口值 (11/12/21/22) 作为末两位。
                let bNum = Int(cleanBuilding) ?? 0
                let bStr = String(format: "%02d", bNum)
                let rNum = Int(cleanRoom) ?? 0
                let rStr = cleanRoom.count >= 3 ? cleanRoom : String(format: "%03d", rNum)
                let suffix = cleanEnd.isEmpty ? "11" : cleanEnd
                roomCode = "30\(bStr)\(rStr)\(suffix)"
            }
            // 项目内慧新接口按表单 POST 传入单数 room 字段。
            formParams["room"] = roomCode
            requestedRoomCode = roomCode
        } else {
            // 合肥校区本科生
            formParams["feeitemid"] = "408"
            formParams["type"] = "IEC"
            formParams["campus"] = "1sh"
            formParams["level"] = "1"
            formParams["building"] = building
            formParams["room"] = room
        }

        let bodyString = formParams
            .sorted { $0.key < $1.key }
            .map { key, value in
                let encodedValue = value.addingPercentEncoding(withAllowedCharacters: Self.formFieldAllowedCharacters) ?? value
                return "\(key)=\(encodedValue)"
            }
            .joined(separator: "&")
        request.httpBody = bodyString.data(using: .utf8)

        let task = URLSession.shared.campusQuery(with: request) { [weak self] data, response, error in
            guard let self = self else { return }
            guard self.isCurrentGeneration(generation) else {
                DispatchQueue.main.async { completion?(.failure(Self.cancelledRequestError())) }
                return
            }

            if let error = error {
                DispatchQueue.main.async { completion?(.failure(error)) }
                return
            }

            let httpStatus = (response as? HTTPURLResponse)?.statusCode ?? 200
            if httpStatus == 401 || httpStatus == 403 {
                guard self.clearToken(failedToken: token, generation: generation) else {
                    DispatchQueue.main.async { completion?(.failure(Self.cancelledRequestError())) }
                    return
                }
                let err = NSError(domain: "cn.edu.hfut.electricity", code: 401, userInfo: [NSLocalizedDescriptionKey: "登录凭据已过期"])
                DispatchQueue.main.async { completion?(.failure(err)) }
                return
            }

            guard let data = data,
                  let jsonObject = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                let err = NSError(domain: "cn.edu.hfut.electricity", code: -1, userInfo: [NSLocalizedDescriptionKey: "服务器响应格式非 JSON (HTTP \(httpStatus))"])
                DispatchQueue.main.async { completion?(.failure(err)) }
                return
            }

            // 检查是否有 401 权限问题
            if let code = jsonObject["code"] as? Int, code == 401 || code == 403 {
                guard self.clearToken(failedToken: token, generation: generation) else {
                    DispatchQueue.main.async { completion?(.failure(Self.cancelledRequestError())) }
                    return
                }
                let err = NSError(domain: "cn.edu.hfut.electricity", code: 401, userInfo: [NSLocalizedDescriptionKey: "登录凭据已过期"])
                DispatchQueue.main.async { completion?(.failure(err)) }
                return
            }

            guard (200..<300).contains(httpStatus) else {
                let message = (jsonObject["msg"] as? String) ?? "电费服务请求失败 (HTTP \(httpStatus))"
                let err = NSError(domain: "cn.edu.hfut.electricity", code: httpStatus, userInfo: [NSLocalizedDescriptionKey: message])
                DispatchQueue.main.async { completion?(.failure(err)) }
                return
            }

            // 解析 map -> showData
            let map = jsonObject["map"] as? [String: Any]
            let dataObject = jsonObject["data"] as? [String: Any]
            guard let showData = (map?["showData"] as? [String: Any])
                ?? (dataObject?["showData"] as? [String: Any])
                ?? dataObject else {
                let msg = (jsonObject["msg"] as? String) ?? "未能获取到电费详情，请核对楼栋与寝室号配置"
                let responseCode = jsonObject["code"].map { String(describing: $0) } ?? "未返回"
                var diagnostics = ["HTTP \(httpStatus)", "响应码 \(responseCode)"]
                if let requestedRoomCode = requestedRoomCode {
                    diagnostics.append("room=\(requestedRoomCode)")
                }
                let err = NSError(
                    domain: "cn.edu.hfut.electricity",
                    code: -2,
                    userInfo: [NSLocalizedDescriptionKey: "\(msg) [\(diagnostics.joined(separator: ", "))]"]
                )
                DispatchQueue.main.async { completion?(.failure(err)) }
                return
            }

            var stringMap: [String: String] = [:]
            var parsedBalance: Double? = nil
            var parsedKWh: Double? = nil

            for (k, v) in showData {
                let vStr = "\(v)"
                stringMap[k] = vStr

                // 精准提取剩余金额：
                // 常见返回：例如 "房间名称: 300731511 剩余金额:33.815300" 或欠费 "-3.50"
                // 关键点：必须截取 "剩余金额" 后方的子字符串进行正则数字匹配，严防把房间号 (300731511) 误识别为金额！
                if vStr.contains("剩余金额") {
                    let afterKeyword = vStr.components(separatedBy: "剩余金额").last ?? ""
                    if let match = afterKeyword.range(of: #"-?[0-9]+(?:\.[0-9]+)?"#, options: .regularExpression) {
                        if let val = Double(afterKeyword[match]) {
                            parsedBalance = (val * 100).rounded() / 100.0
                        }
                    }
                } else if k.contains("剩余金额") || k.contains("余额") {
                    if let match = vStr.range(of: #"-?[0-9]+(?:\.[0-9]+)?"#, options: .regularExpression) {
                        if let val = Double(vStr[match]) {
                            parsedBalance = (val * 100).rounded() / 100.0
                        }
                    }
                }

                // 精准提取剩余电量：
                if vStr.contains("剩余电量") {
                    let afterKeyword = vStr.components(separatedBy: "剩余电量").last ?? ""
                    if let match = afterKeyword.range(of: #"-?[0-9]+(?:\.[0-9]+)?"#, options: .regularExpression) {
                        parsedKWh = Double(afterKeyword[match])
                    }
                } else if k.contains("剩余电量") || k.contains("度") {
                    if let match = vStr.range(of: #"-?[0-9]+(?:\.[0-9]+)?"#, options: .regularExpression) {
                        parsedKWh = Double(vStr[match])
                    }
                }
            }

            // 若既未提取到剩余金额也未提取到剩余电量，说明房间号有误或电表接口返回了业务提示，不覆盖有效缓存
            if parsedBalance == nil && parsedKWh == nil {
                let detailHint = stringMap.values.first { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
                let msg = detailHint ?? (jsonObject["msg"] as? String) ?? "未能解析到有效电费数据，请核对楼栋、房间号及端口配置"
                let responseCode = jsonObject["code"].map { String(describing: $0) } ?? "未返回"
                var diagnostics = ["HTTP \(httpStatus)", "响应码 \(responseCode)"]
                if let requestedRoomCode = requestedRoomCode {
                    diagnostics.append("room=\(requestedRoomCode)")
                }
                let err = NSError(
                    domain: "cn.edu.hfut.electricity",
                    code: -2,
                    userInfo: [NSLocalizedDescriptionKey: "\(msg) [\(diagnostics.joined(separator: ", "))]"]
                )
                DispatchQueue.main.async { completion?(.failure(err)) }
                return
            }

            var elecData = ElectricityData(
                campus: campus,
                building: building,
                room: room,
                endNumber: endNumber,
                balanceRMB: parsedBalance,
                remainingKWh: parsedKWh,
                lastUpdated: Date(),
                rawDetails: stringMap
            )

            // 若只抓取到了金额而无明确度数，按工大标准电价 (~0.58元/度) 智能折算
            if elecData.remainingKWh == nil, let b = parsedBalance {
                elecData.remainingKWh = (b / 0.58 * 10).rounded() / 10.0
            }

            DispatchQueue.main.async {
                guard self.saveCachedData(elecData, generation: generation) else {
                    completion?(.failure(Self.cancelledRequestError()))
                    return
                }

                // 记录至历史统计管理器
                CampusHistoryManager.shared.recordElectricity(elecData)

                // 低电费预警通知
                self.checkLowBalanceWarning(elecData)

                // 发送全局广播
                NotificationCenter.default.post(name: .dormElectricityDidUpdate, object: elecData)
                completion?(.success(elecData))
            }
        }
        task.resume()
    }

    /// 检查低电费并推送通知
    private func checkLowBalanceWarning(_ data: ElectricityData) {
        guard let bal = data.balanceRMB else { return }
        let threshold = SettingsManager.shared.electricityLowWarningThreshold
        if bal < threshold {
            let today = CourseCalendarHelper.dateString(from: Date())

            if SettingsManager.shared.lastNotifiedLowElectricityDate != today {
                SettingsManager.shared.lastNotifiedLowElectricityDate = today
                NotificationHelper.showNotification(
                    title: "⚠️ 宿舍电费不足预警",
                    subtitle: "\(SettingsManager.shared.dormRoomName) 电费仅剩 \(data.displayBalance)",
                    body: "当前余额低于预警线 (\(String(format: "%.0f", threshold))元)，请及时充值以免宿舍断电影响使用！"
                )
            }
        }
    }

    /// 离线/校外模式下通过慧新易校查询校园网流量与余额 (feeitemid=417)
    public func fetchSchoolNetInfoFromHuiXin(completion: ((_ flow: String?, _ balance: String?) -> Void)? = nil) {
        let requestedUsername = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        func isCurrentAccount() -> Bool {
            SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines) == requestedUsername
        }
        func completeWithoutResult() {
            DispatchQueue.main.async { completion?(nil, nil) }
        }

        func query(token: String, allowRetry: Bool) {
            guard isCurrentAccount() else {
                completeWithoutResult()
                return
            }
            var urlComponents = URLComponents(string: "http://121.251.19.62/charge/feeitem/getThirdData")!
            urlComponents.queryItems = [
                URLQueryItem(name: "feeitemid", value: "417"),
                URLQueryItem(name: "type", value: "IEC"),
                URLQueryItem(name: "level", value: "0")
            ]
            var request = URLRequest(url: urlComponents.url!)
            request.httpMethod = "POST"
            request.timeoutInterval = 8.0

            let authHeader = Self.synjonesAuthHeaderValue(for: token)
            request.setValue(authHeader, forHTTPHeaderField: "synjones-auth")
            request.setValue("application/x-www-form-urlencoded; charset=UTF-8", forHTTPHeaderField: "Content-Type")

            let body = "feeitemid=417&type=IEC&level=0"
            request.httpBody = body.data(using: .utf8)

            URLSession.shared.campusQuery(with: request) { [weak self] data, response, _ in
                guard isCurrentAccount() else {
                    completeWithoutResult()
                    return
                }
                let httpStatus = (response as? HTTPURLResponse)?.statusCode ?? 200
                let json = data.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] }
                let jsonCode = json?["code"] as? Int

                if httpStatus == 401 || httpStatus == 403 || jsonCode == 401 || jsonCode == 403 {
                    if SettingsManager.shared.huixinAuthToken == token {
                        SettingsManager.shared.huixinAuthToken = nil
                    }
                    if allowRetry {
                        self?.obtainHuiXinToken { res in
                            guard isCurrentAccount() else {
                                completeWithoutResult()
                                return
                            }
                            switch res {
                            case .success(let newToken):
                                query(token: newToken, allowRetry: false)
                            case .failure:
                                completeWithoutResult()
                            }
                        }
                    } else {
                        completeWithoutResult()
                    }
                    return
                }

                guard (200..<300).contains(httpStatus) else {
                    DispatchQueue.main.async { completion?(nil, nil) }
                    return
                }

                let map = json?["map"] as? [String: Any]
                let dataObject = json?["data"] as? [String: Any]
                guard let showData = (map?["showData"] as? [String: Any])
                    ?? (dataObject?["showData"] as? [String: Any])
                    ?? dataObject else {
                    DispatchQueue.main.async { completion?(nil, nil) }
                    return
                }

                var rawFlow: String? = (showData["本期已使用流量"] ?? showData["已使用流量"] ?? showData["已用流量"]).map { "\($0)" }
                var rawFee: String? = (showData["储值余额"] ?? showData["账户余额"] ?? showData["余额"]).map { "\($0)" }
                if rawFlow == nil || rawFee == nil {
                    for (k, v) in showData {
                        if rawFlow == nil && (k.contains("已使用流量") || k.contains("已用流量")) {
                            rawFlow = "\(v)"
                        } else if rawFee == nil && k.contains("余额") {
                            rawFee = "\(v)"
                        }
                    }
                }

                var cleanFlow = rawFlow?.components(separatedBy: CharacterSet(charactersIn: "（(")).first?.trimmingCharacters(in: .whitespaces)
                if let f = cleanFlow, !f.isEmpty, Double(f) != nil {
                    cleanFlow = "\(f) M"
                }
                var cleanFee = rawFee?.components(separatedBy: CharacterSet(charactersIn: "（(")).first?.trimmingCharacters(in: .whitespaces)
                if let b = cleanFee, !b.isEmpty {
                    let numPart = b.replacingOccurrences(of: "元", with: "").trimmingCharacters(in: .whitespaces)
                    if let val = Double(numPart) {
                        cleanFee = String(format: "%.2f 元", val)
                    }
                }

                DispatchQueue.main.async {
                    guard isCurrentAccount() else {
                        completion?(nil, nil)
                        return
                    }
                    completion?(cleanFlow, cleanFee)
                }
            }.resume()
        }

        if let token = SettingsManager.shared.huixinAuthToken, !token.isEmpty {
            query(token: token, allowRetry: true)
        } else {
            obtainHuiXinToken { result in
                guard isCurrentAccount() else {
                    completeWithoutResult()
                    return
                }
                switch result {
                case .success(let token):
                    query(token: token, allowRetry: false)
                case .failure:
                    completeWithoutResult()
                }
            }
        }
    }
}
