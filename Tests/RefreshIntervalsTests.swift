import Foundation

@main
struct RefreshIntervalsTests {
    static func main() {
        // Run as a standalone test executable with its own defaults domain.
        let settings = SettingsManager.shared
        settings.refreshInterval = 600
        settings.powerSaverIncludeDashboard = true
        settings.powerSaverDashboardSec = 900
        settings.powerSaverIncludeSecondary = true
        settings.powerSaverSecondaryDivisor = 2
        settings.powerSaverEnabled = true
        settings.powerSaverApplyOnAC = false
        precondition(RefreshFeature.card.seconds(true) == 1800)
        precondition(RefreshFeature.dashboard.seconds(false) == 600)
        precondition(RefreshFeature.quota.seconds(true) == 60)
        precondition(RefreshFeature.library.seconds(false) == 0)
        for feature in RefreshFeature.allCases {
            let others = RefreshFeature.allCases.filter { $0 != feature }
            let before = others.map { [$0.seconds(false), $0.seconds(true)] }
            let normal = feature.options.first!
            let saving = feature.options.last!
            feature.setSeconds(normal, saving: false)
            feature.setSeconds(saving, saving: true)
            feature.setSeconds(-1, saving: true)
            precondition(feature.interval(onBattery: false) == Double(normal))
            precondition(feature.interval(onBattery: true) == Double(saving))
            settings.powerSaverApplyOnAC = true
            precondition(feature.interval(onBattery: false) == Double(saving))
            settings.powerSaverEnabled = false
            precondition(feature.interval(onBattery: true) == Double(normal))
            settings.powerSaverEnabled = true
            settings.powerSaverApplyOnAC = false
            precondition(others.map { [$0.seconds(false), $0.seconds(true)] } == before)
        }
        let custom = RefreshFeature.allCases.map { [$0.seconds(false), $0.seconds(true)] }
        precondition(RefreshPreset.current == nil)
        for preset in RefreshPreset.allCases {
            preset.apply()
            precondition(RefreshPreset.current == preset)
            for feature in RefreshFeature.allCases {
                precondition(feature.options.contains(feature.seconds(false)))
                precondition(feature.options.contains(feature.seconds(true)))
            }
        }
        RefreshPreset.balanced.apply()
        let expected = [[600,1800],[300,600],[3600,7200],[7200,14400],[900,7200],
                        [86400,0],[86400,0],[86400,0],[14400,86400],[900,1800],[30,300],[1,5]]
        precondition(RefreshFeature.allCases.map { [$0.seconds(false), $0.seconds(true)] } == expected)
        RefreshPreset.restoreCustom()
        precondition(RefreshFeature.allCases.map { [$0.seconds(false), $0.seconds(true)] } == custom)
        RefreshPreset.balanced.apply()
        RefreshFeature.quota.setSeconds(120, saving: false)
        precondition(RefreshPreset.current == nil)
        RefreshPreset.endurance.apply()
        RefreshPreset.restoreCustom()
        precondition(RefreshFeature.quota.seconds(false) == 120)
        testAdaptiveRefresh()
        print("Passed refresh interval tests for \(RefreshFeature.allCases.count) features")
    }
}

private func testAdaptiveRefresh() {
    let start = Calendar.current.startOfDay(for: Date()).addingTimeInterval(3600)
    func time(_ seconds: Double) -> Date { start.addingTimeInterval(seconds) }
    var state = AdaptiveRefresh()
    state.sample(["en0": 0], at: start)
    state.sample(["en0": 3000], at: time(15))
    precondition(state.target(.dashboard, saving: false, at: time(15)) == nil)
    state.sample(["en0": 6000], at: time(30))
    precondition(state.target(.dashboard, saving: false, at: time(30)) == 60)
    precondition(state.target(.dashboard, saving: true, at: time(30)) == 120)
    precondition(state.target(.quota, saving: false, at: time(30)) == nil)
    precondition(state.target(.dashboard, saving: false, at: time(210)) == nil)
    state.sample(["en0": 100], at: time(240))
    state.sample(["en1": 1000000], at: time(255))
    precondition(state.target(.dashboard, saving: false, at: time(255)) == nil)

    state = AdaptiveRefresh()
    state.sampleCampus(ip: "192.0.2.1", at: start) { _ in ["en0": 0] }
    for t in [0.0, 10, 150, 160] { state.chat(at: time(t)) }
    precondition(state.target(.quota, saving: false, at: time(160)) == nil)
    state.chat(at: time(170))
    precondition(state.target(.quota, saving: false, at: time(170)) == 30)
    precondition(state.target(.quota, saving: true, at: time(170)) == 60)
    precondition(state.target(.card, saving: false, at: time(170)) == nil)
    precondition(state.target(.quota, saving: false, at: time(470)) == nil)

    state = AdaptiveRefresh()
    state.sampleCampus(ip: "192.0.2.1", at: start) { _ in ["en0": 0] }
    state.observe(requests: 5, tokens: 100000, at: start)
    state.observe(requests: 6, tokens: 100010, at: time(300))
    precondition(state.target(.quota, saving: false, at: time(300)) == nil)
    state.observe(requests: 16, tokens: 100020, at: time(600))
    precondition(state.target(.quota, saving: false, at: time(600)) == 30)
    state.observe(requests: 17, tokens: 150020, at: time(900))
    precondition(state.target(.quota, saving: true, at: time(900)) == 60)
    state.observe(requests: 0, tokens: 0, at: time(1200))
    precondition(state.target(.quota, saving: false, at: time(1200)) == nil)
    state = AdaptiveRefresh()
    for index in 0...2 {
        state.sampleCampus(ip: "192.0.2.1", at: time(Double(index * 15))) { _ in
            ["en0": UInt32(index * 3000)]
        }
        state.chat(at: time(Double(index * 15)))
    }
    precondition(state.target(.dashboard, saving: false, at: time(30)) == 60)
    precondition(state.target(.quota, saving: false, at: time(30)) == 30)
    state.sampleCampus(ip: nil, at: time(31)) { _ in
        fatalError("Non-campus paths must not read packet counters")
    }
    precondition(state.target(.dashboard, saving: false, at: time(31)) == nil)
    precondition(state.target(.quota, saving: false, at: time(31)) == nil)
    for t in [32.0, 33, 34] {
        state.chat(at: time(t))
        state.observe(requests: Int64(t * 100), tokens: 500000, at: time(t))
    }
    precondition(state.target(.quota, saving: false, at: time(34)) == nil)
    state.sampleCampus(ip: "192.0.2.1", at: time(45)) { _ in ["en0": 300000] }
    state.observe(requests: 0, tokens: 0, at: time(44))
    state.observe(requests: 5000, tokens: 1000000, at: time(46))
    state.chat(at: time(47))
    precondition(state.target(.quota, saving: false, at: time(47)) == nil)
    state.sampleCampus(ip: "192.0.2.1", at: time(60)) { _ in ["en0": 303000] }
    precondition(state.target(.dashboard, saving: false, at: time(60)) == nil)
    state.sampleCampus(ip: "192.0.2.1", at: time(75)) { _ in ["en0": 306000] }
    precondition(state.target(.dashboard, saving: false, at: time(75)) == 60)
    state.sampleCampus(ip: "192.0.2.1", at: time(76)) { _ in [:] }
    precondition(state.target(.dashboard, saving: false, at: time(76)) == nil)
    print("Passed adaptive network and AI refresh tests")
}
