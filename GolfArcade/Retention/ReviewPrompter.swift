import Foundation
import UIKit
import StoreKit
import Observation

/// THE REVIEW PROMPT (Adnan 2026-12-01: "at least once every time they play … after a game is played … if they don't do it then it
/// moves to the next time they play"). Once per play session, after the first finished game, back on the menu: Apple's own prompt
/// (App Review 5.6.1 allows no other). iOS shows it at most 3 times in 365 days and never says whether the player rated, so the app
/// keeps asking each session and iOS decides; the only "done" we can see is the player tapping Rate in Settings, which stops it
/// for this version. Lessons, calibration and quits don't count as a game.
@MainActor @Observable
final class ReviewPrompter {
    static let shared = ReviewPrompter()

    /// A new play session: launching the app, or coming back after this long away.
    static let sessionGap: TimeInterval = 30 * 60
    /// At most one request a week (Adnan 12-01: "show the review prompt once a week"; Apple's design guidance says a week or two),
    /// so iOS's 3 showings a year aren't all spent in the first days.
    static let minGap: TimeInterval = 7 * 86400
    /// How long the menu must be quiet (no card, sheet or match) before asking, and how long to wait for that before giving up
    /// until the next game.
    static let settle: TimeInterval = 2, giveUp: TimeInterval = 180
    private static let ratedKey = "review.ratedVersion.v1", requestsKey = "review.requests.v1", lastKey = "review.lastRequest.v1"
    /// The App Store's write-a-review page (a Rate button the player taps; Apple's documented link).
    static let writeReviewURL = URL(string: "https://apps.apple.com/app/id6820719910?action=write-review")!

    @ObservationIgnored let defaults: UserDefaults
    /// Asked (or carried) this session already.
    private(set) var askedThisSession = false
    /// A finished game is waiting for the menu to be quiet.
    private(set) var pending = false
    @ObservationIgnored private var waiter: Task<Void, Never>?

    // seams
    @ObservationIgnored var version: () -> String = { Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "" }
    @ObservationIgnored var quiet: @MainActor () -> Bool = { ReviewPrompter.menuIsQuiet }
    @ObservationIgnored var present: @MainActor () -> Void = { ReviewPrompter.presentSystemPrompt() }
    @ObservationIgnored var offerNotifications: @MainActor () -> Bool = { RetentionNotifications.shared.offerAfterGame() }
    @ObservationIgnored var now: @MainActor () -> Date = { Date() }
    @ObservationIgnored var sleep: @Sendable (TimeInterval) async -> Void = { try? await Task.sleep(for: .seconds($0)) }

    init(defaults: UserDefaults = .standard) { self.defaults = defaults }

    /// The player rated from Settings (this version): no more prompts until the next version.
    var ratedThisVersion: Bool { defaults.string(forKey: Self.ratedKey) == version() }
    var requests: Int { defaults.integer(forKey: Self.requestsKey) }
    /// A week since the last request (or never asked).
    var weekSinceLast: Bool {
        let last = defaults.double(forKey: Self.lastKey)
        return last == 0 || now().timeIntervalSince1970 - last >= Self.minGap
    }

    /// The app came to the front after `away` seconds (0: just launched): a long break starts a new play session.
    func appBecameActive(away: TimeInterval) {
        if away >= Self.sessionGap { askedThisSession = false }
    }

    /// A game was played to its end (SportsSession.end). The prompt comes once the menu is back and quiet.
    func gameFinished() {
        guard !askedThisSession, !ratedThisVersion else { return }
        // (the notifications card may still want this moment inside the week)
        guard weekSinceLast || RetentionNotifications.shared.status == .notDetermined else { return }
        pending = true
        waiter?.cancel()
        waiter = Task { @MainActor [weak self] in
            var quietFor: TimeInterval = 0, waited: TimeInterval = 0
            let step: TimeInterval = 0.5
            while let self, !Task.isCancelled, waited < Self.giveUp {
                await self.sleep(step); waited += step
                quietFor = self.quiet() ? quietFor + step : 0
                if quietFor >= Self.settle { self.fire(); return }
            }
        }
    }

    private func fire() {
        pending = false
        // The first time, the notifications card has this moment; the review waits for the next game (never two prompts at once).
        if offerNotifications() { return }
        guard weekSinceLast else { return }
        askedThisSession = true
        defaults.set(now().timeIntervalSince1970, forKey: Self.lastKey)
        defaults.set(requests + 1, forKey: Self.requestsKey)
        Analytics.track("review_requested", ["count": String(requests), "version": version()])
        present()
    }

    /// Settings → Rate MotionSports: the App Store's review page.
    func rateTapped() {
        defaults.set(version(), forKey: Self.ratedKey)
        Analytics.track("review_rate_tapped", ["version": version()])
        UIApplication.shared.open(Self.writeReviewURL)
    }

    // MARK: the live app

    /// Back on the menu with nothing over it: no match, no card, sheet or post-game panel, the app in front.
    static var menuIsQuiet: Bool {
        let session = SportsSession.shared, hub = HubSession.shared
        return UIApplication.shared.applicationState == .active && !session.active && hub.matchOver == nil
            && PermissionGate.shared.request == nil && PlaySafeGate.shared.request == nil && TVConnect.shared.request == nil
            && !ClubHub.shared.hubOpen && !PartyUI.shared.settingsOpen && TennisMenu.shared.screen != .postMatch
            && OnboardingFlow.shared.lessonSport == nil && !LessonCenter.shared.active
    }
    /// Apple's prompt on the phone's own screen (never the TV's).
    static func presentSystemPrompt() {
        let scene = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
            .first { $0.session.role == .windowApplication && $0.activationState == .foregroundActive }
        guard let scene else { SportsDiagnostics.write("review: no phone scene in front"); return }
        AppStore.requestReview(in: scene)
        SportsDiagnostics.write("review: requested")
    }

    #if DEBUG
    func debugReset() { waiter?.cancel(); askedThisSession = false; pending = false; defaults.removeObject(forKey: Self.ratedKey); defaults.removeObject(forKey: Self.requestsKey); defaults.removeObject(forKey: Self.lastKey) }
    #endif
}
