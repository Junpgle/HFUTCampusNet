import SwiftUI
import AppKit

/// 预计算的教室展示行模型（在后台线程一次算好状态与排序键）。
private struct ClassroomDisplayRow: Identifiable {
    let id: Int
    let room: EmptyClassroomItem
    let summaryText: String
    let summaryLevel: RoomFreeLevel
    let isAllDayFree: Bool
    let isRestOfDayFree: Bool
    let isFreeNow: Bool
}

/// 极简 macOS 27 SwiftUI Liquid Glass 空教室视图：
/// - 校区 / 日期切换位于 Toolbar 中央，刷新与诊断位于 Toolbar 右侧。
/// - 顶部三栏智能自习推荐面板：当前自习室与冲突附近换座 / 今日全天无课推荐 / 明日全天无课搬书推荐。
/// - 「常用楼」严格仅展示主力教学楼（宣城校区仅含敬亭学堂、新安学堂）；其他实验楼/场馆收进「其他楼栋」菜单。
@available(macOS 13.0, *)
public struct CampusEmptyClassroomView: View {
    @ObservedObject var store: CampusAppStore

    @State private var selectedBuildingId: Int? = nil
    @State private var selectedFloor: Int = 0
    @State private var statusFilter: Int = 0
    @State private var searchKeyword: String = ""

    @State private var buildings: [ClassroomBuilding] = []
    @State private var allRows: [ClassroomDisplayRow] = []
    @State private var pinnedRoom: EmptyClassroomItem? = nil
    @State private var currentStudyRecord: CurrentStudyRoomRecord? = nil
    @State private var nextDayStudyRecord: CurrentStudyRoomRecord? = nil
    @State private var switchConflictOcc: ClassroomOccupation? = nil
    @State private var switchConflictOngoing: Bool = false
    @State private var switchConflictMinsUntil: Int? = nil
    @State private var switchRecommendations: [RecommendedSwitchRoom] = []
    @State private var todayRecs: [EmptyClassroomItem] = []
    @State private var tomorrowRec: TomorrowStudyRecommendation? = nil
    @State private var lastSyncShort: String = "未同步"
    @State private var diningBadgeText: String = ""
    @State private var currentStudyRoomId: Int? = nil
    @State private var isLoading: Bool = true
    @State private var loadGeneration: Int = 0

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var selectedCampus: StudyCampus { store.emptyRoomCampus }
    private var selectedDateString: String { store.emptyRoomDateString }
    private var isToday: Bool { selectedDateString == EmptyClassroomService.todayDateString() }
    private var isTomorrow: Bool { selectedDateString == EmptyClassroomService.tomorrowDateString() }
    private var tomorrowDateShort: String {
        String(EmptyClassroomService.tomorrowDateString().suffix(5))
    }

    private var nowMinutes: Int {
        let comps = Calendar.current.dateComponents([.hour, .minute], from: Date())
        return (comps.hour ?? 8) * 60 + (comps.minute ?? 0)
    }

    private var campusAllBuildings: [ClassroomBuilding] {
        let source = buildings.isEmpty ? EmptyClassroomService.shared.allBuildings : buildings
        return source.filter { $0.campusAssoc == selectedCampus.rawValue }
    }

    /// 主力常用教学楼（如宣城校区仅「敬亭学堂」「新安学堂」）。
    private var mainBuildings: [ClassroomBuilding] {
        campusAllBuildings
            .filter { $0.isPreferredStudyBuilding }
            .sorted { selectedCampus.compareBuildingNames($0.cleanName, $1.cleanName) }
    }

    /// 其他非主力楼栋（实验室、场馆、图书馆等），收纳至「其他楼栋」下拉菜单。
    private var extraBuildings: [ClassroomBuilding] {
        campusAllBuildings
            .filter { !$0.isPreferredStudyBuilding }
            .sorted { selectedCampus.compareBuildingNames($0.cleanName, $1.cleanName) }
    }

    private var selectedExtraBuilding: ClassroomBuilding? {
        guard let bid = selectedBuildingId else { return nil }
        return extraBuildings.first { $0.id == bid }
    }

    private var preferredBuildingIds: Set<Int> {
        Set(mainBuildings.map(\.id))
    }

    private var filteredRows: [ClassroomDisplayRow] {
        let kw = searchKeyword.trimmingCharacters(in: .whitespacesAndNewlines)
        return allRows.filter { row in
            if let bid = selectedBuildingId, row.room.buildingId != bid { return false }
            if selectedFloor > 0 && row.room.inferredFloor != selectedFloor { return false }
            if !kw.isEmpty && !row.room.nameZh.localizedCaseInsensitiveContains(kw) { return false }
            switch statusFilter {
            case 1: return row.isAllDayFree
            case 2: return row.isRestOfDayFree
            case 3: return row.isFreeNow
            case 4: return !row.isFreeNow
            default: return true
            }
        }
    }

    public var body: some View {
        VStack(spacing: 0) {
            VStack(spacing: 10) {
                studyRecommendationPanel
                singleFilterBar
            }
            .padding(.horizontal, 20)
            .padding(.top, 12)
            .padding(.bottom, 10)

            if isLoading && allRows.isEmpty {
                WebVPNNotice(isAI4S: false)
                VStack(spacing: 12) {
                    ProgressView().controlSize(.large)
                    Text("正在加载空教室数据...")
                        .font(.system(size: 13.5, weight: .medium))
                        .foregroundStyle(.secondary)
                }
                .padding(28)
                .liquidGlassCard(cornerRadius: 18)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else if filteredRows.isEmpty {
                WebVPNNotice(isAI4S: false)
                VStack(spacing: 10) {
                    Image(systemName: "building.2")
                        .font(.system(size: 28))
                        .foregroundStyle(.tertiary)
                    Text(allRows.isEmpty ? "暂无缓存数据，请点击右上角刷新按钮 (⌘R)" : "当前筛选条件下没有匹配教室")
                        .font(.system(size: 13))
                        .foregroundStyle(.secondary)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                sharedTimeScaleHeader
                ScrollView {
                    LazyVStack(spacing: 8) {
                        WebVPNNotice(isAI4S: false)
                        ForEach(filteredRows) { row in
                            ClassroomCardRow(
                                row: row,
                                isToday: isToday,
                                isTomorrow: isTomorrow,
                                nowMin: nowMinutes,
                                isPinned: isTomorrow ? (row.id == nextDayStudyRecord?.roomId) : (row.id == currentStudyRoomId),
                                badgeLabel: isTomorrow ? "明日预约" : "当前自习",
                                actionLabel: isTomorrow ? (row.id == nextDayStudyRecord?.roomId ? "取消" : "预约") : (row.id == currentStudyRoomId ? "取消" : "自习"),
                                onOpenSchedule: {
                                    ClassroomScheduleWindowController.shared.showClassroomSchedule(
                                        roomId: row.room.id,
                                        roomName: row.room.nameZh,
                                        campusName: row.room.campusNameZh,
                                        initialDateString: selectedDateString
                                    )
                                },
                                onToggleStudy: {
                                    if isTomorrow {
                                        toggleTomorrowRoom(row.room)
                                    } else {
                                        toggleTodayRoom(row.room)
                                    }
                                }
                            )
                        }
                    }
                    .padding(.horizontal, 20)
                    .padding(.top, 4)
                    .padding(.bottom, 12)
                }
            }

            bottomFooter
        }
        .onAppear {
            isLoading = true
            DispatchQueue.main.async {
                loadCachedAndSync(forceRefresh: false)
            }
        }
        .onChange(of: store.emptyRoomCampus) { _ in
            selectedBuildingId = nil
            loadCachedAndSync(forceRefresh: false)
        }
        .onChange(of: store.emptyRoomDateString) { _ in
            loadCachedAndSync(forceRefresh: false)
        }
        .onChange(of: selectedBuildingId) { _ in
            loadCachedAndSync(forceRefresh: false)
        }
        .onChange(of: store.emptyRoomRefreshToken) { _ in
            loadCachedAndSync(forceRefresh: true)
        }
    }

    // MARK: - 三栏智能自习推荐面板

    private var studyRecommendationPanel: some View {
        HStack(alignment: .top, spacing: 14) {
            currentStudyColumn
                .frame(maxWidth: .infinity, alignment: .leading)

            Divider().frame(height: 66).opacity(0.25)

            todayRecommendationColumn
                .frame(maxWidth: .infinity, alignment: .leading)

            Divider().frame(height: 66).opacity(0.25)

            tomorrowRecommendationColumn
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 11)
        .liquidGlassCard(cornerRadius: 16)
    }

    // 左栏：当前自习室与冲突附近换座
    private var currentStudyColumn: some View {
        VStack(alignment: .leading, spacing: 5) {
            HStack(spacing: 6) {
                Text("当前自习室")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(.secondary)
                if let record = currentStudyRecord {
                    Text(record.roomName)
                        .font(.system(size: 12, weight: .semibold))
                        .lineLimit(1)
                    Spacer(minLength: 4)
                    Button("取消") {
                        EmptyClassroomService.shared.clearCurrentStudyRoom()
                        store.showToast("已取消当前自习室")
                        rebuildAsync(rooms: allRows.map(\.room))
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 10.5))
                } else {
                    Text("未设定")
                        .font(.system(size: 11))
                        .foregroundStyle(.tertiary)
                    Spacer()
                }
            }

            if currentStudyRecord != nil {
                if pinnedRoom != nil {
                    if let occ = switchConflictOcc {
                        let isUrgent = switchConflictOngoing || (switchConflictMinsUntil ?? 99) <= 35
                        let statusText: String = {
                            if switchConflictOngoing {
                                return "当前有\(occ.causeTitle)：\(occ.shortCourseName) (\(occ.startTimeString)-\(occ.endTimeString))"
                            } else if let m = switchConflictMinsUntil, m <= 35 {
                                return "\(m) 分钟后有\(occ.causeTitle)（\(occ.startTimeString) \(occ.shortCourseName)）"
                            } else {
                                return "可自习至 \(occ.startTimeString)，附近全空："
                            }
                        }()
                        HStack(spacing: 5) {
                            Circle()
                                .fill(isUrgent ? Color.orange : Color.green)
                                .frame(width: 6, height: 6)
                            Text(statusText)
                                .font(.system(size: 11))
                                .foregroundStyle(isUrgent ? Color.orange : Color.secondary)
                                .lineLimit(1)
                        }

                        if !switchRecommendations.isEmpty {
                            ScrollView(.horizontal, showsIndicators: false) {
                                HStack(spacing: 5) {
                                    ForEach(switchRecommendations.prefix(3)) { rec in
                                        let shortProx = rec.proximity.badgeText.replacingOccurrences(of: "同楼层 · ", with: "")
                                        Button {
                                            selectTodayStudyRoom(rec.room)
                                        } label: {
                                            Text("\(rec.room.shortRoomCode) (\(shortProx))")
                                                .font(.system(size: 10.5, weight: .medium))
                                        }
                                        .liquidGlassButton(prominent: false)
                                        .controlSize(.mini)
                                        .help("点击切换至 \(rec.room.nameZh)（\(rec.freeUntilText)）")
                                    }
                                }
                            }
                        }
                    } else {
                        HStack(spacing: 5) {
                            Circle().fill(Color.green).frame(width: 6, height: 6)
                            Text("今日余下时段无课（至 22:00 闭楼无需换座）")
                                .font(.system(size: 11))
                                .foregroundStyle(.secondary)
                                .lineLimit(1)
                        }
                        Text("排课变动时将自动推荐附近空教室")
                            .font(.system(size: 10.5))
                            .foregroundStyle(.tertiary)
                            .lineLimit(1)
                    }
                } else {
                    Text(isLoading ? "正在同步该自习室今日排课..." : "刷新后将自动分析冲突与附近换座")
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            } else {
                Text("点击右侧推荐或下方「自习」，即可在有课前收到隔壁空教室切换提醒。")
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
                    .lineLimit(2)
            }
        }
    }

    // 中栏：今日全天无课推荐
    private var todayRecommendationColumn: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text("今日全天无课推荐")
                .font(.system(size: 11, weight: .semibold))
                .foregroundStyle(.secondary)

            Text("08:00–22:00 无排课，点击设为当前自习室")
                .font(.system(size: 10.5))
                .foregroundStyle(.tertiary)
                .lineLimit(1)

            if todayRecs.isEmpty {
                Text(isLoading ? "正在同步..." : "暂无全天空闲教室")
                    .font(.system(size: 11))
                    .foregroundStyle(.tertiary)
                    .padding(.top, 2)
            } else {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 5) {
                        ForEach(todayRecs.prefix(6), id: \.id) { room in
                            let isSelected = (room.id == currentStudyRoomId)
                            Button {
                                selectTodayStudyRoom(room)
                            } label: {
                                Text(room.nameZh)
                                    .font(.system(size: 10.5, weight: isSelected ? .semibold : .medium))
                            }
                            .liquidGlassButton(prominent: isSelected)
                            .controlSize(.mini)
                            .help("\(room.nameZh)（\(room.inferredFloor)F · 全天无课）")
                        }
                    }
                }
            }
        }
    }

    // 右栏：晚间离校前 · 明日全天无课推荐
    private var tomorrowRecommendationColumn: some View {
        let sameCampusNext: CurrentStudyRoomRecord? = {
            guard let rec = nextDayStudyRecord, rec.campusAssoc == selectedCampus.rawValue else { return nil }
            return rec
        }()

        return VStack(alignment: .leading, spacing: 5) {
            HStack(spacing: 6) {
                Text("明日全天无课 (\(tomorrowDateShort))")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                Spacer(minLength: 4)
                if let nextRec = sameCampusNext {
                    Text("已约 \(nextRec.roomName)")
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundStyle(Color.accentColor)
                        .lineLimit(1)
                    Button("取消") {
                        EmptyClassroomService.shared.clearNextDayStudyRoom()
                        store.showToast("已取消明日自习室预约")
                        rebuildAsync(rooms: allRows.map(\.room))
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 10.5))
                }
            }

            if let rec = tomorrowRec {
                let statusColor: Color = {
                    if rec.isCurrentRoomAllDayFreeTomorrow { return .green }
                    if rec.currentRoomTomorrowFirstOccupation != nil { return .orange }
                    return .secondary
                }()
                let statusLine: String = {
                    if let curName = rec.currentStudyRoomName {
                        if rec.isCurrentRoomAllDayFreeTomorrow {
                            return "\(curName) 明天继续全天无课，无需搬书"
                        } else if let firstOcc = rec.currentRoomTomorrowFirstOccupation {
                            return "\(curName) 明天 \(firstOcc.startTimeString) 有课，离校前建议搬至："
                        }
                    }
                    return "离校前可预约明日全天无课且今晚空闲的教室："
                }()

                Text(statusLine)
                    .font(.system(size: 10.5))
                    .foregroundStyle(statusColor)
                    .lineLimit(1)

                if rec.candidates.isEmpty {
                    Text("正在同步明日空教室...")
                        .font(.system(size: 11))
                        .foregroundStyle(.tertiary)
                } else {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 5) {
                            ForEach(rec.candidates.prefix(5)) { cand in
                                let isReserved = (cand.room.id == sameCampusNext?.roomId)
                                Button {
                                    toggleTomorrowRoom(cand.room)
                                } label: {
                                    Text(cand.room.nameZh)
                                        .font(.system(size: 10.5, weight: isReserved ? .semibold : .medium))
                                }
                                .liquidGlassButton(prominent: isReserved)
                                .controlSize(.mini)
                                .help("\(cand.room.nameZh)（\(cand.badgeText)，点击预约或取消）")
                            }
                        }
                    }
                }
            } else {
                Text(isLoading ? "正在同步明日排课..." : "刷新后自动推荐明日搬书教室")
                    .font(.system(size: 10.5))
                    .foregroundStyle(.tertiary)
                    .lineLimit(1)
            }
        }
    }

    // MARK: - 单行响应式筛选栏（常用楼仅展示主力教学楼）

    private var singleFilterBar: some View {
        HStack(spacing: 10) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) {
                    buildingChip(title: "常用楼", buildingId: nil)
                    ForEach(mainBuildings, id: \.id) { b in
                        buildingChip(title: b.cleanName, buildingId: b.id)
                    }
                    if !extraBuildings.isEmpty {
                        Menu {
                            ForEach(extraBuildings, id: \.id) { b in
                                Button {
                                    selectedBuildingId = b.id
                                } label: {
                                    if selectedBuildingId == b.id {
                                        Label(b.cleanName, systemImage: "checkmark")
                                    } else {
                                        Text(b.cleanName)
                                    }
                                }
                            }
                        } label: {
                            HStack(spacing: 4) {
                                Text(selectedExtraBuilding?.cleanName ?? "其他楼栋")
                                    .font(.system(size: 11.5, weight: selectedExtraBuilding != nil ? .semibold : .medium))
                                Image(systemName: "chevron.down")
                                    .font(.system(size: 9, weight: .semibold))
                            }
                            .foregroundStyle(selectedExtraBuilding != nil ? Color.white : Color.primary)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 4)
                            .background(
                                Capsule().fill(selectedExtraBuilding != nil ? Color.accentColor : Color.primary.opacity(0.07))
                            )
                        }
                        .menuStyle(.borderlessButton)
                        .fixedSize()
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)

            Picker("", selection: $selectedFloor) {
                Text("全部楼层").tag(0)
                ForEach(1...5, id: \.self) { f in
                    Text("\(f) 楼").tag(f)
                }
            }
            .labelsHidden()
            .frame(width: 92)

            Picker("", selection: $statusFilter) {
                Text("全部状态").tag(0)
                Text("全天无课").tag(1)
                Text("余下无课").tag(2)
                Text("当前空闲").tag(3)
                Text("当前占用").tag(4)
            }
            .labelsHidden()
            .frame(width: 92)

            LiquidGlassSearchBar(placeholder: "搜索教室", text: $searchKeyword)
                .frame(width: 148)
        }
    }

    // MARK: - 共享单行时间刻度头

    private var sharedTimeScaleHeader: some View {
        HStack(spacing: 14) {
            Text("教室与状态")
                .font(.system(size: 10.5, weight: .medium))
                .foregroundStyle(.tertiary)
                .frame(width: 196, alignment: .leading)

            HStack {
                ForEach(["08:00", "12:00", "16:00", "20:00", "22:00"], id: \.self) { t in
                    Text(t)
                        .font(.system(size: 10, weight: .medium).monospacedDigit())
                        .foregroundStyle(.tertiary)
                    if t != "22:00" { Spacer() }
                }
            }
            .frame(maxWidth: .infinity)

            Color.clear.frame(width: 128, height: 1)
        }
        .padding(.horizontal, 34)
        .padding(.top, 2)
        .padding(.bottom, 4)
    }

    private func buildingChip(title: String, buildingId: Int?) -> some View {
        let active = selectedBuildingId == buildingId
        return Button {
            selectedBuildingId = buildingId
        } label: {
            Text(title)
                .font(.system(size: 11.5, weight: active ? .semibold : .medium))
                .foregroundStyle(active ? Color.white : Color.primary)
                .padding(.horizontal, 10)
                .padding(.vertical, 4)
                .background(
                    Capsule().fill(active ? Color.accentColor : Color.primary.opacity(0.07))
                )
        }
        .buttonStyle(.plain)
    }

    // MARK: - 简洁底部状态栏

    private var bottomFooter: some View {
        let rows = filteredRows
        let total = rows.count
        let allDayFree = rows.filter(\.isAllDayFree).count
        let restFree = rows.filter(\.isRestOfDayFree).count

        return HStack(spacing: 12) {
            Text("\(total) 间 · 全天无课 \(allDayFree) · 余下无课 \(restFree) · \(lastSyncShort)")
                .font(.system(size: 11).monospacedDigit())
                .foregroundStyle(.secondary)
                .lineLimit(1)

            if !diningBadgeText.isEmpty {
                Text(diningBadgeText)
                    .font(.system(size: 10.5, weight: .medium))
                    .foregroundStyle(.orange)
                    .padding(.horizontal, 7)
                    .padding(.vertical, 2)
                    .background(Color.orange.opacity(0.12), in: Capsule())
                    .lineLimit(1)
            }

            Spacer()

            legendDot(color: .blue, text: "上课")
            legendDot(color: .red, text: "考试")
            legendDot(color: .orange, text: "借用")
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 8)
        .background(Color.primary.opacity(0.02))
    }

    private func legendDot(color: Color, text: String) -> some View {
        HStack(spacing: 4) {
            RoundedRectangle(cornerRadius: 2).fill(color.opacity(0.85)).frame(width: 7, height: 7)
            Text(text).font(.system(size: 10.5)).foregroundStyle(.secondary)
        }
    }

    // MARK: - 自习室切换/预约操作

    private func selectTodayStudyRoom(_ room: EmptyClassroomItem) {
        EmptyClassroomService.shared.setCurrentStudyRoom(
            room,
            campus: selectedCampus,
            roomDateString: EmptyClassroomService.todayDateString()
        )
        store.showToast("已设为自习室：\(room.nameZh)")
        rebuildAsync(rooms: allRows.map(\.room))
    }

    private func toggleTodayRoom(_ room: EmptyClassroomItem) {
        let service = EmptyClassroomService.shared
        if room.id == currentStudyRoomId {
            service.clearCurrentStudyRoom()
            store.showToast("已取消当前自习室")
        } else {
            service.setCurrentStudyRoom(
                room,
                campus: selectedCampus,
                roomDateString: selectedDateString
            )
            store.showToast("已设为自习室：\(room.nameZh)")
        }
        rebuildAsync(rooms: allRows.map(\.room))
    }

    private func toggleTomorrowRoom(_ room: EmptyClassroomItem) {
        let service = EmptyClassroomService.shared
        if room.id == nextDayStudyRecord?.roomId {
            service.clearNextDayStudyRoom()
            store.showToast("已取消明日自习室预约")
        } else {
            service.setNextDayStudyRoom(room, campus: selectedCampus)
            store.showToast("已预约明日自习室：\(room.nameZh)")
        }
        rebuildAsync(rooms: allRows.map(\.room))
    }

    // MARK: - 常用楼严格筛选辅助

    private static func isPreferredStudyRoom(
        _ room: EmptyClassroomItem,
        preferredIds: Set<Int>,
        campus: StudyCampus
    ) -> Bool {
        if !preferredIds.isEmpty, let bid = room.buildingId {
            return preferredIds.contains(bid)
        }
        return campus.preferredStudyBuildingNames.contains { room.nameZh.contains($0) }
    }

    // MARK: - 全异步读取与预计算

    private func rebuildAsync(rooms: [EmptyClassroomItem]) {
        let campus = selectedCampus
        let dateStr = selectedDateString
        let todayFlag = (dateStr == EmptyClassroomService.todayDateString())
        let nowMin = nowMinutes
        let activeBuildingId = selectedBuildingId
        let prefIds = preferredBuildingIds
        loadGeneration &+= 1
        let gen = loadGeneration

        // 在主线程快照 EmptyClassroomService 的可变缓存数据，避免后台线程与主线程发生 Swift Dictionary 数据竞争
        let service = EmptyClassroomService.shared
        let curRecord = SettingsManager.shared.currentStudyRoom
        let nextRecord = SettingsManager.shared.nextDayStudyRoom
        let pinned = service.currentStudyRoomItem(on: EmptyClassroomService.todayDateString())
        let pinnedId = curRecord?.roomId
        let nextId = nextRecord?.roomId

        let switchInfo: (ClassroomOccupation?, Bool, Int?, [RecommendedSwitchRoom])
        if let cur = pinned {
            let curCampus = StudyCampus(rawValue: curRecord?.campusAssoc ?? campus.rawValue) ?? campus
            switchInfo = service.nearbySwitchRecommendations(for: cur, campus: curCampus, limit: 3)
        } else {
            switchInfo = (nil, false, nil, [])
        }
        let recsToday = service.recommendedTodayAllDayFreeRooms(campus: campus, limit: 6)
            .filter { Self.isPreferredStudyRoom($0, preferredIds: prefIds, campus: campus) }
        let recTomorrow = service.buildTomorrowRecommendation(campus: campus, limit: 5)
        let syncShort = service.formattedShortLastSync(for: campus)

        DispatchQueue.global(qos: .userInitiated).async {
            let effectiveRooms: [EmptyClassroomItem]
            if activeBuildingId == nil {
                effectiveRooms = rooms.filter {
                    Self.isPreferredStudyRoom($0, preferredIds: prefIds, campus: campus)
                        || $0.id == pinnedId
                        || $0.id == nextId
                }
            } else {
                effectiveRooms = rooms
            }

            let builtRows: [ClassroomDisplayRow] = effectiveRooms.map { room in
                let s = room.statusSummary(isToday: todayFlag, nowMin: nowMin)
                return ClassroomDisplayRow(
                    id: room.id,
                    room: room,
                    summaryText: s.text,
                    summaryLevel: s.level,
                    isAllDayFree: room.isAllDayFree,
                    isRestOfDayFree: room.isRestOfDayFree(atMinutes: nowMin),
                    isFreeNow: room.isFree(from: nowMin, to: nowMin + 1)
                )
            }
            .sorted {
                if $0.id == pinnedId { return true }
                if $1.id == pinnedId { return false }
                if $0.summaryLevel.rawValue != $1.summaryLevel.rawValue {
                    return $0.summaryLevel.rawValue < $1.summaryLevel.rawValue
                }
                return $0.room.nameZh < $1.room.nameZh
            }

            DispatchQueue.main.async {
                guard self.loadGeneration == gen else { return }
                self.currentStudyRecord = curRecord
                self.nextDayStudyRecord = nextRecord
                self.currentStudyRoomId = pinnedId
                self.pinnedRoom = pinned
                self.switchConflictOcc = switchInfo.0
                self.switchConflictOngoing = switchInfo.1
                self.switchConflictMinsUntil = switchInfo.2
                self.switchRecommendations = switchInfo.3
                self.todayRecs = recsToday
                self.tomorrowRec = recTomorrow
                self.lastSyncShort = syncShort
                self.allRows = builtRows
                self.isLoading = false
            }
        }
    }

    private func loadCachedAndSync(forceRefresh: Bool) {
        let campus = selectedCampus
        let dateStr = selectedDateString
        let targetBuildingId = selectedBuildingId
        let todayStr = EmptyClassroomService.todayDateString()
        let tomorrowStr = EmptyClassroomService.tomorrowDateString()
        let isTodayOrTomorrow = (dateStr == todayStr || dateStr == tomorrowStr)
        isLoading = true

        let service = EmptyClassroomService.shared
        service.fetchBuildings(forceRefresh: false) { result in
            DispatchQueue.main.async {
                if case .success(let list) = result {
                    self.buildings = list
                } else if self.buildings.isEmpty && !service.allBuildings.isEmpty {
                    self.buildings = service.allBuildings
                }

                let campusBldgs = (self.buildings.isEmpty ? service.allBuildings : self.buildings)
                    .filter { $0.campusAssoc == campus.rawValue }
                let prefIds = Set(campusBldgs.filter { $0.isPreferredStudyBuilding }.map(\.id))

                if dateStr == todayStr {
                    service.fetchCampusDiningEstimate(campus: campus, dateString: dateStr, forceRefresh: false) { diningRes in
                        if case .success(let est) = diningRes {
                            DispatchQueue.main.async {
                                self.diningBadgeText = "食堂：午\(est.lunch.crowdLabel) · 晚\(est.dinner.crowdLabel)"
                            }
                        }
                    }
                } else {
                    self.diningBadgeText = ""
                }

                guard self.selectedCampus == campus,
                      self.selectedDateString == dateStr,
                      self.selectedBuildingId == targetBuildingId else {
                    if forceRefresh { self.store.isRefreshingEmptyRooms = false }
                    return
                }

                // 指定单栋楼（含主力楼或「其他楼栋」）
                if let bid = targetBuildingId {
                    if !forceRefresh, let singleCached = service.cachedBuildingRooms(campus: campus, dateString: dateStr, buildingId: bid) {
                        self.rebuildAsync(rooms: singleCached)
                        return
                    }
                    service.fetchRooms(
                        dateString: dateStr,
                        campus: campus,
                        buildingIds: [bid],
                        forceRefresh: forceRefresh
                    ) { roomRes in
                        DispatchQueue.main.async {
                            if forceRefresh { self.store.isRefreshingEmptyRooms = false }
                            guard self.selectedCampus == campus,
                                  self.selectedDateString == dateStr,
                                  self.selectedBuildingId == targetBuildingId else { return }
                            switch roomRes {
                            case .success(let fetched):
                                self.rebuildAsync(rooms: fetched)
                                if forceRefresh {
                                    self.store.showToast("已刷新 \(fetched.count) 间教室")
                                }
                            case .failure(let err):
                                self.isLoading = false
                                if forceRefresh {
                                    self.store.showToast("空教室刷新失败：\(err.localizedDescription)", isError: true)
                                }
                            }
                        }
                    }
                    return
                }

                // 常用楼：严格过滤主力教学楼（宣城仅新安、敬亭）
                if isTodayOrTomorrow {
                    let cached = service.cachedStudyRooms(campus: campus, dateString: dateStr)
                        .filter { Self.isPreferredStudyRoom($0, preferredIds: prefIds, campus: campus) }
                    if !cached.isEmpty {
                        self.rebuildAsync(rooms: cached)
                        if !forceRefresh {
                            return
                        }
                    }

                    service.syncTodayAndTomorrowStudyRooms(campus: campus, forceRefresh: forceRefresh) { syncRes in
                        DispatchQueue.main.async {
                            if forceRefresh { self.store.isRefreshingEmptyRooms = false }
                            guard self.selectedCampus == campus,
                                  self.selectedDateString == dateStr,
                                  self.selectedBuildingId == nil else { return }
                            switch syncRes {
                            case .success:
                                let refreshed = service.cachedStudyRooms(campus: campus, dateString: dateStr)
                                self.rebuildAsync(rooms: refreshed)
                                if forceRefresh {
                                    self.store.showToast("已刷新今日与明日主力教学楼空教室")
                                }
                            case .failure(let err):
                                self.isLoading = false
                                if forceRefresh {
                                    self.store.showToast("空教室刷新失败：\(err.localizedDescription)", isError: true)
                                }
                            }
                        }
                    }
                } else {
                    let bIds: [Int]? = prefIds.isEmpty ? nil : Array(prefIds)
                    service.fetchRooms(
                        dateString: dateStr,
                        campus: campus,
                        buildingIds: bIds,
                        forceRefresh: forceRefresh
                    ) { roomRes in
                        DispatchQueue.main.async {
                            if forceRefresh { self.store.isRefreshingEmptyRooms = false }
                            guard self.selectedCampus == campus,
                                  self.selectedDateString == dateStr,
                                  self.selectedBuildingId == nil else { return }
                            switch roomRes {
                            case .success(let fetched):
                                self.rebuildAsync(rooms: fetched)
                                if forceRefresh {
                                    self.store.showToast("已刷新 \(fetched.count) 间教室")
                                }
                            case .failure(let err):
                                self.isLoading = false
                                if forceRefresh {
                                    self.store.showToast("空教室刷新失败：\(err.localizedDescription)", isError: true)
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

/// 单间教室清爽平面卡片（无重复刻度小字，视觉专注度大幅提升）。
@available(macOS 13.0, *)
private struct ClassroomCardRow: View {
    let row: ClassroomDisplayRow
    let isToday: Bool
    let isTomorrow: Bool
    let nowMin: Int
    let isPinned: Bool
    let badgeLabel: String
    let actionLabel: String
    let onOpenSchedule: () -> Void
    let onToggleStudy: () -> Void

    private var statusColor: Color {
        switch row.summaryLevel {
        case .allDayFree, .restOfDayFree: return .green
        case .partiallyFree: return .blue
        case .soonOccupied: return .orange
        case .occupied: return .red
        }
    }

    var body: some View {
        HStack(spacing: 14) {
            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 6) {
                    Text(row.room.nameZh)
                        .font(.system(size: 13.5, weight: .semibold))
                        .lineLimit(1)
                    if row.room.inferredFloor > 0 {
                        Text("\(row.room.inferredFloor)F")
                            .font(.system(size: 10.5))
                            .foregroundStyle(.tertiary)
                    }
                    if isPinned {
                        Text(badgeLabel)
                            .font(.system(size: 10, weight: .semibold))
                            .foregroundStyle(Color.accentColor)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 1)
                            .background(Color.accentColor.opacity(0.16), in: Capsule())
                    }
                }

                HStack(spacing: 5) {
                    Circle().fill(statusColor).frame(width: 6, height: 6)
                    Text(row.summaryText)
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            }
            .frame(width: 196, alignment: .leading)

            GeometryReader { geo in
                let w = geo.size.width
                let dayStart = 8.0 * 60.0
                let daySpan = 14.0 * 60.0

                ZStack(alignment: .leading) {
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(Color.primary.opacity(0.055))

                    ForEach(row.room.roomOccupationInfoVms ?? [], id: \.id) { occ in
                        let s = max(dayStart, Double(occ.startMinutes))
                        let e = min(dayStart + daySpan, Double(occ.endMinutes))
                        if e > s {
                            let x = CGFloat((s - dayStart) / daySpan) * w
                            let barW = max(14, CGFloat((e - s) / daySpan) * w)
                            let upper = occ.activityType.uppercased()
                            let color: Color = {
                                if upper.contains("EXAM") { return .red }
                                if upper.contains("BORROW") || upper.contains("ACTIVITY") || upper.contains("SELF_STUDY") { return .orange }
                                return .blue
                            }()

                            RoundedRectangle(cornerRadius: 4.5, style: .continuous)
                                .fill(color.opacity(0.84))
                                .frame(width: barW, height: geo.size.height - 4)
                                .overlay(
                                    Text(occ.shortCourseName)
                                        .font(.system(size: 9.5, weight: .semibold))
                                        .foregroundStyle(.white)
                                        .lineLimit(1)
                                        .padding(.horizontal, 4)
                                )
                                .help("\(occ.causeTitle)：\(occ.activityName) (\(occ.startTimeString)-\(occ.endTimeString))")
                                .offset(x: x)
                        }
                    }

                    if isToday && Double(nowMin) >= dayStart && Double(nowMin) <= dayStart + daySpan {
                        let nowX = CGFloat((Double(nowMin) - dayStart) / daySpan) * w
                        Rectangle()
                            .fill(Color.red)
                            .frame(width: 1.5, height: geo.size.height + 2)
                            .offset(x: nowX)
                    }
                }
            }
            .frame(height: 22)
            .frame(maxWidth: .infinity)

            HStack(spacing: 8) {
                Button("课表", action: onOpenSchedule)
                    .liquidGlassButton(prominent: false)
                    .controlSize(.small)
                Button(actionLabel, action: onToggleStudy)
                    .liquidGlassButton(prominent: isPinned)
                    .controlSize(.small)
            }
            .frame(width: 128, alignment: .trailing)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
        .contentCardSurface(cornerRadius: 12, tint: isPinned ? Color.accentColor.opacity(0.08) : nil)
    }
}
