import SwiftUI
import AppKit

/// macOS 27 原生风格「偏好设置」视图：
/// 所有开关（Toggle）与选择器（Picker）即改即生效，去掉底部常驻通栏「保存设置」条。
@available(macOS 13.0, *)
public struct CampusSettingsView: View {
    @ObservedObject var store: CampusAppStore

    @State private var portalUsername: String = ""
    @State private var editedPortalPassword = false
    @State private var editedCasPassword = false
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

    @State private var cdtAuthToken: String = ""
    @State private var cdtAccountName: String = "校园一卡通"
    @State private var cdtAutoSyncCardBills: Bool = false
    @State private var cdtSyncBalanceSnapshot: Bool = true
    @State private var cdtLastSyncSummary: String = ""
    @State private var cdtStatusMessage: String = ""
    @State private var cdtStatusSuccess: Bool? = nil
    @State private var cdtIsTesting: Bool = false

    @State private var hideScoreInNotification: Bool = false
    @State private var menubarStyle: Int = 0
    @State private var showAI4SMenubarItem: Bool = true
    @State private var ai4sMenubarStyle: Int = 0
    @State private var widgetPinToDesktop: Bool = true
    @State private var powerSaverEnabled: Bool = true
    @State private var powerSaverApplyOnAC: Bool = false
    @State private var hideSpeedOnBattery: Bool = false
    @State private var autoCheckUpdate: Bool = true
    @State private var showCredits: Bool = false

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
                WebVPNNotice(isAI4S: false)
                ssoCard
                    .campusStaggeredAppear(index: 0, yOffset: 8)
                networkCard
                    .campusStaggeredAppear(index: 1, yOffset: 8)
                WebVPNCard()
                courseCard
                    .campusStaggeredAppear(index: 2, yOffset: 8)
                dormCard
                    .campusStaggeredAppear(index: 3, yOffset: 8)
                campusCardBudgetCard
                    .campusStaggeredAppear(index: 4, yOffset: 8)
                countDownTodoSyncCard
                    .campusStaggeredAppear(index: 5, yOffset: 8)
                appearanceAndRefreshCard
                    .campusStaggeredAppear(index: 6, yOffset: 8)
                RefreshIntervalsCard()
                powerAndUpdateCard
                    .campusStaggeredAppear(index: 7, yOffset: 8)
                aboutCard
                    .campusStaggeredAppear(index: 8, yOffset: 8)
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 20)
            .frame(maxWidth: 740)
            .frame(maxWidth: .infinity)
        }
        .onAppear {
            isLoaded = false
            loadFromSettings()
            isLoaded = true
            checkGatewayStatus()
            store.checkLoginValidity(showToastOnFinish: false)
        }
        .onChange(of: autoLoginPortal) { val in guard isLoaded else { return }; SettingsManager.shared.autoLoginPortal = val }
        .onChange(of: courseTableEnabled) { val in
            guard isLoaded else { return }
            SettingsManager.shared.courseTableEnabled = val
            NotificationCenter.default.post(name: .courseScheduleDidUpdate, object: nil)
        }
        .onChange(of: dormCampus) { val in guard isLoaded else { return }; SettingsManager.shared.dormCampus = val; ElectricityService.shared.invalidateCacheIfDormChanged() }
        .onChange(of: dormEndNumber) { val in guard isLoaded else { return }; SettingsManager.shared.dormEndNumber = val; ElectricityService.shared.invalidateCacheIfDormChanged() }
        .onChange(of: hideScoreInNotification) { val in guard isLoaded else { return }; SettingsManager.shared.hideScoreInNotification = val }
        .onChange(of: menubarStyle) { val in
            guard isLoaded else { return }
            SettingsManager.shared.menubarStyle = val
            MenubarController.shared.applyDisplaySettingsChanged()
            store.syncAllSnapshots()
        }
        .onChange(of: showAI4SMenubarItem) { val in
            guard isLoaded else { return }
            SettingsManager.shared.showAI4SMenubarItem = val
            MenubarController.shared.applyDisplaySettingsChanged()
        }
        .onChange(of: ai4sMenubarStyle) { val in
            guard isLoaded else { return }
            SettingsManager.shared.ai4sMenubarStyle = val
            MenubarController.shared.applyDisplaySettingsChanged()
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
        .onChange(of: cdtAutoSyncCardBills) { val in guard isLoaded else { return }; SettingsManager.shared.cdtAutoSyncCardBills = val }
        .onChange(of: cdtSyncBalanceSnapshot) { val in guard isLoaded else { return }; SettingsManager.shared.cdtSyncBalanceSnapshot = val }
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

                Button(store.isUnifiedSSOAuthenticated ? "统一身份已认证" : "统一认证登录") {
                    store.openUnifiedSSO()
                }
                .liquidGlassButton(prominent: !store.isUnifiedSSOAuthenticated)
                .controlSize(.regular)
                .disabled(store.isUnifiedSSOAuthenticated)
                .help(store.isUnifiedSSOAuthenticated ? "统一身份认证会话有效，无需重复登录" : "打开统一身份认证登录窗口")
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
            case .unknown, .notLoggedIn, .notApplicable: return .secondary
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
                Button("仅保存") {
                    saveAccountFields()
                    store.showToast("账号设置已保存")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
                .disabled(portalUsername.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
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
                TextField("例如 2024xxxxxx", text: Binding(get: { portalUsername }, set: { value in
                    if value.trimmingCharacters(in: .whitespacesAndNewlines) != portalUsername.trimmingCharacters(in: .whitespacesAndNewlines) {
                        portalPassword = ""
                        casPassword = ""
                        editedPortalPassword = false
                        editedCasPassword = false
                    }
                    portalUsername = value
                }))
                    .textFieldStyle(.roundedBorder)
            }
            formRow("校园网密码") {
                SecureField("用于 172.18.3.3 网关自动认证", text: Binding(
                    get: { portalPassword }, set: { portalPassword = $0; editedPortalPassword = true }))
                    .textFieldStyle(.roundedBorder)
            }
            formRow("信息门户密码") {
                SecureField("用于统一身份认证 (CAS) 自动同步", text: Binding(
                    get: { casPassword }, set: { casPassword = $0; editedCasPassword = true }))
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

    private var countDownTodoSyncCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("CountDownTodo 账单云同步", systemImage: "icloud.and.arrow.up")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                Button {
                    testCountDownTodoConnection()
                } label: {
                    HStack(spacing: 4) {
                        if cdtIsTesting {
                            ProgressView().controlSize(.small)
                        }
                        Text(cdtIsTesting ? "测试中" : "测试连接")
                    }
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
                .disabled(cdtIsTesting)

                Button("保存配置") {
                    saveCountDownTodoFields()
                    store.showToast("已保存 CountDownTodo 云同步配置")
                }
                .liquidGlassButton(prominent: false)
                .controlSize(.small)
            }

            Divider().opacity(0.35)

            formRow("同步 Token") {
                SecureField("粘贴 cdt_mcp_...（记账读写 Token）", text: $cdtAuthToken)
                    .textFieldStyle(.roundedBorder)
            }
            formRow("记账账户名") {
                TextField("校园一卡通", text: $cdtAccountName)
                    .textFieldStyle(.roundedBorder)
                    .frame(width: 200)
            }

            Toggle("刷新一卡通流水后自动增量云同步", isOn: $cdtAutoSyncCardBills)
                .toggleStyle(.switch)
            Toggle("同步时更新 CountDownTodo 账户余额快照", isOn: $cdtSyncBalanceSnapshot)
                .toggleStyle(.switch)

            Text("在 CountDownTodo「设置 → 云端 MCP」创建读写 Token（关闭只读并勾选「个人记账」），按订单号自动幂等去重。")
                .font(.system(size: 11.5))
                .foregroundStyle(.secondary)

            if !cdtStatusMessage.isEmpty {
                Text(cdtStatusMessage)
                    .font(.system(size: 11.5, weight: .medium))
                    .foregroundStyle(cdtStatusSuccess == true ? Color.green : Color.orange)
            } else if !cdtLastSyncSummary.isEmpty {
                Text("上次同步：\(cdtLastSyncSummary)")
                    .font(.system(size: 11.5))
                    .foregroundStyle(.secondary)
            }
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }

    private var appearanceAndRefreshCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            Label("状态栏与桌面小组件", systemImage: "menubar.rectangle")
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

            Toggle("状态栏标题联动显示 AI4S 额度", isOn: $showAI4SMenubarItem)
                .toggleStyle(.switch)

            if showAI4SMenubarItem {
                formRow("AI4S 显示样式") {
                    Picker("", selection: $ai4sMenubarStyle) {
                        Text("余量（100M）").tag(0)
                        Text("已用/限额（0/100M）").tag(1)
                        Text("剩余百分比（100%）").tag(2)
                    }
                    .labelsHidden()
                }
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
            Toggle("启用应用内省电模式", isOn: $powerSaverEnabled)
                .toggleStyle(.switch)
            Toggle("插电时也应用省电措施", isOn: $powerSaverApplyOnAC)
                .toggleStyle(.switch)
            Toggle("省电模式下隐藏实时网速并暂停采样", isOn: $hideSpeedOnBattery)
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
        editedPortalPassword = false
        editedCasPassword = false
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

        cdtAuthToken = s.cdtAuthToken
        cdtAccountName = s.cdtAccountName
        cdtAutoSyncCardBills = s.cdtAutoSyncCardBills
        cdtSyncBalanceSnapshot = s.cdtSyncBalanceSnapshot
        cdtLastSyncSummary = s.cdtLastSyncSummary

        hideScoreInNotification = s.hideScoreInNotification
        menubarStyle = s.menubarStyle
        showAI4SMenubarItem = s.showAI4SMenubarItem
        ai4sMenubarStyle = s.ai4sMenubarStyle
        widgetPinToDesktop = s.widgetPinToDesktop
        powerSaverEnabled = s.powerSaverEnabled
        powerSaverApplyOnAC = s.powerSaverApplyOnAC
        hideSpeedOnBattery = s.hideSpeedOnBattery
        autoCheckUpdate = s.autoCheckUpdate
    }

    private func saveAccountFields() {
        let s = SettingsManager.shared
        let prevUsername = s.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let prevStudentId = s.courseStudentId.trimmingCharacters(in: .whitespacesAndNewlines)
        let newUsername = portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        s.portalUsername = newUsername
        if editedPortalPassword || newUsername != prevUsername { s.portalPassword = portalPassword }
        if editedCasPassword || newUsername != prevUsername { s.casPassword = casPassword }
        editedPortalPassword = false
        editedCasPassword = false
        portalPassword = s.portalPassword
        casPassword = s.casPassword
        if newUsername != prevUsername {
            SettingsWindowController.shared.handleExternalAccountSwitch(
                previousUsername: prevUsername,
                previousStudentID: prevStudentId,
                preserveCourseStudentID: false,
                preserveUnifiedLoginSession: false,
                preservePortalPassword: true,
                preserveCasPassword: true
            )
            courseStudentId = s.courseStudentId
            courseSemesterId = s.courseSemesterId
        }
    }

    private func saveCourseFields() {
        let s = SettingsManager.shared
        let prevStudentId = s.courseStudentId.trimmingCharacters(in: .whitespacesAndNewlines)
        let prevSemesterId = s.courseSemesterId.trimmingCharacters(in: .whitespacesAndNewlines)
        let newStudentId = courseStudentId.trimmingCharacters(in: .whitespacesAndNewlines)
        let newSemesterId = courseSemesterId.trimmingCharacters(in: .whitespacesAndNewlines)
        s.courseStudentId = newStudentId
        s.courseSemesterId = newSemesterId
        s.courseSemesterIdManuallySelected = !newSemesterId.isEmpty
        if newStudentId != prevStudentId || newSemesterId != prevSemesterId {
            CourseScheduleService.shared.clearSchedule()
            AcademicService.shared.clearCache()
        }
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

    private func saveCountDownTodoFields() {
        let s = SettingsManager.shared
        s.cdtAuthToken = cdtAuthToken.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedAccount = cdtAccountName.trimmingCharacters(in: .whitespacesAndNewlines)
        s.cdtAccountName = trimmedAccount.isEmpty ? CountDownTodoBillMapper.defaultAccountName : trimmedAccount
        cdtAccountName = s.cdtAccountName
        s.cdtAutoSyncCardBills = cdtAutoSyncCardBills
        s.cdtSyncBalanceSnapshot = cdtSyncBalanceSnapshot
    }

    private func testCountDownTodoConnection() {
        saveCountDownTodoFields()
        cdtIsTesting = true
        cdtStatusMessage = ""
        cdtStatusSuccess = nil

        CountDownTodoSyncService.shared.testConnection(
            token: cdtAuthToken
        ) { result in
            cdtIsTesting = false
            switch result {
            case .success(let status):
                cdtStatusSuccess = true
                let accountHint: String
                if let matched = status.matchedAccountName, !matched.isEmpty {
                    accountHint = " · 已匹配账户「\(matched)」"
                } else {
                    accountHint = " · 首次同步将自动创建「\(cdtAccountName)」"
                }
                cdtStatusMessage = "连接成功：\(status.username)\(accountHint)"
            case .failure(let error):
                cdtStatusSuccess = false
                cdtStatusMessage = "连接失败：\(error.localizedDescription)"
            }
        }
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

@available(macOS 13.0, *)
private struct RefreshIntervalsCard: View {
    @AppStorage(AdaptiveRefresh.key) private var adaptiveEnabled = true
    @State private var boostSummary = CampusNetworkClient.shared.boostSummary
    @State private var preset = RefreshPreset.current
    @State private var intervals = Self.readIntervals()

    private static func readIntervals() -> [RefreshFeature: [Int]] {
        Dictionary(uniqueKeysWithValues: RefreshFeature.allCases.map { ($0, [$0.seconds(false), $0.seconds(true)]) })
    }
    @State private var saving = PowerSaver.savingActive(onBattery: SettingsManager.isOnBatteryPower())

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("数据刷新频率", systemImage: "arrow.clockwise")
                    .font(.system(size: 14, weight: .semibold))
                Spacer()
                Text(saving ? "当前使用省电频率" : "当前使用常规频率").foregroundColor(.secondary)
            }
            HStack {
                Text("刷新预设")
                Picker("刷新预设", selection: Binding<RefreshPreset?>(
                    get: { preset },
                    set: { value in
                        if let value { value.apply() } else { RefreshPreset.restoreCustom() }
                    }
                )) {
                    ForEach(RefreshPreset.allCases, id: \.self) { item in
                        Text(item.rawValue).tag(Optional(item))
                    }
                    Text("自定义").tag(nil as RefreshPreset?)
                        .disabled(!RefreshPreset.canRestore && preset != nil)
                }
                .labelsHidden()
                .pickerStyle(.segmented)
            }
            Toggle("校园网或 AI4S 使用频繁时自动加快刷新", isOn: $adaptiveEnabled)
                .toggleStyle(.switch)
                .onChange(of: adaptiveEnabled) { _ in
                    NotificationCenter.default.post(name: .powerModeConfigDidChange, object: nil)
                }
                .onReceive(NotificationCenter.default.publisher(for: .adaptiveRefreshChanged)) { _ in
                    boostSummary = CampusNetworkClient.shared.boostSummary
                }
            if adaptiveEnabled {
                Text(boostSummary.isEmpty ? "按表中频率刷新。校内检测网络活动，校外 AI4S 可通过 WebVPN 刷新。" : "正在加快刷新 · " + boostSummary)
                    .foregroundColor(boostSummary.isEmpty ? Color.secondary : Color.accentColor)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Text("切换预设会同时更新两列。单独调整任意一项即可自定义，切换后可选「自定义」恢复上次配置。")
                .foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
            Divider()
            HStack {
                Text("功能")
                Spacer()
                Text("常规").frame(width: 128)
                Text("省电").frame(width: 128)
            }.font(.headline)
            ForEach(RefreshFeature.allCases, id: \.self) { feature in
                HStack {
                    Text(feature.title)
                    Spacer()
                    IntervalPicker(feature: feature, saving: false, seconds: intervals[feature]?[0] ?? feature.seconds(false))
                    IntervalPicker(feature: feature, saving: true, seconds: intervals[feature]?[1] ?? feature.seconds(true))
                }
            }
            Divider()
            Text("选择后立即生效。按需刷新保留原有同步方式。课表需先启用，账单云同步跟随一卡通刷新。省电模式下若隐藏网速，网速采样将暂停。")
                .foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
        }
        .font(.system(size: 12.5))
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
        .onReceive(NotificationCenter.default.publisher(for: .powerModeConfigDidChange)) { _ in
            updateMode()
            preset = RefreshPreset.current
            intervals = Self.readIntervals()
        }
        .onReceive(NotificationCenter.default.publisher(for: .powerSourceDidChange)) { _ in updateMode() }
    }

    private func updateMode() {
        saving = PowerSaver.savingActive(onBattery: SettingsManager.isOnBatteryPower())
    }
}

private struct IntervalPicker: View {
    let feature: RefreshFeature
    let saving: Bool
    let seconds: Int

    var body: some View {
        Picker(feature.title + (saving ? "省电" : "常规"), selection: Binding(
            get: { seconds }, set: { feature.setSeconds($0, saving: saving) }
        )) {
            ForEach(Array(Set(feature.options + [seconds])).sorted(), id: \.self) { value in
                Text(label(value)).tag(value)
            }
        }
        .labelsHidden()
        .frame(width: 128)
    }

    private func label(_ value: Int) -> String {
        if value == 0 { return "按需刷新" }
        if value % 3600 == 0 { return "\(value / 3600) 小时" }
        if value % 60 == 0 { return "\(value / 60) 分钟" }
        return "\(value) 秒"
    }
}

@available(macOS 13.0, *)
private struct WebVPNCard: View {
    @ObservedObject private var query = WebVPNQuery.shared
    @State private var input = ""
    private let services = [
        ("AI4S", AI4SModelService.webModelsURL.absoluteString),
        ("校园门户", "https://one.hfut.edu.cn/"),
        ("教务系统", "http://jxglstu.hfut.edu.cn/eams5-student/"),
        ("图书馆", "https://lib.hfut.edu.cn/"),
        ("校园网自服务", "https://xywzz.hfut.edu.cn:8443/Self/dashboard"),
        ("软件正版化", "http://ms.hfut.edu.cn/"),
        ("知网", "https://www.cnki.net/")
    ]

    var body: some View {
        let output = WebVPN.convert(input)
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Label("校外访问 · WebVPN", systemImage: "globe").font(.headline)
                Spacer()
                if query.hasSession {
                    Label("已登录", systemImage: "checkmark.circle.fill")
                        .font(.caption).foregroundStyle(.green)
                    Button("清除会话") { WebVPNWindow.shared.clear() }
                } else {
                    Button("登录 WebVPN") { WebVPNWindow.shared.open(WebVPN.login) }
                        .liquidGlassButton(prominent: true)
                }
            }
            if query.hasSession {
                HStack {
                    TextField("输入完整校内网址或 WebVPN 链接", text: $input)
                        .textFieldStyle(.roundedBorder)
                    Menu("常用服务") {
                        ForEach(services, id: \.0) { item in
                            Button(item.0) { input = item.1 }
                        }
                    }.fixedSize()
                }
                if let output {
                    Text(output.absoluteString).font(.caption).textSelection(.enabled)
                        .fixedSize(horizontal: false, vertical: true)
                    HStack {
                        Button("复制链接") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(output.absoluteString, forType: .string)
                        }
                        Button(output.host == WebVPN.gateway ? "通过 WebVPN 打开" : "打开原网址") {
                            if output.host == WebVPN.gateway { WebVPNWindow.shared.open(output) }
                            else { NSWorkspace.shared.open(output) }
                        }.liquidGlassButton(prominent: true)
                    }
                } else if !input.isEmpty {
                    Text("请输入完整的 HTTP 或 HTTPS 网址，或有效的工大 WebVPN 链接。").font(.caption)
                }
            }
        }
        .onChange(of: query.hasSession) { valid in
            if valid { CampusAppStore.shared.showToast("WebVPN 已登录") }
            else { input = "" }
        }
        .onReceive(Timer.publish(every: 30, on: .main, in: .common).autoconnect()) { _ in
            query.checkExpiry()
        }
        .padding(18)
        .contentCardSurface(cornerRadius: 16)
    }
}
