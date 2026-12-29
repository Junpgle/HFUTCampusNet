import SwiftUI
import AppKit

/// 极简液态玻璃柱状图数据点（供「用量统计」与「综合画像」共享）。
public struct LiquidGlassBarDatum: Identifiable {
    public let id: String
    public let label: String
    public let value: Double
    public let valueText: String

    public init(id: String? = nil, label: String, value: Double, valueText: String) {
        self.id = id ?? label
        self.label = label
        self.value = value
        self.valueText = valueText
    }
}

/// 简洁流畅的液态玻璃柱状图卡片（无噪点网格线、无文字重叠）。
@available(macOS 13.0, *)
public struct LiquidGlassBarChartCard: View {
    public let title: String
    public let data: [LiquidGlassBarDatum]
    public let tint: Color

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var revealed: Bool = false
    @State private var hasAppearedOnce: Bool = false
    @State private var hoveredID: String? = nil
    @State private var revealWorkItem: DispatchWorkItem? = nil

    public init(title: String, data: [LiquidGlassBarDatum], tint: Color) {
        self.title = title
        self.data = data
        self.tint = tint
    }

    private var dataSignature: String {
        data.map { "\($0.id):\($0.value)" }.joined(separator: "|")
    }

    private func triggerReveal() {
        revealWorkItem?.cancel()
        if reduceMotion {
            revealed = true
            hasAppearedOnce = true
            return
        }
        var transaction = Transaction()
        transaction.disablesAnimations = true
        withTransaction(transaction) {
            revealed = false
        }
        let work = DispatchWorkItem {
            revealed = true
            hasAppearedOnce = true
        }
        revealWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.016, execute: work)
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(title)
                .font(.system(size: 12.5, weight: .semibold))
                .foregroundStyle(.secondary)

            if data.isEmpty {
                Text("暂无统计数据")
                    .font(.system(size: 12.5))
                    .foregroundStyle(.tertiary)
                    .frame(maxWidth: .infinity, minHeight: 132)
            } else {
                let finiteValues = data.map(\.value).filter { $0.isFinite && $0 >= 0 }
                let maxVal = max(0.01, finiteValues.max() ?? 1.0)
                HStack(alignment: .bottom, spacing: 10) {
                    ForEach(Array(data.enumerated()), id: \.element.id) { idx, item in
                        let safeValue = (item.value.isFinite && item.value >= 0) ? item.value : 0
                        let ratio = max(0.03, min(1.0, safeValue / maxVal))
                        let isHovered = hoveredID == item.id
                        let targetHeight = max(6, CGFloat(ratio) * 116)
                        let barHeight = (reduceMotion || revealed) ? targetHeight : 3
                        let stagger = Double(min(idx, 12)) * 0.032
                        let growAnim = (hasAppearedOnce ? CampusMotion.barRedraw : CampusMotion.barGrow).delay(stagger)

                        VStack(spacing: 6) {
                            Text(item.valueText)
                                .font(.system(size: 10.5, weight: .medium).monospacedDigit())
                                .foregroundStyle(isHovered ? tint : .secondary)
                                .lineLimit(1)
                                .minimumScaleFactor(0.75)
                                .opacity((reduceMotion || revealed) ? 1 : 0)
                                .offset(y: (reduceMotion || revealed) ? 0 : 6)
                                .animation(CampusMotion.smooth.delay(0.14 + stagger), value: revealed)

                            RoundedRectangle(cornerRadius: 6, style: .continuous)
                                .fill(
                                    LinearGradient(
                                        colors: [isHovered ? tint : tint.opacity(0.95), tint.opacity(isHovered ? 0.72 : 0.50)],
                                        startPoint: .top,
                                        endPoint: .bottom
                                    )
                                )
                                .frame(maxWidth: 38)
                                .frame(height: barHeight)
                                .scaleEffect(
                                    x: (!reduceMotion && isHovered) ? 1.06 : 1.0,
                                    y: (!reduceMotion && isHovered) ? 1.03 : 1.0,
                                    anchor: .bottom
                                )
                                .shadow(color: tint.opacity((!reduceMotion && isHovered) ? 0.35 : 0), radius: 8, y: 2)
                                .animation(growAnim, value: revealed)
                                .animation(CampusMotion.snappy, value: isHovered)

                            Text(item.label)
                                .font(.system(size: 10.5).monospacedDigit())
                                .foregroundStyle(isHovered ? .primary : .tertiary)
                                .lineLimit(1)
                                .minimumScaleFactor(0.7)
                        }
                        .frame(maxWidth: .infinity)
                        .contentShape(Rectangle())
                        .onHover { hovering in
                            if hovering {
                                hoveredID = item.id
                            } else if hoveredID == item.id {
                                hoveredID = nil
                            }
                        }
                    }
                }
                .frame(height: 158, alignment: .bottom)
            }
        }
        .padding(18)
        .liquidGlassCard(cornerRadius: 18)
        .onAppear {
            triggerReveal()
        }
        .onChange(of: dataSignature) { _ in
            triggerReveal()
        }
        .onChange(of: reduceMotion) { newValue in
            if newValue {
                revealWorkItem?.cancel()
                revealed = true
            }
        }
        .onDisappear {
            revealWorkItem?.cancel()
        }
    }
}

/// 极简 macOS 27 SwiftUI Liquid Glass 用量统计视图（校园网 / 宿舍电费 / 一卡通）。
@available(macOS 13.0, *)
public struct CampusUsageStatsView: View {
    @ObservedObject var store: CampusAppStore
    @State private var showAllRecords: Bool = false
    @State private var showOnlineDevices: Bool = false
    @State private var pendingKickDevice: OnlineDeviceSession? = nil

    public init(store: CampusAppStore) {
        self.store = store
    }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                WebVPNNotice(isAI4S: false)
                Group {
                    switch store.usageTab {
                    case 0: networkSection
                    case 1: electricitySection
                    default: campusCardSection
                    }
                }
                .id(store.usageTab)
                .transition(.opacity.combined(with: .offset(y: 6)))
            }
            .animation(CampusMotion.snappy, value: store.usageTab)
            .padding(.horizontal, 24)
            .padding(.vertical, 18)
            .frame(maxWidth: 1080)
            .frame(maxWidth: .infinity)
        }
        .onChange(of: store.usageTab) { _ in
            showAllRecords = false
        }
        .alert(
            "强制下线该终端？",
            isPresented: Binding(
                get: { pendingKickDevice != nil },
                set: { if !$0 { pendingKickDevice = nil } }
            ),
            presenting: pendingKickDevice
        ) { dev in
            Button("取消", role: .cancel) {}
            Button("强制下线", role: .destructive) {
                store.kickOnlineDevice(dev)
            }
        } message: { dev in
            Text("将立即断开 \(dev.ip)（\(dev.formattedMAC)）的校园网连接。如果该终端是当前这台 Mac，本机校园网也会同步断开。")
        }
    }

    // MARK: - 校园网

    private var networkSection: some View {
        let todayMB = max(0, store.todayFlowMB)
        let monthMB = max(0, max(store.networkData.usedMB ?? 0, CampusHistoryManager.shared.currentMonthUsedFlowMB ?? 0))
        let records = Array(CampusHistoryManager.shared.getPastDaysFlowRecords(days: 30).reversed())
        let chartData = records.prefix(10).reversed().map { rec -> LiquidGlassBarDatum in
            let shortDate = String(rec.dateString.suffix(5))
            let delta = max(0, rec.dailyDeltaMB)
            let valGB = delta / 1024.0
            let label = delta >= 1024 ? String(format: "%.1fG", valGB) : String(format: "%.0fM", delta)
            return LiquidGlassBarDatum(label: shortDate, value: delta, valueText: label)
        }

        return VStack(alignment: .leading, spacing: 16) {
            LiquidGlassGroup(spacing: 12) {
                HStack(spacing: 12) {
                    kpiCard(title: "今日用量", value: formatMB(todayMB), color: .blue)
                    kpiCard(title: "本月已用", value: formatMB(monthMB), color: .indigo)
                    kpiCard(title: "账户余额", value: store.networkData.balance, color: .green)
                }
            }
            .campusStaggeredAppear(index: 0)

            VStack(spacing: 12) {
                progressRow(
                    title: "今日限额 · \(CampusHistoryManager.shared.dailyResetCountdownString)",
                    valueText: "\(formatMB(todayMB)) / 30 GB",
                    ratio: todayMB / (30.0 * 1024.0),
                    tint: .blue
                )
                progressRow(
                    title: "本月免费额度 · \(CampusHistoryManager.shared.monthlyResetCountdownString)",
                    valueText: "\(formatMB(monthMB)) / 200 GB",
                    ratio: monthMB / (200.0 * 1024.0),
                    tint: monthMB > 200 * 1024 ? .orange : .green
                )
                HStack(spacing: 8) {
                    Text("消费保护 \(store.networkData.flowProtection)")
                        .font(.system(size: 11, weight: .medium))
                        .foregroundStyle(.secondary)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3)
                        .background(Color.primary.opacity(0.05), in: Capsule())
                    Text("在线终端 \(store.networkData.onlineDevices.count)/3 台")
                        .font(.system(size: 11, weight: .medium))
                        .foregroundStyle(.secondary)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3)
                        .background(Color.primary.opacity(0.05), in: Capsule())
                    Spacer()
                    Button("自服务授权") {
                        LoginWebViewController.shared.showLoginWindow()
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 11.5))
                    Button("自服务网页") {
                        if let url = URL(string: "https://xywzz.hfut.edu.cn:8443/Self/dashboard") {
                            NSWorkspace.shared.open(url)
                        }
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 11.5))
                }
            }
            .padding(18)
            .liquidGlassCard(cornerRadius: 18)
            .campusStaggeredAppear(index: 1)

            if !store.networkData.onlineDevices.isEmpty {
                DisclosureGroup(isExpanded: $showOnlineDevices) {
                    VStack(spacing: 6) {
                        ForEach(store.networkData.onlineDevices, id: \.sessionId) { dev in
                            let isKicking = store.kickingDeviceSessionIds.contains(dev.sessionId)
                            HStack(spacing: 12) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(dev.displayTitle)
                                        .font(.system(size: 12.5, weight: .medium))
                                    Text("\(dev.ip) · \(dev.formattedMAC)")
                                        .font(.system(size: 11, design: .monospaced))
                                        .foregroundStyle(.tertiary)
                                }
                                Spacer()
                                Text(String(format: "%.0f MB", dev.usedFlowMB))
                                    .font(.system(size: 11.5).monospacedDigit())
                                    .foregroundStyle(.secondary)
                                Button {
                                    pendingKickDevice = dev
                                } label: {
                                    HStack(spacing: 4) {
                                        if isKicking {
                                            ProgressView()
                                                .controlSize(.small)
                                        } else {
                                            Image(systemName: "wifi.slash")
                                        }
                                        Text(isKicking ? "下线中..." : "强制下线")
                                    }
                                    .padding(.horizontal, 2)
                                }
                                .liquidGlassButton(prominent: false)
                                .controlSize(.small)
                                .tint(.red)
                                .disabled(isKicking)
                            }
                            .padding(.horizontal, 12)
                            .padding(.vertical, 6)
                            .background(Color.primary.opacity(0.03), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                        }
                    }
                    .padding(.top, 8)
                } label: {
                    Text("在线终端明细 (\(store.networkData.onlineDevices.count))")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundStyle(.secondary)
                }
                .padding(16)
                .liquidGlassCard(cornerRadius: 16)
            }

            LiquidGlassBarChartCard(title: "近 10 日流量趋势", data: chartData, tint: .blue)
                .campusStaggeredAppear(index: 2)

            recordListSection(
                title: "每日流量明细",
                count: records.count,
                displayedCount: showAllRecords ? records.count : min(records.count, 15)
            ) {
                ForEach(records.prefix(showAllRecords ? records.count : 15), id: \.id) { rec in
                    HStack {
                        Text(rec.dateString)
                            .font(.system(size: 13, weight: .medium).monospacedDigit())
                        Spacer()
                        Text("本月 \(formatMB(rec.totalUsedMB))")
                            .font(.system(size: 11.5).monospacedDigit())
                            .foregroundStyle(.secondary)
                        Text("+\(formatMB(rec.dailyDeltaMB))")
                            .font(.system(size: 13, weight: .semibold).monospacedDigit())
                            .foregroundStyle(.blue)
                            .frame(width: 84, alignment: .trailing)
                    }
                    .padding(.horizontal, 16)
                    .padding(.vertical, 10)
                    .contentCardSurface(cornerRadius: 12)
                }
            }
            .campusStaggeredAppear(index: 3)
        }
    }

    // MARK: - 宿舍电费

    private var electricitySection: some View {
        let records = Array(CampusHistoryManager.shared.getPastDaysElectricityRecords(days: 30).reversed())
        let avgCost: Double = {
            let recent = records.prefix(7).map(\.dailyCostRMB).filter { $0 > 0 }
            guard !recent.isEmpty else { return 0 }
            return recent.reduce(0, +) / Double(recent.count)
        }()
        let chartData = records.prefix(10).reversed().map { rec in
            LiquidGlassBarDatum(
                label: String(rec.dateString.suffix(5)),
                value: max(0, rec.dailyCostRMB),
                valueText: String(format: "%.1f元", rec.dailyCostRMB)
            )
        }

        return VStack(alignment: .leading, spacing: 16) {
            LiquidGlassGroup(spacing: 12) {
                HStack(spacing: 12) {
                    kpiCard(
                        title: "当前余额",
                        value: store.electricityData?.displayBalance ?? "--",
                        color: (store.electricityData?.isLowBalance == true) ? .red : .orange
                    )
                    kpiCard(
                        title: "剩余电量",
                        value: store.electricityData?.displayPower ?? "--",
                        color: .blue
                    )
                    kpiCard(
                        title: "近 7 日均耗",
                        value: avgCost > 0 ? String(format: "%.2f 元/天", avgCost) : "--",
                        color: .teal
                    )
                }
            }
            .campusStaggeredAppear(index: 0)

            if let elec = store.electricityData, let bal = elec.balanceRMB {
                VStack(spacing: 8) {
                    progressRow(
                        title: elec.formattedRoom,
                        valueText: String(format: "%.2f 元", bal),
                        ratio: bal / 100.0,
                        tint: elec.isLowBalance ? .red : .orange
                    )
                }
                .padding(18)
                .liquidGlassCard(cornerRadius: 18)
                .campusStaggeredAppear(index: 1)
            }

            LiquidGlassBarChartCard(title: "近 10 日电费消耗", data: chartData, tint: .orange)
                .campusStaggeredAppear(index: 2)

            recordListSection(
                title: "每日用电记录",
                count: records.count,
                displayedCount: showAllRecords ? records.count : min(records.count, 15)
            ) {
                ForEach(records.prefix(showAllRecords ? records.count : 15), id: \.id) { rec in
                    HStack {
                        Text(rec.dateString)
                            .font(.system(size: 13, weight: .medium).monospacedDigit())
                        Spacer()
                        Text(String(format: "余 %.2f 元", rec.balanceRMB))
                            .font(.system(size: 11.5).monospacedDigit())
                            .foregroundStyle(.secondary)
                        Text(String(format: "-%.2f 元", rec.dailyCostRMB))
                            .font(.system(size: 13, weight: .semibold).monospacedDigit())
                            .foregroundStyle(.orange)
                            .frame(width: 84, alignment: .trailing)
                    }
                    .padding(.horizontal, 16)
                    .padding(.vertical, 10)
                    .contentCardSurface(cornerRadius: 12)
                }
            }
            .campusStaggeredAppear(index: 3)
        }
    }

    // MARK: - 一卡通

    private var campusCardSection: some View {
        let card = store.campusCardData
        let tx = card?.transactions ?? []
        let todayStr = EmptyClassroomService.todayDateString()
        let todayExpense = tx.filter { $0.isExpense && $0.dateOnlyString == todayStr }.reduce(0) { $0 + $1.amountRMB }
        let monthPrefix = String(todayStr.prefix(7))
        let monthExpense = tx.filter { $0.isExpense && $0.monthPrefixString == monthPrefix }.reduce(0) { $0 + $1.amountRMB }
        let budget = max(1, SettingsManager.shared.campusCardDailyBudget)

        // 近 6 个月消费柱状图
        var monthlyTotals: [String: Double] = [:]
        for item in tx where item.isExpense {
            monthlyTotals[item.monthPrefixString, default: 0] += item.amountRMB
        }
        let sortedMonths = monthlyTotals.keys.sorted().suffix(8)
        let chartData = sortedMonths.map { m in
            let v = monthlyTotals[m] ?? 0
            return LiquidGlassBarDatum(label: String(m.suffix(5)), value: v, valueText: String(format: "%.0f元", v))
        }

        let breakdown = card?.expenseStructureBreakdown()

        return VStack(alignment: .leading, spacing: 16) {
            LiquidGlassGroup(spacing: 12) {
                HStack(spacing: 12) {
                    kpiCard(
                        title: "卡内余额",
                        value: card?.displayBalance ?? "--",
                        color: (card?.isLowBalance == true) ? .red : .green
                    )
                    kpiCard(
                        title: "今日消费",
                        value: String(format: "%.2f 元", todayExpense),
                        color: .orange
                    )
                    kpiCard(
                        title: "本月支出",
                        value: String(format: "%.2f 元", monthExpense),
                        color: .teal
                    )
                }
            }
            .campusStaggeredAppear(index: 0)

            VStack(spacing: 12) {
                progressRow(
                    title: "今日预算参考",
                    valueText: String(format: "%.0f / %.0f 元", todayExpense, budget),
                    ratio: todayExpense / budget,
                    tint: todayExpense > budget ? .red : .teal
                )
                if let b = breakdown {
                    HStack(spacing: 10) {
                        mealPill(label: "早", amount: b.breakfastRMB, color: .yellow)
                        mealPill(label: "午", amount: b.lunchRMB, color: .orange)
                        mealPill(label: "晚", amount: b.dinnerRMB, color: .indigo)
                        mealPill(label: "其他", amount: b.otherRMB, color: .gray)
                        Spacer()
                    }
                }
            }
            .padding(18)
            .liquidGlassCard(cornerRadius: 18)
            .campusStaggeredAppear(index: 1)

            LiquidGlassBarChartCard(title: "月度消费趋势", data: chartData, tint: .teal)
                .campusStaggeredAppear(index: 2)

            recordListSection(
                title: "交易流水",
                count: tx.count,
                displayedCount: showAllRecords ? tx.count : min(tx.count, 20)
            ) {
                ForEach(tx.prefix(showAllRecords ? tx.count : 20), id: \.id) { item in
                    HStack(spacing: 12) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(item.cleanMerchantName)
                                .font(.system(size: 13, weight: .medium))
                                .lineLimit(1)
                            Text(item.dateTimeString)
                                .font(.system(size: 11).monospacedDigit())
                                .foregroundStyle(.tertiary)
                        }
                        Spacer()
                        Text(item.sceneCategoryTag)
                            .font(.system(size: 10.5, weight: .medium))
                            .foregroundStyle(.secondary)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 2)
                            .background(Color.primary.opacity(0.06), in: Capsule())
                        Text(String(format: "%@%.2f 元", item.isExpense ? "-" : "+", item.amountRMB))
                            .font(.system(size: 13, weight: .semibold).monospacedDigit())
                            .foregroundStyle(item.isExpense ? Color.primary : Color.green)
                            .frame(width: 88, alignment: .trailing)
                    }
                    .padding(.horizontal, 16)
                    .padding(.vertical, 10)
                    .contentCardSurface(cornerRadius: 12)
                }
            }
            .campusStaggeredAppear(index: 3)
        }
    }

    // MARK: - 通用组件

    private func kpiCard(title: String, value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.system(size: 11.5, weight: .medium))
                .foregroundStyle(.secondary)
            Text(value)
                .font(.system(size: 21, weight: .bold).monospacedDigit())
                .foregroundStyle(color)
                .lineLimit(1)
                .campusNumeric(value: value)
        }
        .padding(16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .liquidGlassCard(cornerRadius: 16)
        .campusHoverLift(scale: 1.015, yOffset: -1.5, accent: color, cornerRadius: 16)
    }

    private func progressRow(title: String, valueText: String, ratio: Double, tint: Color) -> some View {
        VStack(spacing: 6) {
            HStack {
                Text(title)
                    .font(.system(size: 12.5, weight: .medium))
                Spacer()
                Text(valueText)
                    .font(.system(size: 12, weight: .medium).monospacedDigit())
                    .foregroundStyle(.secondary)
                    .campusNumeric(value: valueText)
            }
            CampusAnimatedProgressBar(ratio: ratio, tint: tint, height: 8)
        }
    }

    private func mealPill(label: String, amount: Double, color: Color) -> some View {
        HStack(spacing: 4) {
            Circle().fill(color.opacity(0.85)).frame(width: 6, height: 6)
            Text(String(format: "%@ ¥%.0f", label, amount))
                .font(.system(size: 11, weight: .medium).monospacedDigit())
                .foregroundStyle(.secondary)
        }
        .padding(.horizontal, 9)
        .padding(.vertical, 4)
        .background(Color.primary.opacity(0.05), in: Capsule())
    }

    private func recordListSection<Content: View>(
        title: String,
        count: Int,
        displayedCount: Int,
        @ViewBuilder content: () -> Content
    ) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 12) {
                Text(title)
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(.secondary)
                Spacer()
                if count > displayedCount || showAllRecords {
                    Button(showAllRecords ? "收起" : "展开全部 (\(count))") {
                        withAnimation(CampusMotion.smooth) {
                            showAllRecords.toggle()
                        }
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 12))
                }
            }
            LazyVStack(spacing: 8) {
                content()
            }
        }
    }

    private func formatMB(_ mb: Double) -> String {
        if mb >= 1024 {
            return String(format: "%.2f GB", mb / 1024.0)
        }
        return String(format: "%.0f MB", mb)
    }
}
