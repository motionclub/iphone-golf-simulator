import Foundation
import UIKit
import UserNotifications
import Observation

/// The local notifications (RetentionPlan decides what and when): the player's switches, the history the plan reads, the ask for
/// permission, the scheduling, and where a tapped one goes. Invites stay remote pushes (ClubPush); this never touches theirs.
@MainActor @Observable
final class RetentionNotifications {
    static let shared = RetentionNotifications()

    private static let dailyKey = "notify.daily.v1", comebackKey = "notify.comeback.v1", lastPlayedKey = "notify.lastPlayed.v1",
                       minutesKey = "notify.playMinutes.v1", askedKey = "notify.asked.v1", askedAtKey = "notify.askedAt.v1"
    /// Our card is shown at most this many times, a week apart (after Not now).
    static let maxAsks = 3, askCooldown: TimeInterval = 7 * 86400
    static let idPrefix = "motion."

    @ObservationIgnored let defaults: UserDefaults
    /// iOS's answer, refreshed when the app opens and after asking.
    private(set) var status: UNAuthorizationStatus = .notDetermined

    // seams (tests replace them)
    @ObservationIgnored var now: @MainActor () -> Date = { Date() }
    @ObservationIgnored var center: NotificationCenterLike = SystemNotificationCenter()
    @ObservationIgnored var dailyDays: @MainActor () -> Set<Int> = { Set(DailyHoleInOne.shared.results.keys) }
    @ObservationIgnored var dailyLastTotal: @MainActor () -> Int? = {
        DailyHoleInOne.shared.results.max { $0.key < $1.key }?.value.total
    }
    @ObservationIgnored var playerName: @MainActor () -> String = {
        let name = TennisMenu.shared.player?.name ?? ""
        return name.hasPrefix("Player") ? "" : String(name.split(separator: " ").first ?? "")
    }
    @ObservationIgnored var installedAt: @MainActor () -> Date = { Date(timeIntervalSince1970: OnboardingStore().installedAt) }

    init(defaults: UserDefaults = .standard) { self.defaults = defaults }

    // MARK: the player's switches (Settings → Notifications)

    var dailyOn: Bool {
        get { access(keyPath: \.dailyOn); return defaults.object(forKey: Self.dailyKey) as? Bool ?? true }
        set { withMutation(keyPath: \.dailyOn) { defaults.set(newValue, forKey: Self.dailyKey) }; Analytics.track("notify_setting", ["daily": String(newValue)]); reschedule() }
    }
    var comebackOn: Bool {
        get { access(keyPath: \.comebackOn); return defaults.object(forKey: Self.comebackKey) as? Bool ?? true }
        set { withMutation(keyPath: \.comebackOn) { defaults.set(newValue, forKey: Self.comebackKey) }; Analytics.track("notify_setting", ["comeback": String(newValue)]); reschedule() }
    }
    var allowed: Bool { [.authorized, .provisional, .ephemeral].contains(status) }

    // MARK: what the plan reads

    /// A game started: the usual hour learns from it, and the come-back clock restarts.
    func gameStarted() {
        let t = now()
        defaults.set(t.timeIntervalSince1970, forKey: Self.lastPlayedKey)
        let c = Calendar.current.dateComponents([.hour, .minute], from: t)
        var minutes = defaults.array(forKey: Self.minutesKey) as? [Int] ?? []
        minutes = Array((minutes + [(c.hour ?? 18) * 60 + (c.minute ?? 0)]).suffix(12))
        defaults.set(minutes, forKey: Self.minutesKey)
    }
    /// A game ended (or the Daily Challenge was finished): the plan changes (today's reminders may be pointless now).
    func gameEnded() { defaults.set(now().timeIntervalSince1970, forKey: Self.lastPlayedKey); reschedule() }

    var state: RetentionState {
        let last = defaults.double(forKey: Self.lastPlayedKey)
        return RetentionState(now: now(), lastPlayed: last > 0 ? Date(timeIntervalSince1970: last) : nil, installedAt: installedAt(),
                              playMinutes: defaults.array(forKey: Self.minutesKey) as? [Int] ?? [], dailyDays: dailyDays(),
                              dailyLastTotal: dailyLastTotal(), dailyOn: dailyOn, comebackOn: comebackOn, playerName: playerName())
    }

    // MARK: scheduling

    /// Ours only (ids "motion."): everything pending is replaced by the plan from now. Run when the app opens, closes, and after games.
    func reschedule() {
        Task { @MainActor in
            status = await center.authorizationStatus()
            let ours = await center.pendingIDs().filter { $0.hasPrefix(Self.idPrefix) }
            center.removePending(ours)
            guard allowed else { return }
            let plan = RetentionPlan.plan(state)
            for n in plan { await center.add(n) }
            lastPlan = plan
            SportsDiagnostics.write("notifications planned: " + plan.map { "\($0.kind.rawValue)@\(Int($0.fireAt.timeIntervalSince(now()) / 60))m" }.joined(separator: " "))
        }
    }
    /// The last plan sent to iOS (tests, diagnostics).
    @ObservationIgnored private(set) var lastPlan: [PlannedNotification] = []

    /// Back in the app: what was delivered is old news; the plan starts again from now.
    func appBecameActive() {
        Task { @MainActor in
            let delivered = await center.deliveredIDs().filter { $0.hasPrefix(Self.idPrefix) }
            center.removeDelivered(delivered)
        }
        reschedule()
    }

    // MARK: asking (our card first: what they'll get and that each kind can be turned off, then iOS's prompt)

    /// After a finished game: our card, if iOS hasn't asked yet and we haven't asked too often. Returns whether it is showing
    /// (the review prompt then waits for the next game).
    @discardableResult
    func offerAfterGame() -> Bool {
        guard status == .notDetermined, !PermissionGate.unitTestHost || PermissionGate.shared.enforceInTests else { return false }
        let asked = defaults.integer(forKey: Self.askedKey)
        let lastAsked = defaults.double(forKey: Self.askedAtKey)
        guard asked < Self.maxAsks, lastAsked == 0 || now().timeIntervalSince1970 - lastAsked >= Self.askCooldown else { return false }
        defaults.set(asked + 1, forKey: Self.askedKey); defaults.set(now().timeIntervalSince1970, forKey: Self.askedAtKey)
        PermissionGate.shared.requireNotifications()
        return true
    }
    /// iOS's own prompt (our card's Turn on, or Settings' button).
    func requestPermission(done: @escaping @MainActor (Bool) -> Void = { _ in }) {
        Task { @MainActor in
            let granted = await center.requestAuthorization()
            Analytics.track("notify_permission", ["granted": String(granted)])
            if granted { ClubPush.registerIfAuthorized() }   // invites can come as pushes too now
            reschedule()
            done(granted)
        }
    }
    func refreshStatus() { Task { @MainActor in status = await center.authorizationStatus() } }

    // MARK: a tapped notification

    func opened(kind: String, route: String?) {
        Analytics.track("notify_open", ["kind": kind])
        if route == "daily" { HubSession.shared.openDailyChallenge() }
    }
    nonisolated static func isOurs(_ info: [AnyHashable: Any]) -> Bool { info["motion.kind"] != nil }

    #if DEBUG
    func debugReset() {
        for k in [Self.dailyKey, Self.comebackKey, Self.lastPlayedKey, Self.minutesKey, Self.askedKey, Self.askedAtKey] { defaults.removeObject(forKey: k) }
        status = .notDetermined; lastPlan = []
    }
    func debugSetStatus(_ s: UNAuthorizationStatus) { status = s }
    #endif
}

// MARK: - iOS's notification center, behind a protocol for the tests

@MainActor protocol NotificationCenterLike {
    func authorizationStatus() async -> UNAuthorizationStatus
    func requestAuthorization() async -> Bool
    func pendingIDs() async -> [String]
    func deliveredIDs() async -> [String]
    func removePending(_ ids: [String])
    func removeDelivered(_ ids: [String])
    func add(_ n: PlannedNotification) async
}

struct SystemNotificationCenter: NotificationCenterLike {
    private var c: UNUserNotificationCenter { .current() }
    func authorizationStatus() async -> UNAuthorizationStatus { await c.notificationSettings().authorizationStatus }
    func requestAuthorization() async -> Bool { (try? await c.requestAuthorization(options: [.alert, .sound, .badge])) ?? false }
    func pendingIDs() async -> [String] { await c.pendingNotificationRequests().map(\.identifier) }
    func deliveredIDs() async -> [String] { await c.deliveredNotifications().map(\.request.identifier) }
    func removePending(_ ids: [String]) { if !ids.isEmpty { c.removePendingNotificationRequests(withIdentifiers: ids) } }
    func removeDelivered(_ ids: [String]) { if !ids.isEmpty { c.removeDeliveredNotifications(withIdentifiers: ids) } }
    func add(_ n: PlannedNotification) async {
        let content = UNMutableNotificationContent()
        content.title = n.title; content.body = n.body; content.sound = .default
        content.userInfo = ["motion.kind": n.kind.rawValue, "motion.route": n.route]
        content.threadIdentifier = n.kind == .comeback ? "comeback" : "daily"
        content.interruptionLevel = .active   // never Time Sensitive: Apple keeps that for things happening now
        let parts = Calendar.current.dateComponents([.year, .month, .day, .hour, .minute], from: n.fireAt)
        let request = UNNotificationRequest(identifier: n.id, content: content, trigger: UNCalendarNotificationTrigger(dateMatching: parts, repeats: false))
        try? await c.add(request)
    }
}
