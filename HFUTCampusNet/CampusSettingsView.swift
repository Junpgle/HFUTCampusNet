import SwiftUI
import AppKit

/// macOS 27 原生风格「偏好设置」视图：
/// 所有开关（Toggle）与选择器（Picker）即改即生效，去掉底部常驻通栏「保存设置」条。
@available(macOS 13.0, *)
public struct CampusSettingsView: View {
    @ObservedObject var store: CampusAppStore

    @State private var portalUsername: String = ""
    @State private var portalPassword: String = ""
    @State private var casPassword: String = ""
    @State private var autoLoginPortal: Bool = true
    @State private var gatewayStatus: String = "未检测"
    @State private var gatewayOnline: Bool? = nil

    @State private var courseTableEnabled: Bool = true
    @State private var courseStudentId: String = ""
    @State private var courseSemesterId: String = ""

    @State private var dormCampus: String = "宣城校区"
    @State private var dormBuilding: String = ""
    @State private var dormRoom: String = ""
    @State private var dormEndNumber: String = "11"
    @State private var electricityThreshold: String = "10"
    @State private var cardDailyBudget: String = "30"
    @State private var cardLowThreshold: String = "15"

    @State private var hideScoreInNotification: Bool = false
    @State private var menubarStyle: Int = 0
    @State private var refreshIntervalSec: Double = 300.0
    @State private var widgetPinToDesktop: Bool = true
    @State private var powerSaverEnabled: Bool = true
    @State private var powerSaverApplyOnAC: Bool = false
    @State private var hideSpeedOnBattery: Bool = false
    @State private var autoCheckUpdate: Bool = true
    @State private var showCredits: Bool = false

    @State private var aiAgentId: String = CampusAIEndpoint.defaultAgentID
    @State private var aiModelId: String = CampusAIEndpoint.defaultModelID
    @State private var isLoaded: Bool = false

    private let campusOptions = ["宣城校区", "合肥翡翠湖校区", "合肥屯溪路校区"]
    private let endOptions: [(String, String)] = [
        ("11", "南楼/南照明 (11)"),
        ("12", "南楼空调 (12)"),
        ("21", "北楼/北照明 (21)"),
        ("22", "北楼空调 (22)")
    ]

    public init(store: CampusAppStore) {
        self.store = store
    }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                ssoCard
                networkCard
                courseCard
                dormCard
                campusCardBudgetCard
                aiConfigCard
                appearanceAndRefreshCard
                powerAndUpdateCard
                aboutCard
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 20)
            .frame(maxWidth: 740)
            .frame(maxWidth: .infinity)
        }
        .onAppear {
            loadFromSettings()
            isLoaded = true
            checkGatewayStatus()
            store.checkLoginValidity(showToastOnFinish: false)
        }
        .onChange(of: autoLoginPortal) { val in guard isLoaded else { return }; SettingsManager.shared.autoLoginPortal = val }
        .onChange(of: courseTableEnabled) { val in guard isLoaded else { return }; SettingsManager.shared.courseTableEnabled = val }
        .onChange(of: dormCampus) { val in guard isLoaded else { return }; SettingsManager.shared.dormCampus = val; ElectricityService.shared.invalidateCacheIfDormChanged() }
        .onChange(of: dormEndNumber) { val in guard isLoaded else { return }; SettingsManager.shared.dormEndNumber = val; ElectricityService.shared.invalidateCacheIfDormChanged() }
        .onChange(of: hideScoreInNotification) { val in guard isLoaded else { return }; SettingsManager.shared.hideScoreInNotification = val }
        .onChange(of: menubarStyle) { val in
            guard isLoaded else { return }
            SettingsManager.shared.menubarStyle = val
            MenubarController.shared.applyDisplaySettingsChanged()
            store.syncAllSnapshots()
        }
        .onChange(of: refreshIntervalSec) { val in
            guard isLoaded else { return }
            CampusNetworkClient.shared.updateInterval(val)
        }
        .onChange(of: widgetPinToDesktop) { val in
            guard isLoaded else { return }
            SettingsManager.shared.widgetPinToDesktop = val
            DesktopWidgetController.shared.applyWindowLayerMode()
        }
        .onChange(of: powerSaverEnabled) { val in guard isLoaded else { return }; SettingsManager.shared.powerSaverEnabled = val }
        .onChange(of: powerSaverApplyOnAC) { val in guard isLoaded else { return }; SettingsManager.shared.powerSaverApplyOnAC = val }
        .onChange(of: hideSpeedOnBattery) { val in
            guard isLoaded else { return }
            SettingsManager.shared.hideSpeedOnBattery = val
            MenubarController.shared.applyDisplaySettingsChanged()
            store.syncAllSnapshots()
        }
        .onChange(of: autoCheckUpdate) { val in guard isLoaded else { return }; SettingsManager.shared.autoCheckUpdate = val }
    }

    // MARK: - 分组卡片

    private var ssoCard: some View {
        let checkTimeText: String? = store.lastAuthCheckTime.map { date in
            let f = DateFormatter()
            f.dateFormat = "HH:mm:ss"
            return "检测于 \(f.string(from: date))"
        }

        return VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 8) {
                        Text("统一身份认证")
                            .font(.system(size: 14, weight: .semibold))
                        authMiniBadge(label: nil, state: store.casLoginState)
                    }
                    Text("登录后自动联动课表、电费、校园卡与自服务")
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                }
                Spacer()
                Button {
                    store.checkLoginValidity(showToastOnFinish: true)
                    checkGatewayStatus()
                } label: {
                    HStack(spacing: 4) {
                        if store.isCheckingAuthValidity {
                            ProgressView().controlSize(.small)
                        } else {
                            Image(systemName: "arrow.clockwise")
                        }
                        Text(store.isCheckingAuthValidity ? "检测中" : "刷新状态")
                    }
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.regular)
                .disabled(store.isCheckingAuthValidity)

                Button {
                    store.openServiceDiagnostics(allServices: true)
                } label: {
                    Label("连接诊断", systemImage: "stethoscope")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.regular)

                Button {
                    CampusOnboardingWindowController.shared.showOnboarding()
                } label: {
                    Label("新手引导", systemImage: "wand.and.stars")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.regular)

                Button("统一认证登录") {
                    store.openUnifiedSSO()
                }
                .liquidGlassButton(prominent: true)
                .controlSize(.regular)
            }

            Divider().opacity(0.32)

            HStack(spacing: 8) {
                authMiniBadge(label: "统一认证 CAS", state: store.casLoginState)
                authMiniBadge(label: "校园网网关", state: store.portalLoginState)
                authMiniBadge(label: "自服务会话", state: store.selfServiceLoginState)
                Spacer()
                if let timeText = checkTimeText {
                    Text(timeText)
                        .font(.system(size: 11).monospacedDigit())
                        .foregroundStyle(.tertiary)
                }
            }
        }
        .padding(18)
        .liquidGlassCard(cornerRadius: 18)
    }

    private func authMiniBadge(label: String?, state: CampusAuthCheckState) -> some View {
        let tint: Color = {
            switch state {
            case .valid: return .green
            case .expired: return .orange
            case .unreachable: return .red
            case .checking: return .blue
            case .unknown, .notLoggedIn: return .secondary
            }
        }()

        return HStack(spacing: 5) {
            if case .checking = state {
                ProgressView().controlSize(.mini)
            } else {
                Circle().fill(tint).frame(width: 6, height: 6)
            }
            Text(label.map { "\($0)：\(state.shortLabel)" } ?? state.shortLabel)
                .font(.system(size: 11, weight: .medium))
                .foregroundStyle(tint)
                .lineLimit(1)
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 3)
        .background(tint.opacity(0.11), in: Capsule())
        .help(state.detailText)
    }

    private var networkCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("校园网网关与信息门户账号", systemImage: "wifi")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                HStack(spacing: 6) {
                    if let online = gatewayOnline {
                        Circle()
                            .fill(online ? Color.green : Color.orange)
                            .frame(width: 7, height: 7)
                    }
                    Text(gatewayStatus)
                        .font(.system(size: 11.5).monospacedDigit())
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            }

            Divider().opacity(0.35)

            formRow("学号 / 账号") {
                TextField("例如 2024xxxxxx", text: $portalUsername)
                    .textFieldStyle(.roundedBorder)
            }
            formRow("校园网密码") {
                SecureField("用于 172.18.3.3 网关自动认证", text: $portalPassword)
                    .textFieldStyle(.roundedBorder)
            }
            formRow("信息门户密码") {
                SecureField("用于统一身份认证 (CAS) 自动同步", text: $casPassword)
                    .textFieldStyle(.roundedBorder)
            }

            HStack(spacing: 8) {
                Toggle("连接校园网时自动登录网关", isOn: $autoLoginPortal)
                    .toggleStyle(.switch)
                    .font(.system(size: 12.5))
                Spacer()
                Button("自服务网页") {
                    if let url = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/dashboard") {
                        NSWorkspace.shared.open(url)
                    }
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
                Button("自服务授权") {
                    LoginWebViewController.shared.showLoginWindow()
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
                Button("注销网关") {
                    saveAccountFields()
                    store.logoutPortal()
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
                Button("保存并测试登录") {
                    saveAccountFields()
                    store.loginPortal()
                    DispatchQueue.main.asyncAfter(deadline: .now() + 1.8) {
                        checkGatewayStatus()
                    }
                }
                .liquidGlassButton(prominent: true)
                .controlSize(.small)
                .keyboardShortcut("s", modifiers: .command)
            }
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var courseCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("教务课表设置", systemImage: "calendar")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                Button("网页登录") {
                    CourseLoginWebViewController.shared.showLoginWindow()
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
                Button("保存并同步课表") {
                    saveCourseFields()
                    store.showToast("正在同步课表...")
                    CourseScheduleService.shared.syncSchedule { result in
                        DispatchQueue.main.async {
                            switch result {
                            case .success:
                                store.showToast("课表同步成功")
                            case .failure(let err):
                                store.showToast("课表同步失败：\(err.localizedDescription)", isError: true)
                            }
                        }
                    }
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
            }

            Divider().opacity(0.35)

            Toggle("启用教务课表自动同步与提醒", isOn: $courseTableEnabled)
                .toggleStyle(.switch)
                .font(.system(size: 12.5))

            formRow("教务学号 ID") {
                TextField("留空则在统一认证后自动识别", text: $courseStudentId)
                    .textFieldStyle(.roundedBorder)
            }
            formRow("学期 ID") {
                TextField("留空则自动匹配当前学期", text: $courseSemesterId)
                    .textFieldStyle(.roundedBorder)
            }
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var dormCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("宿舍电费配置", systemImage: "bolt.fill")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                Button("保存并查询电费") {
                    saveDormFields()
                    store.showToast("正在查询宿舍电费...")
                    ElectricityService.shared.fetchData { result in
                        DispatchQueue.main.async {
                            switch result {
                            case .success(let data):
                                store.showToast("电费已更新：\(data.displayBalance)")
                            case .failure(let err):
                                store.showToast("电费查询失败：\(err.localizedDescription)", isError: true)
                            }
                        }
                    }
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
            }

            Divider().opacity(0.35)

            formRow("校区") {
                Picker("", selection: $dormCampus) {
                    ForEach(campusOptions, id: \.self) { campus in
                        Text(campus).tag(campus)
                    }
                }
                .labelsHidden()
            }
            formRow("楼栋 / 房间号") {
                HStack(spacing: 10) {
                    TextField("楼栋，如 1", text: $dormBuilding)
                        .textFieldStyle(.roundedBorder)
                    TextField("房间号，如 212", text: $dormRoom)
                        .textFieldStyle(.roundedBorder)
                }
            }
            formRow("电表端口") {
                Picker("", selection: $dormEndNumber) {
                    ForEach(endOptions, id: \.0) { code, title in
                        Text(title).tag(code)
                    }
                }
                .labelsHidden()
            }
            formRow("低电费提醒 (元)") {
                TextField("10", text: $electricityThreshold)
                    .textFieldStyle(.roundedBorder)
                    .frame(width: 120)
            }
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var campusCardBudgetCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("一卡通预算与预警", systemImage: "creditcard")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                Button("应用预算") {
                    saveCardBudgetFields()
                    store.syncAllSnapshots()
                    store.showToast("已更新一卡通预算设置")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
            }

            Divider().opacity(0.35)

            formRow("日均消费预算 (元)") {
                TextField("30", text: $cardDailyBudget)
                    .textFieldStyle(.roundedBorder)
                    .frame(width: 120)
            }
            formRow("余额预警红线 (元)") {
                TextField("15", text: $cardLowThreshold)
                    .textFieldStyle(.roundedBorder)
                    .frame(width: 120)
            }
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var aiConfigCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("校园 AI 配置", systemImage: "sparkles")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                Button("应用配置") {
                    saveAIFields()
                    store.showToast("已保存校园 AI 配置")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
            }

            Divider().opacity(0.35)

            formRow("智能体 ID") {
                TextField(CampusAIEndpoint.defaultAgentID, text: $aiAgentId)
                    .textFieldStyle(.roundedBorder)
                    .font(.system(size: 12, design: .monospaced))
            }
            formRow("模型 ID") {
                TextField(CampusAIEndpoint.defaultModelID, text: $aiModelId)
                    .textFieldStyle(.roundedBorder)
                    .font(.system(size: 12, design: .monospaced))
            }
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var appearanceAndRefreshCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            Label("状态栏、桌面小组件与刷新", systemImage: "menubar.rectangle")
                .font(.system(size: 14, weight: .semibold))

            Divider().opacity(0.35)

            formRow("状态栏显示模式") {
                Picker("", selection: $menubarStyle) {
                    Text("智能轮播（流量与网速交替）").tag(0)
                    Text("仅显示校园网流量与余额").tag(1)
                    Text("仅显示实时下载与上传速度").tag(2)
                    Text("并排紧凑显示（流量 · 网速）").tag(3)
                }
                .labelsHidden()
            }

            formRow("数据刷新频率") {
                Picker("", selection: $refreshIntervalSec) {
                    Text("1 分钟").tag(60.0)
                    Text("3 分钟").tag(180.0)
                    Text("5 分钟（推荐）").tag(300.0)
                    Text("10 分钟").tag(600.0)
                    Text("30 分钟").tag(1800.0)
                }
                .labelsHidden()
                .frame(width: 180)
            }

            Toggle("显示桌面悬浮小组件", isOn: Binding(
                get: { store.widgetVisible },
                set: { newValue in
                    if newValue != store.widgetVisible {
                        store.toggleDesktopWidget()
                    }
                }
            ))
            .toggleStyle(.switch)

            Toggle("小组件嵌入桌面层（不遮挡窗口，F11 驻留）", isOn: $widgetPinToDesktop)
                .toggleStyle(.switch)
        }
        .font(.system(size: 12.5))
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var powerAndUpdateCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("通知、省电与更新", systemImage: "bell.badge")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                Button("检查更新") {
                    UpdateChecker.shared.checkForUpdates(manual: true)
                    store.showToast("正在检查新版本...")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
            }

            Divider().opacity(0.35)

            Toggle("成绩通知中隐藏具体分数", isOn: $hideScoreInNotification)
                .toggleStyle(.switch)
            Toggle("启用应用内省电措施（仅电池供电时生效）", isOn: $powerSaverEnabled)
                .toggleStyle(.switch)
            Toggle("插电时也应用省电措施", isOn: $powerSaverApplyOnAC)
                .toggleStyle(.switch)
            Toggle("使用电池时隐藏状态栏实时网速", isOn: $hideSpeedOnBattery)
                .toggleStyle(.switch)
            Toggle("启动后自动检查软件更新", isOn: $autoCheckUpdate)
                .toggleStyle(.switch)
        }
        .font(.system(size: 12.5))
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var aboutCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 14) {
                if let icon = NSApp.applicationIconImage {
                    Image(nsImage: icon)
                        .resizable()
                        .scaledToFit()
                        .frame(width: 44, height: 44)
                        .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                }
                VStack(alignment: .leading, spacing: 3) {
                    Text("HFUT 校园网与生活助手 · v\(UpdateChecker.shared.currentVersion)")
                        .font(.system(size: 14, weight: .semibold))
                    Text("专为合肥工业大学学子打造的原生校园效率伴侣 · MIT License")
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                }
                Spacer()
                Button("检查更新") {
                    store.checkForUpdates()
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
                Button("GitHub 仓库") {
                    if let url = URL(string: "https://github.com/Junpgle/HFUTCampusNet") {
                        NSWorkspace.shared.open(url)
                    }
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
            }

            DisclosureGroup("开源鸣谢", isExpanded: $showCredits) {
                VStack(alignment: .leading, spacing: 6) {
                    Text("• Chiu-xaH/HFUT-Schedule — 教务、CAS 统一认证与慧新生活协议参考")
                    Text("• elonzh/hfut — 合工大教务系统 (EAMS) 接口与会话机制参考")
                    Text("• drcom-generic — Dr.COM (172.18.3.3) 网关认证与重连思路参考")
                }
                .font(.system(size: 11.5))
                .foregroundStyle(.secondary)
                .padding(.top, 6)
            }
            .font(.system(size: 12, weight: .medium))
            .foregroundStyle(.secondary)
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    @ViewBuilder
    private func formRow<Content: View>(_ label: String, @ViewBuilder content: () -> Content) -> some View {
        HStack(spacing: 12) {
            Text(label)
                .font(.system(size: 12.5))
                .foregroundStyle(.secondary)
                .frame(width: 118, alignment: .trailing)
            content()
            Spacer(minLength: 0)
        }
    }

    // MARK: - 读取与保存

    private func loadFromSettings() {
        let s = SettingsManager.shared
        portalUsername = s.portalUsername
        portalPassword = s.portalPassword
        casPassword = s.casPassword
        autoLoginPortal = s.autoLoginPortal

        courseTableEnabled = s.courseTableEnabled
        courseStudentId = s.courseStudentId
        courseSemesterId = s.courseSemesterId

        if campusOptions.contains(s.dormCampus) {
            dormCampus = s.dormCampus
        } else if s.dormCampus.contains("屯溪路") {
            dormCampus = "合肥屯溪路校区"
        } else if s.dormCampus.contains("翡翠湖") || s.dormCampus.contains("合肥") {
            dormCampus = "合肥翡翠湖校区"
        } else {
            dormCampus = "宣城校区"
        }
        dormBuilding = s.dormBuilding
        dormRoom = s.dormRoom
        dormEndNumber = s.dormEndNumber
        electricityThreshold = String(format: "%.0f", s.electricityLowWarningThreshold)
        cardDailyBudget = String(format: "%.0f", s.campusCardDailyBudget)
        cardLowThreshold = String(format: "%.0f", s.campusCardLowWarningThreshold)

        hideScoreInNotification = s.hideScoreInNotification
        menubarStyle = s.menubarStyle
        refreshIntervalSec = s.refreshInterval
        widgetPinToDesktop = s.widgetPinToDesktop
        powerSaverEnabled = s.powerSaverEnabled
        powerSaverApplyOnAC = s.powerSaverApplyOnAC
        hideSpeedOnBattery = s.hideSpeedOnBattery
        autoCheckUpdate = s.autoCheckUpdate

        let defaults = UserDefaults.standard
        aiAgentId = defaults.string(forKey: "campus_ai_agent_id") ?? CampusAIEndpoint.defaultAgentID
        aiModelId = defaults.string(forKey: "campus_ai_model_id") ?? CampusAIEndpoint.defaultModelID
    }

    private func saveAccountFields() {
        let s = SettingsManager.shared
        s.portalUsername = portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        s.portalPassword = portalPassword
        s.casPassword = casPassword
    }

    private func saveCourseFields() {
        let s = SettingsManager.shared
        s.courseStudentId = courseStudentId.trimmingCharacters(in: .whitespacesAndNewlines)
        s.courseSemesterId = courseSemesterId.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private func saveDormFields() {
        let s = SettingsManager.shared
        let prev = (s.dormCampus, s.dormBuilding, s.dormRoom, s.dormEndNumber)
        s.dormCampus = dormCampus
        s.dormBuilding = dormBuilding.trimmingCharacters(in: .whitespacesAndNewlines)
        s.dormRoom = dormRoom.trimmingCharacters(in: .whitespacesAndNewlines)
        s.dormEndNumber = dormEndNumber
        if let val = Double(electricityThreshold.trimmingCharacters(in: .whitespacesAndNewlines)), val >= 0 {
            s.electricityLowWarningThreshold = val
        }
        if prev != (s.dormCampus, s.dormBuilding, s.dormRoom, s.dormEndNumber) {
            ElectricityService.shared.invalidateCacheIfDormChanged()
        }
    }

    private func saveCardBudgetFields() {
        let s = SettingsManager.shared
        if let b = Double(cardDailyBudget.trimmingCharacters(in: .whitespacesAndNewlines)), b > 0 {
            s.campusCardDailyBudget = b
        }
        if let t = Double(cardLowThreshold.trimmingCharacters(in: .whitespacesAndNewlines)), t >= 0 {
            s.campusCardLowWarningThreshold = t
        }
    }

    private func saveAIFields() {
        let defaults = UserDefaults.standard
        let trimmedAgent = aiAgentId.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedModel = aiModelId.trimmingCharacters(in: .whitespacesAndNewlines)
        defaults.set(trimmedAgent.isEmpty ? CampusAIEndpoint.defaultAgentID : trimmedAgent, forKey: "campus_ai_agent_id")
        defaults.set(trimmedModel.isEmpty ? CampusAIEndpoint.defaultModelID : trimmedModel, forKey: "campus_ai_model_id")
    }

    private func checkGatewayStatus() {
        PortalAuthService.shared.checkStatus { status in
            DispatchQueue.main.async {
                switch status {
                case .online(let uid, let ip, _, let fee, _):
                    self.gatewayOnline = true
                    let feePart = fee >= 0 ? " · 余额 \(String(format: "%.2f", fee)) 元" : ""
                    let ipPart = ip.isEmpty ? "" : " · \(ip)"
                    self.gatewayStatus = "已在线 (\(uid)\(ipPart)\(feePart))"
                case .offline(let reason):
                    self.gatewayOnline = false
                    self.gatewayStatus = "未认证：\(reason)"
                case .notInCampusNet:
                    self.gatewayOnline = false
                    self.gatewayStatus = "未连接校园网"
                }
            }
        }
    }
}
