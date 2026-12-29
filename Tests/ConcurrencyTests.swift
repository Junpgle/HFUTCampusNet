import Foundation

@main
struct ConcurrencyTests {
    static func main() {
        // Deliberately keep the main queue busy. A synchronous hop back to it
        // from either history path must fail the test instead of hanging CI.
        let history = CampusHistoryManager.shared
        let group = DispatchGroup()
        for _ in 0..<8 {
            DispatchQueue.global().async(group: group) {
                history.recordFlow(usedFlowStr: "1 M")
                for _ in 0..<100 {
                    _ = history.todayFlowDeltaMB
                    _ = StudentPortraitEatService.shared.latestData
                    _ = AI4SModelService.shared.usesWebVPN
                    _ = AI4SModelService.shared.latestSnapshot
                    _ = CampusCardService.shared.latestData
                    _ = ElectricityService.shared.latestData
                    _ = CourseScheduleService.shared.currentSchedule
                }
            }
        }
        guard group.wait(timeout: .now() + 10) == .success else {
            fatalError("Concurrent snapshot readers stalled")
        }
        print("Concurrent snapshot reads passed")
    }
}
