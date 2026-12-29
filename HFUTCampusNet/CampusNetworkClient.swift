import Foundation
import Network
import AppKit
import CryptoKit

public protocol CampusNetworkClientDelegate: AnyObject {
    func clientDidUpdate(data: CampusNetworkData)
    func clientDidFail(error: String)
}

public class CampusNetworkClient: NSObject, URLSessionDelegate, URLSessionTaskDelegate {
    public static let shared = CampusNetworkClient()

    public weak var delegate: CampusNetworkClientDelegate?
    // History readers must not wait for the UI or initialize the network client.
    private static let devicesLock = NSLock()
    private static var devices: [OnlineDeviceSession] = []
    static var onlineDevicesSnapshot: [OnlineDeviceSession] {
        devicesLock.lock()
        defer { devicesLock.unlock() }
        return devices
    }

    public private(set) var latestData: CampusNetworkData = CampusNetworkData() {
        didSet {
            Self.devicesLock.lock()
            Self.devices = latestData.onlineDevices
            Self.devicesLock.unlock()
        }
    }

    private let dashboardURL = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/dashboard")!
    
    private var monitoringTimers: [RefreshFeature: Timer] = [:]

    private var pathGeneration = 0
    private var campusIP: String?
    private var adaptive = AdaptiveRefresh()
    private var activityTimer: Timer?
    private var boostedFeatures: Set<RefreshFeature> = []
    private(set) var boostSummary = "" {
        didSet {
            if oldValue != boostSummary { NotificationCenter.default.post(name: .adaptiveRefreshChanged, object: nil) }
        }
    }

    private var isHeartbeating: Bool = false
    private var pendingForceDashboard: Bool = false
    private var isFetchingDashboard: Bool = false
    private var isMonitoring = false
    private var isPausedForSleep = false
    private var wasOffline: Bool = false
    private var isManuallyLoggedOut: Bool = false
    private var manualLogoutTimestamp: Date? = nil
    private var manualLogoutFailed: Bool = false
    private var hasFetchedHuiXinFallback: Bool = false
    private var lastDashboardAttemptTime: Date? = nil
    private var redirectSessionIds: [Int: String] = [:]
    private var accountGeneration = 0

    private func isCurrentPortalAccount(_ username: String) -> Bool {
        SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines) == username
    }

    private func isCurrentPortalAccount(_ username: String, generation: Int) -> Bool {
        accountGeneration == generation && isCurrentPortalAccount(username)
    }

    private func tagAccountScopedTask(_ task: URLSessionTask, generation: Int) {
        task.taskDescription = "portal-account-generation:\(generation)"
    }

    private func isTaskForCurrentAccount(_ task: URLSessionTask) -> Bool {
        guard let description = task.taskDescription,
              description.hasPrefix("portal-account-generation:"),
              let generation = Int(description.dropFirst("portal-account-generation:".count)) else {
            return true
        }
        return generation == accountGeneration
    }

    public func clearAccountScopedData() {
        campusIP = nil
        AI4SModelService.shared.setCampusOnline(false)
        adaptive = AdaptiveRefresh()
        if isMonitoring { scheduleMonitoringTimers() }
        accountGeneration &+= 1
        isHeartbeating = false
        pendingForceDashboard = false
        isFetchingDashboard = false
        wasOffline = false
        isManuallyLoggedOut = false
        manualLogoutTimestamp = nil
        manualLogoutFailed = false
        hasFetchedHuiXinFallback = false
        lastDashboardAttemptTime = nil
        redirectSessionIds.removeAll()
        latestData = CampusNetworkData()
        if let usedMB = CampusHistoryManager.shared.currentMonthUsedFlowMB, usedMB > 0 {
            latestData.usedFlow = String(format: "%.0f M", usedMB)
        }
        if let balance = CampusHistoryManager.shared.latestFlowBalanceRMB {
            latestData.balance = String(format: "%.2f 元", balance)
        }
        delegate?.clientDidUpdate(data: latestData)
    }

    // 系统网络路径监视器 (Wi-Fi 断开/重连毫秒级感知)
    private var pathMonitor: NWPathMonitor?
    private let monitorQueue = DispatchQueue(label: "cn.edu.hfut.network.pathmonitor")

    private lazy var session: URLSession = {
        let config = URLSessionConfiguration.default
        config.timeoutIntervalForRequest = 15.0
        config.timeoutIntervalForResource = 20.0
        config.httpShouldSetCookies = false
        config.httpCookieAcceptPolicy = .never
        config.httpCookieStorage = nil
        return URLSession(configuration: config, delegate: self, delegateQueue: .main)
    }()

    private override init() {
        super.init()
        if let usedMB = CampusHistoryManager.shared.currentMonthUsedFlowMB, usedMB > 0 {
            latestData.usedFlow = String(format: "%.0f M", usedMB)
        }
        if let bal = CampusHistoryManager.shared.latestFlowBalanceRMB {
            latestData.balance = String(format: "%.2f 元", bal)
        }
        NotificationCenter.default.addObserver(self, selector: #selector(recordChat), name: .campusChatStarted, object: nil)
        NotificationCenter.default.addObserver(self, selector: #selector(recordBilling), name: .ai4sModelsDidUpdate, object: nil)
        setupSystemWakeListener()
        setupPathMonitor()
    }

    /// 启动实时监测
    public func startMonitoring() {
        isMonitoring = true

        // 立即执行一次快速探测
        performHeartbeatCheck()

        scheduleMonitoringTimers()
    }

    @objc private func recordChat() {
        guard activityTimer != nil else { return }
        adaptive.chat(at: Date())
        scheduleMonitoringTimers()
    }

    @objc private func recordBilling() {
        guard activityTimer != nil else { return }
        if let snapshot = AI4SModelService.shared.latestSnapshot, let billing = snapshot.billing {
            adaptive.observe(requests: billing.dailyRequestUsed, tokens: billing.dailyTokenUsed, at: snapshot.lastSyncTime)
        }
        scheduleMonitoringTimers()
    }

    private func setCampusIP(_ ip: String?) {
        let path = pathMonitor?.currentPath
        let online = ip != nil && path?.status == .satisfied && path?.isExpensive == false
            && path?.usesInterfaceType(.cellular) == false
        let confirmedIP = online ? ip : nil
        guard campusIP != confirmedIP else { return }
        campusIP = confirmedIP
        stopActivityTimer()
        let service = AI4SModelService.shared
        service.setCampusOnline(online)
        if isMonitoring { scheduleMonitoringTimers() }
        if online { service.refreshQuotaQuick() }
    }

    private func sampleCampusTraffic(at now: Date) {
        adaptive.sampleCampus(ip: campusIP, at: now) {
            NetworkSpeedMonitor.shared.campusPackets(ip: $0)
        }
    }

    private func configureActivityTimer() {
        guard AdaptiveRefresh.enabled, campusIP != nil else {
            stopActivityTimer()
            return
        }
        guard activityTimer == nil else { return }
        sampleCampusTraffic(at: Date())
        // Only compare fresh billing samples from this campus session.
        let timer = Timer.scheduledTimer(withTimeInterval: 15, repeats: true) { [weak self] _ in
            guard let self, self.isMonitoring, !self.isPausedForSleep else { return }
            let now = Date()
            self.sampleCampusTraffic(at: now)
            let active = self.activeBoosts(at: now)
            if self.boostedFeatures != active { self.scheduleMonitoringTimers() }
        }
        timer.tolerance = 2
        activityTimer = timer
    }

    private func activeBoosts(at now: Date) -> Set<RefreshFeature> {
        Set([RefreshFeature.dashboard, .quota].filter { adaptive.target($0, saving: false, at: now) != nil })
    }

    private func stopActivityTimer() {
        boostedFeatures.removeAll()
        activityTimer?.invalidate()
        activityTimer = nil
        adaptive = AdaptiveRefresh()
        boostSummary = ""
    }

    /// 仅重排定时器，不立即发起网络请求。
    private func scheduleMonitoringTimers() {
        configureActivityTimer()
        let battery = SettingsManager.isOnBatteryPower()
        let saving = PowerSaver.savingActive(onBattery: battery)
        let now = Date()
        boostedFeatures = activeBoosts(at: now)
        var boosts: [String] = []
        func schedule(_ feature: RefreshFeature, _ action: @escaping (CampusNetworkClient) -> Void) {
            var interval = feature.interval(onBattery: battery)
            if let target = adaptive.target(feature, saving: saving, at: now), target < interval {
                interval = target
                boosts.append((feature == .quota ? "AI4S" : "校园网") + "每\(Int(target))秒")
            }
            if monitoringTimers[feature]?.timeInterval == interval { return }
            let old = monitoringTimers.removeValue(forKey: feature)
            var next = now.addingTimeInterval(interval)
            if let old, old.timeInterval > interval { next = min(next, old.fireDate) }
            old?.invalidate()
            guard interval > 0 else { return }
            let timer = Timer(fire: next, interval: interval, repeats: true) { [weak self] _ in
                guard let self, self.isMonitoring, !self.isPausedForSleep else { return }
                action(self)
            }
            timer.tolerance = PowerSaver.tolerance(for: interval)
            RunLoop.main.add(timer, forMode: .common)
            monitoringTimers[feature] = timer
        }
        schedule(.heartbeat) { $0.performHeartbeatCheck() }
        schedule(.dashboard) { $0.fetchDashboardData() }
        if AI4SModelService.shared.canAccessCampus {
            schedule(.quota) { _ in AI4SModelService.shared.refreshQuotaQuick() }
        } else {
            monitoringTimers.removeValue(forKey: .quota)?.invalidate()
        }
        boostSummary = boosts.joined(separator: "、")
        schedule(.electricity) { _ in ElectricityService.shared.fetchData { _ in } }
        schedule(.card) { _ in CampusCardService.shared.fetchData { _ in } }
        schedule(.courses) { _ in
            guard SettingsManager.shared.courseTableEnabled else { return }
            CourseScheduleService.shared.syncSchedule { _ in }
        }
        schedule(.library) { _ in LibraryBorrowManager.shared.syncWithRemote() }
        schedule(.portrait) { _ in StudentPortraitEatService.shared.sync() }
        schedule(.rooms) { _ in
            EmptyClassroomService.shared.syncTodayAndTomorrowStudyRooms(forceRefresh: true) { _ in }
        }
    }

    /// 停止监测
    public func stopMonitoring() {
        isMonitoring = false
        pathGeneration &+= 1
        isHeartbeating = false
        campusIP = nil
        AI4SModelService.shared.setCampusOnline(false)
        invalidateMonitoringTimers()
    }

    private func invalidateMonitoringTimers() {
        stopActivityTimer()
        monitoringTimers.values.forEach { $0.invalidate() }
        monitoringTimers.removeAll()
    }

    @objc private func handlePowerSourceChange() {
        guard isMonitoring else { return }
        scheduleMonitoringTimers()
    }

    /// 记录用户主动点击了注销网关，暂停自动重连直到用户再次主动登录
    public func markManualLogout() {
        isManuallyLoggedOut = true
        manualLogoutTimestamp = Date()
        manualLogoutFailed = false
        markOfflineInstantly(reason: "已手动注销校园网")
    }

    /// 标记手动注销请求失败，保持暂停自动重连，避免意外重新上线
    public func markManualLogoutFailed() {
        if isManuallyLoggedOut {
            manualLogoutFailed = true
        }
    }

    /// 清除手动注销标记，恢复自动重连
    public func clearManualLogout() {
        isManuallyLoggedOut = false
        manualLogoutTimestamp = nil
        manualLogoutFailed = false
    }

    /// 手动强制刷新
    public func fetchData() {
        performHeartbeatCheck(forceDashboard: true)
        ElectricityService.shared.fetchData { _ in }
    }

    // MARK: - 系统休眠唤醒与网络变化监听

    private func setupSystemWakeListener() {
        NSWorkspace.shared.notificationCenter.addObserver(
            self,
            selector: #selector(handleSystemWake),
            name: NSWorkspace.didWakeNotification,
            object: nil
        )
        NSWorkspace.shared.notificationCenter.addObserver(
            self,
            selector: #selector(handleSystemSleep),
            name: NSWorkspace.willSleepNotification,
            object: nil
        )
        NSWorkspace.shared.notificationCenter.addObserver(
            self,
            selector: #selector(handleSystemSleep),
            name: NSWorkspace.screensDidSleepNotification,
            object: nil
        )
        NSWorkspace.shared.notificationCenter.addObserver(
            self,
            selector: #selector(handleSystemWake),
            name: NSWorkspace.screensDidWakeNotification,
            object: nil
        )
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handlePowerConfigChange),
            name: .powerModeConfigDidChange,
            object: nil
        )
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handlePowerSourceChange),
            name: .powerSourceDidChange,
            object: nil
        )
    }

    @objc private func handleSystemSleep() {
        // 睡眠前停止心跳与轮询定时器，杜绝睡眠期间唤醒系统
        guard SettingsManager.shared.shouldPauseOnScreenSleep, !isPausedForSleep else { return }
        isPausedForSleep = true
        stopMonitoring()
    }

    @objc private func handleSystemWake() {
        // 唤醒后恢复定时监测
        guard isPausedForSleep else { return }
        isPausedForSleep = false
        startMonitoring()
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) { [weak self] in
            guard let self = self, self.isMonitoring, !self.isPausedForSleep else { return }
            self.performHeartbeatCheck(forceDashboard: true)
        }
    }

    @objc private func handlePowerConfigChange() {
        // 省电配置变化时重设心跳与数据轮询定时器
        if isPausedForSleep {
            guard !SettingsManager.shared.shouldPauseOnScreenSleep else { return }
            isPausedForSleep = false
            startMonitoring()
            return
        }
        guard isMonitoring else { return }
        scheduleMonitoringTimers()
    }

    private func setupPathMonitor() {
        pathMonitor = NWPathMonitor()
        pathMonitor?.pathUpdateHandler = { [weak self] path in
            DispatchQueue.main.async {
                guard let self = self, self.isMonitoring, !self.isPausedForSleep else { return }
                self.pathGeneration &+= 1
                self.isHeartbeating = false
                self.setCampusIP(nil)
                if path.status == .satisfied {
                    // Wi-Fi 重新连上，立刻触发检测与自动重连！
                    self.performHeartbeatCheck(forceDashboard: true)
                } else {
                    // Wi-Fi 物理断开，立刻将状态置为离线！
                    if #available(macOS 13.0, *) {
                        CampusAppStore.shared.applyPortalStatus(.notInCampusNet)
                    }
                    self.markOfflineInstantly(reason: "Wi-Fi 或网络已断开")
                }
            }
        }
        pathMonitor?.start(queue: monitorQueue)
    }

    /// 立即置为离线，秒级响应状态栏
    private func markOfflineInstantly(reason: String) {
        setCampusIP(nil)
        self.wasOffline = true
        var data = self.latestData
        data.isLoggedIn = false
        data.errorMessage = reason
        self.latestData = data
        self.delegate?.clientDidUpdate(data: data)
    }

    // MARK: - 快速轻量心跳（每 8 秒探测一次 172.18.3.3）

    private func performHeartbeatCheck(forceDashboard: Bool = false) {
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let generation = accountGeneration
        let observedAt = Date()
        if forceDashboard {
            pendingForceDashboard = true
        }
        guard !isHeartbeating else { return }
        isHeartbeating = true

        let checkedPath = pathGeneration
        PortalAuthService.shared.checkStatus { [weak self] portalStatus in
            guard let self, self.pathGeneration == checkedPath else { return }
            if self.accountGeneration == generation {
                self.isHeartbeating = false
            }
            guard self.isCurrentPortalAccount(username, generation: generation) else { return }
            let shouldForceDashboard = forceDashboard || self.pendingForceDashboard
            self.pendingForceDashboard = false

            if #available(macOS 13.0, *) {
                DispatchQueue.main.async { [weak self] in
                    guard let self, self.pathGeneration == checkedPath, self.accountGeneration == generation else { return }
                    CampusAppStore.shared.applyPortalStatus(portalStatus)
                }
            }
            switch portalStatus {
            case .offline(let reason):
                self.setCampusIP(nil)
                // 掉线了！立刻将 UI 置为离线，秒级反应！
                self.wasOffline = true
                var data = self.latestData
                data.isLoggedIn = false
                data.errorMessage = self.isManuallyLoggedOut ? "已手动注销校园网" : "校园网离线 (\(reason))"
                self.latestData = data
                self.delegate?.clientDidUpdate(data: data)

                // 若开启了自动登录、设置了密码且非用户手动注销，立即触发无感重连！
                if !self.isManuallyLoggedOut && SettingsManager.shared.autoLoginPortal && !SettingsManager.shared.portalPassword.isEmpty {
                    PortalAuthService.shared.login { success, msg in
                        guard self.isCurrentPortalAccount(username, generation: generation) else { return }
                        if success {
                            // 重新检测状态并通知
                            DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) {
                                guard self.isCurrentPortalAccount(username, generation: generation), !self.isManuallyLoggedOut else { return }
                                self.performHeartbeatCheck(forceDashboard: true)
                            }
                        }
                    }
                }

            case .online(_, let ip, let flowMB, let fee, _):
                // 若用户已手动点击注销：注销失败或 6 秒过渡期内忽略在线响应，防止意外清除 isManuallyLoggedOut 后触发自动重连
                if self.isManuallyLoggedOut {
                    if self.manualLogoutFailed {
                        return
                    }
                    if let logoutTime = self.manualLogoutTimestamp,
                       Date().timeIntervalSince(logoutTime) < 6.0 {
                        return
                    }
                }
                self.setCampusIP(ip.trimmingCharacters(in: .whitespacesAndNewlines))
                self.isManuallyLoggedOut = false
                self.manualLogoutTimestamp = nil
                self.manualLogoutFailed = false
                // 如果先前处于掉线状态，现在恢复了，触发系统横幅通知！
                if self.wasOffline {
                    self.wasOffline = false
                    let usedStr = flowMB >= 0
                        ? String(format: "%.0f M", flowMB * 2.0)
                        : self.latestData.usedFlow
                    let balStr = fee >= 0 ? String(format: "%.2f 元", fee) : self.latestData.balance
                    NotificationHelper.showNotification(
                        title: "合工大校园网已自动重连",
                        subtitle: "设备重新认证成功，网络已恢复",
                        body: "📊 当前已用流量: \(usedStr)  💰 账户余额: \(balStr)"
                    )
                }

                var data = self.latestData
                data.isLoggedIn = true
                data.errorMessage = nil
                data.lastUpdated = Date()

                // 更新网关数据（仅当返回有效非负数值时覆盖）
                if flowMB >= 0 {
                    data.usedFlow = String(format: "%.0f M", flowMB * 2.0)
                }
                if fee >= 0 {
                    data.balance = String(format: "%.2f 元", fee)
                }
                self.latestData = data

                self.delegate?.clientDidUpdate(data: data)

                // 记录历史流量
                let currentSpd = max(NetworkSpeedMonitor.shared.currentDownloadBytes, NetworkSpeedMonitor.shared.currentUploadBytes) / (1024.0 * 1024.0)
                CampusHistoryManager.shared.recordFlow(
                    usedFlowStr: data.usedFlow,
                    availableFlowStr: (data.availableFlow != "-- M") ? data.availableFlow : nil,
                    balanceStr: data.balance,
                    currentSpeedMBs: currentSpd,
                    observedAt: observedAt
                )

                let shouldRetryMissingFlow = (data.availableFlow == "-- M") &&
                    (self.lastDashboardAttemptTime == nil || Date().timeIntervalSince(self.lastDashboardAttemptTime!) >= 60.0)
                if shouldForceDashboard || shouldRetryMissingFlow {
                    self.fetchDashboardData()
                }

            case .notInCampusNet:
                self.markOfflineInstantly(reason: "未连接校园网络 Wi-Fi")
                if shouldForceDashboard || !self.hasFetchedHuiXinFallback {
                    let observedAt = Date()
                    ElectricityService.shared.fetchSchoolNetInfoFromHuiXin { [weak self] flow, balance in
                        DispatchQueue.main.async {
                            guard let self = self,
                                  self.isCurrentPortalAccount(username, generation: generation) else { return }
                            self.applyHuiXinFallback(
                                usedFlow: flow,
                                balance: balance,
                                expectedAccountGeneration: generation,
                                observedAt: observedAt
                            )
                        }
                    }
                }
            }
        }
    }

    /// 当处于校外/热点或网关暂不可达时，利用慧新易校接口返回的校园网已用流量与余额更新 UI 及历史统计
    public func applyHuiXinFallback(
        usedFlow: String?,
        balance: String?,
        expectedAccountGeneration: Int? = nil,
        observedAt: Date = Date()
    ) {
        let generation = expectedAccountGeneration ?? accountGeneration
        guard generation == accountGeneration else { return }
        guard usedFlow != nil || balance != nil else { return }
        var updated = self.latestData
        var gotValid = false
        if let f = usedFlow, !f.isEmpty, f != "-- M" {
            let actualFlow = CampusNetworkData.actualTrafficFlow(fromBillableFlow: f) ?? f
            let newMB = CampusNetworkData(usedFlow: actualFlow).usedMB ?? 0
            let curMB = updated.usedMB ?? -1
            if updated.usedFlow == "-- M" || (!updated.isLoggedIn && newMB >= curMB) {
                updated.usedFlow = actualFlow
                gotValid = true
            }
        }
        if let b = balance, !b.isEmpty, b != "-- 元" {
            if !updated.isLoggedIn || updated.balance == "-- 元" {
                updated.balance = b
                gotValid = true
            }
        }
        guard gotValid else { return }
        self.hasFetchedHuiXinFallback = true
        updated.lastUpdated = Date()
        self.latestData = updated
        self.delegate?.clientDidUpdate(data: updated)
        if updated.usedFlow != "-- M" && !updated.usedFlow.isEmpty {
            CampusHistoryManager.shared.recordFlow(
                usedFlowStr: updated.usedFlow,
                balanceStr: updated.balance,
                observedAt: observedAt
            )
        }
    }

    // MARK: - 自服务平台数据拉取 (xywzz:8443)

    private func fetchDashboardData() {
        guard !isFetchingDashboard else { return }
        lastDashboardAttemptTime = Date()
        let observedAt = Date()
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let generation = accountGeneration
        guard let cookie = SettingsManager.shared.sessionCookie, !cookie.trimmingCharacters(in: .whitespaces).isEmpty else {
            silentLoginSelfServiceAndFetch()
            return
        }

        isFetchingDashboard = true
        var request = URLRequest(url: dashboardURL)
        request.httpMethod = "GET"
        request.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")
        request.setValue(dashboardURL.absoluteString, forHTTPHeaderField: "Referer")

        let cleanCookie = cookie.contains("JSESSIONID=") ? cookie : "JSESSIONID=\(cookie)"
        request.setValue(cleanCookie, forHTTPHeaderField: "Cookie")

        let task = session.dataTask(with: request) { [weak self] data, response, error in
            guard let self = self else { return }
            if self.accountGeneration == generation {
                self.isFetchingDashboard = false
            }
            guard self.isCurrentPortalAccount(username, generation: generation) else { return }

            if let error = error {
                print("自服务抓取异常: \(error.localizedDescription)")
                return
            }

            if let httpResp = response as? HTTPURLResponse, (httpResp.statusCode == 302 || httpResp.statusCode == 301) {
                // Cookie 已过期，清空失效 Cookie 并静默重新登录自服务系统
                SettingsManager.shared.sessionCookie = nil
                self.silentLoginSelfServiceAndFetch()
                return
            }

            guard let data = data, let html = String(data: data, encoding: .utf8) ?? String(data: data, encoding: .ascii) else {
                return
            }

            if html.contains("欢迎登录用户自助服务系统") && !html.contains("已用流量") {
                SettingsManager.shared.sessionCookie = nil
                self.silentLoginSelfServiceAndFetch()
                return
            }

            if !self.applyParsedDashboardHTML(html, expectedAccountGeneration: generation, observedAt: observedAt) {
                SettingsManager.shared.sessionCookie = nil
                self.silentLoginSelfServiceAndFetch()
            }
        }
        tagAccountScopedTask(task, generation: generation)
        task.resume()
    }

    @discardableResult
    public func applyParsedDashboardHTML(
        _ html: String,
        expectedAccountGeneration: Int? = nil,
        observedAt: Date = Date()
    ) -> Bool {
        let generation = expectedAccountGeneration ?? accountGeneration
        guard generation == accountGeneration else { return false }
        guard let parsed = self.parseDashboardHTML(html) else { return false }
        var result = self.latestData
        result.availableFlow = parsed.availableFlow
        result.flowProtection = parsed.flowProtection
        if parsed.usedFlow != "-- M" {
            // 若当前已有网关精确到 MB 的数值，且自服务面板返回的粗粒度 GB 折算值因两位小数截断略小于当前值（2× 折算误差约 20.48 MB），保留精确 MB 值防止倒退
            if let curMB = result.usedMB, let newMB = parsed.usedMB, curMB > newMB && (curMB - newMB) <= 21.0 {
                // keep result.usedFlow
            } else {
                result.usedFlow = parsed.usedFlow
            }
        }
        if parsed.balance != "-- 元" {
            result.balance = parsed.balance
        }
        result.lastUpdated = Date()
        self.latestData = result
        self.delegate?.clientDidUpdate(data: result)

        let currentSpd = max(NetworkSpeedMonitor.shared.currentDownloadBytes, NetworkSpeedMonitor.shared.currentUploadBytes) / (1024.0 * 1024.0)
        CampusHistoryManager.shared.recordFlow(
            usedFlowStr: result.usedFlow,
            availableFlowStr: result.availableFlow,
            balanceStr: result.balance,
            currentSpeedMBs: currentSpd,
            observedAt: observedAt
        )
        self.fetchOnlineDevices(observedAt: observedAt)
        return true
    }

    /// 获取当前自服务平台在线设备列表 (dashboard/getOnlineList)
    public func fetchOnlineDevices(completion: (() -> Void)? = nil, observedAt: Date = Date()) {
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let generation = accountGeneration
        guard let cookie = SettingsManager.shared.sessionCookie, !cookie.trimmingCharacters(in: .whitespaces).isEmpty else {
            completion?()
            return
        }
        let cleanCookie = cookie.contains("JSESSIONID=") ? cookie : "JSESSIONID=\(cookie)"
        let url = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/dashboard/getOnlineList")!
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue(cleanCookie, forHTTPHeaderField: "Cookie")
        req.setValue(dashboardURL.absoluteString, forHTTPHeaderField: "Referer")
        req.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")

        let task = session.dataTask(with: req) { [weak self] data, response, error in
            guard let self = self else {
                completion?()
                return
            }
            guard self.isCurrentPortalAccount(username, generation: generation) else {
                DispatchQueue.main.async { completion?() }
                return
            }
            if let httpResp = response as? HTTPURLResponse,
               (httpResp.statusCode == 301 || httpResp.statusCode == 302) {
                SettingsManager.shared.sessionCookie = nil
                DispatchQueue.main.async { completion?() }
                return
            }
            guard error == nil, let data = data,
                  let arr = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]] else {
                if let data = data,
                   let text = String(data: data, encoding: .utf8),
                   text.contains("欢迎登录用户自助服务系统") || text.trimmingCharacters(in: .whitespacesAndNewlines).hasPrefix("<") {
                    SettingsManager.shared.sessionCookie = nil
                }
                DispatchQueue.main.async { completion?() }
                return
            }

            var sessions: [OnlineDeviceSession] = []
            for item in arr {
                let rawSid = item["sessionId"]
                let sid = ((rawSid as? String) ?? (rawSid as? NSNumber)?.stringValue ?? "")
                    .trimmingCharacters(in: .whitespacesAndNewlines)
                guard !sid.isEmpty else { continue }
                let ip = (item["ip"] as? String) ?? "--"
                let mac = (item["mac"] as? String) ?? ""
                let loginTime = (item["loginTime"] as? String) ?? "--"
                let useTimeSec = (item["useTime"] as? NSNumber)?.doubleValue
                    ?? Double("\(item["useTime"] ?? "0")") ?? 0
                let useMinutes = useTimeSec.isFinite ? max(0, Int(round(useTimeSec / 60.0))) : 0
                let rawDownKB = (item["downFlow"] as? NSNumber)?.doubleValue
                    ?? Double("\(item["downFlow"] ?? "0")") ?? 0
                let rawUpKB = (item["upFlow"] as? NSNumber)?.doubleValue
                    ?? Double("\(item["upFlow"] ?? "0")") ?? 0
                let downKB = rawDownKB.isFinite && rawDownKB >= 0 ? rawDownKB : 0
                let upKB = rawUpKB.isFinite && rawUpKB >= 0 ? rawUpKB : 0
                let usedMB = (downKB + upKB) / 1024.0
                var termType = (item["terminalType"] as? String) ?? "未知终端"
                if termType.hasPrefix("#") {
                    termType = String(termType.dropFirst())
                }
                if termType.isEmpty { termType = "在线终端" }
                let hostName = (item["hostName"] as? String) ?? ""

                sessions.append(OnlineDeviceSession(
                    sessionId: sid,
                    ip: ip,
                    mac: mac,
                    loginTime: loginTime,
                    useMinutes: useMinutes,
                    usedFlowMB: usedMB,
                    terminalType: termType,
                    hostName: hostName
                ))
            }

            DispatchQueue.main.async {
                guard self.isCurrentPortalAccount(username, generation: generation) else {
                    completion?()
                    return
                }
                var updated = self.latestData
                updated.onlineDevices = sessions
                self.latestData = updated
                self.delegate?.clientDidUpdate(data: updated)
                if updated.usedFlow != "-- M" && !updated.usedFlow.isEmpty {
                    CampusHistoryManager.shared.recordFlow(
                        usedFlowStr: updated.usedFlow,
                        availableFlowStr: (updated.availableFlow != "-- M") ? updated.availableFlow : nil,
                        balanceStr: updated.balance,
                        observedAt: observedAt
                    )
                } else {
                    NotificationCenter.default.post(name: .historyStatsDidUpdate, object: nil)
                }
                completion?()
            }
        }
        tagAccountScopedTask(task, generation: generation)
        task.resume()
    }

    /// 强制注销指定在线设备 (dashboard/tooffline?sessionid=xxx)
    public func kickOnlineDevice(sessionId: String, completion: @escaping (Bool, String) -> Void) {
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let generation = accountGeneration
        guard let cookie = SettingsManager.shared.sessionCookie, !cookie.trimmingCharacters(in: .whitespaces).isEmpty else {
            completion(false, "自服务会话未就绪，请稍后重试")
            return
        }
        let cleanCookie = cookie.contains("JSESSIONID=") ? cookie : "JSESSIONID=\(cookie)"
        var strictQueryAllowed = CharacterSet.urlQueryAllowed
        strictQueryAllowed.remove(charactersIn: "+&=%#")
        let encodedSid = sessionId.addingPercentEncoding(withAllowedCharacters: strictQueryAllowed) ?? sessionId
        guard let url = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/dashboard/tooffline?sessionid=\(encodedSid)") else {
            completion(false, "设备会话 ID 无效")
            return
        }
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue(cleanCookie, forHTTPHeaderField: "Cookie")
        req.setValue(dashboardURL.absoluteString, forHTTPHeaderField: "Referer")
        req.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")

        let task = session.dataTask(with: req) { [weak self] data, _, error in
            guard let self = self else { return }
            guard self.isCurrentPortalAccount(username, generation: generation) else {
                DispatchQueue.main.async { completion(false, "账号已切换，本次操作已取消") }
                return
            }
            if let error = error {
                DispatchQueue.main.async {
                    completion(false, "网络异常: \(error.localizedDescription)")
                }
                return
            }
            var ok = false
            if let data = data,
               let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
               let success = json["success"] as? Bool {
                ok = success
            }

            DispatchQueue.main.async {
                guard self.isCurrentPortalAccount(username, generation: generation) else {
                    completion(false, "账号已切换，本次操作已取消")
                    return
                }
                if ok {
                    var updated = self.latestData
                    updated.onlineDevices.removeAll { $0.sessionId == sessionId }
                    self.latestData = updated
                    self.delegate?.clientDidUpdate(data: updated)
                    self.fetchOnlineDevices()
                    self.fetchData()
                    completion(true, "设备已成功强制下线！")
                } else {
                    completion(false, "注销失败，该设备可能已下线或会话已过期")
                }
            }
        }
        tagAccountScopedTask(task, generation: generation)
        task.resume()
    }

    /// 静默后台登录校园网自服务系统 (xywzz.hfut.edu.cn:8443) 并抓取可用流量与消费保护
    public func silentLoginSelfServiceAndFetch() {
        let observedAt = Date()
        let username = SettingsManager.shared.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let password = SettingsManager.shared.portalPassword.trimmingCharacters(in: .whitespacesAndNewlines)
        let generation = accountGeneration
        guard !username.isEmpty, !password.isEmpty, !isFetchingDashboard else { return }

        isFetchingDashboard = true
        let loginPageURL = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/login/?302=LI")!
        var step1Req = URLRequest(url: loginPageURL)
        step1Req.httpMethod = "GET"
        step1Req.httpShouldHandleCookies = false
        step1Req.cachePolicy = .reloadIgnoringLocalCacheData
        step1Req.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")

        let step1Task = session.dataTask(with: step1Req) { [weak self] data, response, error in
            guard let self = self else { return }
            guard self.isCurrentPortalAccount(username, generation: generation) else {
                if self.accountGeneration == generation { self.isFetchingDashboard = false }
                return
            }
            guard error == nil, let data = data,
                  let html = String(data: data, encoding: .utf8) ?? String(data: data, encoding: .ascii) else {
                self.isFetchingDashboard = false
                return
            }

            // 1. 提取 JSESSIONID
            var jsessionId: String? = nil
            if let httpResp = response as? HTTPURLResponse,
               let setCookie = httpResp.value(forHTTPHeaderField: "Set-Cookie"),
               let match = setCookie.range(of: #"JSESSIONID=([0-9A-Za-z_.-]+)"#, options: .regularExpression) {
                jsessionId = String(setCookie[match]).replacingOccurrences(of: "JSESSIONID=", with: "")
            }
            if jsessionId == nil,
               let match = html.range(of: #"jsessionid=([0-9A-Za-z_]+)"#, options: .regularExpression) {
                jsessionId = String(html[match]).replacingOccurrences(of: "jsessionid=", with: "")
            }

            // 2. 提取隐藏字段 checkcode
            var checkcode = ""
            if let regex = try? NSRegularExpression(pattern: #"name="checkcode"\s+value="([^"]*)""#),
               let m = regex.firstMatch(in: html, range: NSRange(html.startIndex..., in: html)) {
                checkcode = (html as NSString).substring(with: m.range(at: 1))
            }

            guard let sid = jsessionId, !sid.isEmpty else {
                self.isFetchingDashboard = false
                return
            }

            let cookieHeader = "JSESSIONID=\(sid)"

            // 3. 触发一次 randomCode 初始化会话验证码状态
            let randomURL = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/login/randomCode?t=\(Double.random(in: 0.1...0.9))")!
            var step2Req = URLRequest(url: randomURL)
            step2Req.httpShouldHandleCookies = false
            step2Req.setValue(cookieHeader, forHTTPHeaderField: "Cookie")
            step2Req.setValue(loginPageURL.absoluteString, forHTTPHeaderField: "Referer")

            let step2Task = self.session.dataTask(with: step2Req) { [weak self] _, _, _ in
                guard let self = self else { return }
                guard self.isCurrentPortalAccount(username, generation: generation) else {
                    if self.accountGeneration == generation { self.isFetchingDashboard = false }
                    return
                }

                // 4. 计算 MD5 密码并提交 POST /Self/login/verify
                let md5Password = Insecure.MD5.hash(data: Data(password.utf8)).map { String(format: "%02x", $0) }.joined()
                let verifyURL = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/login/verify")!
                var step3Req = URLRequest(url: verifyURL)
                step3Req.httpMethod = "POST"
                step3Req.httpShouldHandleCookies = false
                step3Req.setValue(cookieHeader, forHTTPHeaderField: "Cookie")
                step3Req.setValue(loginPageURL.absoluteString, forHTTPHeaderField: "Referer")
                step3Req.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
                step3Req.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")

                var formAllowed = CharacterSet.urlQueryAllowed
                formAllowed.remove(charactersIn: "+&=%#")
                let encUser = username.addingPercentEncoding(withAllowedCharacters: formAllowed) ?? username
                let encCheckcode = checkcode.addingPercentEncoding(withAllowedCharacters: formAllowed) ?? checkcode
                let bodyStr = "foo=&bar=&checkcode=\(encCheckcode)&account=\(encUser)&password=\(md5Password)&code="
                step3Req.httpBody = bodyStr.data(using: .utf8)

                final class TaskIdBox: @unchecked Sendable { var id: Int? }
                let taskIdBox = TaskIdBox()
                let step3Task = self.session.dataTask(with: step3Req) { [weak self] verifyData, verifyResp, _ in
                    guard let self = self else { return }
                    let redirectedSid = taskIdBox.id.flatMap { self.redirectSessionIds.removeValue(forKey: $0) }
                    if self.accountGeneration == generation {
                        self.isFetchingDashboard = false
                    }
                    guard self.isCurrentPortalAccount(username, generation: generation) else { return }

                    var finalSid = redirectedSid ?? sid
                    if let httpResp = verifyResp as? HTTPURLResponse,
                       let setCookie = httpResp.value(forHTTPHeaderField: "Set-Cookie"),
                       let match = setCookie.range(of: #"JSESSIONID=([0-9A-Za-z_.-]+)"#, options: .regularExpression) {
                        finalSid = String(setCookie[match]).replacingOccurrences(of: "JSESSIONID=", with: "")
                    }

                    if let verifyData = verifyData,
                       let dashHTML = String(data: verifyData, encoding: .utf8) ?? String(data: verifyData, encoding: .ascii),
                       dashHTML.contains("可用流量") || dashHTML.contains("已用流量") {
                        SettingsManager.shared.sessionCookie = finalSid
                        self.applyParsedDashboardHTML(dashHTML, expectedAccountGeneration: generation, observedAt: observedAt)
                    }
                }
                taskIdBox.id = step3Task.taskIdentifier
                self.tagAccountScopedTask(step3Task, generation: generation)
                step3Task.resume()
            }
            self.tagAccountScopedTask(step2Task, generation: generation)
            step2Task.resume()
        }
        tagAccountScopedTask(step1Task, generation: generation)
        step1Task.resume()
    }

    public func parseDashboardHTML(_ html: String) -> CampusNetworkData? {
        var usedFlow: String?
        var availFlow: String?
        var protection: String?
        var balance: String?

        let targets: [(key: String, label: String, unitFallback: String)] = [
            ("used", "已用流量", "M"),
            ("avail", "可用流量", "M"),
            ("prot", "消费保护", "元"),
            ("bal", "账户余额", "元")
        ]

        for target in targets {
            let label = target.label

            // 1. 优先精确匹配自服务面板的 <dl><dt>数值 <small>单位</small></dt><dd>标签</dd></dl> 结构
            // 注意：JSP 模板在“消费保护”的 <dt>...</dt> 内部有 8 行超长缩进空白（超过 500 个空格字符），且不能跨越前一个指标的 </dt>
            let dlPattern = "<dt[^>]*>((?:(?!</dt>)[\\s\\S]){1,1500}?)</dt>\\s*<dd[^>]*>\\s*\(NSRegularExpression.escapedPattern(for: label))\\s*</dd>"
            if let dlRegex = try? NSRegularExpression(pattern: dlPattern, options: [.caseInsensitive]),
               let dlMatch = dlRegex.firstMatch(in: html, range: NSRange(html.startIndex..., in: html)),
               let dtRange = Range(dlMatch.range(at: 1), in: html) {
                let dtClean = String(html[dtRange])
                    .replacingOccurrences(of: "<[^>]+>", with: " ", options: .regularExpression)
                    .replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression)
                    .trimmingCharacters(in: .whitespacesAndNewlines)
                let valPattern = "(-?[0-9]+(?:\\.[0-9]+)?)\\s*([GMK]B?|M|G|元)?"
                if let valRegex = try? NSRegularExpression(pattern: valPattern, options: [.caseInsensitive]),
                   let valMatch = valRegex.firstMatch(in: dtClean, range: NSRange(dtClean.startIndex..., in: dtClean)) {
                    let num = (dtClean as NSString).substring(with: valMatch.range(at: 1))
                    let unit = valMatch.range(at: 2).location != NSNotFound
                        ? (dtClean as NSString).substring(with: valMatch.range(at: 2))
                        : target.unitFallback
                    assignValue(target.key, "\(num) \(unit)".trimmingCharacters(in: .whitespaces), &usedFlow, &availFlow, &protection, &balance)
                    continue
                } else if target.key == "prot" && (dtClean.contains("--") || dtClean.contains("未设置") || dtClean.contains("无") || dtClean.isEmpty) {
                    // 用户未开启/未设置消费保护时，自服务页面 <dt> 内为 "--" 或 "未设置"
                    assignValue(target.key, "未设置", &usedFlow, &availFlow, &protection, &balance)
                    continue
                }
            }

            // 2. 兜底：遍历 HTML 中该标签的所有出现位置（扩大上下文窗口至 1000 字符以跨越 JSP 大量缩进空白）
            var searchStart = html.startIndex
            var matched = false
            while !matched, searchStart < html.endIndex,
                  let range = html.range(of: label, range: searchStart..<html.endIndex) {
                searchStart = range.upperBound

                let lowerIdx = html.index(range.lowerBound, offsetBy: -1000, limitedBy: html.startIndex) ?? html.startIndex
                let upperIdx = html.index(range.upperBound, offsetBy: 400, limitedBy: html.endIndex) ?? html.endIndex
                let windowStr = String(html[lowerIdx..<upperIdx])
                let cleanStr = windowStr
                    .replacingOccurrences(of: "<[^>]+>", with: " ", options: .regularExpression)
                    .replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression)

                let prePattern = "(-?[0-9]+(?:\\.[0-9]+)?)\\s*([GMK]B?|M|G|元)?\\s*\(label)"
                if let preRegex = try? NSRegularExpression(pattern: prePattern, options: [.caseInsensitive]),
                   let match = preRegex.firstMatch(in: cleanStr, range: NSRange(cleanStr.startIndex..., in: cleanStr)) {
                    let num = (cleanStr as NSString).substring(with: match.range(at: 1))
                    let unit = match.range(at: 2).location != NSNotFound ? (cleanStr as NSString).substring(with: match.range(at: 2)) : target.unitFallback
                    assignValue(target.key, "\(num) \(unit)".trimmingCharacters(in: .whitespaces), &usedFlow, &availFlow, &protection, &balance)
                    matched = true
                    break
                }

                let postPattern = "\(label)\\s*[:：]?\\s*(-?[0-9]+(?:\\.[0-9]+)?)\\s*([GMK]B?|M|G|元)?"
                if let postRegex = try? NSRegularExpression(pattern: postPattern, options: [.caseInsensitive]),
                   let match = postRegex.firstMatch(in: cleanStr, range: NSRange(cleanStr.startIndex..., in: cleanStr)) {
                    let num = (cleanStr as NSString).substring(with: match.range(at: 1))
                    let unit = match.range(at: 2).location != NSNotFound ? (cleanStr as NSString).substring(with: match.range(at: 2)) : target.unitFallback
                    assignValue(target.key, "\(num) \(unit)".trimmingCharacters(in: .whitespaces), &usedFlow, &availFlow, &protection, &balance)
                    matched = true
                    break
                }
            }
        }

        if availFlow != nil || usedFlow != nil || balance != nil || protection != nil {
            return CampusNetworkData(
                usedFlow: usedFlow.flatMap { CampusNetworkData.actualTrafficFlow(fromBillableFlow: $0) } ?? latestData.usedFlow,
                availableFlow: availFlow.flatMap { CampusNetworkData.actualTrafficFlow(fromBillableFlow: $0) } ?? latestData.availableFlow,
                flowProtection: protection ?? latestData.flowProtection,
                balance: balance ?? latestData.balance,
                lastUpdated: Date(),
                isLoggedIn: latestData.isLoggedIn
            )
        }

        return nil
    }

    private func assignValue(_ key: String, _ value: String, _ used: inout String?, _ avail: inout String?, _ prot: inout String?, _ bal: inout String?) {
        switch key {
        case "used": used = value
        case "avail": avail = value
        case "prot": prot = value
        case "bal": bal = value
        default: break
        }
    }

    public func urlSession(_ session: URLSession, didReceive challenge: URLAuthenticationChallenge, completionHandler: @escaping (URLSession.AuthChallengeDisposition, URLCredential?) -> Void) {
        completionHandler(.performDefaultHandling, nil)
    }

    public func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        guard isTaskForCurrentAccount(task),
              let redirectURL = request.url,
              redirectURL.scheme?.caseInsensitiveCompare(dashboardURL.scheme ?? "") == .orderedSame,
              redirectURL.host?.caseInsensitiveCompare(dashboardURL.host ?? "") == .orderedSame,
              redirectURL.port == dashboardURL.port else {
            completionHandler(nil)
            return
        }
        if let location = response.value(forHTTPHeaderField: "Location"), location.contains("login") {
            completionHandler(nil)
        } else {
            var redirectReq = request
            redirectReq.httpShouldHandleCookies = false
            if let setCookie = response.value(forHTTPHeaderField: "Set-Cookie"),
               let match = setCookie.range(of: #"JSESSIONID=([0-9A-Za-z_.-]+)"#, options: .regularExpression) {
                let cookieKV = String(setCookie[match])
                self.redirectSessionIds[task.taskIdentifier] = cookieKV.replacingOccurrences(of: "JSESSIONID=", with: "")
                redirectReq.setValue(cookieKV, forHTTPHeaderField: "Cookie")
            } else if let origCookie = task.originalRequest?.value(forHTTPHeaderField: "Cookie") {
                redirectReq.setValue(origCookie, forHTTPHeaderField: "Cookie")
            }
            completionHandler(redirectReq)
        }
    }
}
