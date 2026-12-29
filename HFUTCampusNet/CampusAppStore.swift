import Foundation
import AppKit
import Combine

/// 统一主窗口响应式状态中心：连接所有后台服务与 macOS 27 SwiftUI Liquid Glass 界面。
/// 确保每一次按钮点击都有明确的 loading 状态与 floating Toast 结果反馈。
@available(macOS 13.0, *)
@MainActor
public final class CampusAppStore: ObservableObject {
    public static let shared = CampusAppStore()

    @Published public var selectedSection: CampusMainSection = .dashboard
    @Published public var usageTab: Int = 0
    @Published public var portraitDomain: Int = 0
    @Published public var academicTab: Int = 0
    @Published public var libraryTab: Int = 0
    @Published public var ai4sTab: Int = 0
    @Published public var ai4sSnapshot: AI4SDashboardSnapshot? = AI4SModelService.shared.latestSnapshot
    @Published public var isSyncingAI4S: Bool = false
    @Published public var ai4sPresentCreateKeySheet: Bool = false
    @Published public var ai4sSelectedPlaygroundModel: String = ""
    @Published public var ai4sLastError: String? = nil
    @Published public var courseWeek: Int = CourseScheduleService.shared.currentSchedule?.currentWeek() ?? 1
    @Published public var emptyRoomCampus: StudyCampus = EmptyClassroomService.shared.currentPreferredCampus
    @Published public var emptyRoomDateMode: Int = 0 // 0: 今天, 1: 明天, 2: 自定义
    @Published public var emptyRoomCustomDate: Date = Date()
    @Published public var emptyRoomDateString: String = EmptyClassroomService.todayDateString()
    @Published public var emptyRoomRefreshToken: Int = 0
    @Published public var emptyRoomSelectTomorrow: Bool = false

    public var maxCourseWeek: Int {
        max(20, courseSchedule?.allWeeks.max() ?? 20)
    }
    @Published public var portraitData: StudentPortraitEatData? = StudentPortraitEatService.shared.latestData
    @Published public var isSyncingPortrait: Bool = false
    @Published public var networkData: CampusNetworkData = CampusNetworkClient.shared.latestData
    @Published public var speedCompact: String = "↓ 0B/s  ↑ 0B/s"
    @Published public var todayFlowMB: Double = CampusHistoryManager.shared.todayFlowDeltaMB
    @Published public var electricityData: ElectricityData? = ElectricityService.shared.latestData
    @Published public var campusCardData: CampusCardData? = CampusCardService.shared.latestData
    @Published public var courseSchedule: CourseScheduleData? = CourseScheduleService.shared.currentSchedule
    @Published public var academicSnapshot: AcademicDataSnapshot? = AcademicService.shared.latestData
    @Published public var preferredCampus: StudyCampus = EmptyClassroomService.shared.currentPreferredCampus
    @Published public var emptyRoomsFreeNow: Int = 0
    @Published public var cachedRoomsCount: Int = 0
    @Published public var currentLoans: [CampusBorrowedBook] = LibraryBorrowManager.shared.currentLoans
    @Published public var historyLoans: [CampusBorrowedBook] = LibraryBorrowManager.shared.historyLoans
    @Published public var nearestDueBook: CampusBorrowedBook? = LibraryBorrowManager.shared.nearestDueBook
    @Published public var todayCourseBadgeCount: Int = 0
    @Published public var upcomingExamBadgeCount: Int = 0

    @Published public var isRefreshing: Bool = false
    @Published public var isRefreshingUsage: Bool = false
    @Published public var isSyncingCourse: Bool = false
    @Published public var isSyncingAcademic: Bool = false
    @Published public var isRefreshingEmptyRooms: Bool = false
    @Published public var isSyncingLibrary: Bool = false
    @Published public var librarySearchRefreshToken: Int = 0
    @Published public var librarySearchHasQuery: Bool = false
    @Published public var libraryIsSearching: Bool = false
    @Published public var kickingDeviceSessionIds: Set<String> = []
    @Published public var showDiagnosticsSheet: Bool = false
    @Published public var diagnosticsFocusServices: [CampusDiagnosticServiceID] = CampusDiagnosticServiceID.allCases
    @Published public var diagnosticsScopeTitle: String = "全部服务"
    @Published public var casLoginState: CampusAuthCheckState = .unknown
    @Published public var portalLoginState: CampusAuthCheckState = .unknown
    @Published public var selfServiceLoginState: CampusAuthCheckState = .unknown
    @Published public var isCheckingAuthValidity: Bool = false
    @Published public var lastAuthCheckTime: Date? = nil
    @Published public var isSpeedMonitorSleeping: Bool = SettingsManager.shared.shouldHideSpeedNow || !NetworkSpeedMonitor.shared.isStarted
    @Published public var isLoggingInPortal: Bool = false
    @Published public var isLoggingOutPortal: Bool = false

    var canLoginPortal: Bool {
        switch portalLoginState {
        case .expired, .notLoggedIn: return true
        default: return false
        }
    }

    var portalLabel: String {
        switch portalLoginState {
        case .valid: return "校园网已登录"
        case .expired, .notLoggedIn: return "校园网未登录"
        case .unreachable, .notApplicable: return "未连接校园网"
        case .unknown, .checking: return "校园网检测中"
        }
    }

    /// 统一身份认证当前是否处于有效会话（总览页「统一身份认证」按钮据此显示已认证并置灰）。
    var isUnifiedSSOAuthenticated: Bool {
        if case .valid = casLoginState { return true }
        return false
    }

    var portalButtonTitle: String {
        if isLoggingInPortal { return "登录中…" }
        if case .unreachable = portalLoginState { return "请连接校园网" }
        return canLoginPortal ? "一键登录校园网" : "检测校园网中…"
    }

    func applyPortalStatus(_ status: PortalStatus) {
        switch status {
        case .online(let uid, _, _, _, _): portalLoginState = .valid("已在线 · \(uid)")
        case .offline(let reason): portalLoginState = .expired("网关未认证：\(reason)")
        case .notInCampusNet: portalLoginState = .unreachable("未连接校园网")
        }
    }

    public var isPortalOnline: Bool {
        switch portalLoginState {
        case .valid: return true
        case .expired, .notLoggedIn, .unreachable, .notApplicable: return false
        case .unknown, .checking: return networkData.isLoggedIn
        }
    }
    @Published public var widgetVisible: Bool = SettingsManager.shared.showDesktopWidget
    @Published public var toastMessage: String? = nil
    @Published public var toastIsError: Bool = false

    private var toastDismissTask: DispatchWorkItem?
    private var refreshClearTask: DispatchWorkItem?
    private var observers: [NSObjectProtocol] = []

    private init() {
        syncAllSnapshots()
        registerNotifications()
    }

    deinit {
        for token in observers {
            NotificationCenter.default.removeObserver(token)
        }
    }

    private func registerNotifications() {
        let names: [Notification.Name] = [
            .courseScheduleDidUpdate,
            .emptyClassroomDidUpdate,
            .dormElectricityDidUpdate,
            .campusCardDidUpdate,
            .academicDataDidUpdate,
            .ai4sModelsDidUpdate,
            .studentPortraitDidUpdate,
            .libraryBorrowDidUpdate,
            .historyStatsDidUpdate,
            .powerModeConfigDidChange,
            .powerSourceDidChange
        ]
        for name in names {
            let token = NotificationCenter.default.addObserver(
                forName: name,
                object: nil,
                queue: .main
            ) { [weak self] _ in
                Task { @MainActor [weak self] in
                    self?.syncAllSnapshots()
                }
            }
            observers.append(token)
        }
    }

    public func resetAccountScopedUIState() {
        casLoginState = .unknown
        portalLoginState = .unknown
        selfServiceLoginState = .unknown
        lastAuthCheckTime = nil
        ai4sSelectedPlaygroundModel = ""
        syncAllSnapshots()
    }

    public func syncAllSnapshots() {
        networkData = CampusNetworkClient.shared.latestData
        todayFlowMB = CampusHistoryManager.shared.todayFlowDeltaMB
        electricityData = ElectricityService.shared.latestData
        campusCardData = CampusCardService.shared.latestData
        courseSchedule = CourseScheduleService.shared.currentSchedule
        academicSnapshot = AcademicService.shared.latestData
        preferredCampus = EmptyClassroomService.shared.currentPreferredCampus
        widgetVisible = SettingsManager.shared.showDesktopWidget

        let rooms = EmptyClassroomService.shared.cachedStudyRooms(campus: preferredCampus)
        cachedRoomsCount = rooms.count
        if !rooms.isEmpty {
            let comps = Calendar.current.dateComponents([.hour, .minute], from: Date())
            let nowMin = (comps.hour ?? 8) * 60 + (comps.minute ?? 0)
            emptyRoomsFreeNow = rooms.filter { $0.isFree(from: nowMin, to: nowMin + 1) }.count
        } else {
            emptyRoomsFreeNow = 0
        }

        currentLoans = LibraryBorrowManager.shared.currentLoans
        historyLoans = LibraryBorrowManager.shared.historyLoans
        nearestDueBook = LibraryBorrowManager.shared.nearestDueBook
        portraitData = StudentPortraitEatService.shared.latestData
        ai4sSnapshot = AI4SModelService.shared.latestSnapshot
        ai4sLastError = AI4SModelService.shared.lastErrorMessage

        if selectedSection == .courseSchedule, let wk = courseSchedule?.currentWeek(), courseWeek <= 0 {
            courseWeek = wk
        }
        todayCourseBadgeCount = courseSchedule?.todayLessons().count ?? 0
        upcomingExamBadgeCount = academicSnapshot?.exams.filter { !$0.isFinished() }.count ?? 0
        isSpeedMonitorSleeping = SettingsManager.shared.shouldHideSpeedNow || !NetworkSpeedMonitor.shared.isStarted
    }

    public func updateNetworkData(_ data: CampusNetworkData) {
        networkData = data
        todayFlowMB = CampusHistoryManager.shared.todayFlowDeltaMB
    }

    public func updateSpeed(compact: String) {
        speedCompact = compact
        let sleeping = SettingsManager.shared.shouldHideSpeedNow || !NetworkSpeedMonitor.shared.isStarted
        if isSpeedMonitorSleeping != sleeping {
            isSpeedMonitorSleeping = sleeping
        }
    }

    // MARK: - 提示反馈（Toast）

    public func showToast(_ message: String, isError: Bool = false, duration: TimeInterval = 2.8) {
        toastDismissTask?.cancel()
        toastIsError = isError
        toastMessage = message

        let item = DispatchWorkItem { [weak self] in
            Task { @MainActor [weak self] in
                self?.toastMessage = nil
            }
        }
        toastDismissTask = item
        DispatchQueue.main.asyncAfter(deadline: .now() + duration, execute: item)
    }

    // MARK: - 核心交互操作（全部带状态与结果反馈）

    public func loginPortal() {
        guard !isLoggingInPortal else { return }
        isLoggingInPortal = true
        showToast("正在登录校园网网关...")
        PortalAuthService.shared.login { [weak self] success, message in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isLoggingInPortal = false
                let hint = message.isEmpty ? (success ? "校园网网关登录成功" : "校园网网关登录失败") : message
                self.showToast(hint, isError: !success)
                if success {
                    CampusNetworkClient.shared.fetchData()
                    self.checkLoginValidity(showToastOnFinish: false)
                }
            }
        }
    }

    public func logoutPortal() {
        guard !isLoggingOutPortal else { return }
        isLoggingOutPortal = true
        showToast("正在注销校园网网关...")
        PortalAuthService.shared.logout { [weak self] success, message in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isLoggingOutPortal = false
                let hint = message.isEmpty ? (success ? "已注销网关认证" : "注销网关失败") : message
                self.showToast(hint, isError: !success)
                if success {
                    self.portalLoginState = .expired("已注销校园网")
                }
                CampusNetworkClient.shared.fetchData()
            }
        }
    }

    public func openUnifiedSSO() {
        UnifiedLoginWebViewController.shared.showLoginWindow()
    }

    public func refreshAll() {
        guard !isRefreshing else { return }
        isRefreshing = true
        showToast("正在刷新校园数据...")

        CampusNetworkClient.shared.fetchData()
        ElectricityService.shared.fetchData { _ in }
        CampusCardService.shared.fetchData { _ in }
        if SettingsManager.shared.courseTableEnabled {
            CourseScheduleService.shared.syncSchedule { _ in }
        }
        AcademicService.shared.syncAll(silent: true) { _ in }
        if selectedSection == .studentPortrait {
            syncStudentPortrait()
        }
        if selectedSection == .emptyClassroom {
            emptyRoomRefreshToken &+= 1
        }
        if selectedSection == .ai4sModels {
            syncAI4SModels(forceSSO: false)
        }
        checkLoginValidity(showToastOnFinish: false)

        refreshClearTask?.cancel()
        let item = DispatchWorkItem { [weak self] in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isRefreshing = false
                self.syncAllSnapshots()
                self.showToast("校园数据已同步")
            }
        }
        refreshClearTask = item
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.4, execute: item)
    }

    public func toggleDesktopWidget() {
        DesktopWidgetController.shared.toggleWidget()
        widgetVisible = SettingsManager.shared.showDesktopWidget
        showToast(widgetVisible ? "已显示桌面液态玻璃小组件" : "已隐藏桌面小组件")
    }

    // MARK: - 各模块定制操作（刷新 / 云同步 / 导出 / 更新）

    private func handleExportResult(_ result: Result<String, Error>?) {
        guard let result = result else { return }
        switch result {
        case .success(let message):
            showToast(message)
        case .failure(let error):
            showToast(error.localizedDescription, isError: true)
        }
    }

    public func refreshCurrentUsageTab() {
        guard !isRefreshingUsage else { return }
        isRefreshingUsage = true
        switch usageTab {
        case 0:
            showToast("正在刷新校园网状态...")
            CampusNetworkClient.shared.fetchData()
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.0) { [weak self] in
                Task { @MainActor [weak self] in
                    guard let self = self else { return }
                    self.isRefreshingUsage = false
                    self.syncAllSnapshots()
                    self.showToast("校园网状态已刷新")
                }
            }
        case 1:
            showToast("正在刷新宿舍电费...")
            ElectricityService.shared.fetchData { [weak self] result in
                Task { @MainActor [weak self] in
                    guard let self = self else { return }
                    self.isRefreshingUsage = false
                    self.syncAllSnapshots()
                    switch result {
                    case .success(let data):
                        self.showToast("电费已更新：\(data.displayBalance)")
                    case .failure(let err):
                        self.showToast("电费刷新失败：\(err.localizedDescription)", isError: true)
                    }
                }
            }
        default:
            showToast("正在刷新一卡通流水...")
            CampusCardService.shared.fetchData { [weak self] result in
                Task { @MainActor [weak self] in
                    guard let self = self else { return }
                    self.isRefreshingUsage = false
                    self.syncAllSnapshots()
                    switch result {
                    case .success:
                        self.showToast("一卡通数据已更新")
                    case .failure(let err):
                        self.showToast("一卡通刷新失败：\(err.localizedDescription)", isError: true)
                    }
                }
            }
        }
    }

    public func exportCurrentUsageTab() {
        switch usageTab {
        case 0:
            let records = CampusHistoryManager.shared.getPastDaysFlowRecords(days: 365)
            handleExportResult(CampusDataExporter.exportFlowHistoryCSV(records: records, window: NSApp.keyWindow))
        case 1:
            let records = CampusHistoryManager.shared.getPastDaysElectricityRecords(days: 365)
            handleExportResult(CampusDataExporter.exportElectricityHistoryCSV(records: records, window: NSApp.keyWindow))
        default:
            CampusCardExportDialog.present(
                from: NSApp.keyWindow,
                transactions: campusCardData?.transactions ?? [],
                cardData: campusCardData
            )
        }
    }

    public func exportStudentPortrait() {
        guard let data = portraitData else {
            showToast("暂无可导出的综合画像数据", isError: true)
            return
        }
        handleExportResult(CampusDataExporter.exportStudentPortraitJSON(data: data, window: NSApp.keyWindow))
    }

    public func syncCourseSchedule() {
        guard !isSyncingCourse else { return }
        isSyncingCourse = true
        showToast("正在云同步课程表...")
        CourseScheduleService.shared.syncSchedule { [weak self] result in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isSyncingCourse = false
                self.syncAllSnapshots()
                switch result {
                case .success(let data):
                    if let wk = data.currentWeek() {
                        self.courseWeek = wk
                    }
                    self.showToast("课表已同步（\(data.lessons.count) 节）")
                case .failure(let err):
                    self.showToast("课表同步失败：\(err.localizedDescription)", isError: true)
                }
            }
        }
    }

    public func exportCourseSchedule() {
        guard let schedule = courseSchedule, !schedule.lessons.isEmpty else {
            showToast("暂无可导出的课程记录", isError: true)
            return
        }
        handleExportResult(CampusDataExporter.exportCourseScheduleICS(schedule: schedule, window: NSApp.keyWindow))
    }

    public func exportAcademicGrades() {
        guard let grades = academicSnapshot?.allGrades, !grades.isEmpty else {
            showToast("暂无可导出的成绩记录", isError: true)
            return
        }
        handleExportResult(CampusDataExporter.exportGradesCSV(grades: grades, window: NSApp.keyWindow))
    }

    public func exportAcademicExams() {
        guard let exams = academicSnapshot?.exams, !exams.isEmpty else {
            showToast("暂无可导出的考试安排", isError: true)
            return
        }
        handleExportResult(CampusDataExporter.exportExamsICS(exams: exams, window: NSApp.keyWindow))
    }

    public func refreshEmptyClassrooms() {
        guard !isRefreshingEmptyRooms else { return }
        isRefreshingEmptyRooms = true
        emptyRoomRefreshToken &+= 1
    }

    public func syncLibraryBorrows() {
        guard !isSyncingLibrary else { return }
        isSyncingLibrary = true
        showToast("正在云同步图书馆借阅...")
        LibraryBorrowManager.shared.syncWithRemote(forceSSO: false) { [weak self] result in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isSyncingLibrary = false
                self.syncAllSnapshots()
                switch result {
                case .success(let books):
                    self.showToast("已同步 \(books.count) 条借阅记录")
                case .failure(let err):
                    self.showToast("借阅同步失败：\(err.localizedDescription)", isError: true)
                }
            }
        }
    }

    public func checkForUpdates() {
        UpdateChecker.shared.checkForUpdates(manual: true)
        showToast("正在检查新版本...")
    }

    public func openServiceDiagnostics(allServices: Bool = false) {
        let services = allServices
            ? CampusDiagnosticServiceID.allCases
            : CampusDiagnosticServiceID.services(
                for: selectedSection,
                usageTab: usageTab,
                academicTab: academicTab
            )
        diagnosticsFocusServices = services
        diagnosticsScopeTitle = (allServices || selectedSection == .dashboard || selectedSection == .settings)
            ? "全部服务"
            : selectedSection.title
        showDiagnosticsSheet = true
    }

    /// 并发实时校验统一身份认证 (CAS)、校园网网关与自服务会话是否有效。
    public func checkLoginValidity(showToastOnFinish: Bool = false) {
        guard !isCheckingAuthValidity else { return }
        isCheckingAuthValidity = true
        casLoginState = .checking
        portalLoginState = .checking
        selfServiceLoginState = .checking

        let group = DispatchGroup()

        group.enter()
        CampusDiagnosticsRunner.shared.verifyCASLogin { [weak self] state, _, _ in
            Task { @MainActor [weak self] in
                self?.casLoginState = state
                group.leave()
            }
        }

        group.enter()
        PortalAuthService.shared.checkStatus { [weak self] status in
            Task { @MainActor [weak self] in
                self?.applyPortalStatus(status)
                group.leave()
            }
        }

        group.enter()
        CampusDiagnosticsRunner.shared.diagnose(.campusSelfService) { [weak self] res in
            Task { @MainActor [weak self] in
                switch res.status {
                case .healthy:
                    self?.selfServiceLoginState = .valid("会话有效")
                case .warning:
                    self?.selfServiceLoginState = .expired(res.summary)
                case .failed:
                    self?.selfServiceLoginState = .unreachable(res.summary)
                case .skipped:
                    self?.selfServiceLoginState = .notApplicable(res.summary)
                case .idle, .checking:
                    self?.selfServiceLoginState = .unknown
                }
                group.leave()
            }
        }

        group.notify(queue: .main) { [weak self] in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isCheckingAuthValidity = false
                self.lastAuthCheckTime = Date()
                if showToastOnFinish {
                    let isCasValid: Bool = {
                        if case .valid = self.casLoginState { return true }
                        return false
                    }()
                    let isPortalValid: Bool = {
                        if case .valid = self.portalLoginState { return true }
                        return false
                    }()
                    let summary = "CAS：\(self.casLoginState.shortLabel) · 网关：\(self.portalLoginState.shortLabel) · 自服务：\(self.selfServiceLoginState.shortLabel)"
                    self.showToast(summary, isError: !(isCasValid && isPortalValid))
                }
            }
        }
    }

    public func kickOnlineDevice(_ device: OnlineDeviceSession) {
        let sid = device.sessionId
        guard !kickingDeviceSessionIds.contains(sid) else { return }
        kickingDeviceSessionIds.insert(sid)
        showToast("正在强制下线 \(device.ip)...")
        CampusNetworkClient.shared.kickOnlineDevice(sessionId: sid) { [weak self] success, message in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.kickingDeviceSessionIds.remove(sid)
                self.syncAllSnapshots()
                self.showToast(message, isError: !success)
            }
        }
    }

    // MARK: - 统一导航入口

    public func navigate(to section: CampusMainSection) {
        selectedSection = section
        DispatchQueue.main.async {
            switch section {
            case .academic:
                AcademicService.shared.markAllGradesAsRead()
            case .dashboard, .historyStats, .studentPortrait, .courseSchedule, .emptyClassroom, .library, .ai4sModels, .settings:
                break // 全部 9 个模块已统一为原生 SwiftUI Liquid Glass 视图
            }
        }
    }

    public func openHistoryStats(mode: Int = 0) {
        if mode == 3 {
            openStudentPortrait()
            return
        }
        usageTab = max(0, min(2, mode))
        selectedSection = .historyStats
    }

    public func openStudentPortrait() {
        portraitData = StudentPortraitEatService.shared.latestData
        ai4sSnapshot = AI4SModelService.shared.latestSnapshot
        ai4sLastError = AI4SModelService.shared.lastErrorMessage
        selectedSection = .studentPortrait
    }

    public func syncStudentPortrait() {
        guard let tgc = SettingsManager.shared.casTgcCookie, !tgc.isEmpty else {
            openUnifiedSSO()
            return
        }
        guard !isSyncingPortrait else { return }
        isSyncingPortrait = true
        showToast("正在同步综合画像...")
        StudentPortraitEatService.shared.sync { [weak self] result in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isSyncingPortrait = false
                switch result {
                case .success(let data):
                    self.portraitData = data
                    self.showToast("综合画像已更新")
                case .failure(let error):
                    if (error as NSError).code == 401 {
                        self.openUnifiedSSO()
                    } else {
                        self.showToast("画像同步失败：\(error.localizedDescription)", isError: true)
                    }
                }
            }
        }
    }

    public func openCourseSchedule() {
        selectedSection = .courseSchedule
    }

    public func openAcademic(mode: Int = 0) {
        let clamped = max(0, min(3, mode))
        academicTab = clamped
        selectedSection = .academic
        if clamped == 0 {
            AcademicService.shared.markAllGradesAsRead()
        }
    }

    public func openEmptyClassroom(selectTomorrow: Bool = false) {
        emptyRoomSelectTomorrow = selectTomorrow
        emptyRoomDateMode = selectTomorrow ? 1 : 0
        emptyRoomDateString = selectTomorrow ? EmptyClassroomService.tomorrowDateString() : EmptyClassroomService.todayDateString()
        selectedSection = .emptyClassroom
    }

    public func syncAcademic() {
        guard !isSyncingAcademic else { return }
        isSyncingAcademic = true
        showToast("正在同步教务数据...")
        AcademicService.shared.syncAll(silent: false) { [weak self] result in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isSyncingAcademic = false
                self.syncAllSnapshots()
                switch result {
                case .success:
                    self.showToast("教务数据已同步")
                case .failure(let err):
                    self.showToast("教务同步失败：\(err.localizedDescription)", isError: true)
                }
            }
        }
    }

    public func openLibrary() {
        selectedSection = .library
    }

    public func openAI4SModels(tab: Int = 0) {
        ai4sTab = max(0, min(3, tab))
        ai4sSnapshot = AI4SModelService.shared.latestSnapshot
        selectedSection = .ai4sModels
    }

    public func syncAI4SModels(forceSSO: Bool = false) {
        guard !isSyncingAI4S else { return }
        isSyncingAI4S = true
        ai4sLastError = nil
        showToast("正在同步 AI4S 模型平台...")
        AI4SModelService.shared.syncDashboard(forceSSO: forceSSO) { [weak self] result in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.isSyncingAI4S = false
                self.syncAllSnapshots()
                switch result {
                case .success(let snap):
                    self.ai4sSnapshot = snap
                    self.ai4sLastError = nil
                    self.showToast("AI4S 已同步（\(snap.apiKeys.count) 个 Key · \(snap.allSelectableModelIds.count) 个模型）")
                case .failure(let error):
                    self.ai4sLastError = error.localizedDescription
                    if (error as NSError).code == 401 {
                        self.showToast("AI4S 会话或统一认证已过期，请重新登录统一身份认证", isError: true)
                    } else {
                        self.showToast("AI4S 同步失败：\(error.localizedDescription)", isError: true)
                    }
                }
            }
        }
    }

    public func openSettings() {
        selectedSection = .settings
    }
}
