import Foundation
import GameKit
import UIKit
import UserNotifications

/// The hub's party, backed by the real MultiplayerService over the hub's relay room.
@MainActor final class MultiplayerRoom: ClubHubRoom {
    private var service: MultiplayerService { .shared }
    var inLobby: Bool { service.lobby != nil && service.isParty }
    var isHost: Bool { service.isOwner }
    var partySize: Int { service.lobby?.participants.filter { !$0.isGuest }.count ?? 1 }
    var sport: String { service.lobby?.sport.rawValue ?? "tennis" }
    var capacity: Int { service.lobby?.capacity ?? 2 }

    func hostParty(over transport: MultiplayerTransport) throws {
        TennisMenu.shared.online.identity(TennisMenu.shared)
        service.setScreen(SportsSession.shared.displayConnected)
        try service.hostParty(over: transport)
    }
    func joinParty(over transport: MultiplayerTransport, host: String) async throws {
        TennisMenu.shared.online.identity(TennisMenu.shared)
        service.setScreen(SportsSession.shared.displayConnected)
        try await service.joinParty(over: transport, host: host)
    }
    func leaveLobby() { service.forgetParty(); if service.isParty { service.leave() } }
}

extension ClubHub {
    /// Wires the shared hub to the real game: what the player is doing, their name, the TV toast, haptics, push.
    func configureLive() {
        context = {
            let hub = HubSession.shared
            return ClubHubContext(background: UIApplication.shared.applicationState != .active,
                                  inMatch: SportsSession.shared.active,
                                  busyLoading: hub.phase == .booting || hub.arriving,
                                  onboarding: OnboardingFlow.shared.introOnPhone)
        }
        playerName = { TennisMenu.shared.player?.name ?? "Player" }
        // Join said mid-game: leave it the way the pause menu's Leave game does (tennis's match ends through the menu; online, only the
        // game is left and the party stays), then the join goes on in the Plaza.
        leaveGame = {
            let session = SportsSession.shared
            guard session.active else { return }
            if session.sport == "tennis" {
                if session.multiplayerMatchID != nil { HubSession.shared.leaveOnlineMatch() } else { TennisMenu.shared.finishMatch(.menu) }
            } else { session.exitGame() }
        }
        tvToast = { HubSession.shared.toast($0) }
        PartyChat.shared.onMessage = { HubSession.shared.showChat($0) }
        onJoined = { HubSession.shared.joinedParty(host: $0) }
        haptic = { if SportsSession.shared.haptics { UINotificationFeedbackGenerator().notificationOccurred(.warning) } }
        requestPushPermission = { ClubPush.requestPermission() }
        friendInParty = { id in
            let service = MultiplayerService.shared
            let gameID = (ClubHub.shared.source as? GameKitFriendsSource)?.player(id)?.gamePlayerID
            return service.isParty && service.lobby?.participants.contains { $0.id == id || $0.id == gameID } == true
        }
        nativeCancel = { MultiplayerService.shared.cancelGameCenterJoin() }
        nativeCancelInvite = { id in
            if let player = (ClubHub.shared.source as? GameKitFriendsSource)?.player(id) { MultiplayerService.shared.cancelGameCenterInvite(player) }
        }
        nativeAccept = { try await MultiplayerService.shared.acceptGameCenterInvitation($0) }
        nativeDecline = { MultiplayerService.shared.declineGameCenterInvitation($0) }
        nativeRefresh = { await MultiplayerService.shared.refreshGameCenterInvitations() }
        autoOpenLobby = true
        isRejoin = { $0.rejoin == true && MultiplayerService.shared.lastPartyLeader == $0.from.id }
        cloud.me = { GKLocalPlayer.local.isAuthenticated ? (GKLocalPlayer.local.teamPlayerID, GKLocalPlayer.local.gamePlayerID, GKLocalPlayer.local.displayName) : nil }
        cloud.presence = { ClubHub.shared.currentPresence() }
        cloud.hostParty = { MultiplayerService.shared.cloudHostParty() }
        cloud.bringIn = { try await MultiplayerService.shared.letIn($0, group: $1, players: $2) }
        cloud.connect = { try await MultiplayerService.shared.joinGroup(host: $0, group: $1, players: $2) }
        cloud.canJoinNow = { ClubHub.shared.canJoinNow }
        cloud.canHost = { MultiplayerService.shared.canLetIn }
        cloud.beginKnock = { MultiplayerService.shared.beginKnock(host: $0, onCancel: $1) }
        cloud.endKnock = { MultiplayerService.shared.endKnock($0) }
        deferOnboarding = { Analytics.track("onboarding_deferred_for_party") }
        clearDeliveredInvites = { ClubPush.removeDelivered(keeping: $0) }
        cloud.isFriend = { id in ClubHub.shared.friends.contains { $0.id == id } }
        cloud.say = { ClubHub.shared.say($0) }
        cloud.joined = { name in ClubHub.shared.say("\(name) joined your party!"); HubSession.shared.toast("\(name) joined your party!") }
        forgetParty = { MultiplayerService.shared.forgetParty() }
        nativeInvite = { id in
            guard let player = (ClubHub.shared.source as? GameKitFriendsSource)?.player(id) else {
                throw MultiplayerError.unavailable("Refresh your Game Center friends list and try again.")
            }
            TennisMenu.shared.online.identity(TennisMenu.shared)
            MultiplayerService.shared.setScreen(SportsSession.shared.displayConnected)
            try await MultiplayerService.shared.inviteGameCenterFriend(player)
        }
        nativeInviteScreen = { message in
            TennisMenu.shared.online.identity(TennisMenu.shared)
            MultiplayerService.shared.setScreen(SportsSession.shared.displayConnected)
            try MultiplayerService.shared.presentGameCenterInvites(message: message)
        }
        ClubPush.registerIfAuthorized()
        ClubSignIn.start()
    }
}

/// Game Center sign-in on every launch, silently (Apple: set the handler as early as possible). Without it a returning player was
/// never signed in after onboarding, so the Club Hub saw them as signed out and nobody could see them online or invite them.
/// Present Apple's controller when it is needed; returning signed-in players have no additional screen.
@MainActor enum ClubSignIn {
    private(set) static var started = false
    /// Apple's sign-in controller while the account needs the player's attention.
    private(set) static var pendingController: UIViewController?
    /// The player picked something online this run (PermissionGate, 11-21): Apple's sign-in sheet may show. Until then a sheet
    /// Game Center offers at launch is held, so a first launch shows no Game Center screen (signed-in players see none anyway).
    static var wanted = false
    /// At launch: Game Center's handler is set at once (Apple: as early as possible), silently. A returning signed-in player is in
    /// with no screen; a signed-out one is asked only when they first pick an online game (signInForPlay).
    static func start() {
        guard !started, !ProcessInfo.processInfo.arguments.contains("--lobby-mock") else { return }
        started = true
        Task { @MainActor in await authenticate() }
    }
    /// PermissionGate: the player picked an online game. Show Apple's held sheet, or sign in again (a sheet closed earlier).
    static func signInForPlay() {
        wanted = true
        if GKLocalPlayer.local.isAuthenticated { PermissionGate.shared.gameCenterChanged(); return }
        if pendingController != nil { presentPending(); return }
        Task { @MainActor in await authenticate() }
    }
    private static func authenticate() async {
        do { try await MultiplayerService.shared.authenticate { offer($0) } }
        catch { if wanted, PermissionGate.shared.request?.kind != .gameCenter { ClubHub.shared.say(error.localizedDescription) } }
        pendingController = nil
        await ClubHub.shared.refresh()
        afterSignIn()
        PermissionGate.shared.gameCenterChanged()
    }
    /// Signed in, and the player wants online play (this run or before): Apple's friends-list prompt and, once, notifications
    /// (so a friend's invite reaches the phone with the game closed). Never at a first launch.
    static func afterSignIn() {
        guard GKLocalPlayer.local.isAuthenticated, wanted || PermissionGate.shared.onlineWanted else { return }
        askForFriendsOnce()
        if !OnboardingFlow.shared.active { ClubPush.requestPermission() }
    }
    static func authenticationFinished() { pendingController = nil; afterSignIn(); PermissionGate.shared.gameCenterChanged() }
    static func offer(_ controller: UIViewController) { pendingController = controller; if wanted { presentPending() } }
    static func presentPending() {
        guard wanted, let controller = pendingController, controller.presentingViewController == nil else { return }
        guard UIApplication.shared.applicationState == .active,
              let top = GameKitFriendsSource.topViewController(), top.viewIfLoaded?.window != nil,
              !top.isBeingDismissed, !top.isBeingPresented else {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { presentPending() }; return
        }
        top.present(controller, animated: true)
    }
    /// The Friends screen's Sign in: Apple's screen if Game Center offered one, else the normal flow.
    /// The Friends list's Sign in: the same as picking an online game (a closed sheet gets the "Sign in to Game Center" card).
    static func signIn() {
        PermissionGate.shared.requireGameCenter(then: { Task { @MainActor in await ClubHub.shared.refresh() } })
    }
    /// Apple only lists friends who BOTH allowed this game to read their friends list, so ask once (a system prompt), the first
    /// time the player is signed in, instead of waiting for them to find the Friends screen.
    static func askForFriendsOnce() {
        let key = "clubhub.askedFriends"
        // (11-21: only once the player wants online play, never on a first launch's menu)
        guard GKLocalPlayer.local.isAuthenticated, wanted || PermissionGate.shared.onlineWanted, !UserDefaults.standard.bool(forKey: key) else { return }
        Task { @MainActor in
            guard await ClubHub.shared.source.access() == .notDetermined else { return }
            UserDefaults.standard.set(true, forKey: key)
            await ClubHub.shared.allowFriends()
        }
    }
}

/// Invites as iOS notifications (the player is out of the app): a banner with Join / Not now, opening the app into the join.
/// Needs the Push Notifications capability and an APNs key on the service; until the app has the `aps-environment` entitlement
/// registering for remote notifications simply fails and the in-game banner and the hub carry the invites.
enum ClubPush {
    static let category = "CLUB_INVITE", joinAction = "CLUB_JOIN", declineAction = "CLUB_DECLINE"
    #if DEBUG
    static let environment = "sandbox"
    #else
    static let environment = "production"
    #endif

    static func registerCategories() {
        let join = UNNotificationAction(identifier: joinAction, title: "Join", options: [.foreground])
        let decline = UNNotificationAction(identifier: declineAction, title: "Not now", options: [])
        UNUserNotificationCenter.current().setNotificationCategories([
            UNNotificationCategory(identifier: category, actions: [join, decline], intentIdentifiers: [], options: [])])
    }

    /// Asked after the player's first invite, never at launch.
    static func requestPermission() {
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound, .timeSensitive]) { granted, _ in
            if granted { DispatchQueue.main.async { UIApplication.shared.registerForRemoteNotifications() } }
        }
    }

    /// Notifications for invites that are over (joined, declined, ended) leave the lock screen and Notification Center, so an old one
    /// is not tapped later.
    static func removeDelivered(keeping open: Set<String>) {
        UNUserNotificationCenter.current().getDeliveredNotifications { delivered in
            let stale = delivered.filter { n in
                guard let cloud = cloudInvite(from: n.request.content.userInfo) else { return false }
                return cloud.knock ? false : !(cloud.invite.map { open.contains($0.id) } ?? false)
            }.map(\.request.identifier)
            if !stale.isEmpty { UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: stale) }
        }
    }

    /// Already allowed in an earlier run: get this launch's device token.
    static func registerIfAuthorized() {
        UNUserNotificationCenter.current().getNotificationSettings { settings in
            guard [.authorized, .provisional, .ephemeral].contains(settings.authorizationStatus) else { return }
            DispatchQueue.main.async { UIApplication.shared.registerForRemoteNotifications() }
        }
    }

    /// The invite a notification carries (the service's payload: club-hub/PROTOCOL.md, Push).
    static func invite(from userInfo: [AnyHashable: Any], now: Double = Date().timeIntervalSince1970 * 1000) -> HubInvite? {
        guard let inviteID = userInfo["inviteID"] as? String, let code = userInfo["lobbyCode"] as? String else { return nil }
        func number(_ any: Any?) -> Double? { (any as? NSNumber)?.doubleValue ?? (any as? String).flatMap(Double.init) }
        guard let group = number(userInfo["group"]) else { return nil }
        let from: HubPlayerRef
        if let dict = userInfo["from"] as? [String: Any], let id = dict["id"] as? String { from = HubPlayerRef(id: id, name: dict["name"] as? String ?? "A friend") }
        else if let id = userInfo["from"] as? String { from = HubPlayerRef(id: id, name: userInfo["fromName"] as? String ?? "A friend") }
        else { return nil }
        return HubInvite(inviteID: inviteID, from: from, sport: userInfo["sport"] as? String ?? "tennis", lobbyCode: code, group: UInt32(group),
                         capacity: Int(number(userInfo["capacity"]) ?? 2), expiresAt: number(userInfo["expiresAt"]) ?? now + 100_000)
    }
}

/// Foreground: the in-game banner shows instead of the system one. Tapped, or Join / Not now chosen: the hub answers.
final class ClubNotificationDelegate: NSObject, UNUserNotificationCenterDelegate, @unchecked Sendable {
    static let shared = ClubNotificationDelegate()
    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification) async -> UNNotificationPresentationOptions {
        // our reminders: never over the game itself
        if RetentionNotifications.isOurs(notification.request.content.userInfo) { return [] }
        // in the game: our own banner shows instead; a knock or an invite is picked up now rather than at the next check
        if ClubPush.cloudInvite(from: notification.request.content.userInfo) != nil {
            await ClubHub.shared.cloud.tick(); await MultiplayerService.shared.refreshGameCenterInvitations()
        }
        return []
    }
    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {
        let info = response.notification.request.content.userInfo
        if let kind = info["motion.kind"] as? String {
            let route = info["motion.route"] as? String
            await MainActor.run { RetentionNotifications.shared.opened(kind: kind, route: route) }; return
        }
        if let cloud = ClubPush.cloudInvite(from: info) {
            let accept: Bool? = response.actionIdentifier == ClubPush.declineAction ? false : true
            await MainActor.run {
                if let invite = cloud.invite { ClubHub.shared.notification(invite: invite, accept: accept) }
                else { Task { await ClubHub.shared.cloud.tick() } }
            }
            return
        }
        guard let invite = ClubPush.invite(from: info) else { return }
        let accept: Bool? = switch response.actionIdentifier {
        case ClubPush.joinAction: true
        case ClubPush.declineAction: false
        case UNNotificationDefaultActionIdentifier: nil
        default: nil
        }
        await MainActor.run { ClubHub.shared.notification(invite: invite, accept: accept) }
    }
}
