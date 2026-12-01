import XCTest
@testable import GolfArcade

/// One-tap friends and invites, all through Game Center (Adnan, 2026-11-30): every friends or invite button asks Game Center's sign-in
/// first and does nothing else until it is done; Invite friends opens Game Center's own invite screen with our words; Add friend opens
/// Apple's friend request sheet; the friends list is asked for at once and a newly added friend pops up. The host's side of the invite
/// screen's match is PartyJoinHarnessTests.testGameCenterInviteScreenMatchIsTheHostsParty.
@MainActor
final class FriendInvitesTests: XCTestCase {
    typealias Source = ClubHubTests.FakeSource
    typealias Room = ClubHubTests.FakeRoom

    func testInviteWordsAreOurs() {
        XCTAssertEqual(ClubHub.inviteMessage(from: "Ann"), "Ann wants to play MotionSports with you! Tap to join the party.")
        XCTAssertEqual(ClubHub.inviteMessage(from: "  "), "Your friend wants to play MotionSports with you! Tap to join the party.")
    }

    func testEveryFriendsAndInviteButtonSignsInFirst() async throws {
        let p = phone(friends: [FriendProfile(id: "cy", name: "Cy")])
        defer { p.hub.debugReset() }
        var nativeInvites: [String] = []
        p.hub.nativeInvite = { nativeInvites.append($0) }

        p.hub.openFriends()
        XCTAssertEqual(p.order, ["gate"]); XCTAssertFalse(p.hub.hubOpen, "the list waits for the sign-in")
        p.signIn(); XCTAssertTrue(p.hub.hubOpen)

        p.signedIn = false; p.order = []
        p.hub.addFriend()
        XCTAssertEqual(p.source.added, 0, "Apple's friend request sheet waits for the sign-in")
        p.signIn(); XCTAssertEqual(p.source.added, 1)

        await p.hub.refresh()
        p.signedIn = false; p.order = []
        p.hub.invite(try XCTUnwrap(p.hub.friends.first))
        try? await Task.sleep(for: .milliseconds(30))
        XCTAssertTrue(nativeInvites.isEmpty, "a friend's Invite waits for the sign-in")
        p.signIn()
        await until("invited") { nativeInvites == ["cy"] }

        p.signedIn = false; p.order = []
        p.hub.inviteFriends()
        XCTAssertTrue(p.screens.isEmpty, "Game Center's invite screen waits for the sign-in")
        p.signIn()
        XCTAssertEqual(p.screens, ["Bea wants to play MotionSports with you! Tap to join the party."])
        XCTAssertEqual(p.order, ["gate", "signed in"])

        // signed in already: one tap, straight through
        p.order = []
        p.hub.inviteFriends()
        XCTAssertEqual(p.order, ["gate", "signed in"]); XCTAssertEqual(p.screens.count, 2)

        // closing Game Center's sign-in opens nothing
        p.signedIn = false; p.hub.hubOpen = false
        p.hub.openFriends(); p.cancelSignIn(); XCTAssertFalse(p.hub.hubOpen)
        p.hub.inviteFriends(); p.cancelSignIn(); XCTAssertEqual(p.screens.count, 2)
        p.hub.addFriend(); p.cancelSignIn(); XCTAssertEqual(p.source.added, 1)
    }

    func testInviteScreenProblemIsSaidInWords() {
        let p = phone(signedIn: true)
        defer { p.hub.debugReset() }
        p.hub.nativeInviteScreen = { _ in throw MultiplayerError.invalidOperation("The party host can invite more friends.") }
        p.hub.inviteFriends()
        XCTAssertEqual(p.hub.notice, "The party host can invite more friends.")
        p.hub.nativeInviteScreen = nil
        p.hub.inviteFriends()
        XCTAssertEqual(p.hub.notice, "Game Center invites aren't available here.")
    }

    /// Added friends pop up: the friends list is asked for at once, and once it has been read a friend who appears (they accepted the
    /// request) is announced, once.
    func testNewGameCenterFriendPopsUp() async {
        let p = phone(signedIn: true, friends: [FriendProfile(id: "cy", name: "Cy")])
        defer { p.hub.debugReset() }
        var haptics = 0
        p.hub.haptic = { haptics += 1 }
        p.source.accessValue = .notDetermined
        await p.hub.showFriendsNow()
        XCTAssertEqual(p.hub.friends.map(\.id), ["cy"], "a list never asked for is asked for at once")
        XCTAssertEqual(p.hub.notice, "", "the first read announces nobody")
        p.source.accessValue = .authorized
        p.source.list.append(FriendProfile(id: "dee", name: "Dee"))
        await p.hub.refresh()
        XCTAssertEqual(p.hub.notice, "Dee is now your friend! Tap Invite to play."); XCTAssertEqual(haptics, 1)
        await p.hub.refresh()
        XCTAssertEqual(haptics, 1, "once")
    }

    // MARK: a phone

    /// The hub with its Game Center gate held until `signIn()` (it passes at once while `signedIn`).
    @MainActor private final class Phone {
        let hub: ClubHub, source: Source
        var order: [String] = [], screens: [String] = []
        var signedIn: Bool
        private var waiting: (then: @MainActor () -> Void, cancel: @MainActor () -> Void)?
        init(hub: ClubHub, source: Source, signedIn: Bool) { self.hub = hub; self.source = source; self.signedIn = signedIn }
        func gate(_ then: @escaping @MainActor () -> Void, _ cancel: @escaping @MainActor () -> Void) {
            order.append("gate")
            if signedIn { order.append("signed in"); then() } else { waiting = (then, cancel) }
        }
        func signIn() { signedIn = true; order.append("signed in"); let w = waiting; waiting = nil; w?.then() }
        func cancelSignIn() { let w = waiting; waiting = nil; w?.cancel() }
    }
    private func phone(signedIn: Bool = false, friends: [FriendProfile] = []) -> Phone {
        let source = Source("bea", "Bea", friends: friends)
        let hub = ClubHub(source: source, room: Room(), makeTransport: { WebSocketHubTransport() }, serverURL: { nil }, devAuth: { true },
                          cloud: ClubCloud(store: nil))
        let p = Phone(hub: hub, source: source, signedIn: signedIn)
        hub.playerName = { "Bea" }
        hub.requestPushPermission = {}
        hub.requireGameCenter = { [unowned p] in p.gate($0, $1) }
        hub.nativeInviteScreen = { [unowned p] in p.screens.append($0) }
        return p
    }

    private func until(_ what: String, _ condition: () -> Bool, file: StaticString = #filePath, line: UInt = #line) async {
        for _ in 0..<300 { if condition() { return }; try? await Task.sleep(for: .milliseconds(10)) }
        XCTFail("timed out waiting for \(what)", file: file, line: line)
    }
}
