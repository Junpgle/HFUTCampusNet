import SwiftUI
import AppKit

/// 培养方案树形节点（去除扁平表格与 ASCII 线/emoji 堆砌，构建清晰可折叠层级）。
private struct ProgramTreeNode: Identifiable {
    let id: String
    let item: ProgramModuleItem
    var children: [ProgramTreeNode] = []

    static func build(from flat: [ProgramModuleItem]) -> [ProgramTreeNode] {
        var roots: [ProgramTreeNode] = []
        for mod in flat {
            let node = ProgramTreeNode(id: mod.id, item: mod, children: [])
            if mod.level <= 0 || roots.isEmpty {
                roots.append(node)
            } else if mod.level == 1 {
                roots[roots.count - 1].children.append(node)
            } else {
                let rIdx = roots.count - 1
                if !roots[rIdx].children.isEmpty {
                    let cIdx = roots[rIdx].children.count - 1
                    roots[rIdx].children[cIdx].children.append(node)
                } else {
                    roots[rIdx].children.append(node)
                }
            }
        }
        return roots
    }
}

/// 现代 macOS 27 SwiftUI Liquid Glass 教务学业视图。
/// 四个子模块统一顶部 28pt 玻璃控制栏 + 分层卡片 + 可折叠培养方案树。
@available(macOS 13.0, *)
public struct CampusAcademicView: View {
    @ObservedObject var store: CampusAppStore

    @State private var selectedTermIndex: Int = 0
    @State private var expandedGradeIDs: Set<String> = []
    @State private var expandedProgramIDs: Set<String> = []
    @State private var textbookQuery: String = ""
    @State private var showFinishedExams: Bool = false
    @State private var showExamForecasts: Bool = true

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var snapshot: AcademicDataSnapshot? { store.academicSnapshot }
    private var termGroups: [TermGradeGroup] { snapshot?.termGroups ?? [] }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                WebVPNNotice(isAI4S: false)
                if store.academicTab == 0 && !termGroups.isEmpty {
                    contextualControlBar
                }
                Group {
                    switch store.academicTab {
                    case 0: gradesSection
                    case 1: examsAndCalendarSection
                    case 2: programSection
                    default: textbooksAndSurveysSection
                    }
                }
                .id(store.academicTab)
                .transition(.opacity.combined(with: .offset(y: 6)))
            }
            .animation(CampusMotion.snappy, value: store.academicTab)
            .padding(.horizontal, 24)
            .padding(.vertical, 18)
            .frame(maxWidth: 1120)
            .frame(maxWidth: .infinity)
        }
        .onAppear {
            syncExpandedDefaults()
            if snapshot == nil {
                store.syncAcademic()
            }
        }
        .onChange(of: store.academicSnapshot?.lastSyncTime) { _ in
            syncExpandedDefaults()
        }
    }

    // MARK: - 上下文辅助操作（主分段 Tab、官方校历、导出与云同步已移至 Toolbar）

    private var contextualControlBar: some View {
        HStack(spacing: 10) {
            Picker("", selection: $selectedTermIndex) {
                ForEach(termGroups.indices, id: \.self) { idx in
                    Text("\(termGroups[idx].termName) (\(termGroups[idx].grades.count))").tag(idx)
                }
                Divider()
                Text("全部学期 (\(snapshot?.allGrades.count ?? 0))").tag(-1)
            }
            .labelsHidden()
            .frame(maxWidth: 230)

            Spacer(minLength: 8)
        }
    }

    // MARK: - Tab 0: 成绩与 GPA

    private var displayedGrades: [GradeItem] {
        guard let snap = snapshot else { return [] }
        if selectedTermIndex >= 0 && selectedTermIndex < termGroups.count {
            return termGroups[selectedTermIndex].grades
        }
        return snap.allGrades
    }

    private var displayedTermGroup: TermGradeGroup? {
        guard selectedTermIndex >= 0 && selectedTermIndex < termGroups.count else { return nil }
        return termGroups[selectedTermIndex]
    }

    private var gradesSection: some View {
        let gpaVal = displayedTermGroup?.weightedGPA ?? snapshot?.overallWeightedGPA
        let scoreVal = displayedTermGroup?.weightedScore ?? snapshot?.overallWeightedScore
        let totalCredits = displayedTermGroup?.totalCredits ?? snapshot?.totalEarnedCredits ?? 0

        return VStack(alignment: .leading, spacing: 16) {
            LiquidGlassGroup(spacing: 12) {
                HStack(spacing: 12) {
                    academicKPI(
                        title: displayedTermGroup == nil ? "总加权 GPA" : "学期加权 GPA",
                        value: gpaVal.map { String(format: "%.3f", $0) } ?? "--",
                        accent: .purple
                    )
                    academicKPI(
                        title: "加权均分",
                        value: scoreVal.map { String(format: "%.1f 分", $0) } ?? "--",
                        accent: .blue
                    )
                    academicKPI(
                        title: "已获学分 / 门数",
                        value: String(format: "%.1f 分 · %d 门", totalCredits, displayedGrades.count),
                        accent: .green
                    )
                }
            }
            .campusStaggeredAppear(index: 0)

            if let ranks = snapshot?.yearGpaRanks, !ranks.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    HStack {
                        Label("历年专业排名", systemImage: "trophy.fill")
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundStyle(.purple)
                        Spacer()
                        Text("按学年总学分绩点统计")
                            .font(.system(size: 11))
                            .foregroundStyle(.tertiary)
                    }

                    let columns = [GridItem(.adaptive(minimum: 190, maximum: 280), spacing: 10)]
                    LazyVGrid(columns: columns, spacing: 10) {
                        ForEach(ranks, id: \.id) { r in
                            let isCurrentYear = displayedTermGroup?.termName.contains(r.academicYear) == true
                            VStack(alignment: .leading, spacing: 8) {
                                HStack(spacing: 6) {
                                    Text("\(r.academicYear) 学年")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundStyle(.secondary)
                                    Spacer(minLength: 4)
                                    if isCurrentYear {
                                        Text("当前学年")
                                            .font(.system(size: 10, weight: .semibold))
                                            .foregroundStyle(.purple)
                                            .padding(.horizontal, 6)
                                            .padding(.vertical, 1.5)
                                            .background(Color.purple.opacity(0.14), in: Capsule())
                                    }
                                }

                                HStack(alignment: .firstTextBaseline) {
                                    Text("第 \(r.majorRank) 名")
                                        .font(.system(size: 19, weight: .bold).monospacedDigit())
                                        .foregroundStyle(.purple)
                                    Spacer(minLength: 6)
                                    Text("总绩点 \(r.totalGpaPoints)")
                                        .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                                        .foregroundStyle(.secondary)
                                }
                            }
                            .padding(.horizontal, 14)
                            .padding(.vertical, 12)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .contentCardSurface(
                                cornerRadius: 12,
                                tint: isCurrentYear ? Color.purple.opacity(0.08) : nil
                            )
                            .overlay(
                                RoundedRectangle(cornerRadius: 12, style: .continuous)
                                    .strokeBorder(
                                        isCurrentYear ? Color.purple.opacity(0.28) : Color.clear,
                                        lineWidth: 1
                                    )
                            )
                            .campusHoverLift(scale: 1.015, yOffset: -1.5, accent: .purple, cornerRadius: 12)
                        }
                    }
                    .animation(CampusMotion.snappy, value: selectedTermIndex)
                }
                .padding(16)
                .liquidGlassCard(cornerRadius: 16)
                .campusStaggeredAppear(index: 1)
            }

            if displayedGrades.isEmpty {
                emptyHintCard(icon: "graduationcap", text: "暂无成绩记录，请点击右上角云同步按钮拉取教务数据。")
            } else {
                LazyVStack(spacing: 10) {
                    ForEach(displayedGrades, id: \.id) { grade in
                        gradeCardRow(grade)
                    }
                }
                .campusStaggeredAppear(index: 2)
            }
        }
    }

    private func gradeCardRow(_ grade: GradeItem) -> some View {
        let isExpanded = expandedGradeIDs.contains(grade.id)
        let scoreColor: Color = {
            if !grade.passed { return .red }
            if let s = grade.numericScore {
                if s >= 90 { return .green }
                if s >= 80 { return .blue }
                if s >= 70 { return .orange }
            }
            return .primary
        }()

        return Button {
            withAnimation(CampusMotion.snappy) {
                if isExpanded {
                    expandedGradeIDs.remove(grade.id)
                } else {
                    expandedGradeIDs.insert(grade.id)
                }
            }
        } label: {
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 12) {
                    VStack(alignment: .leading, spacing: 3) {
                        Text(grade.courseName)
                            .font(.system(size: 13.5, weight: .semibold))
                            .foregroundStyle(.primary)
                            .lineLimit(1)
                        HStack(spacing: 8) {
                            Text(String(format: "%.1f 学分", grade.credits))
                                .font(.system(size: 11.5))
                                .foregroundStyle(.secondary)
                            if let rank = grade.majorRank {
                                Text("专业第 \(rank) 名")
                                    .font(.system(size: 11, weight: .medium))
                                    .foregroundStyle(.purple)
                                    .padding(.horizontal, 6)
                                    .padding(.vertical, 1)
                                    .background(Color.purple.opacity(0.14), in: Capsule())
                            }
                            if selectedTermIndex >= termGroups.count {
                                Text(grade.termName)
                                    .font(.system(size: 11))
                                    .foregroundStyle(.tertiary)
                            }
                        }
                    }

                    Spacer()

                    if let gpa = grade.gpa {
                        Text(String(format: "GPA %.1f", gpa))
                            .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                            .foregroundStyle(.secondary)
                    }

                    Text(grade.scoreText)
                        .font(.system(size: 14, weight: .bold).monospacedDigit())
                        .foregroundStyle(scoreColor)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 4)
                        .background(scoreColor.opacity(0.14), in: Capsule())
                        .frame(minWidth: 54)
                }

                if isExpanded && !grade.detailText.isEmpty {
                    Divider().opacity(0.35)
                    Text(grade.detailText)
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                }
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 12)
            .contentShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
            .contentCardSurface(cornerRadius: 14)
        }
        .buttonStyle(.plain)
    }

    // MARK: - Tab 1: 考试校历

    private var examsAndCalendarSection: some View {
        let info = SemesterMilestoneInfo.calculate()
        let allExams = snapshot?.exams ?? []
        let upcoming = allExams.filter { !$0.isFinished() }
        let finished = allExams.filter { $0.isFinished() }
        let forecasts = CourseExamForecastService.upcoming(officialExams: allExams)

        return VStack(alignment: .leading, spacing: 18) {
            // 学期校历进度卡片
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(info.semesterName)
                            .font(.system(size: 15, weight: .semibold))
                        Text("\(info.campusName) · \(info.startDateString) 至 \(info.endDateString)")
                            .font(.system(size: 12))
                            .foregroundStyle(.secondary)
                    }
                    Spacer()
                    Text(info.currentTeachingWeekText)
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundStyle(Color.accentColor)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 4)
                        .background(Color.accentColor.opacity(0.14), in: Capsule())
                }

                ProgressView(value: Double(max(0, min(100, info.progressPercentage))), total: 100)
                    .tint(Color.accentColor)

                HStack {
                    Text("已完成 \(info.progressPercentage)% · 剩余 \(info.remainingDays) 天")
                        .font(.system(size: 11.5).monospacedDigit())
                        .foregroundStyle(.secondary)
                    Spacer()
                    if info.daysUntilExamWeek > 0 {
                        Text("距期末考试周 \(info.daysUntilExamWeek) 天")
                            .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                            .foregroundStyle(.purple)
                    }
                }
            }
            .padding(18)
            .liquidGlassCard(cornerRadius: 18)

            // 待考列表
            VStack(alignment: .leading, spacing: 10) {
                Text("待考安排 (\(upcoming.count))")
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(.secondary)

                if upcoming.isEmpty {
                    emptyHintCard(icon: "checkmark.seal", text: "目前没有即将到来的正式排考。")
                } else {
                    ForEach(upcoming, id: \.id) { exam in
                        examRowCard(exam, finished: false)
                    }
                }
            }

            // 预测结课考试周（可折叠）
            if !forecasts.isEmpty {
                DisclosureGroup(isExpanded: $showExamForecasts) {
                    VStack(spacing: 8) {
                        ForEach(forecasts, id: \.id) { fc in
                            HStack(spacing: 12) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(fc.courseName)
                                        .font(.system(size: 13, weight: .medium))
                                    Text(fc.basisDisplayText)
                                        .font(.system(size: 11.5))
                                        .foregroundStyle(.tertiary)
                                }
                                Spacer()
                                Text(fc.predictedDateDisplayText)
                                    .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                                    .foregroundStyle(.orange)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 3)
                                    .background(Color.orange.opacity(0.14), in: Capsule())
                            }
                            .padding(.horizontal, 14)
                            .padding(.vertical, 10)
                            .background(Color.primary.opacity(0.03), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                        }
                    }
                    .padding(.top, 8)
                } label: {
                    Text("结课考试周预测 (\(forecasts.count))")
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundStyle(.secondary)
                }
                .padding(16)
                .liquidGlassCard(cornerRadius: 16)
            }

            // 已结束考试（默认折叠）
            if !finished.isEmpty {
                DisclosureGroup(isExpanded: $showFinishedExams) {
                    VStack(spacing: 8) {
                        ForEach(finished, id: \.id) { exam in
                            examRowCard(exam, finished: true)
                        }
                    }
                    .padding(.top, 8)
                } label: {
                    Text("已结束考试 (\(finished.count))")
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundStyle(.secondary)
                }
                .padding(16)
                .liquidGlassCard(cornerRadius: 16)
            }
        }
    }

    private func examRowCard(_ exam: ExamItem, finished: Bool) -> some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                Text(exam.courseName)
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(finished ? .secondary : .primary)
                Text("\(exam.dateTimeString) · \(exam.displayLocation)")
                    .font(.system(size: 12).monospacedDigit())
                    .foregroundStyle(.secondary)
            }
            Spacer()
            Text(finished ? "已结束" : exam.countdownBadgeText())
                .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
                .foregroundStyle(finished ? Color.secondary : Color.purple)
                .padding(.horizontal, 9)
                .padding(.vertical, 4)
                .background((finished ? Color.primary : Color.purple).opacity(finished ? 0.08 : 0.14), in: Capsule())
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 12)
        .contentCardSurface(cornerRadius: 14)
    }

    // MARK: - Tab 2: 培养方案（分层可折叠树）

    private var programSection: some View {
        guard let prog = snapshot?.programCompletion else {
            return AnyView(emptyHintCard(icon: "list.bullet.indent", text: "暂无培养方案数据，请点击右上角云同步按钮。"))
        }

        let roots = ProgramTreeNode.build(from: prog.modules)
        let passedRatio = prog.requiredCredits > 0 ? min(1.0, prog.passedCredits / prog.requiredCredits) : 0
        let projectedRatio = prog.requiredCredits > 0 ? min(1.0, (prog.passedCredits + prog.takingCredits) / prog.requiredCredits) : 0

        return AnyView(
            VStack(alignment: .leading, spacing: 16) {
                // 顶部毕业学分总览卡片
                VStack(alignment: .leading, spacing: 14) {
                    HStack(alignment: .top) {
                        VStack(alignment: .leading, spacing: 3) {
                            Text(prog.programName)
                                .font(.system(size: 15, weight: .semibold))
                            Text("毕业要求 \(formatCredit(prog.requiredCredits)) 学分 · 已通过 \(prog.passedCourseCount) 门 · 在修 \(prog.takingCourseCount) 门")
                                .font(.system(size: 12))
                                .foregroundStyle(.secondary)
                        }
                        Spacer()
                        Text(String(format: "%.1f%%", prog.projectedPercentageWithTaking))
                            .font(.system(size: 20, weight: .bold).monospacedDigit())
                            .foregroundStyle(.green)
                    }

                    // 双层进度条：已获（蓝）+ 含在修预计（绿）
                    GeometryReader { geo in
                        ZStack(alignment: .leading) {
                            Capsule()
                                .fill(Color.primary.opacity(0.08))
                            Capsule()
                                .fill(Color.green.opacity(0.45))
                                .frame(width: max(0, geo.size.width * projectedRatio))
                            Capsule()
                                .fill(Color.accentColor)
                                .frame(width: max(0, geo.size.width * passedRatio))
                        }
                    }
                    .frame(height: 10)

                    HStack(spacing: 18) {
                        creditLegend(color: .accentColor, label: "已获 \(formatCredit(prog.passedCredits)) 分")
                        creditLegend(color: .green.opacity(0.75), label: "在修 +\(formatCredit(prog.takingCredits)) 分")
                        if prog.outerPassedCredits > 0 || prog.outerTakingCredits > 0 {
                            creditLegend(color: .secondary, label: "计划外 \(formatCredit(prog.outerPassedCredits + prog.outerTakingCredits)) 分")
                        }
                        Spacer()
                        let deficit = prog.remainingCreditsAfterTaking
                        Text(deficit > 0 ? "扣除在修还差 \(formatCredit(deficit)) 分" : "含在修已达到毕业学分")
                            .font(.system(size: 12, weight: .semibold).monospacedDigit())
                            .foregroundStyle(deficit > 0 ? .orange : .green)
                    }
                }
                .padding(20)
                .liquidGlassCard(cornerRadius: 20)

                // 层级可折叠模块树
                ForEach(roots) { root in
                    programRootCard(root)
                }
            }
        )
    }

    private func programRootCard(_ node: ProgramTreeNode) -> some View {
        let isExpandedBinding = Binding<Bool>(
            get: { expandedProgramIDs.contains(node.id) },
            set: { expanded in
                withAnimation(CampusMotion.snappy) {
                    if expanded { expandedProgramIDs.insert(node.id) } else { expandedProgramIDs.remove(node.id) }
                }
            }
        )

        return VStack(alignment: .leading, spacing: 0) {
            if node.children.isEmpty {
                programModuleHeader(node.item, isTopLevel: true)
            } else {
                DisclosureGroup(isExpanded: isExpandedBinding) {
                    VStack(spacing: 8) {
                        ForEach(node.children) { child in
                            programChildRow(child)
                        }
                    }
                    .padding(.top, 10)
                } label: {
                    programModuleHeader(node.item, isTopLevel: true)
                }
            }
        }
        .padding(16)
        .liquidGlassCard(cornerRadius: 16)
    }

    private func programChildRow(_ node: ProgramTreeNode) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            if node.children.isEmpty {
                programModuleHeader(node.item, isTopLevel: false)
                courseTagChips(taking: node.item.takingCourseNames, pending: node.item.unrepairedCourseNames)
            } else {
                DisclosureGroup(isExpanded: Binding(
                    get: { expandedProgramIDs.contains(node.id) },
                    set: { expanded in
                        withAnimation(CampusMotion.snappy) {
                            if expanded { expandedProgramIDs.insert(node.id) } else { expandedProgramIDs.remove(node.id) }
                        }
                    }
                )) {
                    VStack(spacing: 6) {
                        ForEach(node.children) { grand in
                            HStack(spacing: 10) {
                                Text(grand.item.name)
                                    .font(.system(size: 12))
                                    .foregroundStyle(.secondary)
                                Spacer()
                                Text(formatCredit(grand.item.passedCredits) + (grand.item.takingCredits > 0 ? " (+\(formatCredit(grand.item.takingCredits)))" : ""))
                                    .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                                    .foregroundStyle(grand.item.passedCredits > 0 ? .primary : .tertiary)
                            }
                            .padding(.horizontal, 12)
                            .padding(.vertical, 6)
                            .background(Color.primary.opacity(0.03), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                        }
                    }
                    .padding(.top, 6)
                } label: {
                    programModuleHeader(node.item, isTopLevel: false)
                }
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .background(Color.primary.opacity(0.035), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }

    private func programModuleHeader(_ item: ProgramModuleItem, isTopLevel: Bool) -> some View {
        let ratio = item.requiredCredits > 0 ? min(1.0, (item.passedCredits + item.takingCredits) / item.requiredCredits) : 0
        let passedRatio = item.requiredCredits > 0 ? min(1.0, item.passedCredits / item.requiredCredits) : 0
        let (statusText, statusColor) = moduleStatusBadge(item)

        return HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 4) {
                Text(item.name)
                    .font(.system(size: isTopLevel ? 14 : 13, weight: isTopLevel ? .semibold : .medium))
                    .foregroundStyle(.primary)

                if item.requiredCredits > 0 {
                    GeometryReader { geo in
                        ZStack(alignment: .leading) {
                            Capsule().fill(Color.primary.opacity(0.08))
                            Capsule().fill(Color.green.opacity(0.45)).frame(width: max(0, geo.size.width * ratio))
                            Capsule().fill(Color.accentColor).frame(width: max(0, geo.size.width * passedRatio))
                        }
                    }
                    .frame(width: isTopLevel ? 180 : 120, height: 5)
                }
            }

            Spacer(minLength: 8)

            if item.requiredCredits > 0 {
                HStack(spacing: 4) {
                    Text("\(formatCredit(item.passedCredits)) / \(formatCredit(item.requiredCredits))")
                        .font(.system(size: 12, weight: .semibold).monospacedDigit())
                    if item.takingCredits > 0 {
                        Text("+\(formatCredit(item.takingCredits))")
                            .font(.system(size: 11, weight: .medium).monospacedDigit())
                            .foregroundStyle(.blue)
                    }
                }
            }

            Text(statusText)
                .font(.system(size: 11, weight: .semibold))
                .foregroundStyle(statusColor)
                .padding(.horizontal, 8)
                .padding(.vertical, 3)
                .background(statusColor.opacity(0.14), in: Capsule())
        }
    }

    @ViewBuilder
    private func courseTagChips(taking: [String], pending: [String]) -> some View {
        let hasTaking = !taking.isEmpty
        let hasPending = !pending.isEmpty
        if hasTaking || hasPending {
            VStack(alignment: .leading, spacing: 4) {
                if hasTaking {
                    Text("在修：\(taking.prefix(4).joined(separator: "、"))\(taking.count > 4 ? " 等 \(taking.count) 门" : "")")
                        .font(.system(size: 11))
                        .foregroundStyle(.blue.opacity(0.9))
                        .lineLimit(2)
                }
                if hasPending {
                    Text("待修：\(pending.prefix(4).joined(separator: "、"))\(pending.count > 4 ? " 等 \(pending.count) 门" : "")")
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                        .lineLimit(2)
                }
            }
            .padding(.leading, 2)
        }
    }

    private func moduleStatusBadge(_ item: ProgramModuleItem) -> (String, Color) {
        if item.requiredCredits <= 0 {
            return ("任选模块", .secondary)
        }
        if item.deficitAfterPassed <= 0 {
            return ("已达标", .green)
        }
        if item.deficitAfterTaking <= 0 {
            return ("含在修达标", .blue)
        }
        return ("差 \(formatCredit(item.deficitAfterTaking)) 分", .orange)
    }

    // MARK: - Tab 3: 教材与评教

    private var textbooksAndSurveysSection: some View {
        let surveys = snapshot?.surveys ?? []
        let pendingSurveys = surveys.filter { !$0.pendingTeachers.isEmpty }
        let textbooks = (snapshot?.textbooks ?? []).filter { item in
            let kw = textbookQuery.trimmingCharacters(in: .whitespacesAndNewlines)
            if kw.isEmpty { return true }
            return item.courseName.localizedCaseInsensitiveContains(kw)
                || item.displayTextbook.localizedCaseInsensitiveContains(kw)
        }

        return VStack(alignment: .leading, spacing: 18) {
            // 评教提醒
            VStack(alignment: .leading, spacing: 10) {
                Text("评教状态")
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundStyle(.secondary)

                if pendingSurveys.isEmpty {
                    HStack(spacing: 8) {
                        Image(systemName: "checkmark.circle.fill")
                            .foregroundStyle(.green)
                        Text("本学期课程评教已全部完成")
                            .font(.system(size: 13, weight: .medium))
                    }
                    .padding(16)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .liquidGlassCard(cornerRadius: 14)
                } else {
                    ForEach(pendingSurveys, id: \.id) { s in
                        HStack(spacing: 12) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(s.courseName)
                                    .font(.system(size: 13, weight: .semibold))
                                Text("待评教师：\(s.pendingTeachers.joined(separator: "、"))")
                                    .font(.system(size: 11.5))
                                    .foregroundStyle(.secondary)
                            }
                            Spacer()
                            Text(s.openEndTimeText)
                                .font(.system(size: 11))
                                .foregroundStyle(.orange)
                        }
                        .padding(14)
                        .liquidGlassCard(cornerRadius: 14)
                    }
                }
            }

            // 课程教材
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Text("课程教材 (\(textbooks.count))")
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundStyle(.secondary)
                    Spacer()
                    LiquidGlassSearchBar(placeholder: "搜索课程或教材", text: $textbookQuery)
                        .frame(width: 220)
                }

                if textbooks.isEmpty {
                    emptyHintCard(icon: "books.vertical", text: "暂无匹配的课程教材信息。")
                } else {
                    ForEach(textbooks, id: \.id) { book in
                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text(book.courseName)
                                    .font(.system(size: 13.5, weight: .semibold))
                                Spacer()
                                Text(String(format: "%.1f 学分 · %@", book.credits, book.examMode))
                                    .font(.system(size: 11.5))
                                    .foregroundStyle(.secondary)
                            }
                            Text(book.displayTextbook)
                                .font(.system(size: 12))
                                .foregroundStyle(.primary.opacity(0.85))
                            if !book.referenceBookName.isEmpty {
                                Text("参考书：\(book.referenceBookName)")
                                    .font(.system(size: 11.5))
                                    .foregroundStyle(.secondary)
                            }
                            if !book.scheduleSummary.isEmpty || !book.department.isEmpty {
                                Text([book.department, book.scheduleSummary].filter { !$0.isEmpty }.joined(separator: " · "))
                                    .font(.system(size: 11))
                                    .foregroundStyle(.tertiary)
                            }
                        }
                        .padding(14)
                        .contentCardSurface(cornerRadius: 14)
                    }
                }
            }
        }
    }

    // MARK: - 通用小组件与动作

    private func academicKPI(title: String, value: String, accent: Color) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.system(size: 11.5, weight: .medium))
                .foregroundStyle(.secondary)
            Text(value)
                .font(.system(size: 20, weight: .bold).monospacedDigit())
                .foregroundStyle(accent)
                .lineLimit(1)
                .campusNumeric(value: value)
        }
        .padding(16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .liquidGlassCard(cornerRadius: 16)
        .campusHoverLift(scale: 1.015, yOffset: -1.5, accent: accent, cornerRadius: 16)
    }

    private func creditLegend(color: Color, label: String) -> some View {
        HStack(spacing: 6) {
            Circle().fill(color).frame(width: 8, height: 8)
            Text(label)
                .font(.system(size: 11.5, weight: .medium).monospacedDigit())
                .foregroundStyle(.secondary)
        }
    }

    private func emptyHintCard(icon: String, text: String) -> some View {
        HStack(spacing: 10) {
            Image(systemName: icon)
                .font(.system(size: 16))
                .foregroundStyle(.secondary)
            Text(text)
                .font(.system(size: 13))
                .foregroundStyle(.secondary)
        }
        .padding(24)
        .frame(maxWidth: .infinity, alignment: .leading)
        .liquidGlassCard(cornerRadius: 16)
    }

    private func formatCredit(_ val: Double) -> String {
        val.truncatingRemainder(dividingBy: 1) == 0
            ? String(format: "%.0f", val)
            : String(format: "%.1f", val)
    }

    private func syncExpandedDefaults() {
        if selectedTermIndex >= termGroups.count {
            selectedTermIndex = termGroups.isEmpty ? -1 : 0
        }
        guard let modules = snapshot?.programCompletion?.modules else {
            expandedProgramIDs.removeAll()
            return
        }
        let validIds = Set(modules.map(\.id))
        expandedProgramIDs.formIntersection(validIds)
        if expandedProgramIDs.isEmpty {
            for m in modules where m.level == 0 {
                expandedProgramIDs.insert(m.id)
            }
        }
    }
}
