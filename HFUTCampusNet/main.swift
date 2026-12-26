import Foundation
import AppKit

class AppDelegate: NSObject, NSApplicationDelegate, CampusNetworkClientDelegate {
    func applicationDidFinishLaunching(_ notification: Notification) {
        // 设置为轻量级状态栏 Accessory 模式
        NSApp.setActivationPolicy(.accessory)

        PowerSaver.startMonitoringPowerSource()

        CampusNetworkClient.shared.delegate = self

        // 初始化通知中心代理与状态栏控制器
        _ = NotificationHelper.shared
        _ = MenubarController.shared
        
        if SettingsManager.shared.showDesktopWidget {
            DesktopWidgetController.shared.showWidget()
        }

        // 无论如何都启动监测引擎！
        CampusNetworkClient.shared.startMonitoring()
        ElectricityService.shared.fetchData { _ in }
        CampusCardService.shared.fetchData { _ in }
        if SettingsManager.shared.courseTableEnabled {
            CourseScheduleService.shared.syncSchedule { _ in }
        }
        AcademicService.shared.startMonitoring()
        EmptyClassroomService.shared.startMonitoring()
        if !(SettingsManager.shared.casTgcCookie ?? "").isEmpty
            || !(SettingsManager.shared.ai4sSessionCookie ?? "").isEmpty {
            AI4SModelService.shared.refreshQuotaQuick(completion: nil)
        }

        if ProcessInfo.processInfo.arguments.contains("--show-main") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) {
                CampusMainWindowController.shared.show(section: .dashboard)
            }
        }

        if ProcessInfo.processInfo.arguments.contains("--show-settings") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                SettingsWindowController.shared.showSettings()
            }
        }

        if ProcessInfo.processInfo.arguments.contains("--show-onboarding") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) {
                CampusOnboardingWindowController.shared.showOnboarding()
            }
        }

        // 启动后延迟 3 秒在后台静默检查 GitHub Releases 更新
        if SettingsManager.shared.autoCheckUpdate {
            DispatchQueue.main.asyncAfter(deadline: .now() + 3.0) {
                UpdateChecker.shared.checkForUpdates(manual: false)
            }
        }

        // 初次启动且尚未配置账号/会话时，打开苹果风分步新手引导
        if SettingsManager.shared.isFirstLaunchNeedingOnboarding {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) {
                CampusOnboardingWindowController.shared.showOnboarding()
            }
        } else if !SettingsManager.shared.hasCompletedOnboarding {
            SettingsManager.shared.hasCompletedOnboarding = true
        }
    }

    func clientDidUpdate(data: CampusNetworkData) {
        MenubarController.shared.updateData(data)
        DesktopWidgetController.shared.updateData(data)
        CampusMainWindowController.shared.updateNetworkData(data)
    }

    func clientDidFail(error: String) {
        var data = CampusNetworkClient.shared.latestData
        data.errorMessage = error
        MenubarController.shared.updateData(data)
        DesktopWidgetController.shared.updateData(data)
        CampusMainWindowController.shared.updateNetworkData(data)
    }

    func applicationWillTerminate(_ notification: Notification) {
        CampusNetworkClient.shared.stopMonitoring()
        AcademicService.shared.stopMonitoring()
        EmptyClassroomService.shared.stopMonitoring()
        NetworkSpeedMonitor.shared.stop()
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.run()
