import SwiftUI
import AppKit

/// macOS 27 原生 SwiftUI Liquid Glass 总览仪表盘：
/// 所有卡片和按钮均为真正的 SwiftUI `Button`，拥有原生交互玻璃反馈与清晰的 Loading / Toast 响应。
@available(macOS 13.0, *)
public struct CampusDashboardView: View {
    @ObservedObject var store: CampusAppStore

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var greetingText: String {
        let hour = Calendar.current.component(.hour, from: Date())
        switch hour {
        case 5..<12: return "早上好，HFUTer"
        case 12..<14: return "中午好，HFUTer"
        case 14..<18: return "下午好，HFUTer"
        case 18..<23: return "晚上好，HFUTer"
        default: return "夜深了，HFUTer"
        }
    }

    private var dateAndWeekText: String {
        let fmt = DateFormatter()
        fmt.locale = Locale(identifier: "zh_CN")
        fmt.dateFormat = "yyyy年M月d日 EEEE"
        var text = fmt.string(from: Date())
        if let week = store.courseSchedule?.currentWeek() {
            text += "  ·  第 \(week) 教学周"
        }
        return text
    }

    private var todayFlowText: String {
        if store.todayFlowMB >= 1024.0 {
            return String(format: "%.2f GB", store.todayFlowMB / 1024.0)
        }
        return String(format: "%.0f MB", store.todayFlowMB)
    }

    private var todayLessons: [CourseLesson] {
        store.courseSchedule?.todayLessons() ?? []
    }

    private var upcomingExams: [ExamItem] {
        (store.academicSnapshot?.exams ?? []).filter { !$0.isFinished() }
    }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                WebVPNNotice(isAI4S: false)
                heroSection
                    .campusStaggeredAppear(index: 0)
                todayOverviewRow
                    .campusStaggeredAppear(index: 1)
                bentoGridSection
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 20)
            .frame(maxWidth: 1180)
            .frame(maxWidth: .infinity)
        }
        .onAppear {
            store.syncAllSnapshots()
            if store.casLoginState == .unknown
                || (store.lastAuthCheckTime.map { Date().timeIntervalSince($0) > 60 } ?? true) {
                store.checkLoginValidity(showToastOnFinish: false)
            }
        }
    }

    // MARK: - Hero 卡片

    private var casStatusPill: some View {
        let (dotColor, labelText): (Color, String) = {
            switch store.casLoginState {
            case .unknown: return (.secondary, "统一认证待检测")
            case .checking: return (.blue, "统一认证检测中…")
            case .valid: return (.green, "统一认证有效")
            case .expired: return (.orange, "统一认证已失效")
            case .notLoggedIn: return (.secondary, "统一认证未登录")
            case .unreachable: return (.red, "统一认证无法验证")
            case .notApplicable: return (.secondary, "统一认证待检测")
            }
        }()

        let checkTimeStr: String = {
            guard let t = store.lastAuthCheckTime else { return "尚未检测" }
            let f = DateFormatter()
            f.dateFormat = "HH:mm:ss"
            return "检测于 \(f.string(from: t))"
        }()

        let tooltip = """
        统一身份认证：\(store.casLoginState.detailText)
        校园网网关：\(store.portalLoginState.detailText)
        自服务会话：\(store.selfServiceLoginState.detailText)
        \(checkTimeStr)（点击重新检测或登录）
        """

        return Button {
            if store.casLoginState.needsLoginAction {
                store.openUnifiedSSO()
            } else {
                store.checkLoginValidity(showToastOnFinish: true)
            }
        } label: {
            HStack(spacing: 6) {
                if case .checking = store.casLoginState {
                    ProgressView().controlSize(.mini)
                } else {
                    CampusPulsingStatusDot(color: dotColor, isPulsing: false, size: 7.5)
                }
                Text(labelText)
                    .font(.system(size: 11.5, weight: .medium))
                    .foregroundStyle(.primary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 7)
            .liquidGlassPill(interactive: true)
            .animation(CampusMotion.snappy, value: store.casLoginState)
        }
        .buttonStyle(.plain)
        .help(tooltip)
    }

    private var heroSection: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack(alignment: .top, spacing: 16) {
                VStack(alignment: .leading, spacing: 5) {
                    Text(greetingText)
                        .font(.system(size: 26, weight: .bold))
                        .foregroundStyle(.primary)
                    Text(dateAndWeekText)
                        .font(.system(size: 13))
                        .foregroundStyle(.secondary)
                }

                Spacer(minLength: 12)

                HStack(spacing: 8) {
                    casStatusPill

                    // 实时状态胶囊（网速休眠时隐藏 0B/s 数值）
                    HStack(spacing: 8) {
                        CampusPulsingStatusDot(
                            color: store.isPortalOnline ? .green : .orange,
                            isPulsing: store.isPortalOnline && !store.isSpeedMonitorSleeping,
                            size: 8
                        )
                        Text(
                            store.isSpeedMonitorSleeping || !store.isPortalOnline
                                ? store.portalLabel
                                : "\(store.portalLabel) · \(store.speedCompact)"
                        )
                            .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                            .foregroundStyle(.primary)
                            .lineLimit(1)
                            .campusNumeric(value: store.speedCompact)
                    }
                    .padding(.horizontal, 13)
                    .padding(.vertical, 7)
                    .liquidGlassPill(interactive: false)
                    .help(store.isSpeedMonitorSleeping ? "网速采样已休眠（省电模式）" : "校园网连接与实时网速")
                }
            }

            LiquidGlassGroup(spacing: 10) {
                HStack(spacing: 10) {
                    if store.isPortalOnline {
                        Button {
                            store.logoutPortal()
                        } label: {
                            HStack(spacing: 6) {
                                if store.isLoggingOutPortal {
                                    ProgressView()
                                        .controlSize(.small)
                                } else {
                                    Image(systemName: "wifi.slash")
                                }
                                Text(store.isLoggingOutPortal ? "登出中..." : "登出校园网")
                            }
                            .padding(.horizontal, 4)
                        }
                        .liquidGlassButton(prominent: false)
                        .tint(.red)
                        .disabled(store.isLoggingOutPortal)
                    } else {
                        Button {
                            store.loginPortal()
                        } label: {
                            HStack(spacing: 6) {
                                if store.isLoggingInPortal {
                                    ProgressView()
                                        .controlSize(.small)
                                } else {
                                    Image(systemName: "wifi")
                                }
                                Text(store.portalButtonTitle)
                            }
                            .padding(.horizontal, 4)
                        }
                        .liquidGlassButton(prominent: store.canLoginPortal)
                        .disabled(!store.canLoginPortal || store.isLoggingInPortal)
                    }

                    Button {
                        store.openUnifiedSSO()
                    } label: {
                        Label(
                            store.isUnifiedSSOAuthenticated ? "统一身份已认证" : "统一身份认证",
                            systemImage: store.isUnifiedSSOAuthenticated ? "checkmark.seal.fill" : "person.badge.key"
                        )
                        .padding(.horizontal, 4)
                    }
                    .liquidGlassButton(prominent: false)
                    .disabled(store.isUnifiedSSOAuthenticated)
                    .help(store.isUnifiedSSOAuthenticated
                          ? "统一身份认证会话有效，无需重复登录；点击上方「统一认证有效」可重新检测"
                          : "打开统一身份认证登录窗口")

                    Button {
                        store.refreshAll()
                    } label: {
                        HStack(spacing: 6) {
                            if store.isRefreshing {
                                ProgressView()
                                    .controlSize(.small)
                            } else {
                                Image(systemName: "arrow.clockwise")
                            }
                            Text(store.isRefreshing ? "刷新中..." : "立即刷新")
                        }
                        .padding(.horizontal, 4)
                    }
                    .liquidGlassButton(prominent: false)
                    .disabled(store.isRefreshing)

                    Button {
                        store.toggleDesktopWidget()
                    } label: {
                        Label(
                            store.widgetVisible ? "隐藏小组件" : "桌面小组件",
                            systemImage: store.widgetVisible ? "macwindow.badge.plus" : "macwindow.on.rectangle"
                        )
                        .padding(.horizontal, 4)
                    }
                    .liquidGlassButton(prominent: false)

                    Spacer()
                }
            }
        }
        .padding(22)
        .liquidGlassCard(cornerRadius: 22, interactive: false)
    }

    // MARK: - 8 张可点击 Bento 液态玻璃卡片

    private var bentoGridSection: some View {
        let columns = [GridItem(.adaptive(minimum: 205, maximum: 300), spacing: 14)]

        return LiquidGlassGroup(spacing: 14) {
            LazyVGrid(columns: columns, spacing: 14) {
                academicTile
                    .campusStaggeredAppear(index: 2, yOffset: 10)
                courseTile
                    .campusStaggeredAppear(index: 3, yOffset: 10)

                BentoCardButton(
                    title: "校园网流量",
                    symbol: "wifi",
                    accent: .blue,
                    value: todayFlowText,
                    detail: "本月 \(store.networkData.formattedUsed) · 余额 \(store.networkData.balance)"
                ) {
                    store.openHistoryStats(mode: 0)
                }
                .campusStaggeredAppear(index: 4, yOffset: 10)

                electricityCard
                    .campusStaggeredAppear(index: 5, yOffset: 10)
                campusCardTile
                    .campusStaggeredAppear(index: 6, yOffset: 10)
                emptyRoomTile
                    .campusStaggeredAppear(index: 7, yOffset: 10)
                libraryTile
                    .campusStaggeredAppear(index: 7, yOffset: 10)

                BentoCardButton(
                    title: "综合画像",
                    symbol: "person.text.rectangle.fill",
                    accent: .cyan,
                    value: "EHALL 画像",
                    detail: "餐饮消费 · 学业成就 · 综合素养"
                ) {
                    store.openStudentPortrait()
                }
                .campusStaggeredAppear(index: 7, yOffset: 10)

                ai4sTile
                    .campusStaggeredAppear(index: 7, yOffset: 10)
            }
        }
    }

    private var ai4sTile: some View {
        let val: String
        let detail: String
        if let snap = store.ai4sSnapshot {
            val = "\(snap.apiKeys.count) 个 Key"
            let tokens = AI4SNumberFormatter.formatTokens(snap.usageSummary30d.totalTokens)
            detail = "\(snap.allSelectableModelIds.count) 个可用模型 · 30天 \(tokens) tok"
        } else {
            val = "模型与 API"
            detail = "API Key 管理 · 模型广场 · 试验场"
        }
        return BentoCardButton(
            title: "AI4S 模型",
            symbol: "cpu",
            accent: .mint,
            value: val,
            detail: detail
        ) {
            store.openAI4SModels()
        }
    }

    private var electricityCard: some View {
        let val: String
        let detail: String
        let isLow: Bool
        if let elec = store.electricityData {
            val = elec.displayBalance
            detail = "\(elec.formattedRoom) · \(elec.displayPower)"
            isLow = elec.isLowBalance
        } else if SettingsManager.shared.isDormConfigured {
            val = "获取中…"
            detail = "\(SettingsManager.shared.dormCampus) \(SettingsManager.shared.dormBuilding)-\(SettingsManager.shared.dormRoom)"
            isLow = false
        } else {
            val = "未配置"
            detail = "点击前往绑定宿舍电费"
            isLow = false
        }
        return BentoCardButton(
            title: "宿舍电费",
            symbol: "bolt.fill",
            accent: isLow ? .red : .orange,
            value: val,
            valueColor: isLow ? .red : .primary,
            detail: detail
        ) {
            if SettingsManager.shared.isDormConfigured {
                store.openHistoryStats(mode: 1)
            } else {
                store.openSettings()
            }
        }
    }

    private var campusCardTile: some View {
        let val: String
        let detail: String
        let isLow: Bool
        if let card = store.campusCardData {
            val = card.displayBalance
            isLow = card.isLowBalance
            if let latest = card.transactions.first {
                let sign = latest.isExpense ? "-" : "+"
                detail = "最近：\(latest.cleanMerchantName) \(sign)\(String(format: "%.2f", latest.amountRMB))"
            } else {
                detail = "卡状态：\(card.cardStatusText)"
            }
        } else {
            val = "--"
            isLow = false
            detail = "点击查看消费账单与分析"
        }
        return BentoCardButton(
            title: "校园一卡通",
            symbol: "creditcard.fill",
            accent: .teal,
            value: val,
            valueColor: isLow ? .red : .primary,
            detail: detail
        ) {
            store.openHistoryStats(mode: 2)
        }
    }

    private var courseTile: some View {
        let val: String
        let detail: String
        if let schedule = store.courseSchedule {
            if let current = schedule.currentLesson() {
                val = current.courseName
                detail = "正在上课 · \(current.formattedTime) · \(current.classroom ?? "待定")"
            } else if let next = schedule.nextLesson() {
                val = next.courseName
                detail = "下节 \(next.formattedStartTime) · \(next.classroom ?? "待定")"
            } else if !todayLessons.isEmpty {
                val = "今日已完课"
                detail = "共 \(todayLessons.count) 节课 · 点击查看全周课表"
            } else {
                val = "今日无课"
                detail = "点击查看全周课程表"
            }
        } else {
            val = "未同步"
            detail = "统一认证登录后自动同步课表"
        }
        return BentoCardButton(
            title: "今日课程",
            symbol: "calendar",
            accent: .indigo,
            value: val,
            detail: detail
        ) {
            store.openCourseSchedule()
        }
    }

    private var academicTile: some View {
        let val: String
        let detail: String
        let targetMode: Int
        if let snap = store.academicSnapshot {
            if let nearest = upcomingExams.first {
                val = nearest.countdownBadgeText()
                detail = "\(nearest.courseName) · \(nearest.dateString)"
                targetMode = 1
            } else if let gpa = snap.overallWeightedGPA {
                val = String(format: "GPA %.2f", gpa)
                detail = "已修 \(String(format: "%.1f", snap.totalEarnedCredits)) 学分 · \(snap.allGrades.count) 门成绩"
                targetMode = 0
            } else {
                val = "暂无排考"
                detail = "点击查看成绩单与培养方案"
                targetMode = 0
            }
        } else {
            val = "--"
            detail = "点击同步成绩、排考与培养方案"
            targetMode = 0
        }
        return BentoCardButton(
            title: "考试与成绩",
            symbol: "graduationcap.fill",
            accent: .purple,
            value: val,
            detail: detail
        ) {
            store.openAcademic(mode: targetMode)
        }
    }

    private var emptyRoomTile: some View {
        let val = store.cachedRoomsCount > 0 ? "\(store.emptyRoomsFreeNow) 间空闲" : "查询教室"
        let detail = store.cachedRoomsCount > 0
            ? "\(store.preferredCampus.displayName) · 共缓存 \(store.cachedRoomsCount) 间教室"
            : "\(store.preferredCampus.displayName) · 点击刷新今日空教室"
        return BentoCardButton(
            title: "自习教室",
            symbol: "building.2.fill",
            accent: .green,
            value: val,
            detail: detail
        ) {
            store.openEmptyClassroom()
        }
    }

    private var libraryTile: some View {
        let count = store.currentLoans.count
        let val = count > 0 ? "\(count) 本在借" : "无在借图书"
        let detail: String
        if let nearest = store.nearestDueBook, let days = nearest.daysRemaining {
            let hint = days < 0 ? "已逾期 \(-days) 天" : "剩 \(days) 天应还"
            detail = "\(hint) · \(nearest.title)"
        } else {
            detail = "支持在借查询与校内 OPAC 检索"
        }
        return BentoCardButton(
            title: "图书馆借阅",
            symbol: "books.vertical.fill",
            accent: .brown,
            value: val,
            detail: detail
        ) {
            store.openLibrary()
        }
    }

    // MARK: - 今日课表与排考速览

    private var todayOverviewRow: some View {
        HStack(alignment: .top, spacing: 14) {
            // 近期排考卡片（优先级最高，置于最前）
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    Label("近期排考提醒", systemImage: "clock.badge.exclamationmark")
                        .font(.system(size: 13.5, weight: .semibold))
                    Spacer()
                    Button("排考与校历") {
                        store.openAcademic(mode: 1)
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 12))
                }

                if upcomingExams.isEmpty {
                    Text("暂无待考科目，同步教务后将自动显示考试倒计时。")
                        .font(.system(size: 12.5))
                        .foregroundStyle(.secondary)
                        .padding(.vertical, 12)
                } else {
                    VStack(spacing: 8) {
                        ForEach(upcomingExams.prefix(5), id: \.id) { exam in
                            HStack(spacing: 10) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(exam.courseName)
                                        .font(.system(size: 12.5, weight: .medium))
                                        .lineLimit(1)
                                    Text("\(exam.dateTimeString) · \(exam.displayLocation)")
                                        .font(.system(size: 11))
                                        .foregroundStyle(.tertiary)
                                        .lineLimit(1)
                                }
                                Spacer()
                                Text(exam.countdownBadgeText())
                                    .font(.system(size: 10.5, weight: .semibold).monospacedDigit())
                                    .foregroundStyle(.purple)
                                    .padding(.horizontal, 7)
                                    .padding(.vertical, 2)
                                    .background(Color.purple.opacity(0.14), in: Capsule())
                            }
                            .padding(.vertical, 4)
                        }
                    }
                }
            }
            .padding(18)
            .frame(maxWidth: .infinity, alignment: .leading)
            .liquidGlassCard(cornerRadius: 20, interactive: false)

            // 今日课表卡片
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    Label("今日课表安排", systemImage: "calendar.day.timeline.left")
                        .font(.system(size: 13.5, weight: .semibold))
                    Spacer()
                    Button("查看全部") {
                        store.openCourseSchedule()
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 12))
                }

                if todayLessons.isEmpty {
                    Text("今天没有课程安排，适合自习或休息。")
                        .font(.system(size: 12.5))
                        .foregroundStyle(.secondary)
                        .padding(.vertical, 12)
                } else {
                    VStack(spacing: 8) {
                        ForEach(todayLessons.prefix(5), id: \.id) { lesson in
                            let ongoing = lesson.isOngoing()
                            HStack(spacing: 10) {
                                Text(lesson.formattedStartTime)
                                    .font(.system(size: 12, weight: .semibold).monospacedDigit())
                                    .foregroundStyle(ongoing ? Color.accentColor : Color.secondary)
                                    .frame(width: 44, alignment: .leading)
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(lesson.courseName)
                                        .font(.system(size: 12.5, weight: .medium))
                                        .lineLimit(1)
                                    Text(lesson.classroom ?? "教室待定")
                                        .font(.system(size: 11))
                                        .foregroundStyle(.tertiary)
                                        .lineLimit(1)
                                }
                                Spacer()
                                if ongoing {
                                    HStack(spacing: 5) {
                                        CampusPulsingStatusDot(color: .accentColor, isPulsing: true, size: 5.5)
                                        Text("进行中")
                                            .font(.system(size: 10.5, weight: .semibold))
                                            .foregroundStyle(Color.accentColor)
                                    }
                                    .padding(.horizontal, 7)
                                    .padding(.vertical, 2)
                                    .background(Color.accentColor.opacity(0.14), in: Capsule())
                                }
                            }
                            .padding(.vertical, 4)
                        }
                    }
                }
            }
            .padding(18)
            .frame(maxWidth: .infinity, alignment: .leading)
            .liquidGlassCard(cornerRadius: 20, interactive: false)
        }
    }
}

/// 可点击的原生 SwiftUI Liquid Glass Bento 卡片按钮。
@available(macOS 13.0, *)
private struct BentoCardButton: View {
    let title: String
    let symbol: String
    let accent: Color
    let value: String
    var valueColor: Color = .primary
    let detail: String
    let action: () -> Void

    @State private var isHovering = false

    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 14) {
                HStack(spacing: 10) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 10, style: .continuous)
                            .fill(accent.opacity(0.18))
                            .frame(width: 32, height: 32)
                        Image(systemName: symbol)
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundStyle(accent)
                    }

                    Text(title)
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)

                    Spacer(minLength: 4)

                    Image(systemName: "chevron.right")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(isHovering ? .primary : .tertiary)
                        .offset(x: isHovering ? 2 : 0)
                }

                VStack(alignment: .leading, spacing: 4) {
                    Text(value)
                        .font(.system(size: 21, weight: .bold).monospacedDigit())
                        .foregroundStyle(valueColor)
                        .lineLimit(1)
                        .campusNumeric(value: value)
                    Text(detail)
                        .font(.system(size: 11.5))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            }
            .padding(16)
            .frame(maxWidth: .infinity, minHeight: 128, alignment: .leading)
            .contentShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
            .liquidGlassCard(
                cornerRadius: 20,
                interactive: true,
                tint: isHovering ? accent.opacity(0.08) : nil
            )
            .overlay(
                RoundedRectangle(cornerRadius: 20, style: .continuous)
                    .stroke(accent.opacity(isHovering ? 0.30 : 0), lineWidth: 1)
                    .allowsHitTesting(false)
            )
            .scaleEffect(isHovering ? 1.012 : 1.0)
            .offset(y: isHovering ? -2 : 0)
            .animation(CampusMotion.snappy, value: isHovering)
        }
        .buttonStyle(.plain)
        .onHover { hovering in
            isHovering = hovering
        }
    }
}
