import SwiftUI
import AppKit

/// 苹果原生 macOS 27 风格的「综合画像」视图：
/// 主分类（餐饮消费 / 学业成就 / 综合素养）已上移至窗口 Toolbar 中央；
/// 页面内完全取消第二层子 Tab，采用清晰的单页纵向液态玻璃卡片流，一眼看全所有画像维度。
@available(macOS 13.0, *)
public struct CampusStudentPortraitView: View {
    @ObservedObject var store: CampusAppStore

    @State private var showAllTopPlaces: Bool = false
    @State private var showAllFrequency: Bool = false
    @State private var showAllVirtueScores: Bool = false
    @State private var showYearAverages: Bool = false

    public init(store: CampusAppStore) {
        self.store = store
    }

    private var data: StudentPortraitEatData? { store.portraitData }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                WebVPNNotice(isAI4S: false)
                if let d = data {
                    Group {
                        switch store.portraitDomain {
                        case 0: diningFlow(d)
                        case 1: academicFlow(d)
                        default: qualityFlow(d)
                        }
                    }
                    .id(store.portraitDomain)
                    .transition(.opacity.combined(with: .offset(y: 6)))

                    // 简洁单行同步时间（云同步与导出已移至右上角工具栏）
                    HStack {
                        Text("上次同步：\(formatDate(d.lastSyncTime))")
                            .font(.system(size: 11.5).monospacedDigit())
                            .foregroundStyle(.tertiary)
                        Spacer()
                    }
                    .padding(.top, 2)
                } else {
                    VStack(spacing: 12) {
                        Image(systemName: "person.text.rectangle")
                            .font(.system(size: 30))
                            .foregroundStyle(.tertiary)
                        Text("尚未同步综合画像数据")
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundStyle(.secondary)
                        Button("登录并同步") {
                            store.syncStudentPortrait()
                        }
                        .liquidGlassButton(prominent: true)
                    }
                    .padding(32)
                    .frame(maxWidth: .infinity)
                    .liquidGlassCard(cornerRadius: 18)
                }
            }
            .padding(.horizontal, 24)
            .padding(.vertical, 18)
            .frame(maxWidth: 1080)
            .frame(maxWidth: .infinity)
            .animation(CampusMotion.snappy, value: store.portraitDomain)
        }
    }

    // MARK: - 餐饮消费（单页纵向流）

    private func diningFlow(_ d: StudentPortraitEatData) -> some View {
        let totalSwipes = d.frequencyMine.reduce(0) { $0 + $1.count }
        let topPlaces = showAllTopPlaces ? d.topMine : Array(d.topMine.prefix(5))
        let topFreq = showAllFrequency ? d.frequencyMine : Array(d.frequencyMine.prefix(5))

        return VStack(alignment: .leading, spacing: 18) {
            kpiRow([
                ("月均消费", String(format: "%.0f 元", d.average.personalMonthRMB), .orange),
                ("日均消费", String(format: "%.1f 元", d.average.personalDayRMB), .blue),
                ("累计刷卡", "\(totalSwipes) 次", .teal)
            ])

            if !d.oneDay.personalFirstTime.isEmpty || !d.oneDay.personalFirstPlace.isEmpty {
                Text("首餐记录：\(d.oneDay.personalFirstTime) · \(d.oneDay.personalFirstPlace)（日均 \(d.oneDay.personalMealCount) 餐 / 全校 \(d.oneDay.campusMealCount) 餐）")
                    .font(.system(size: 11.5))
                    .foregroundStyle(.secondary)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(Color.primary.opacity(0.05), in: Capsule())
            }

            // Section 1: 常去消费档口
            sectionBlock(
                title: "常去消费档口",
                expandable: d.topMine.count > 5,
                expanded: $showAllTopPlaces,
                totalCount: d.topMine.count
            ) {
                LiquidGlassBarChartCard(
                    title: "金额排行",
                    data: Array(d.topMine.prefix(6).enumerated()).map { idx, item in
                        LiquidGlassBarDatum(id: "top-\(idx)-\(item.place)", label: shortLabel(item.place), value: item.amountRMB, valueText: String(format: "%.0f元", item.amountRMB))
                    },
                    tint: .orange
                )
                detailCards(topPlaces.map {
                    (title: $0.place, sub: "本人消费", trailing: String(format: "%.2f 元", $0.amountRMB), color: .orange)
                })
            }
            .campusStaggeredAppear(index: 1)

            // Section 2: 高频就餐地点
            sectionBlock(
                title: "就餐频次",
                expandable: d.frequencyMine.count > 5,
                expanded: $showAllFrequency,
                totalCount: d.frequencyMine.count
            ) {
                LiquidGlassBarChartCard(
                    title: "刷卡次数分布",
                    data: Array(d.frequencyMine.prefix(6).enumerated()).map { idx, item in
                        LiquidGlassBarDatum(id: "freq-\(idx)-\(item.place)", label: shortLabel(item.place), value: Double(item.count), valueText: "\(item.count)次")
                    },
                    tint: .teal
                )
                detailCards(topFreq.map {
                    (title: $0.place, sub: "就餐频次", trailing: "\($0.count) 次", color: .teal)
                })
            }
            .campusStaggeredAppear(index: 2)

            // Section 3: 学年消费趋势
            if !d.annual.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    sectionTitle("学年趋势")
                    LiquidGlassBarChartCard(
                        title: "个人年度支出",
                        data: d.annual.map {
                            LiquidGlassBarDatum(label: $0.academicYear, value: $0.personalRMB, valueText: String(format: "%.0f元", $0.personalRMB))
                        },
                        tint: .orange
                    )
                    detailCards(d.annual.map {
                        (title: $0.academicYear, sub: String(format: "全校均值 %.0f 元", $0.campusAverageRMB), trailing: String(format: "%.0f 元", $0.personalRMB), color: .orange)
                    })

                    if !d.yearAverages.isEmpty {
                        DisclosureGroup(isExpanded: $showYearAverages) {
                            detailCards(d.yearAverages.map {
                                (
                                    title: $0.academicYear,
                                    sub: String(format: "全校月均 %.0f · 日均 %.1f 元", $0.average.campusMonthRMB, $0.average.campusDayRMB),
                                    trailing: String(format: "月 %.0f · 日 %.1f", $0.average.personalMonthRMB, $0.average.personalDayRMB),
                                    color: .blue
                                )
                            })
                            .padding(.top, 8)
                        } label: {
                            Text("各学年日均 / 月均明细 (\(d.yearAverages.count))")
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundStyle(.secondary)
                        }
                        .padding(14)
                        .liquidGlassCard(cornerRadius: 14)
                    }
                }
                .campusStaggeredAppear(index: 3)
            }
        }
    }

    // MARK: - 学业成就（单页纵向流）

    private func academicFlow(_ d: StudentPortraitEatData) -> some View {
        let points = d.gpaHistory ?? []
        let stats = d.courseTypeStats ?? []
        let awards = d.awardList ?? []

        return VStack(alignment: .leading, spacing: 18) {
            kpiRow([
                ("最新绩点", points.last.map { String(format: "%.2f", $0.gpa) } ?? "--", .purple),
                ("累计学分", d.completedCredits.map { String(format: "%.1f 分", $0) } ?? "--", .blue),
                ("累计获奖", "\(d.awardSummary?.totalCount ?? 0) 项", .orange)
            ])

            if !points.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    sectionTitle("学分绩点")
                    LiquidGlassBarChartCard(
                        title: "历学期 GPA 走势",
                        data: points.map {
                            LiquidGlassBarDatum(label: $0.semester, value: $0.gpa, valueText: String(format: "%.2f", $0.gpa))
                        },
                        tint: .purple
                    )
                    detailCards(points.reversed().map {
                        (title: $0.semester, sub: String(format: "全校均绩 %.2f · 学分 %.1f", $0.averageGPA, $0.credits), trailing: String(format: "%.2f", $0.gpa), color: .purple)
                    })
                }
                .campusStaggeredAppear(index: 1)
            }

            if !stats.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    HStack {
                        sectionTitle("课程类别成绩")
                        Spacer()
                        if let ext = d.courseExtremes {
                            Text(String(format: "最高 %.0f · 最低 %.0f", ext.highestScore, ext.lowestScore))
                                .font(.system(size: 11.5).monospacedDigit())
                                .foregroundStyle(.secondary)
                        }
                    }
                    LiquidGlassBarChartCard(
                        title: "各类课程平均分",
                        data: Array(stats.enumerated()).map { idx, item in
                            LiquidGlassBarDatum(id: "course-\(idx)-\(item.categoryName)", label: shortLabel(item.categoryName), value: item.averageScore, valueText: String(format: "%.1f", item.averageScore))
                        },
                        tint: .blue
                    )
                    detailCards(stats.map {
                        (title: $0.categoryName, sub: "最高 \($0.highestCourse) · \(String(format: "%.0f", $0.highestScore)) 分", trailing: String(format: "均 %.1f", $0.averageScore), color: .blue)
                    })
                }
                .campusStaggeredAppear(index: 2)
            }

            if !awards.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    HStack {
                        sectionTitle("荣誉表彰")
                        Spacer()
                        Text(String(format: "奖助总额 %.0f 元", d.awardSummary?.totalMoney ?? 0))
                            .font(.system(size: 11.5).monospacedDigit())
                            .foregroundStyle(.secondary)
                    }
                    detailCards(awards.map {
                        (title: $0.name, sub: String(format: "奖金 %.0f 元", $0.totalMoney), trailing: "\($0.count) 项", color: .orange)
                    })
                }
                .campusStaggeredAppear(index: 3)
            }
        }
    }

    // MARK: - 综合素养（单页纵向流）

    private func qualityFlow(_ d: StudentPortraitEatData) -> some View {
        let orgs = d.volunteerWelfare ?? []
        let tests = d.healthTests ?? []
        let ranges = d.libraryBorrowRanges ?? []
        let scTotalStars = d.secondClass.map {
            $0.techInnovationStars + $0.sportsFitnessStars + $0.laborPracticeStars +
            $0.publicWelfareStars + $0.socialPracticeStars + $0.artsCultureStars +
            $0.skillsProjectStars + $0.ideologicalStars
        }

        return VStack(alignment: .leading, spacing: 18) {
            kpiRow([
                ("志愿工时", d.volunteerCompare.map { String(format: "%.1f 小时", $0.myTotalHours) } ?? "--", .green),
                ("最新体测", tests.last.map { String(format: "%.1f 分", $0.myScore) } ?? "--", .blue),
                ("第二课堂", scTotalStars.map { "\($0) 星" } ?? "--", .indigo)
            ])

            // 志愿公益 & 德育积分
            if !orgs.isEmpty || (d.virtueScores?.isEmpty == false) {
                VStack(alignment: .leading, spacing: 10) {
                    sectionTitle("志愿公益")
                    if !orgs.isEmpty {
                        LiquidGlassBarChartCard(
                            title: "志愿组织工时分布",
                            data: Array(orgs.prefix(6).enumerated()).map { idx, item in
                                LiquidGlassBarDatum(id: "vol-\(idx)-\(item.organization)", label: shortLabel(item.organization), value: item.hours, valueText: String(format: "%.1fh", item.hours))
                            },
                            tint: .green
                        )
                        detailCards(orgs.map {
                            (title: $0.organization, sub: "认证志愿工时", trailing: String(format: "%.1f 小时", $0.hours), color: .green)
                        })
                    }
                    if let scores = d.virtueScores, !scores.isEmpty {
                        DisclosureGroup(isExpanded: $showAllVirtueScores) {
                            detailCards(scores.map {
                                (title: $0.name, sub: String(format: "全校均值 %.1f 分", $0.avgScore), trailing: String(format: "%.1f 分", $0.myScore), color: .purple)
                            })
                            .padding(.top, 8)
                        } label: {
                            Text("德育示范积分明细 (\(scores.count))")
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundStyle(.secondary)
                        }
                        .padding(14)
                        .liquidGlassCard(cornerRadius: 14)
                    }
                }
                .campusStaggeredAppear(index: 1)
            }

            // 体质健康
            if !tests.isEmpty {
                VStack(alignment: .leading, spacing: 10) {
                    sectionTitle("体质健康")
                    LiquidGlassBarChartCard(
                        title: "历年体测成绩",
                        data: tests.map {
                            LiquidGlassBarDatum(label: "\($0.year)", value: $0.myScore, valueText: String(format: "%.1f", $0.myScore))
                        },
                        tint: .blue
                    )
                    detailCards(tests.reversed().map {
                        (title: "\($0.year) 学年", sub: String(format: "全校均值 %.1f 分", $0.avgScore), trailing: String(format: "%.1f 分", $0.myScore), color: .blue)
                    })
                }
                .campusStaggeredAppear(index: 2)
            }

            // 第二课堂八维星级
            if let sc = d.secondClass {
                let items: [(String, Int)] = [
                    ("科技创新", sc.techInnovationStars),
                    ("体育健身", sc.sportsFitnessStars),
                    ("劳动实践", sc.laborPracticeStars),
                    ("公益服务", sc.publicWelfareStars),
                    ("社会实践", sc.socialPracticeStars),
                    ("文娱活动", sc.artsCultureStars),
                    ("技能项目", sc.skillsProjectStars),
                    ("思政学习", sc.ideologicalStars)
                ]
                VStack(alignment: .leading, spacing: 10) {
                    HStack {
                        sectionTitle("第二课堂")
                        Spacer()
                        Text("必修 Lv.\(sc.requiredLevel) · 选修 Lv.\(sc.electiveLevel)")
                            .font(.system(size: 11.5))
                            .foregroundStyle(.secondary)
                    }
                    LiquidGlassBarChartCard(
                        title: "八维星级分布",
                        data: items.map { LiquidGlassBarDatum(label: $0.0, value: Double($0.1), valueText: "\($0.1)★") },
                        tint: .indigo
                    )
                }
                .campusStaggeredAppear(index: 3)
            }

            // 图书自习
            if !ranges.isEmpty || d.libraryStudyTime != nil {
                VStack(alignment: .leading, spacing: 10) {
                    sectionTitle("图书借阅与在馆自习")
                    if let lib = d.libraryStudyTime {
                        kpiRow([
                            ("全校年均入馆", String(format: "%.0f 次", lib.campusCount), .brown),
                            ("全校年均时长", String(format: "%.0f 小时", lib.campusHours), .orange),
                            ("专业年均时长", String(format: "%.0f 小时", lib.majorHours), .blue)
                        ])
                    }
                    if !ranges.isEmpty {
                        LiquidGlassBarChartCard(
                            title: "全校借阅区间分布",
                            data: ranges.map {
                                LiquidGlassBarDatum(label: $0.range, value: Double($0.studentCount), valueText: "\($0.studentCount)人")
                            },
                            tint: .brown
                        )
                        detailCards(ranges.map {
                            (title: $0.range, sub: "全校分布", trailing: "\($0.studentCount) 人", color: .brown)
                        })
                    }
                }
                .campusStaggeredAppear(index: 4)
            }
        }
    }

    // MARK: - 通用组件

    private func sectionTitle(_ title: String) -> some View {
        Text(title)
            .font(.system(size: 14, weight: .semibold))
            .foregroundStyle(.primary)
    }

    private func sectionBlock<Content: View>(
        title: String,
        expandable: Bool,
        expanded: Binding<Bool>,
        totalCount: Int,
        @ViewBuilder content: () -> Content
    ) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                sectionTitle(title)
                Spacer()
                if expandable {
                    Button(expanded.wrappedValue ? "收起" : "展开全部 (\(totalCount))") {
                        withAnimation(CampusMotion.smooth) {
                            expanded.wrappedValue.toggle()
                        }
                    }
                    .buttonStyle(.link)
                    .font(.system(size: 12))
                }
            }
            content()
        }
    }

    private func kpiRow(_ items: [(String, String, Color)]) -> some View {
        LiquidGlassGroup(spacing: 12) {
            HStack(spacing: 12) {
                ForEach(Array(items.enumerated()), id: \.offset) { _, item in
                    VStack(alignment: .leading, spacing: 6) {
                        Text(item.0)
                            .font(.system(size: 11.5, weight: .medium))
                            .foregroundStyle(.secondary)
                        Text(item.1)
                            .font(.system(size: 21, weight: .bold).monospacedDigit())
                            .foregroundStyle(item.2)
                            .lineLimit(1)
                            .campusNumeric(value: item.1)
                    }
                    .padding(16)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .liquidGlassCard(cornerRadius: 16)
                    .campusHoverLift(scale: 1.015, yOffset: -1.5, accent: item.2, cornerRadius: 16)
                }
            }
            .campusStaggeredAppear(index: 0)
        }
    }

    private func detailCards(_ items: [(title: String, sub: String, trailing: String, color: Color)]) -> some View {
        LazyVStack(spacing: 8) {
            ForEach(Array(items.enumerated()), id: \.offset) { _, item in
                HStack(spacing: 12) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(item.title)
                            .font(.system(size: 13, weight: .medium))
                            .lineLimit(1)
                        Text(item.sub)
                            .font(.system(size: 11))
                            .foregroundStyle(.tertiary)
                    }
                    Spacer()
                    Text(item.trailing)
                        .font(.system(size: 13, weight: .semibold).monospacedDigit())
                        .foregroundStyle(item.color)
                }
                .padding(.horizontal, 16)
                .padding(.vertical, 10)
                .contentCardSurface(cornerRadius: 12)
            }
        }
    }

    private func shortLabel(_ text: String) -> String {
        text.count > 6 ? String(text.prefix(6)) : text
    }

    private func formatDate(_ date: Date) -> String {
        let f = DateFormatter()
        f.dateFormat = "MM-dd HH:mm"
        return f.string(from: date)
    }
}
