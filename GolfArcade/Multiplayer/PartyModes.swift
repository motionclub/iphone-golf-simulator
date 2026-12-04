import Foundation

/// 12-04 party modes (Adnan: "adding some new game modes, elimination bowling + golf"). Unity plays them (NetworkGolfRound with
/// `elimination`, BowlingGame.Elimination); the app only says which mode a match is (MultiplayerMatchConfiguration.mode) and fills
/// the table with bots to eight.
enum PartyMode: String, Codable, CaseIterable, Sendable {
    case eliminationGolf, eliminationBowling
    var sport: MultiplayerSport { self == .eliminationGolf ? .golf : .bowling }
    var title: String { self == .eliminationGolf ? "Elimination Golf" : "Elimination Bowling" }
    /// One line for the menu's card.
    var rules: String {
        switch self {
        case .eliminationGolf: "8 golfers, 5 holes. The worst scores are cut after every hole (8 → 6 → 4 → 3 → 2); hole 5 is a 1v1 final."
        case .eliminationBowling: "8 bowlers, one game. Lowest score goes after frames 3 to 8; the last two bowl frames 9 and 10 for the win. Ties: sudden-death roll-off."
        }
    }
}

@MainActor
enum PartyModes {
    /// Elimination tables always seat eight (people first, bots for the rest).
    static let players = PartyLimits.maxPlayers
    /// Elimination golf's round: the first five holes from the course (a six-hole course plays five; Unity caps it at
    /// EliminationRules.Holes either way).
    static let golfHoles = 5

    /// SOLO: this phone and seven bots, offline, started at once. `course`: a GolfCourseChoice raw value (nil: the last one picked).
    /// `together`: everyone plays each hole at once, as quick play's bots table does (false: turns, as friends' parties play).
    static func startEliminationGolf(course: String? = nil, together: Bool = true) throws {
        try MultiplayerService.shared.playPartyModeWithBots(.eliminationGolf, venue: golfVenue(course ?? SportsSession.shared.golfCourse), together: together)
    }
    /// SOLO: this phone and seven bots on one lane, offline, started at once. `venue`: a BowlingVenueChoice raw value (nil: the last one).
    static func startEliminationBowling(venue: String? = nil) throws {
        try MultiplayerService.shared.playPartyModeWithBots(.eliminationBowling, venue: venue ?? SportsSession.shared.bowlingVenue)
    }
    /// A FRIENDS' PARTY, NEARBY LOCAL PLAY or an online lobby this phone leads: the next game is this mode (nil: the usual game). Start
    /// it as any game (startPartyGame in a party, startMatch otherwise): the empty seats fill with bots to eight.
    static func setLobbyMode(_ mode: PartyMode?) throws { try MultiplayerService.shared.setPartyMode(mode) }
    /// What the lobby will play (nil: the usual game).
    static var lobbyMode: PartyMode? { MultiplayerService.shared.lobby?.mode.flatMap(PartyMode.init(rawValue:)) }

    /// The mode a match from this lobby plays: the lobby's, when it is that sport's and every player's build can (an older build in
    /// the game plays the usual game instead of a broken one).
    static func modeForMatch(_ lobby: MultiplayerLobby) -> PartyMode? {
        guard let mode = lobby.mode.flatMap(PartyMode.init(rawValue:)), mode.sport == lobby.sport, lobby.canPlayPartyModes else { return nil }
        return mode
    }
    /// Elimination golf's venue on a course: its first five holes ("cliffside+5").
    static func golfVenue(_ course: String) -> String {
        let key = MultiplayerLobby.currentGolfVenue(MultiplayerLobby.golfRoundParts(course).course)
        return MultiplayerLobby.golfRound(MultiplayerLobby.golfVenues.contains(key) ? key : "cliffside", holes: golfHoles, link: true)
    }
}
