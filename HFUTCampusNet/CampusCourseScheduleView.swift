import SwiftUI
import AppKit

/// 现代 macOS 27 SwiftUI Liquid Glass 课程表视图：
/// 固定顶部控制栏 + 固定周一～周日表头（永不随滚动或标题栏消失）+ 流畅 `08:00–22:00` 时间轴网格。
@available(macOS 13.0, *)
public struct CampusCourseScheduleView: View {
    @ObservedObject var store: CampusAppStore

    @State private var selectedLesson: CourseLesson? = nil
    @State private var currentTime: Date = Date()
    @State private var didInitWeek: Bool = false
    @State private var clockTimer: Timer? = nil

    private let hourStart: Double = 8.0
    private let hourEnd: Double = 22.0
    private let hourHeight: CGFloat = 56.0
    private let timeRailWidth: CGFloat = 52.0
    private let weekdays = ["周一", "周二", "周三", "周四", "周五", "周六", "周日"]

    private let cardPalette: [Color] = [
        .blue, .teal, .indigo, .purple, .orange, .pink, .green, .cyan
    ]

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var schedule: CourseScheduleData? { store.courseSchedule }

    private var maxWeek: Int {
        max(20, schedule?.allWeeks.max() ?? 20)
    }

    private var weekDates: [Int: Date] {
        schedule?.datesForWeek(store.courseWeek) ?? [:]
    }

    private var weekLessons: [CourseLesson] {
        schedule?.lessonsForWeek(store.courseWeek) ?? []
    }

    private var todayWeekday: Int {
        let cal = CourseCalendarHelper.beijingCalendar
        let w = cal.component(.weekday, from: currentTime)
        return w == 1 ? 7 : w - 1
    }

    private func isTodayColumn(_ weekday: Int) -> Bool {
        guard let date = weekDates[weekday] else { return false }
        return CourseCalendarHelper.beijingCalendar.isDate(date, inSameDayAs: currentTime)
    }

    public var body: some View {
        VStack(spacing: 0) {
            // 固定周一～周日表头（周次切换已上移至 Toolbar 中央，节省 54pt 纵向空间）
            weekdayHeaderBar

            if schedule == nil {
                WebVPNNotice(isAI4S: false)
                VStack(spacing: 12) {
                    Image(systemName: "calendar")
                        .font(.system(size: 30))
                        .foregroundStyle(.tertiary)
                    Text("尚未同步课程表")
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(.secondary)
                    Button("立即同步课表") {
                        store.syncCourseSchedule()
                    }
                    .liquidGlassButton(prominent: true)
                }
                .padding(32)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView(.vertical) {
                    WebVPNNotice(isAI4S: false)
                    timelineGrid
                        .id(store.courseWeek)
                        .transition(.opacity.combined(with: .scale(scale: 0.99)))
                        .padding(.vertical, 8)
                }
                .animation(CampusMotion.snappy, value: store.courseWeek)
            }

            bottomFooter
        }
        .onAppear {
            currentTime = Date()
            if !didInitWeek, let wk = schedule?.currentWeek() {
                store.courseWeek = wk
                didInitWeek = true
            }
            clockTimer?.invalidate()
            clockTimer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { _ in
                currentTime = Date()
            }
        }
        .onDisappear {
            clockTimer?.invalidate()
            clockTimer = nil
        }
    }

    // MARK: - 固定星期表头

    private var weekdayHeaderBar: some View {
        let fmt: DateFormatter = {
            let f = DateFormatter()
            f.dateFormat = "M/d"
            f.timeZone = CourseCalendarHelper.beijingCalendar.timeZone
            return f
        }()

        return HStack(spacing: 0) {
            Color.clear.frame(width: timeRailWidth, height: 46)

            ForEach(1...7, id: \.self) { day in
                let isToday = isTodayColumn(day)
                VStack(spacing: 3) {
                    Text(weekdays[day - 1])
                        .font(.system(size: 12, weight: isToday ? .bold : .semibold))
                        .foregroundStyle(isToday ? Color.white : Color.primary)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 2)
                        .background(
                            Capsule().fill(isToday ? Color.accentColor : Color.clear)
                        )

                    if let date = weekDates[day] {
                        Text(fmt.string(from: date))
                            .font(.system(size: 10.5).monospacedDigit())
                            .foregroundStyle(isToday ? Color.accentColor : Color.secondary)
                    }
                }
                .frame(maxWidth: .infinity, minHeight: 46)
            }
        }
        .padding(.horizontal, 8)
        .background(Color.primary.opacity(0.025))
    }

    // MARK: - 时间轴课程网格

    private var timelineGrid: some View {
        let totalHeight = CGFloat(hourEnd - hourStart) * hourHeight

        return GeometryReader { geo in
            let gridWidth = max(420, geo.size.width - timeRailWidth)
            let dayWidth = gridWidth / 7.0

            ZStack(alignment: .topLeading) {
                // 今日列浅色高亮
                ForEach(1...7, id: \.self) { day in
                    if isTodayColumn(day) {
                        Rectangle()
                            .fill(Color.accentColor.opacity(0.06))
                            .frame(width: dayWidth, height: totalHeight)
                            .offset(x: timeRailWidth + CGFloat(day - 1) * dayWidth)
                    }
                }

                // 竖向分隔线
                ForEach(0...7, id: \.self) { idx in
                    Rectangle()
                        .fill(Color.primary.opacity(0.06))
                        .frame(width: 0.75, height: totalHeight)
                        .offset(x: timeRailWidth + CGFloat(idx) * dayWidth)
                }

                // 横向小时刻度线与左侧时间
                ForEach(Int(hourStart)...Int(hourEnd), id: \.self) { hour in
                    let y = CGFloat(Double(hour) - hourStart) * hourHeight
                    Text(String(format: "%02d:00", hour))
                        .font(.system(size: 10.5).monospacedDigit())
                        .foregroundStyle(.tertiary)
                        .frame(width: timeRailWidth - 8, alignment: .trailing)
                        .offset(x: 0, y: max(0, y - 6))

                    Rectangle()
                        .fill(Color.primary.opacity(0.06))
                        .frame(width: gridWidth, height: 0.75)
                        .offset(x: timeRailWidth, y: y)
                }

                // 课程卡片（按天做贪心子列排布，避免同时段重叠课程互相遮挡）
                ForEach(layoutLessons(weekLessons), id: \.lesson.id) { placed in
                    let lesson = placed.lesson
                    let dayIdx = max(0, min(6, lesson.weekday - 1))
                    let startH = max(hourStart, Double(lesson.startMinutes) / 60.0)
                    let endH = min(hourEnd, Double(lesson.endMinutes) / 60.0)
                    if endH > startH {
                        let colCount = CGFloat(max(1, placed.totalColumns))
                        let colWidth = (dayWidth - 6) / colCount
                        let x = timeRailWidth + CGFloat(dayIdx) * dayWidth + 3 + CGFloat(placed.column) * colWidth
                        let y = CGFloat(startH - hourStart) * hourHeight + 1.5
                        let w = max(20, colWidth - (placed.totalColumns > 1 ? 2 : 0))
                        let h = max(28, CGFloat(endH - startH) * hourHeight - 3)
                        let color = courseColor(for: lesson.courseName)

                        Button {
                            selectedLesson = lesson
                        } label: {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(lesson.formattedTime)
                                    .font(.system(size: 9.5, weight: .semibold).monospacedDigit())
                                    .foregroundStyle(.white.opacity(0.88))
                                    .lineLimit(1)
                                Text(lesson.courseName)
                                    .font(.system(size: 11.5, weight: .bold))
                                    .foregroundStyle(.white)
                                    .lineLimit(2)
                                Spacer(minLength: 0)
                                if let room = lesson.classroom, !room.isEmpty {
                                    Text(room)
                                        .font(.system(size: 10, weight: .medium))
                                        .foregroundStyle(.white.opacity(0.92))
                                        .lineLimit(1)
                                }
                                if let teacher = lesson.teacher, !teacher.isEmpty, h >= 68 {
                                    Text(teacher)
                                        .font(.system(size: 9.5))
                                        .foregroundStyle(.white.opacity(0.78))
                                        .lineLimit(1)
                                }
                            }
                            .padding(6)
                            .frame(width: w, height: h, alignment: .topLeading)
                            .background(
                                RoundedRectangle(cornerRadius: 10, style: .continuous)
                                    .fill(
                                        LinearGradient(
                                            colors: [color.opacity(0.92), color.opacity(0.72)],
                                            startPoint: .topLeading,
                                            endPoint: .bottomTrailing
                                        )
                                    )
                            )
                            .overlay(
                                RoundedRectangle(cornerRadius: 10, style: .continuous)
                                    .strokeBorder(Color.white.opacity(0.22), lineWidth: 0.75)
                            )
                        }
                        .buttonStyle(.plain)
                        .popover(
                            isPresented: Binding(
                                get: { selectedLesson?.id == lesson.id },
                                set: { if !$0 { selectedLesson = nil } }
                            ),
                            arrowEdge: dayIdx >= 5 ? .leading : .trailing
                        ) {
                            lessonDetailPopover(lesson, color: color)
                        }
                        .padding(.leading, x)
                        .padding(.top, y)
                    }
                }

                // 当前时间红线（仅强调今日列，避免横跨整周）
                if let wk = schedule?.currentWeek(), wk == store.courseWeek,
                   let todayIdx = (1...7).first(where: { isTodayColumn($0) }) {
                    let comps = CourseCalendarHelper.beijingCalendar.dateComponents([.hour, .minute], from: currentTime)
                    let nowH = Double(comps.hour ?? 8) + Double(comps.minute ?? 0) / 60.0
                    if nowH >= hourStart && nowH <= hourEnd {
                        let y = CGFloat(nowH - hourStart) * hourHeight
                        HStack(spacing: 0) {
                            Circle().fill(Color.red).frame(width: 7, height: 7)
                            Rectangle().fill(Color.red.opacity(0.9)).frame(height: 1.5)
                        }
                        .frame(width: dayWidth + 3.5)
                        .offset(x: timeRailWidth + CGFloat(todayIdx - 1) * dayWidth - 3.5, y: y - 3.5)
                    }
                }
            }
        }
        .frame(height: totalHeight + 10)
        .padding(.horizontal, 8)
    }

    private struct PlacedLesson {
        let lesson: CourseLesson
        let column: Int
        let totalColumns: Int
    }

    private func layoutLessons(_ lessons: [CourseLesson]) -> [PlacedLesson] {
        var result: [PlacedLesson] = []
        let byDay = Dictionary(grouping: lessons) { max(1, min(7, $0.weekday)) }
        for day in 1...7 {
            guard let dayLessons = byDay[day], !dayLessons.isEmpty else { continue }
            let sorted = dayLessons.sorted {
                if $0.startMinutes != $1.startMinutes { return $0.startMinutes < $1.startMinutes }
                return $0.endMinutes < $1.endMinutes
            }
            var cluster: [(lesson: CourseLesson, col: Int)] = []
            var colEndMinutes: [Int] = []
            var clusterMaxEnd = Int.min

            func flushCluster() {
                guard !cluster.isEmpty else { return }
                let cols = max(1, colEndMinutes.count)
                for item in cluster {
                    result.append(PlacedLesson(lesson: item.lesson, column: item.col, totalColumns: cols))
                }
                cluster.removeAll()
                colEndMinutes.removeAll()
                clusterMaxEnd = Int.min
            }

            for lesson in sorted {
                if !cluster.isEmpty && lesson.startMinutes >= clusterMaxEnd {
                    flushCluster()
                }
                var assignedCol: Int?
                for i in colEndMinutes.indices where lesson.startMinutes >= colEndMinutes[i] {
                    assignedCol = i
                    colEndMinutes[i] = lesson.endMinutes
                    break
                }
                let col = assignedCol ?? {
                    colEndMinutes.append(lesson.endMinutes)
                    return colEndMinutes.count - 1
                }()
                cluster.append((lesson, col))
                clusterMaxEnd = max(clusterMaxEnd, lesson.endMinutes)
            }
            flushCluster()
        }
        return result
    }

    private func lessonDetailPopover(_ lesson: CourseLesson, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 8) {
                Circle().fill(color).frame(width: 10, height: 10)
                Text(lesson.courseName)
                    .font(.system(size: 14, weight: .bold))
            }
            Divider().opacity(0.4)
            LabeledContent("时间", value: "\(lesson.dateString)  \(lesson.formattedTime)")
            LabeledContent("教室", value: lesson.classroom ?? "未指定")
            LabeledContent("教师", value: lesson.teacher ?? "未指定")
            LabeledContent("周次", value: "第 \(lesson.weekIndex ?? store.courseWeek) 周")
        }
        .font(.system(size: 12))
        .padding(14)
        .frame(width: 260)
    }

    // MARK: - 固定底部状态栏

    private var bottomFooter: some View {
        let syncStr: String = {
            guard let date = schedule?.lastSyncTime else { return "尚未同步" }
            let f = DateFormatter()
            f.dateFormat = "yyyy-MM-dd HH:mm"
            f.timeZone = CourseCalendarHelper.beijingCalendar.timeZone
            return "更新于 \(f.string(from: date))"
        }()
        let totalLessons = schedule?.lessons.count ?? 0

        return HStack {
            Text("\(schedule?.semesterName ?? "当前学期") · \(syncStr) · 第 \(store.courseWeek) 周共 \(weekLessons.count) 节 / 本学期 \(totalLessons) 节")
                .font(.system(size: 11.5).monospacedDigit())
                .foregroundStyle(.secondary)
            Spacer()
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 8)
        .background(Color.primary.opacity(0.025))
    }

    // MARK: - 辅助

    private func courseColor(for name: String) -> Color {
        var hash = 0
        for scalar in name.unicodeScalars {
            hash = (hash &* 31 &+ Int(scalar.value)) & 0x7fffffff
        }
        return cardPalette[hash % cardPalette.count]
    }
}
