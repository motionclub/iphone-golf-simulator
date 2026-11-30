import SwiftUI

@main
struct GolfArcadeApp: App {
    @UIApplicationDelegateAdaptor(SportsAppDelegate.self) private var appDelegate
    init() { Analytics.start(); MultiplayerService.shared.prepare(); ClubSound.preload() }
    var body: some Scene {
        WindowGroup {
            SportsHome()
        }
    }
}
