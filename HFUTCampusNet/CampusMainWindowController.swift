import Foundation
import AppKit
import SwiftUI

/// 主窗口侧边栏模块枚举。
public enum CampusMainSection: Int, CaseIterable, Identifiable, Hashable {
    case dashboard = 0
    case historyStats
    case studentPortrait
    case courseSchedule
    case academic
    case emptyClassroom
    case library
    case ai4sModels
    case settings

    public var id: Int { rawValue }

    public var title: String {
        switch self {
        case .dashboard: return "总览"
        case .historyStats: return "用量统计"
        case .studentPortrait: return "综合画像"
        case .courseSchedule: return "课程表"
        case .academic: return "教务学业"
        case .emptyClassroom: return "空教室"
        case .library: return "图书馆"
        case .ai4sModels: return "AI4S 模型"
        case .settings: return "偏好设置"
        }
    }

    public var subtitle: String {
        switch self {
        case .dashboard: return "实时状态与校园服务入口"
        case .historyStats: return "校园网流量 · 宿舍电费 · 一卡通"
        case .studentPortrait: return "餐饮消费 · 学业成就 · 综合素养"
        case .courseSchedule: return "全周课程与时间进度"
        case .academic: return "成绩单 · 排考校历 · 培养方案 · 教材评教"
        case .emptyClassroom: return "自习室空闲查询与推荐"
        case .library: return "借阅管理与馆藏检索"
        case .ai4sModels: return "API Key 管理 · 模型广场 · 配额用量 · 试验场"
        case .settings: return "账号配置 · 省电策略 · 应用更新"
        }
    }

    public var symbolName: String {
        switch self {
        case .dashboard: return "square.grid.2x2"
        case .historyStats: return "chart.bar"
        case .studentPortrait: return "person.text.rectangle"
        case .courseSchedule: return "calendar"
        case .academic: return "graduationcap"
        case .emptyClassroom: return "building.2"
        case .library: return "books.vertical"
        case .ai4sModels: return "cpu"
        case .settings: return "gearshape"
        }
    }
}

/// 极简 macOS 12 兼容宿主视图。
private final class ModuleHostNSView: NSView {
    func mount(_ newView: NSView) {
        newView.removeFromSuperview()
        newView.translatesAutoresizingMaskIntoConstraints = true
        newView.autoresizingMask = [.width, .height]
        newView.frame = bounds
        addSubview(newView)
    }
}

/// 侧边栏单行直连按钮（避开 macOS SwiftUI `List(selection:)` / `.tag(...)` 在 Accessory 应用下吞点击的问题）。
@available(macOS 13.0, *)
private struct SidebarNavButton: View {
    let section: CampusMainSection
    let isSelected: Bool
    let badgeCount: Int
    let action: () -> Void

    @State private var isHovering = false

    var body: some View {
        Button(action: action) {
            HStack(spacing: 10) {
                Image(systemName: section.symbolName)
                    .font(.system(size: 13.5, weight: .medium))
                    .foregroundStyle(isSelected ? Color.white : Color.accentColor)
                    .frame(width: 18, alignment: .center)

                Text(section.title)
                    .font(.system(size: 13, weight: isSelected ? .semibold : .medium))
                    .foregroundStyle(isSelected ? Color.white : Color.primary)
                    .lineLimit(1)

                Spacer(minLength: 4)

                if badgeCount > 0 {
                    Text("\(badgeCount)")
                        .font(.system(size: 10.5, weight: .semibold).monospacedDigit())
                        .foregroundStyle(isSelected ? Color.white : Color.secondary)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 1.5)
                        .background(
                            Capsule()
                                .fill(isSelected ? Color.white.opacity(0.24) : Color.primary.opacity(0.08))
                        )
                }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 6.5)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(
                        isSelected
                            ? Color.accentColor
                            : (isHovering ? Color.primary.opacity(0.07) : Color.clear)
                    )
            )
            .contentShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
            .animation(CampusMotion.snappy, value: isHovering)
            .animation(CampusMotion.snappy, value: isSelected)
        }
        .buttonStyle(.plain)
        .onHover { hovering in
            isHovering = hovering
        }
        .listRowInsets(EdgeInsets(top: 1.5, leading: 6, bottom: 1.5, trailing: 6))
        .listRowBackground(Color.clear)
    }
}

/// 空教室指定日期弹出按钮（独立玻璃胶囊）。
@available(macOS 13.0, *)
private struct EmptyClassroomDateButton: View {
    @ObservedObject var store: CampusAppStore
    @State private var showDatePopover: Bool = false

    var body: some View {
        Button(store.emptyRoomDateMode == 2 ? String(store.emptyRoomDateString.suffix(5)) : "指定日期") {
            showDatePopover.toggle()
        }
        .popover(isPresented: $showDatePopover) {
            VStack(spacing: 10) {
                DatePicker("选择日期", selection: $store.emptyRoomCustomDate, displayedComponents: .date)
                    .datePickerStyle(.graphical)
                    .labelsHidden()
                Button("查询该日期") {
                    let fmt = DateFormatter()
                    fmt.dateFormat = "yyyy-MM-dd"
                    fmt.timeZone = CourseCalendarHelper.beijingCalendar.timeZone
                    store.emptyRoomDateString = fmt.string(from: store.emptyRoomCustomDate)
                    store.emptyRoomDateMode = 2
                    showDatePopover = false
                }
                .liquidGlassButton(prominent: true)
            }
            .padding(14)
        }
    }
}

/// 原生 macOS 27 SwiftUI `NavigationSplitView` 主界面外壳。
@available(macOS 13.0, *)
struct WebVPNNotice: View {
    @ObservedObject private var vpn = WebVPNQuery.shared
    let isAI4S: Bool

    var body: some View {
        let aiRoute = isAI4S && AI4SModelService.shared.usesWebVPN && vpn.hasSession
        if vpn.recentlyUsed || aiRoute {
            Label(vpn.activeRequests > 0 || aiRoute
                  ? "当前使用 WebVPN 模式，网络请求可能较慢"
                  : "刚刚通过 WebVPN 访问，网络请求可能较慢",
                  systemImage: "network")
                .font(.system(size: 12.5, weight: .medium))
                .frame(maxWidth: .infinity)
                .padding(.vertical, 8)
                .background(Color.orange.opacity(0.16), in: RoundedRectangle(cornerRadius: 10))
                .accessibilityAddTraits(.isStaticText)
        }
    }
}

@available(macOS 13.0, *)
private struct CampusMainShellView: View {
    @ObservedObject var store: CampusAppStore

    var body: some View {
        NavigationSplitView {
            List {
                Section("概览") {
                    sidebarRow(.dashboard)
                }
                Section("校园服务") {
                    sidebarRow(.historyStats)
                    sidebarRow(.studentPortrait)
                    sidebarRow(.courseSchedule, badge: store.todayCourseBadgeCount)
                    sidebarRow(.academic, badge: store.upcomingExamBadgeCount)
                    sidebarRow(.emptyClassroom)
                    sidebarRow(.library)
                    sidebarRow(.ai4sModels)
                }
                Section("系统") {
                    sidebarRow(.settings)
                }
            }
            .listStyle(.sidebar)
            .navigationSplitViewColumnWidth(min: 196, ideal: 224, max: 280)
        } detail: {
            ZStack(alignment: .bottom) {
                CampusAmbientBackground()

                Group {
                    switch store.selectedSection {
                    case .dashboard:
                        CampusDashboardView(store: store)
                    case .historyStats:
                        CampusUsageStatsView(store: store)
                    case .studentPortrait:
                        CampusStudentPortraitView(store: store)
                    case .courseSchedule:
                        CampusCourseScheduleView(store: store)
                    case .academic:
                        CampusAcademicView(store: store)
                    case .emptyClassroom:
                        CampusEmptyClassroomView(store: store)
                    case .library:
                        CampusLibraryView(store: store)
                    case .ai4sModels:
                        CampusAI4SView(store: store)
                    case .settings:
                        CampusSettingsView(store: store)
                    }
                }
                .id(store.selectedSection)
                .transition(.opacity.combined(with: .offset(y: 6)))
                .frame(maxWidth: .infinity, maxHeight: .infinity)

                if let toast = store.toastMessage {
                    LiquidGlassToastView(message: toast, isError: store.toastIsError)
                        .padding(.bottom, 20)
                        .transition(.move(edge: .bottom).combined(with: .opacity))
                }
            }
            .animation(CampusMotion.snappy, value: store.selectedSection)
            .animation(.spring(response: 0.30, dampingFraction: 0.85), value: store.toastMessage)
            .navigationTitle(store.selectedSection.title)
            .toolbar {
                ToolbarItem(placement: .principal) {
                    toolbarPrincipalPicker
                }

                // 课程表「回到本周」独立胶囊：仅在离开本周时出现（与 macOS 27 原生日历一致）
                if store.selectedSection == .courseSchedule,
                   let currentWk = store.courseSchedule?.currentWeek(),
                   store.courseWeek != currentWk {
                    ToolbarItem(placement: .automatic) {
                        Button("本周") {
                            store.courseWeek = currentWk
                        }
                        .help("回到本周（第 \(currentWk) 周）")
                    }
                }

                // 空教室独立校区与指定日期胶囊
                if store.selectedSection == .emptyClassroom {
                    ToolbarItem(placement: .navigation) {
                        Picker("", selection: $store.emptyRoomCampus) {
                            ForEach(StudyCampus.allCases, id: \.self) { campus in
                                Text(campus.displayName).tag(campus)
                            }
                        }
                        .labelsHidden()
                        .frame(width: 102)
                    }
                    ToolbarItem(placement: .automatic) {
                        EmptyClassroomDateButton(store: store)
                    }
                }

                ToolbarItemGroup(placement: .primaryAction) {
                    primaryToolbarActions
                }
            }
            .sheet(isPresented: $store.showDiagnosticsSheet) {
                CampusServiceDiagnosticsSheet(store: store)
            }
        }
    }

    private func diagnosticsToolbarButton(allServices: Bool = false) -> some View {
        Button {
            store.openServiceDiagnostics(allServices: allServices)
        } label: {
            Label("诊断连接", systemImage: "stethoscope")
        }
        .keyboardShortcut("d", modifiers: [.command, .shift])
        .help(allServices ? "诊断全部校园服务连接 (⇧⌘D)" : "诊断当前服务连接状态 (⇧⌘D)")
    }

    @ViewBuilder
    private var primaryToolbarActions: some View {
        switch store.selectedSection {
        case .dashboard:
            diagnosticsToolbarButton(allServices: true)

            toolbarButton(
                title: "刷新全部",
                systemImage: "arrow.clockwise",
                isLoading: store.isRefreshing,
                helpText: "立即刷新全部校园数据 (⌘R)",
                shortcut: "r"
            ) {
                store.refreshAll()
            }
            .disabled(store.isRefreshing)

            Button {
                store.openUnifiedSSO()
            } label: {
                Label(
                    store.isUnifiedSSOAuthenticated ? "统一身份已认证" : "统一认证",
                    systemImage: store.isUnifiedSSOAuthenticated ? "checkmark.seal.fill" : "person.badge.key"
                )
            }
            .disabled(store.isUnifiedSSOAuthenticated)
            .help(store.isUnifiedSSOAuthenticated ? "统一身份认证会话有效，无需重复登录" : "打开统一身份认证登录窗口")

        case .historyStats:
            switch store.usageTab {
            case 0:
                diagnosticsToolbarButton()

                if store.isPortalOnline {
                    toolbarButton(
                        title: "登出校园网",
                        systemImage: "wifi.slash",
                        isLoading: store.isLoggingOutPortal,
                        helpText: "注销当前校园网网关认证"
                    ) {
                        store.logoutPortal()
                    }
                    .disabled(store.isLoggingOutPortal)
                } else {
                    toolbarButton(
                        title: store.portalButtonTitle,
                        systemImage: "wifi",
                        isLoading: store.isLoggingInPortal,
                        helpText: store.portalButtonTitle
                    ) {
                        store.loginPortal()
                    }
                    .disabled(!store.canLoginPortal || store.isLoggingInPortal)
                }

                Button {
                    store.exportCurrentUsageTab()
                } label: {
                    Label("导出流量记录", systemImage: "square.and.arrow.up")
                }
                .keyboardShortcut("e", modifiers: [.command, .shift])
                .help("导出校园网流量历史记录 (CSV) (⇧⌘E)")

                toolbarButton(
                    title: "刷新校园网",
                    systemImage: "arrow.clockwise",
                    isLoading: store.isRefreshingUsage,
                    helpText: "刷新校园网流量与余额 (⌘R)",
                    shortcut: "r"
                ) {
                    store.refreshCurrentUsageTab()
                }
                .disabled(store.isRefreshingUsage)

            case 1:
                diagnosticsToolbarButton()

                Button {
                    store.exportCurrentUsageTab()
                } label: {
                    Label("导出用电记录", systemImage: "square.and.arrow.up")
                }
                .keyboardShortcut("e", modifiers: [.command, .shift])
                .help("导出宿舍用电记录 (CSV) (⇧⌘E)")

                toolbarButton(
                    title: "刷新电费",
                    systemImage: "arrow.clockwise",
                    isLoading: store.isRefreshingUsage,
                    helpText: "刷新宿舍电费与剩余电量 (⌘R)",
                    shortcut: "r"
                ) {
                    store.refreshCurrentUsageTab()
                }
                .disabled(store.isRefreshingUsage)

            default:
                diagnosticsToolbarButton()

                Button {
                    store.exportCurrentUsageTab()
                } label: {
                    Label("导出账单", systemImage: "square.and.arrow.up")
                }
                .keyboardShortcut("e", modifiers: [.command, .shift])
                .help("导出校园一卡通消费账单 (⇧⌘E)")

                toolbarButton(
                    title: "刷新一卡通",
                    systemImage: "arrow.clockwise",
                    isLoading: store.isRefreshingUsage,
                    helpText: "刷新一卡通余额与消费流水 (⌘R)",
                    shortcut: "r"
                ) {
                    store.refreshCurrentUsageTab()
                }
                .disabled(store.isRefreshingUsage)
            }

        case .studentPortrait:
            diagnosticsToolbarButton()

            Button {
                store.exportStudentPortrait()
            } label: {
                Label("导出画像", systemImage: "square.and.arrow.up")
            }
            .keyboardShortcut("e", modifiers: [.command, .shift])
            .disabled(store.portraitData == nil)
            .help("导出综合画像数据 (JSON) (⇧⌘E)")

            toolbarButton(
                title: "云同步画像",
                systemImage: "icloud.and.arrow.down",
                isLoading: store.isSyncingPortrait,
                helpText: "从 EHALL 云端同步综合画像 (⌘R)",
                shortcut: "r"
            ) {
                store.syncStudentPortrait()
            }
            .disabled(store.isSyncingPortrait)

        case .courseSchedule:
            diagnosticsToolbarButton()

            Button {
                store.exportCourseSchedule()
            } label: {
                Label("导出日历", systemImage: "square.and.arrow.up")
            }
            .keyboardShortcut("e", modifiers: [.command, .shift])
            .disabled(store.courseSchedule?.lessons.isEmpty ?? true)
            .help("导出课程表为日历文件 (.ics) (⇧⌘E)")

            toolbarButton(
                title: "云同步课表",
                systemImage: "icloud.and.arrow.down",
                isLoading: store.isSyncingCourse,
                helpText: "从教务系统云同步课程表 (⌘R)",
                shortcut: "r"
            ) {
                store.syncCourseSchedule()
            }
            .disabled(store.isSyncingCourse)

        case .academic:
            switch store.academicTab {
            case 0:
                diagnosticsToolbarButton()

                Button {
                    store.exportAcademicGrades()
                } label: {
                    Label("导出成绩单", systemImage: "square.and.arrow.up")
                }
                .keyboardShortcut("e", modifiers: [.command, .shift])
                .disabled(store.academicSnapshot?.allGrades.isEmpty ?? true)
                .help("导出成绩单为 CSV (⇧⌘E)")

                toolbarButton(
                    title: "云同步教务",
                    systemImage: "icloud.and.arrow.down",
                    isLoading: store.isSyncingAcademic,
                    helpText: "云同步成绩、排考与培养方案 (⌘R)",
                    shortcut: "r"
                ) {
                    store.syncAcademic()
                }
                .disabled(store.isSyncingAcademic)

            case 1:
                diagnosticsToolbarButton()

                Button {
                    NSWorkspace.shared.open(CampusCalendarService.calendarURL())
                } label: {
                    Label("官方校历", systemImage: "safari")
                }
                .help("在浏览器中打开合工大官方校历")

                Button {
                    store.exportAcademicExams()
                } label: {
                    Label("导出排考", systemImage: "square.and.arrow.up")
                }
                .keyboardShortcut("e", modifiers: [.command, .shift])
                .disabled(store.academicSnapshot?.exams.isEmpty ?? true)
                .help("导出考试安排为日历文件 (.ics) (⇧⌘E)")

                toolbarButton(
                    title: "云同步教务",
                    systemImage: "icloud.and.arrow.down",
                    isLoading: store.isSyncingAcademic,
                    helpText: "云同步考试安排与教务数据 (⌘R)",
                    shortcut: "r"
                ) {
                    store.syncAcademic()
                }
                .disabled(store.isSyncingAcademic)

            default:
                diagnosticsToolbarButton()

                toolbarButton(
                    title: "云同步教务",
                    systemImage: "icloud.and.arrow.down",
                    isLoading: store.isSyncingAcademic,
                    helpText: "云同步教务学业数据 (⌘R)",
                    shortcut: "r"
                ) {
                    store.syncAcademic()
                }
                .disabled(store.isSyncingAcademic)
            }

        case .emptyClassroom:
            diagnosticsToolbarButton()

            toolbarButton(
                title: "刷新空教室",
                systemImage: "arrow.clockwise",
                isLoading: store.isRefreshingEmptyRooms,
                helpText: "刷新当前校区与日期的空教室数据 (⌘R)",
                shortcut: "r"
            ) {
                store.refreshEmptyClassrooms()
            }
            .disabled(store.isRefreshingEmptyRooms)

        case .library:
            switch store.libraryTab {
            case 0:
                diagnosticsToolbarButton()

                toolbarButton(
                    title: "云同步借阅",
                    systemImage: "icloud.and.arrow.down",
                    isLoading: store.isSyncingLibrary,
                    helpText: "云同步图书馆借阅记录 (⌘R)",
                    shortcut: "r"
                ) {
                    store.syncLibraryBorrows()
                }
                .disabled(store.isSyncingLibrary)

            default:
                diagnosticsToolbarButton()

                Button {
                    if let url = URL(string: "https://lib.hfut.edu.cn") {
                        NSWorkspace.shared.open(url)
                    }
                } label: {
                    Label("图书馆官网", systemImage: "safari")
                }
                .help("在浏览器中打开合工大图书馆官网")

                toolbarButton(
                    title: "重新检索",
                    systemImage: "arrow.clockwise",
                    isLoading: store.libraryIsSearching,
                    helpText: "重新检索当前关键词 (⌘R)",
                    shortcut: "r"
                ) {
                    store.librarySearchRefreshToken &+= 1
                }
                .disabled(!store.librarySearchHasQuery || store.libraryIsSearching)
            }

        case .ai4sModels:
            diagnosticsToolbarButton()

            Button {
                NSWorkspace.shared.open(AI4SModelService.webModelsURL)
            } label: {
                Label("网页版", systemImage: "safari")
            }
            .help("在浏览器中打开 AI4S 科研一体化平台")

            Button {
                store.ai4sPresentCreateKeySheet = true
            } label: {
                Label("新建 API", systemImage: "plus")
            }
            .help("新建个人 API Key")

            toolbarButton(
                title: "刷新 AI4S",
                systemImage: "arrow.clockwise",
                isLoading: store.isSyncingAI4S,
                helpText: "同步 AI4S 模型、配额与 API Key (⌘R)",
                shortcut: "r"
            ) {
                store.syncAI4SModels(forceSSO: false)
            }
            .disabled(store.isSyncingAI4S)

        case .settings:
            toolbarButton(
                title: "刷新状态",
                systemImage: "arrow.clockwise",
                isLoading: store.isCheckingAuthValidity,
                helpText: "刷新登录与会话有效性状态 (⌘R)",
                shortcut: "r"
            ) {
                store.checkLoginValidity(showToastOnFinish: true)
            }
            .disabled(store.isCheckingAuthValidity)

            diagnosticsToolbarButton(allServices: true)

            Button {
                CampusOnboardingWindowController.shared.showOnboarding()
            } label: {
                Label("新手引导", systemImage: "wand.and.stars")
            }
            .help("重新打开新手配置引导")

            Button {
                store.openUnifiedSSO()
            } label: {
                Label(
                    store.isUnifiedSSOAuthenticated ? "统一身份已认证" : "统一认证",
                    systemImage: store.isUnifiedSSOAuthenticated ? "checkmark.seal.fill" : "person.badge.key"
                )
            }
            .disabled(store.isUnifiedSSOAuthenticated)
            .help(store.isUnifiedSSOAuthenticated ? "统一身份认证会话有效，无需重复登录" : "打开统一身份认证登录窗口")

            Button {
                store.checkForUpdates()
            } label: {
                Label("检查更新", systemImage: "arrow.down.circle")
            }
            .help("检查应用新版本")
        }
    }

    @ViewBuilder
    private func toolbarButton(
        title: String,
        systemImage: String,
        isLoading: Bool,
        helpText: String,
        shortcut: KeyEquivalent? = nil,
        action: @escaping () -> Void
    ) -> some View {
        let base = Button(action: action) {
            if isLoading {
                ProgressView()
                    .controlSize(.small)
            } else {
                Label(title, systemImage: systemImage)
            }
        }
        .help(helpText)

        if let shortcut = shortcut {
            base.keyboardShortcut(shortcut, modifiers: .command)
        } else {
            base
        }
    }

    @ViewBuilder
    private var toolbarPrincipalPicker: some View {
        switch store.selectedSection {
        case .historyStats:
            Picker("", selection: $store.usageTab) {
                Text("校园网").tag(0)
                Text("宿舍电费").tag(1)
                Text("一卡通").tag(2)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
        case .studentPortrait:
            Picker("", selection: $store.portraitDomain) {
                Text("餐饮消费").tag(0)
                Text("学业成就").tag(1)
                Text("综合素养").tag(2)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
        case .courseSchedule:
            HStack(spacing: 4) {
                Button {
                    if store.courseWeek > 1 { store.courseWeek -= 1 }
                } label: {
                    Image(systemName: "chevron.left")
                }
                .disabled(store.courseWeek <= 1)

                Picker("", selection: $store.courseWeek) {
                    ForEach(1...store.maxCourseWeek, id: \.self) { wk in
                        Text("第 \(wk) 周").tag(wk)
                    }
                }
                .labelsHidden()
                .frame(width: 94)

                Button {
                    if store.courseWeek < store.maxCourseWeek { store.courseWeek += 1 }
                } label: {
                    Image(systemName: "chevron.right")
                }
                .disabled(store.courseWeek >= store.maxCourseWeek)
            }
        case .emptyClassroom:
            Picker("", selection: $store.emptyRoomDateMode) {
                Text("今天").tag(0)
                Text("明天").tag(1)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
            .onChange(of: store.emptyRoomDateMode) { mode in
                if mode == 0 {
                    store.emptyRoomDateString = EmptyClassroomService.todayDateString()
                } else if mode == 1 {
                    store.emptyRoomDateString = EmptyClassroomService.tomorrowDateString()
                }
            }
        case .academic:
            Picker("", selection: $store.academicTab) {
                Text("成绩与 GPA").tag(0)
                Text("考试校历").tag(1)
                Text("培养方案").tag(2)
                Text("教材评教").tag(3)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
        case .library:
            Picker("", selection: $store.libraryTab) {
                Text("我的借阅").tag(0)
                Text("馆藏检索").tag(1)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
        case .ai4sModels:
            Picker("", selection: $store.ai4sTab) {
                Text("API 管理").tag(0)
                Text("模型广场").tag(1)
                Text("用量配额").tag(2)
                Text("试验场").tag(3)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
        default:
            EmptyView()
        }
    }

    private func sidebarRow(_ section: CampusMainSection, badge: Int = 0) -> some View {
        let key: KeyEquivalent = {
            switch section {
            case .dashboard: return "1"
            case .historyStats: return "2"
            case .studentPortrait: return "3"
            case .courseSchedule: return "4"
            case .academic: return "5"
            case .emptyClassroom: return "6"
            case .library: return "7"
            case .ai4sModels: return "8"
            case .settings: return ","
            }
        }()

        return SidebarNavButton(
            section: section,
            isSelected: store.selectedSection == section,
            badgeCount: badge
        ) {
            store.navigate(to: section)
        }
        .keyboardShortcut(key, modifiers: .command)
    }
}

/// 统一主窗口控制器：在 macOS 13+ 使用原生 SwiftUI `NavigationSplitView` + Liquid Glass，
/// 兼容旧版调用方 API（`show(section:)`, `showHistoryStats(mode:)`, 等）。
public final class CampusMainWindowController: NSWindowController, NSWindowDelegate {
    public static let shared = CampusMainWindowController()

    private var fallbackCurrentSection: CampusMainSection = .dashboard

    public var currentSection: CampusMainSection {
        if #available(macOS 13.0, *) {
            return CampusAppStore.shared.selectedSection
        }
        return fallbackCurrentSection
    }

    private init() {
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1240, height: 820),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.title = "HFUT校园网助手 · 总览"
        window.minSize = NSSize(width: 980, height: 640)
        window.center()
        window.setFrameAutosaveName("CampusMainWindowFrame")
        LiquidGlassStyle.configureMainWindow(window)

        super.init(window: window)
        window.delegate = self

        if #available(macOS 13.0, *) {
            let hosting = NSHostingController(rootView: CampusMainShellView(store: CampusAppStore.shared))
            window.contentViewController = hosting
        } else {
            let host = ModuleHostNSView(frame: NSRect(x: 0, y: 0, width: 1240, height: 820))
            host.mount(HistoryStatsWindowController.shared.embeddedView)
            window.contentView = host
        }
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) has not been implemented")
    }

    public func windowWillClose(_ notification: Notification) {
        guard let closing = notification.object as? NSWindow, closing === window else { return }
        NSApp.setActivationPolicy(.accessory)
    }

    private func bringWindowToFront() {
        guard let window else { return }
        if NSApp.activationPolicy() != .regular {
            NSApp.setActivationPolicy(.regular)
        }
        if window.isMiniaturized { window.deminiaturize(nil) }
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    public func show(section: CampusMainSection = .dashboard) {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.navigate(to: section)
        } else {
            fallbackCurrentSection = section
        }
        bringWindowToFront()
    }

    public func showHistoryStats(mode: Int = 0) {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openHistoryStats(mode: mode)
        } else {
            HistoryStatsWindowController.shared.prepareMode(mode)
        }
        bringWindowToFront()
    }

    public func showStudentPortrait() {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openStudentPortrait()
        } else {
            HistoryStatsWindowController.shared.prepareMode(3)
        }
        bringWindowToFront()
    }

    public func showCourseSchedule() {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openCourseSchedule()
        } else {
            CourseScheduleWindowController.shared.prepareScheduleView()
        }
        bringWindowToFront()
    }

    public func showAcademic(mode: Int = 0) {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openAcademic(mode: mode)
        } else {
            AcademicWindowController.shared.prepareMode(mode)
        }
        bringWindowToFront()
    }

    public func showEmptyClassroom(selectTomorrow: Bool = false) {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openEmptyClassroom(selectTomorrow: selectTomorrow)
        } else {
            EmptyClassroomWindowController.shared.prepareAndSync(selectTomorrow: selectTomorrow)
        }
        bringWindowToFront()
    }

    public func showLibrary() {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openLibrary()
        } else {
            LibraryWindowController.shared.prepareLibraryView()
        }
        bringWindowToFront()
    }

    public func showAI4SModels(tab: Int = 0) {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openAI4SModels(tab: tab)
        } else {
            NSWorkspace.shared.open(AI4SModelService.webModelsURL)
        }
        bringWindowToFront()
    }

    public func showSettings() {
        if #available(macOS 13.0, *) {
            CampusAppStore.shared.openSettings()
        }
        bringWindowToFront()
    }

    public func updateNetworkData(_ data: CampusNetworkData) {
        if #available(macOS 13.0, *) {
            DispatchQueue.main.async {
                CampusAppStore.shared.updateNetworkData(data)
            }
        }
    }

    public func updateSpeed(compact: String) {
        if #available(macOS 13.0, *) {
            DispatchQueue.main.async {
                CampusAppStore.shared.updateSpeed(compact: compact)
            }
        }
    }
}
