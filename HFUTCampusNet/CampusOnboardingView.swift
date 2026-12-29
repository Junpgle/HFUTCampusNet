import Foundation
import AppKit
import SwiftUI

/// 新手引导步骤模型（macOS Setup Assistant 风格，一页专注一项配置）。
public enum OnboardingStep: Int, CaseIterable, Hashable {
    case welcome = 0
    case campusNetwork
    case casAuth
    case dormElectricity
    case preferences
    case finish

    public var title: String {
        switch self {
        case .welcome: return "欢迎使用 HFUT 校园网助手"
        case .campusNetwork: return "连接校园网"
        case .casAuth: return "统一身份认证 (CAS)"
        case .dormElectricity: return "宿舍电费与校区"
        case .preferences: return "个性化偏好"
        case .finish: return "一切准备就绪"
        }
    }

    public var subtitle: String {
        switch self {
        case .welcome: return "一站式管理校园网、课表、成绩、电费、空教室与图书馆"
        case .campusNetwork: return "填写学号与校园网密码，连入校园网时自动登录网关"
        case .casAuth: return "用于同步课程表、成绩单、排考、一卡通与综合画像"
        case .dormElectricity: return "绑定宿舍房间后可实时监测电费余额，并自动匹配空教室校区"
        case .preferences: return "按你的日常习惯定制提醒与省电策略，随时可在偏好设置修改"
        case .finish: return "配置已保存，点击下方按钮立即开始同步校园服务"
        }
    }

    public var symbolName: String {
        switch self {
        case .welcome: return "sparkles"
        case .campusNetwork: return "wifi"
        case .casAuth: return "person.badge.key.fill"
        case .dormElectricity: return "bolt.fill"
        case .preferences: return "slider.horizontal.3"
        case .finish: return "checkmark"
        }
    }

    public var accentColor: Color {
        switch self {
        case .welcome: return .blue
        case .campusNetwork: return .blue
        case .casAuth: return .indigo
        case .dormElectricity: return .orange
        case .preferences: return .teal
        case .finish: return .green
        }
    }

    public var isSkippable: Bool {
        switch self {
        case .campusNetwork, .casAuth, .dormElectricity:
            return true
        case .welcome, .preferences, .finish:
            return false
        }
    }
}

/// 苹果 macOS 安装助理风格的新手引导窗口控制器。
public final class CampusOnboardingWindowController: NSWindowController, NSWindowDelegate {
    public static let shared = CampusOnboardingWindowController()

    private init() {
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 680, height: 560),
            styleMask: [.titled, .closable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.title = "欢迎使用 HFUT 校园网助手"
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.isMovableByWindowBackground = true
        window.isReleasedWhenClosed = false
        window.standardWindowButton(.miniaturizeButton)?.isHidden = true
        window.standardWindowButton(.zoomButton)?.isHidden = true
        window.center()

        super.init(window: window)
        window.delegate = self
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) has not been implemented")
    }

    public func showOnboarding(startAt step: OnboardingStep = .welcome) {
        if #available(macOS 13.0, *) {
            let root = CampusOnboardingView(initialStep: step) { [weak self] openMain in
                self?.window?.close()
                if openMain {
                    CampusMainWindowController.shared.show(section: .dashboard)
                }
            }
            window?.contentViewController = NSHostingController(rootView: root)
            window?.center()
            NSApp.activate(ignoringOtherApps: true)
            window?.makeKeyAndOrderFront(nil)
        } else {
            CampusMainWindowController.shared.showSettings()
        }
    }
}

// MARK: - 主引导视图

@available(macOS 13.0, *)
struct CampusOnboardingView: View {
    let onDismiss: (Bool) -> Void

    @State private var currentStep: OnboardingStep
    @State private var direction: Int = 1
    @State private var animateIn: Bool = false
    @State private var pulseRing: Bool = false

    // 表单状态
    @State private var portalUsername: String = ""
    @State private var portalPassword: String = ""
    @State private var casPassword: String = ""
    @State private var autoLoginPortal: Bool = true

    @State private var dormCampus: String = "宣城校区"
    @State private var dormBuilding: String = ""
    @State private var dormRoom: String = ""
    @State private var dormEndNumber: String = "11"
    @State private var electricityThreshold: String = "10"

    @State private var courseTableEnabled: Bool = true
    @State private var hideScoreInNotification: Bool = false
    @State private var powerSaverEnabled: Bool = true
    @State private var autoCheckUpdate: Bool = true
    @State private var showDesktopWidget: Bool = true

    // 测试状态
    @State private var isTestingPortal: Bool = false
    @State private var portalTestMessage: String? = nil
    @State private var portalTestSuccess: Bool = false

    @State private var isTestingElectricity: Bool = false
    @State private var electricityTestMessage: String? = nil
    @State private var electricityTestSuccess: Bool = false

    @State private var hasCasCookie: Bool = false

    private let campusOptions = ["宣城校区", "合肥翡翠湖校区", "合肥屯溪路校区"]
    private let endOptions: [(String, String)] = [
        ("11", "南楼/南照明 (11)"),
        ("12", "南楼空调 (12)"),
        ("21", "北楼/北照明 (21)"),
        ("22", "北楼空调 (22)")
    ]

    init(initialStep: OnboardingStep = .welcome, onDismiss: @escaping (Bool) -> Void) {
        self._currentStep = State(initialValue: initialStep)
        self.onDismiss = onDismiss
    }

    var body: some View {
        ZStack {
            ambientBackdrop

            VStack(spacing: 0) {
                // 主页面容器（带方向性缩放滑动切换动画）
                ZStack {
                    pageContent(for: currentStep)
                        .id(currentStep)
                        .transition(pageTransition)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .padding(.horizontal, 42)
                .padding(.top, 28)
                .padding(.bottom, 16)
                .clipped()

                Divider().opacity(0.32)

                footerBar
                    .padding(.horizontal, 28)
                    .padding(.vertical, 16)
            }
        }
        .frame(width: 680, height: 560)
        .onAppear {
            loadFromSettings()
            triggerEntranceAnimation()
        }
        .onChange(of: currentStep) { _ in
            hasCasCookie = !(SettingsManager.shared.casTgcCookie ?? "").isEmpty
            triggerEntranceAnimation()
        }
    }

    // MARK: - 动态氛围背景

    private var ambientBackdrop: some View {
        ZStack {
            Color(nsColor: .windowBackgroundColor)

            RadialGradient(
                colors: [currentStep.accentColor.opacity(0.14), Color.clear],
                center: .top,
                startRadius: 20,
                endRadius: 360
            )
            .offset(y: -80)

            RadialGradient(
                colors: [currentStep.accentColor.opacity(0.08), Color.clear],
                center: .bottomTrailing,
                startRadius: 10,
                endRadius: 300
            )
        }
        .ignoresSafeArea()
        .animation(.easeInOut(duration: 0.55), value: currentStep)
    }

    private var pageTransition: AnyTransition {
        let insertionEdge: Edge = direction >= 0 ? .trailing : .leading
        let removalEdge: Edge = direction >= 0 ? .leading : .trailing
        return .asymmetric(
            insertion: .move(edge: insertionEdge)
                .combined(with: .opacity)
                .combined(with: .scale(scale: 0.97)),
            removal: .move(edge: removalEdge)
                .combined(with: .opacity)
                .combined(with: .scale(scale: 0.97))
        )
    }

    // MARK: - 页面路由

    @ViewBuilder
    private func pageContent(for step: OnboardingStep) -> some View {
        switch step {
        case .welcome:
            welcomePage
        case .campusNetwork:
            campusNetworkPage
        case .casAuth:
            casAuthPage
        case .dormElectricity:
            dormElectricityPage
        case .preferences:
            preferencesPage
        case .finish:
            finishPage
        }
    }

    // MARK: - Page 0: 欢迎页

    private var welcomePage: some View {
        VStack(spacing: 22) {
            ZStack {
                Circle()
                    .fill(Color.blue.opacity(0.14))
                    .frame(width: 112, height: 112)
                    .scaleEffect(pulseRing ? 1.14 : 0.92)
                    .opacity(pulseRing ? 0.25 : 0.6)
                    .animation(
                        .easeInOut(duration: 2.2).repeatForever(autoreverses: true),
                        value: pulseRing
                    )

                Image(nsImage: NSApp.applicationIconImage)
                    .resizable()
                    .scaledToFit()
                    .frame(width: 84, height: 84)
                    .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
                    .shadow(color: Color.black.opacity(0.16), radius: 14, y: 6)
            }
            .scaleEffect(animateIn ? 1.0 : 0.86)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.5, dampingFraction: 0.78), value: animateIn)

            VStack(spacing: 7) {
                Text(OnboardingStep.welcome.title)
                    .font(.system(size: 26, weight: .bold))
                    .foregroundStyle(.primary)
                Text(OnboardingStep.welcome.subtitle)
                    .font(.system(size: 13.5))
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)
            }
            .offset(y: animateIn ? 0 : 12)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.48, dampingFraction: 0.84).delay(0.06), value: animateIn)

            VStack(spacing: 14) {
                featureRow(
                    symbol: "wifi",
                    color: .blue,
                    title: "校园网与流量监控",
                    description: "自动完成网关认证，实时掌握流量与余额",
                    delay: 0.12
                )
                featureRow(
                    symbol: "calendar",
                    color: .indigo,
                    title: "课表、成绩与排考",
                    description: "统一身份认证后自动同步全学期教务数据",
                    delay: 0.18
                )
                featureRow(
                    symbol: "bolt.fill",
                    color: .orange,
                    title: "电费、一卡通与自习室",
                    description: "低余额预警、账单导出与空教室推荐",
                    delay: 0.24
                )
            }
            .padding(20)
            .frame(maxWidth: .infinity, alignment: .leading)
            .liquidGlassCard(cornerRadius: 20)
            .offset(y: animateIn ? 0 : 16)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.5, dampingFraction: 0.86).delay(0.10), value: animateIn)
        }
    }

    private func featureRow(
        symbol: String,
        color: Color,
        title: String,
        description: String,
        delay: Double
    ) -> some View {
        HStack(spacing: 14) {
            ZStack {
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .fill(color.opacity(0.15))
                    .frame(width: 36, height: 36)
                Image(systemName: symbol)
                    .font(.system(size: 16, weight: .semibold))
                    .foregroundStyle(color)
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(.primary)
                Text(description)
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
            }
            Spacer()
        }
        .offset(x: animateIn ? 0 : 10)
        .opacity(animateIn ? 1.0 : 0.0)
        .animation(.spring(response: 0.45, dampingFraction: 0.84).delay(delay), value: animateIn)
    }

    // MARK: - Page 1: 校园网

    private var campusNetworkPage: some View {
        VStack(spacing: 22) {
            stepHeader(step: .campusNetwork)

            VStack(alignment: .leading, spacing: 14) {
                labeledField("学号 / 账号") {
                    OnboardingTextField(placeholder: "例如 2024xxxxxx", text: $portalUsername)
                }

                labeledField("校园网密码") {
                    OnboardingSecureField(placeholder: "用于 172.18.3.3 网关与自服务系统", text: $portalPassword)
                }

                Toggle("连接校园网时自动登录网关", isOn: $autoLoginPortal)
                    .toggleStyle(.switch)
                    .font(.system(size: 12.5))
                    .padding(.top, 2)

                Divider().opacity(0.35)

                HStack(spacing: 10) {
                    Button {
                        testPortalLogin()
                    } label: {
                        HStack(spacing: 6) {
                            if isTestingPortal {
                                ProgressView().controlSize(.small)
                            } else {
                                Image(systemName: "wifi")
                            }
                            Text(isTestingPortal ? "登录中..." : "测试登录")
                        }
                        .padding(.horizontal, 4)
                    }
                    .liquidGlassButton(prominent: false)
                    .disabled(isTestingPortal || portalUsername.trimmingCharacters(in: .whitespaces).isEmpty || portalPassword.isEmpty)

                    if let msg = portalTestMessage {
                        OnboardingStatusPill(message: msg, isSuccess: portalTestSuccess)
                            .transition(.opacity.combined(with: .scale(scale: 0.94)))
                    }

                    Spacer()
                }

                HStack(spacing: 6) {
                    Image(systemName: "lock.shield")
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                    Text("密码仅保存于本机，不上传任何第三方服务器")
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                }
            }
            .padding(22)
            .liquidGlassCard(cornerRadius: 20)
            .offset(y: animateIn ? 0 : 14)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.46, dampingFraction: 0.85).delay(0.11), value: animateIn)
        }
        .animation(.easeOut(duration: 0.22), value: portalTestMessage)
    }

    // MARK: - Page 2: 统一身份认证 (CAS)

    private var casAuthPage: some View {
        VStack(spacing: 22) {
            stepHeader(step: .casAuth)

            VStack(alignment: .leading, spacing: 14) {
                labeledField("学号 / 账号") {
                    OnboardingTextField(placeholder: "例如 2024xxxxxx", text: $portalUsername)
                }

                labeledField("信息门户密码") {
                    OnboardingSecureField(placeholder: "cas.hfut.edu.cn 统一认证密码（与校园网密码独立）", text: $casPassword)
                }

                Text("用于后台自动保活与无感同步课表、成绩、排考、图书馆与一卡通。")
                    .font(.system(size: 11.5))
                    .foregroundStyle(.secondary)

                Divider().opacity(0.35)

                HStack(spacing: 10) {
                    Button {
                        persistAllSettings()
                        UnifiedLoginWebViewController.shared.showLoginWindow()
                    } label: {
                        Label("立即统一认证登录", systemImage: "person.badge.key")
                            .padding(.horizontal, 4)
                    }
                    .liquidGlassButton(prominent: false)

                    if hasCasCookie {
                        OnboardingStatusPill(message: "已获取统一认证会话", isSuccess: true)
                    }

                    Spacer()
                }
            }
            .padding(22)
            .liquidGlassCard(cornerRadius: 20)
            .offset(y: animateIn ? 0 : 14)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.46, dampingFraction: 0.85).delay(0.11), value: animateIn)
        }
    }

    // MARK: - Page 3: 宿舍电费与校区

    private var dormElectricityPage: some View {
        VStack(spacing: 20) {
            stepHeader(step: .dormElectricity)

            VStack(alignment: .leading, spacing: 13) {
                labeledField("所在校区") {
                    Picker("", selection: $dormCampus) {
                        ForEach(campusOptions, id: \.self) { campus in
                            Text(campus).tag(campus)
                        }
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                }

                labeledField("楼栋 / 房间号") {
                    HStack(spacing: 10) {
                        OnboardingTextField(placeholder: "楼栋，如 1", text: $dormBuilding)
                        OnboardingTextField(placeholder: "房间号，如 212", text: $dormRoom)
                    }
                }

                HStack(spacing: 14) {
                    labeledField("电表端口") {
                        Picker("", selection: $dormEndNumber) {
                            ForEach(endOptions, id: \.0) { code, title in
                                Text(title).tag(code)
                            }
                        }
                        .labelsHidden()
                        .frame(maxWidth: .infinity, alignment: .leading)
                    }

                    labeledField("低电费提醒 (元)") {
                        OnboardingTextField(placeholder: "10", text: $electricityThreshold)
                    }
                    .frame(width: 140)
                }

                Divider().opacity(0.35)

                HStack(spacing: 10) {
                    Button {
                        testElectricityQuery()
                    } label: {
                        HStack(spacing: 6) {
                            if isTestingElectricity {
                                ProgressView().controlSize(.small)
                            } else {
                                Image(systemName: "bolt.fill")
                            }
                            Text(isTestingElectricity ? "查询中..." : "测试查询电费")
                        }
                        .padding(.horizontal, 4)
                    }
                    .liquidGlassButton(prominent: false)
                    .disabled(isTestingElectricity || dormBuilding.trimmingCharacters(in: .whitespaces).isEmpty || dormRoom.trimmingCharacters(in: .whitespaces).isEmpty)

                    if let msg = electricityTestMessage {
                        OnboardingStatusPill(message: msg, isSuccess: electricityTestSuccess)
                            .transition(.opacity.combined(with: .scale(scale: 0.94)))
                    }

                    Spacer()
                }
            }
            .padding(22)
            .liquidGlassCard(cornerRadius: 20)
            .offset(y: animateIn ? 0 : 14)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.46, dampingFraction: 0.85).delay(0.11), value: animateIn)
        }
        .animation(.easeOut(duration: 0.22), value: electricityTestMessage)
    }

    // MARK: - Page 4: 个性化偏好

    private var preferencesPage: some View {
        VStack(spacing: 20) {
            stepHeader(step: .preferences)

            VStack(spacing: 0) {
                preferenceToggleRow(
                    symbol: "calendar.badge.clock",
                    color: .indigo,
                    title: "课表自动同步与上课提醒",
                    subtitle: "登录后自动拉取本学期课程并推送课前提醒",
                    isOn: $courseTableEnabled
                )
                Divider().opacity(0.28).padding(.leading, 48)
                preferenceToggleRow(
                    symbol: "eye.slash",
                    color: .purple,
                    title: "成绩通知中隐藏具体分数",
                    subtitle: "保护隐私，点击通知后在主窗口查看明细",
                    isOn: $hideScoreInNotification
                )
                Divider().opacity(0.28).padding(.leading, 48)
                preferenceToggleRow(
                    symbol: "leaf.fill",
                    color: .green,
                    title: "电池供电时启用智能省电",
                    subtitle: "使用电池时自动降低后台轮询频率",
                    isOn: $powerSaverEnabled
                )
                Divider().opacity(0.28).padding(.leading, 48)
                preferenceToggleRow(
                    symbol: "arrow.down.circle",
                    color: .blue,
                    title: "启动后自动检查应用更新",
                    subtitle: "及时获取新功能与接口适配修复",
                    isOn: $autoCheckUpdate
                )
                Divider().opacity(0.28).padding(.leading, 48)
                preferenceToggleRow(
                    symbol: "macwindow.on.rectangle",
                    color: .orange,
                    title: "在桌面显示悬浮小组件",
                    subtitle: "可随时在状态栏菜单或偏好设置中切换",
                    isOn: $showDesktopWidget
                )
            }
            .padding(.horizontal, 18)
            .padding(.vertical, 8)
            .liquidGlassCard(cornerRadius: 20)
            .offset(y: animateIn ? 0 : 14)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.46, dampingFraction: 0.85).delay(0.11), value: animateIn)
        }
    }

    private func preferenceToggleRow(
        symbol: String,
        color: Color,
        title: String,
        subtitle: String,
        isOn: Binding<Bool>
    ) -> some View {
        HStack(spacing: 12) {
            ZStack {
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(color.opacity(0.15))
                    .frame(width: 30, height: 30)
                Image(systemName: symbol)
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(color)
            }
            VStack(alignment: .leading, spacing: 1.5) {
                Text(title)
                    .font(.system(size: 13, weight: .medium))
                    .foregroundStyle(.primary)
                Text(subtitle)
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
            }
            Spacer()
            Toggle("", isOn: isOn)
                .toggleStyle(.switch)
                .labelsHidden()
        }
        .padding(.vertical, 9)
    }

    // MARK: - Page 5: 完成页

    private var finishPage: some View {
        let trimmedUser = portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedBld = dormBuilding.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedRoom = dormRoom.trimmingCharacters(in: .whitespacesAndNewlines)

        let netConfigured = !trimmedUser.isEmpty && !portalPassword.isEmpty
        let casConfigured = !casPassword.isEmpty || hasCasCookie
        let dormConfigured = !trimmedBld.isEmpty && !trimmedRoom.isEmpty

        return VStack(spacing: 22) {
            OnboardingHeroBadge(symbol: "checkmark", color: .green, pulsing: true, pulseRing: pulseRing)
                .scaleEffect(animateIn ? 1.0 : 0.72)
                .opacity(animateIn ? 1.0 : 0.0)
                .animation(.spring(response: 0.48, dampingFraction: 0.68), value: animateIn)

            VStack(spacing: 6) {
                Text(OnboardingStep.finish.title)
                    .font(.system(size: 25, weight: .bold))
                Text(OnboardingStep.finish.subtitle)
                    .font(.system(size: 13))
                    .foregroundStyle(.secondary)
            }
            .offset(y: animateIn ? 0 : 10)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.46, dampingFraction: 0.84).delay(0.06), value: animateIn)

            VStack(spacing: 12) {
                summaryRow(
                    title: "校园网账号",
                    value: trimmedUser.isEmpty ? "暂未填写" : "\(trimmedUser) · \(portalPassword.isEmpty ? "未填密码" : "已填密码")",
                    ready: netConfigured
                )
                Divider().opacity(0.28)
                summaryRow(
                    title: "统一身份认证 CAS",
                    value: casConfigured ? (casPassword.isEmpty ? "已获取统一认证会话" : "已配置信息门户密码") : "暂未填写",
                    ready: casConfigured
                )
                Divider().opacity(0.28)
                summaryRow(
                    title: "宿舍电费",
                    value: dormConfigured ? "\(dormCampus) \(trimmedBld)号楼 \(trimmedRoom)室" : "暂未绑定",
                    ready: dormConfigured
                )
                Divider().opacity(0.28)
                summaryRow(
                    title: "课表与省电",
                    value: "\(courseTableEnabled ? "已开启课表" : "已关闭课表") · \(powerSaverEnabled ? "智能省电" : "标准模式")",
                    ready: true
                )
            }
            .padding(20)
            .liquidGlassCard(cornerRadius: 20)
            .offset(y: animateIn ? 0 : 14)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.48, dampingFraction: 0.86).delay(0.11), value: animateIn)
        }
    }

    private func summaryRow(title: String, value: String, ready: Bool) -> some View {
        HStack(spacing: 12) {
            Image(systemName: ready ? "checkmark.circle.fill" : "minus.circle")
                .font(.system(size: 15, weight: .medium))
                .foregroundStyle(ready ? Color.green : Color.secondary.opacity(0.55))
            Text(title)
                .font(.system(size: 13, weight: .medium))
                .foregroundStyle(.primary)
            Spacer()
            Text(value)
                .font(.system(size: 12.5))
                .foregroundStyle(ready ? .secondary : .tertiary)
                .lineLimit(1)
        }
    }

    // MARK: - 通用页头与表单标签

    private func stepHeader(step: OnboardingStep) -> some View {
        VStack(spacing: 12) {
            OnboardingHeroBadge(symbol: step.symbolName, color: step.accentColor)
                .scaleEffect(animateIn ? 1.0 : 0.82)
                .opacity(animateIn ? 1.0 : 0.0)
                .animation(.spring(response: 0.44, dampingFraction: 0.78), value: animateIn)

            VStack(spacing: 5) {
                Text(step.title)
                    .font(.system(size: 22, weight: .bold))
                    .foregroundStyle(.primary)
                Text(step.subtitle)
                    .font(.system(size: 12.5))
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)
            }
            .offset(y: animateIn ? 0 : 10)
            .opacity(animateIn ? 1.0 : 0.0)
            .animation(.spring(response: 0.46, dampingFraction: 0.84).delay(0.05), value: animateIn)
        }
    }

    private func labeledField<Content: View>(_ label: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(label)
                .font(.system(size: 12, weight: .medium))
                .foregroundStyle(.secondary)
            content()
        }
    }

    // MARK: - 底部导航栏

    private var footerBar: some View {
        HStack {
            // 左侧按钮
            Group {
                if currentStep == .welcome {
                    Button("稍后配置") {
                        SettingsManager.shared.hasCompletedOnboarding = true
                        onDismiss(true)
                    }
                    .buttonStyle(.plain)
                    .font(.system(size: 12.5, weight: .medium))
                    .foregroundStyle(.secondary)
                } else {
                    Button {
                        goBack()
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "chevron.left")
                                .font(.system(size: 11, weight: .semibold))
                            Text("上一步")
                        }
                        .padding(.horizontal, 4)
                    }
                    .liquidGlassButton(prominent: false)
                }
            }
            .frame(minWidth: 110, alignment: .leading)

            Spacer()

            // 中央进度圆点
            OnboardingStepIndicator(currentStep: currentStep) { target in
                guard target.rawValue < currentStep.rawValue else { return }
                navigate(to: target)
            }

            Spacer()

            // 右侧按钮组
            HStack(spacing: 10) {
                if currentStep.isSkippable {
                    Button("跳过") {
                        goNext()
                    }
                    .buttonStyle(.plain)
                    .font(.system(size: 12.5, weight: .medium))
                    .foregroundStyle(.secondary)
                }

                Button {
                    if currentStep == .finish {
                        completeOnboarding()
                    } else {
                        goNext()
                    }
                } label: {
                    Text(primaryButtonTitle)
                        .padding(.horizontal, 8)
                }
                .liquidGlassButton(prominent: true)
                .keyboardShortcut(.defaultAction)
            }
            .frame(minWidth: 140, alignment: .trailing)
        }
    }

    private var primaryButtonTitle: String {
        switch currentStep {
        case .welcome: return "开始配置"
        case .finish: return "开始使用"
        default: return "继续"
        }
    }

    // MARK: - 导航与动画

    private func triggerEntranceAnimation() {
        animateIn = false
        pulseRing = false
        DispatchQueue.main.async {
            animateIn = true
            pulseRing = true
        }
    }

    private func navigate(to target: OnboardingStep) {
        persistAllSettings()
        direction = target.rawValue >= currentStep.rawValue ? 1 : -1
        withAnimation(.spring(response: 0.44, dampingFraction: 0.86)) {
            currentStep = target
        }
    }

    private func goNext() {
        guard let next = OnboardingStep(rawValue: currentStep.rawValue + 1) else { return }
        navigate(to: next)
    }

    private func goBack() {
        guard let prev = OnboardingStep(rawValue: currentStep.rawValue - 1) else { return }
        navigate(to: prev)
    }

    // MARK: - 数据读取 / 持久化 / 联调测试

    private func loadFromSettings() {
        let s = SettingsManager.shared
        portalUsername = s.portalUsername
        portalPassword = s.portalPassword
        casPassword = s.casPassword
        autoLoginPortal = s.autoLoginPortal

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

        courseTableEnabled = s.courseTableEnabled
        hideScoreInNotification = s.hideScoreInNotification
        powerSaverEnabled = s.powerSaverEnabled
        autoCheckUpdate = s.autoCheckUpdate
        showDesktopWidget = s.showDesktopWidget
        hasCasCookie = !(s.casTgcCookie ?? "").isEmpty
    }

    private func persistAllSettings() {
        let s = SettingsManager.shared
        let prevDorm = (s.dormCampus, s.dormBuilding, s.dormRoom, s.dormEndNumber)
        let prevUsername = s.portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)
        let prevStudentId = s.courseStudentId.trimmingCharacters(in: .whitespacesAndNewlines)
        let newUsername = portalUsername.trimmingCharacters(in: .whitespacesAndNewlines)

        s.portalUsername = newUsername
        s.portalPassword = portalPassword
        s.casPassword = casPassword
        s.autoLoginPortal = autoLoginPortal
        if newUsername != prevUsername {
            SettingsWindowController.shared.handleExternalAccountSwitch(
                previousUsername: prevUsername,
                previousStudentID: prevStudentId,
                preserveCourseStudentID: false,
                preserveUnifiedLoginSession: false,
                preservePortalPassword: true,
                preserveCasPassword: true
            )
        }

        s.dormCampus = dormCampus
        s.dormBuilding = dormBuilding.trimmingCharacters(in: .whitespacesAndNewlines)
        s.dormRoom = dormRoom.trimmingCharacters(in: .whitespacesAndNewlines)
        s.dormEndNumber = dormEndNumber
        if let val = Double(electricityThreshold.trimmingCharacters(in: .whitespacesAndNewlines)), val >= 0 {
            s.electricityLowWarningThreshold = val
        }
        if prevDorm != (s.dormCampus, s.dormBuilding, s.dormRoom, s.dormEndNumber) {
            ElectricityService.shared.invalidateCacheIfDormChanged()
        }

        s.courseTableEnabled = courseTableEnabled
        s.hideScoreInNotification = hideScoreInNotification
        s.powerSaverEnabled = powerSaverEnabled
        s.autoCheckUpdate = autoCheckUpdate
    }

    private func testPortalLogin() {
        persistAllSettings()
        isTestingPortal = true
        portalTestMessage = nil
        PortalAuthService.shared.login { success, message in
            DispatchQueue.main.async {
                self.isTestingPortal = false
                self.portalTestSuccess = success
                if !message.isEmpty {
                    self.portalTestMessage = message
                } else {
                    self.portalTestMessage = success ? "校园网网关登录成功" : "登录失败，请检查账号或网络"
                }
            }
        }
    }

    private func testElectricityQuery() {
        persistAllSettings()
        isTestingElectricity = true
        electricityTestMessage = nil
        ElectricityService.shared.fetchData { result in
            DispatchQueue.main.async {
                self.isTestingElectricity = false
                switch result {
                case .success(let data):
                    self.electricityTestSuccess = true
                    self.electricityTestMessage = "余额 \(data.displayBalance) · \(data.displayPower)"
                case .failure(let err):
                    self.electricityTestSuccess = false
                    self.electricityTestMessage = err.localizedDescription
                }
            }
        }
    }

    private func completeOnboarding() {
        persistAllSettings()
        SettingsManager.shared.hasCompletedOnboarding = true

        if showDesktopWidget != SettingsManager.shared.showDesktopWidget {
            DesktopWidgetController.shared.toggleWidget()
        }

        let shouldLoginPortal = autoLoginPortal
            && !portalUsername.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
            && !portalPassword.isEmpty

        Task { @MainActor in
            CampusAppStore.shared.syncAllSnapshots()
            CampusAppStore.shared.refreshAll()
            if shouldLoginPortal {
                CampusAppStore.shared.loginPortal()
            }
        }

        onDismiss(true)
    }
}

// MARK: - 可复用苹果风子组件

@available(macOS 13.0, *)
private struct OnboardingHeroBadge: View {
    let symbol: String
    let color: Color
    var pulsing: Bool = false
    var pulseRing: Bool = false

    var body: some View {
        ZStack {
            if pulsing {
                Circle()
                    .stroke(color.opacity(0.28), lineWidth: 2)
                    .frame(width: 82, height: 82)
                    .scaleEffect(pulseRing ? 1.38 : 0.88)
                    .opacity(pulseRing ? 0.0 : 0.85)
                    .animation(
                        .easeOut(duration: 1.8).repeatForever(autoreverses: false),
                        value: pulseRing
                    )
            }

            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .fill(
                    LinearGradient(
                        colors: [color.opacity(0.92), color.opacity(0.68)],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    )
                )
                .frame(width: 64, height: 64)
                .overlay(
                    RoundedRectangle(cornerRadius: 18, style: .continuous)
                        .strokeBorder(Color.white.opacity(0.28), lineWidth: 0.9)
                )
                .shadow(color: color.opacity(0.28), radius: 14, y: 6)

            Image(systemName: symbol)
                .font(.system(size: 27, weight: .medium))
                .foregroundStyle(.white)
        }
    }
}

@available(macOS 13.0, *)
private struct OnboardingTextField: View {
    let placeholder: String
    @Binding var text: String

    var body: some View {
        TextField(placeholder, text: $text)
            .textFieldStyle(.plain)
            .font(.system(size: 13))
            .padding(.horizontal, 12)
            .padding(.vertical, 8.5)
            .contentCardSurface(cornerRadius: 10)
    }
}

@available(macOS 13.0, *)
private struct OnboardingSecureField: View {
    let placeholder: String
    @Binding var text: String
    @State private var isRevealed: Bool = false

    var body: some View {
        HStack(spacing: 8) {
            Group {
                if isRevealed {
                    TextField(placeholder, text: $text)
                } else {
                    SecureField(placeholder, text: $text)
                }
            }
            .textFieldStyle(.plain)
            .font(.system(size: 13))

            Button {
                withAnimation(.easeInOut(duration: 0.16)) {
                    isRevealed.toggle()
                }
            } label: {
                Image(systemName: isRevealed ? "eye.slash" : "eye")
                    .font(.system(size: 12.5, weight: .medium))
                    .foregroundStyle(.secondary)
                    .frame(width: 22, height: 22)
            }
            .buttonStyle(.plain)
            .help(isRevealed ? "隐藏密码" : "显示密码")
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8.5)
        .contentCardSurface(cornerRadius: 10)
    }
}

@available(macOS 13.0, *)
private struct OnboardingStepIndicator: View {
    let currentStep: OnboardingStep
    let onSelectEarlier: (OnboardingStep) -> Void

    var body: some View {
        HStack(spacing: 7) {
            ForEach(OnboardingStep.allCases, id: \.self) { step in
                let isCurrent = step == currentStep
                let isCompleted = step.rawValue < currentStep.rawValue
                Capsule()
                    .fill(
                        isCurrent
                            ? currentStep.accentColor
                            : (isCompleted ? currentStep.accentColor.opacity(0.38) : Color.primary.opacity(0.14))
                    )
                    .frame(width: isCurrent ? 22 : 7, height: 7)
                    .contentShape(Capsule().inset(by: -4))
                    .onTapGesture {
                        if isCompleted {
                            onSelectEarlier(step)
                        }
                    }
                    .animation(.spring(response: 0.36, dampingFraction: 0.78), value: currentStep)
            }
        }
    }
}

@available(macOS 13.0, *)
private struct OnboardingStatusPill: View {
    let message: String
    let isSuccess: Bool

    var body: some View {
        HStack(spacing: 5) {
            Image(systemName: isSuccess ? "checkmark.circle.fill" : "exclamationmark.triangle.fill")
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundStyle(isSuccess ? Color.green : Color.orange)
            Text(message)
                .font(.system(size: 11.5, weight: .medium))
                .foregroundStyle(isSuccess ? Color.green : Color.orange)
                .lineLimit(1)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 4.5)
        .background(
            (isSuccess ? Color.green : Color.orange).opacity(0.12),
            in: Capsule()
        )
    }
}
