import Foundation
import IOKit.ps

/// 省电措施的取值形态
public enum PowerSaverKind {
    case toggle   // 只有开关，没有可改数值
    case seconds  // 秒
    case minutes  // 分钟（持久化仍以秒存储）
    case cycles   // 每 N 个轮询周期一次
}

/// 一条应用内省电措施（默认仅电池供电时生效，可选择插电同样生效）
public struct PowerSaverMeasure {
    public let key: String
    public let title: String
    public let detail: String
    public let kind: PowerSaverKind
    /// 可填写的最小值（单位随 kind）；toggle 忽略
    public let minValue: Int
    /// 可填写的最大值（单位随 kind）；toggle 忽略
    public let maxValue: Int
    /// 插电时的行为，仅用于行内文案
    public let acHint: String
}

/// 应用内省电措施：清单、取值与生效后的实际间隔
/// 所有读写都走 SettingsManager，改动即时生效（post .powerModeConfigDidChange）
public enum PowerSaver {
    private static let powerSourceMonitor = PowerSourceStateMonitor()

    /// 未配置独立刷新频率时的常规默认值
    public static let acHeartbeatSec = 30
    public static let acAcademicSec = 900
    public static let acStudyRoomSec = 60

    /// Install one run-loop source so power-mode changes are observed even when Settings is closed.
    public static func startMonitoringPowerSource() {
        _ = powerSourceMonitor
    }

    public static let measures: [PowerSaverMeasure] = [
        PowerSaverMeasure(key: "heartbeat", title: "网关心跳",
                          detail: "多久探测一次校园网网关是否在线",
                          kind: .seconds, minValue: 10, maxValue: 1800,
                          acHint: "插电 \(acHeartbeatSec) 秒"),
        PowerSaverMeasure(key: "dashboard", title: "自服务数据轮询",
                          detail: "流量余额、在线设备等数据的刷新周期",
                          kind: .minutes, minValue: 1, maxValue: 360,
                          acHint: "插电跟随「刷新间隔」"),
        PowerSaverMeasure(key: "secondary", title: "电费 · 一卡通降频",
                          detail: "每 N 个轮询周期拉取一次，1 表示不降频",
                          kind: .cycles, minValue: 1, maxValue: 12,
                          acHint: "插电每周期"),
        PowerSaverMeasure(key: "academic", title: "成绩 · 考场同步",
                          detail: "后台同步成绩、考试与考场安排的周期",
                          kind: .minutes, minValue: 1, maxValue: 480,
                          acHint: "插电 \(acAcademicSec / 60) 分钟"),
        PowerSaverMeasure(key: "studyroom", title: "自习室检查",
                          detail: "检查空教室提醒与跨天日切的周期",
                          kind: .seconds, minValue: 10, maxValue: 1800,
                          acHint: "插电 \(acStudyRoomSec) 秒"),
        PowerSaverMeasure(key: "hidespeed", title: "隐藏网速采样",
                          detail: "挂起网速采样，菜单栏与小组件改显省电状态",
                          kind: .toggle, minValue: 0, maxValue: 0, acHint: ""),
        PowerSaverMeasure(key: "pausecarousel", title: "暂停状态栏轮播",
                          detail: "停止多信息轮播定时器",
                          kind: .toggle, minValue: 0, maxValue: 0, acHint: ""),
        PowerSaverMeasure(key: "pausescreensleep", title: "息屏 / 睡眠时暂停",
                          detail: "屏幕熄灭或系统睡眠时停止监测与采样",
                          kind: .toggle, minValue: 0, maxValue: 0, acHint: ""),
    ]

    /// 当前省电是否应当介入（总开关开启，且处于电池供电或已选择插电同样生效）
    public static func savingActive(onBattery: Bool) -> Bool {
        let s = SettingsManager.shared
        guard s.powerSaverEnabled else { return false }
        return onBattery || s.powerSaverApplyOnAC
    }

    // MARK: - 措施开关与取值（由设置卡片读写）

    public static func isIncluded(_ key: String) -> Bool {
        let s = SettingsManager.shared
        switch key {
        case "heartbeat": return s.powerSaverIncludeHeartbeat
        case "dashboard": return s.powerSaverIncludeDashboard
        case "secondary": return s.powerSaverIncludeSecondary
        case "academic": return s.powerSaverIncludeAcademic
        case "studyroom": return s.powerSaverIncludeStudyRoom
        case "hidespeed": return s.hideSpeedOnBattery
        case "pausecarousel": return s.powerSaverPauseCarousel
        case "pausescreensleep": return s.powerSaverPauseScreenSleep
        default: return false
        }
    }

    public static func setIncluded(_ included: Bool, for key: String) {
        let s = SettingsManager.shared
        switch key {
        case "heartbeat": s.powerSaverIncludeHeartbeat = included
        case "dashboard": s.powerSaverIncludeDashboard = included
        case "secondary": s.powerSaverIncludeSecondary = included
        case "academic": s.powerSaverIncludeAcademic = included
        case "studyroom": s.powerSaverIncludeStudyRoom = included
        case "hidespeed": s.hideSpeedOnBattery = included
        case "pausecarousel": s.powerSaverPauseCarousel = included
        case "pausescreensleep": s.powerSaverPauseScreenSleep = included
        default: break
        }
    }

    /// 值控件显示用的数字（分钟类措施以分钟为单位）
    public static func displayValue(_ key: String) -> Int {
        let s = SettingsManager.shared
        switch key {
        case "heartbeat": return s.powerSaverHeartbeatSec
        case "dashboard": return s.powerSaverDashboardSec / 60
        case "secondary": return s.powerSaverSecondaryDivisor
        case "academic": return s.powerSaverAcademicSec / 60
        case "studyroom": return s.powerSaverStudyRoomSec
        default: return 0
        }
    }

    public static func setDisplayValue(_ value: Int, for key: String) {
        guard let measure = measures.first(where: { $0.key == key }) else { return }
        let clamped = clamp(value, measure: measure)
        let s = SettingsManager.shared
        switch key {
        case "heartbeat": s.powerSaverHeartbeatSec = clamped
        case "dashboard": s.powerSaverDashboardSec = clamped * 60
        case "secondary": s.powerSaverSecondaryDivisor = clamped
        case "academic": s.powerSaverAcademicSec = clamped * 60
        case "studyroom": s.powerSaverStudyRoomSec = clamped
        default: break
        }
    }

    /// 数值控件右侧的单位
    public static func unit(for kind: PowerSaverKind) -> String {
        switch kind {
        case .toggle: return ""
        case .seconds: return "秒"
        case .minutes: return "分钟"
        case .cycles: return "周期"
        }
    }

    /// 把数字限制在措施允许的范围内
    public static func clamp(_ value: Int, measure: PowerSaverMeasure) -> Int {
        min(max(value, measure.minValue), measure.maxValue)
    }

    /// 解析用户填写的文本并限制在合法范围内（无法解析时回退到当前值）
    public static func clamp(_ raw: String, fallback: Int, measure: PowerSaverMeasure) -> Int {
        let cleaned = raw.trimmingCharacters(in: .whitespaces)
        guard !cleaned.isEmpty, let value = Int(cleaned) else { return fallback }
        return clamp(value, measure: measure)
    }

    /// 行内说明里的取值范围提示
    public static func rangeHint(for measure: PowerSaverMeasure) -> String {
        "可填 \(measure.minValue)~\(measure.maxValue) \(unit(for: measure.kind))"
    }

    // MARK: - 生效后的实际间隔

    /// 定时器容差：允许内核合并唤醒，最长 30 秒
    public static func tolerance(for interval: TimeInterval) -> TimeInterval {
        min(30.0, max(1.0, interval * 0.1))
    }

    /// 当前已生效的省电措施数（仅统计会改变轮询节奏的项）
    public static func activeCount(onBattery: Bool) -> Int {
        guard savingActive(onBattery: onBattery) else { return 0 }
        var count = 0
        for measure in measures where measure.kind != .toggle {
            if isIncluded(measure.key) { count += 1 }
        }
        if isIncluded("hidespeed") { count += 1 }
        return count
    }
}

private final class PowerSourceStateMonitor {
    private var runLoopSource: CFRunLoopSource?
    private var lastOnBattery = SettingsManager.isOnBatteryPower()

    init() {
        let context = Unmanaged.passUnretained(self).toOpaque()
        guard let source = IOPSNotificationCreateRunLoopSource(Self.powerSourceDidChange, context) else {
            return
        }
        let retainedSource = source.takeRetainedValue()
        runLoopSource = retainedSource
        CFRunLoopAddSource(CFRunLoopGetMain(), retainedSource, .commonModes)
    }

    private static let powerSourceDidChange: IOPowerSourceCallbackType = { context in
        guard let context else { return }
        let monitor = Unmanaged<PowerSourceStateMonitor>.fromOpaque(context).takeUnretainedValue()
        DispatchQueue.main.async {
            monitor.publishIfPowerModeChanged()
        }
    }

    private func publishIfPowerModeChanged() {
        let isOnBattery = SettingsManager.isOnBatteryPower()
        guard isOnBattery != lastOnBattery else { return }
        lastOnBattery = isOnBattery
        NotificationCenter.default.post(name: .powerSourceDidChange, object: nil)
    }
}

enum RefreshFeature: String, CaseIterable {
    case dashboard, quota, electricity, card, academic, courses, library, portrait, rooms, studyReminder, heartbeat, speed

    var title: String {
        switch self {
        case .dashboard: return "校园网流量与余额"
        case .quota: return "AI4S Token 额度"
        case .electricity: return "宿舍电费"
        case .card: return "校园一卡通"
        case .academic: return "成绩与考试安排"
        case .courses: return "课表"
        case .library: return "图书借阅"
        case .portrait: return "学生画像 · 饮食"
        case .rooms: return "空教室数据"
        case .studyReminder: return "自习室提醒检查"
        case .heartbeat: return "校园网在线检测"
        case .speed: return "实时网速采样"
        }
    }

    var options: [Int] {
        switch self {
        case .speed: return [1, 2, 3, 5]
        case .heartbeat, .studyReminder: return [10, 15, 30, 60, 90, 120, 180, 300, 600, 900, 1800]
        case .courses, .library, .portrait, .rooms: return [0, 900, 1800, 3600, 7200, 14400, 28800, 43200, 86400]
        default: return [60, 120, 180, 300, 600, 900, 1800, 3600, 7200, 14400, 28800]
        }
    }

    fileprivate func key(_ saving: Bool) -> String {
        "campus_interval_\(rawValue)_\(saving ? "saving" : "normal")"
    }

    // Read legacy values only as defaults. Changing one row never updates another.
    func seconds(_ saving: Bool) -> Int {
        let defaults = UserDefaults.standard
        if let value = defaults.object(forKey: key(saving)) as? Int, options.contains(value) { return value }
        let s = SettingsManager.shared
        let base = max(60, Int(s.refreshInterval))
        let dashboard = saving && s.powerSaverIncludeDashboard ? max(base, s.powerSaverDashboardSec) : base
        switch self {
        case .dashboard: return dashboard
        case .electricity, .card: return dashboard * (saving && s.powerSaverIncludeSecondary ? s.powerSaverSecondaryDivisor : 1)
        case .quota: return 60
        case .heartbeat: return saving && s.powerSaverIncludeHeartbeat ? s.powerSaverHeartbeatSec : PowerSaver.acHeartbeatSec
        case .academic: return saving && s.powerSaverIncludeAcademic ? s.powerSaverAcademicSec : PowerSaver.acAcademicSec
        case .studyReminder: return saving && s.powerSaverIncludeStudyRoom ? s.powerSaverStudyRoomSec : PowerSaver.acStudyRoomSec
        case .speed: return 1
        default: return 0
        }
    }

    func setSeconds(_ value: Int, saving: Bool) {
        guard options.contains(value) else { return }
        UserDefaults.standard.set(value, forKey: key(saving))
        NotificationCenter.default.post(name: .powerModeConfigDidChange, object: nil)
    }

    func interval(onBattery: Bool) -> TimeInterval {
        TimeInterval(seconds(PowerSaver.savingActive(onBattery: onBattery)))
    }
}

enum RefreshPreset: String, CaseIterable {
    case frequent = "高频刷新"
    case balanced = "日常均衡"
    case endurance = "续航优先"

    // Each pair is (normal, power saving), in seconds. Zero means on demand.
    func pair(_ feature: RefreshFeature) -> (Int, Int) {
        func choose(_ frequent: (Int, Int), _ balanced: (Int, Int), _ endurance: (Int, Int)) -> (Int, Int) {
            switch self {
            case .frequent: return frequent
            case .balanced: return balanced
            case .endurance: return endurance
            }
        }
        switch feature {
        case .dashboard: return choose((120, 300), (600, 1800), (1800, 3600))
        case .quota: return choose((60, 120), (300, 600), (900, 1800))
        case .electricity: return choose((900, 1800), (3600, 7200), (7200, 14400))
        case .card: return choose((900, 3600), (7200, 14400), (14400, 28800))
        case .academic: return choose((300, 900), (900, 7200), (3600, 14400))
        case .courses, .library, .portrait: return choose((14400, 43200), (86400, 0), (0, 0))
        case .rooms: return choose((1800, 7200), (14400, 86400), (86400, 0))
        case .studyReminder: return choose((60, 300), (900, 1800), (1800, 1800))
        case .heartbeat: return choose((15, 60), (30, 300), (120, 600))
        case .speed: return choose((1, 2), (1, 5), (3, 5))
        }
    }

    static var current: RefreshPreset? {
        allCases.first { preset in
            RefreshFeature.allCases.allSatisfy { feature in
                preset.pair(feature) == (feature.seconds(false), feature.seconds(true))
            }
        }
    }

    private static let backup = "campus_interval_custom_v1"
    static var canRestore: Bool { UserDefaults.standard.dictionary(forKey: backup) != nil }

    func apply() {
        let defaults = UserDefaults.standard
        if Self.current == nil {
            // Missing keys keep their inherited legacy values on restore.
            var saved: [String: Int] = [:]
            for feature in RefreshFeature.allCases {
                for saving in [false, true] {
                    let key = feature.key(saving)
                    saved[key] = defaults.object(forKey: key) as? Int
                }
            }
            defaults.set(saved, forKey: Self.backup)
        }
        for feature in RefreshFeature.allCases {
            let (normal, saving) = pair(feature)
            defaults.set(normal, forKey: feature.key(false))
            defaults.set(saving, forKey: feature.key(true))
        }
        NotificationCenter.default.post(name: .powerModeConfigDidChange, object: nil)
    }

    static func restoreCustom() {
        let defaults = UserDefaults.standard
        guard let saved = defaults.dictionary(forKey: backup) else { return }
        for feature in RefreshFeature.allCases {
            for saving in [false, true] {
                let key = feature.key(saving)
                defaults.set(saved[key], forKey: key)
            }
        }
        NotificationCenter.default.post(name: .powerModeConfigDidChange, object: nil)
    }
}

struct AdaptiveRefresh {
    static let key = "campus_adaptive_refresh"
    static var enabled: Bool { UserDefaults.standard.object(forKey: key) as? Bool ?? true }
    private var previous: (time: Date, packets: [String: UInt32])?
    private var busySamples = 0
    private var chats: [Date] = []
    private var billing: (time: Date, requests: Int64, tokens: Int64)?
    private var networkUntil = Date.distantPast
    private var quotaUntil = Date.distantPast

    private var campusSince: Date?

    mutating func sampleCampus(ip: String?, at now: Date, read: (String) -> [String: UInt32]) {
        guard let ip, !ip.isEmpty else { self = AdaptiveRefresh(); return }
        let packets = read(ip)
        guard !packets.isEmpty else { self = AdaptiveRefresh(); return }
        if campusSince == nil { campusSince = now }
        sample(packets, at: now)
    }

    mutating func sample(_ packets: [String: UInt32], at now: Date) {
        defer { previous = (now, packets) }
        guard let previous else { return }
        let elapsed = now.timeIntervalSince(previous.time)
        guard elapsed > 0, elapsed <= 45 else { busySamples = 0; return }
        let count = packets.reduce(0.0) { total, item in
            guard let old = previous.packets[item.key] else { return total }
            let delta = Double(item.value &- old)
            return total + (delta <= elapsed * 2_000_000 ? delta : 0)
        }
        busySamples = count >= elapsed * 150 ? busySamples + 1 : 0
        if busySamples >= 2 { networkUntil = now.addingTimeInterval(180) }
    }

    mutating func chat(at now: Date) {
        guard let campusSince, now >= campusSince else { return }
        chats.removeAll { now.timeIntervalSince($0) > 120 }
        chats.append(now)
        if chats.count >= 3 { quotaUntil = now.addingTimeInterval(300) }
    }

    mutating func observe(requests: Int64, tokens: Int64, at now: Date) {
        guard let campusSince, now >= campusSince, requests >= 0, tokens >= 0 else { return }
        defer { billing = (now, requests, tokens) }
        guard let billing, requests >= billing.requests, tokens >= billing.tokens,
              Calendar.current.isDate(now, inSameDayAs: billing.time) else { return }
        let minutes = max(1, now.timeIntervalSince(billing.time) / 60)
        if Double(requests - billing.requests) >= 2 * minutes ||
            Double(tokens - billing.tokens) >= 10000 * minutes {
            quotaUntil = now.addingTimeInterval(300)
        }
    }

    func target(_ feature: RefreshFeature, saving: Bool, at now: Date) -> TimeInterval? {
        switch feature {
        case .dashboard where now < networkUntil: return saving ? 120 : 60
        case .quota where now < quotaUntil: return saving ? 60 : 30
        default: return nil
        }
    }
}

extension Notification.Name {
    static let adaptiveRefreshChanged = Notification.Name("campus.adaptiveRefreshChanged")
    static let campusChatStarted = Notification.Name("campus.chatStarted")
}
