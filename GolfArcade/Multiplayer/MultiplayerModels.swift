import Foundation

/// Bowling: one lane, 2-8 players taking turns; every phone runs the whole game and shows it itself (no TV needed; BowlingGame.Network).
enum MultiplayerSport: String, Codable, CaseIterable, Sendable {
    case tennis, golf, bowling, baseball
    /// Baseball: one against one (the visitors and the home team).
    var headToHead: Bool { self == .tennis || self == .baseball }
    /// The Plaza bench (pointer-menu row) for this sport's online games.
    var onlineBay: String { "bay-\(rawValue)-online" }
}
/// How many people a lobby holds (12-02, Adnan: "up to 8 ppl in lobbies"). Game Center's own real-time limit is 16 (it reports it at
/// runtime; the app once capped it at 4 itself). Golf and bowling seat everyone; tennis seats two and the rest watch.
enum PartyLimits {
    static let maxPlayers = 8
    /// Everyone in a lobby: the players, plus a phone that is the screen (phone casting).
    static let maxParticipants = maxPlayers + 1
}
/// `calibrating` is tennis only: every phone is loaded and each player points their phone at the TV and taps Ready
/// before the owner starts the match. Golf goes straight from `loading` to `playing`.
enum MultiplayerPhase: String, Codable, Sendable { case lobby, loading, calibrating, playing, results, interrupted }
/// How one phone shows a tennis match. `near`: its own TV, with its player in front. `split`: it is the only phone with a TV, so the
/// TV shows both players. `controllerOnly` (sent to Unity as "none"): no screen, the phone is only a controller.
enum MultiplayerView: String, Codable, Sendable { case near, split, controllerOnly = "none" }
enum MultiplayerError: LocalizedError {
    case unavailable(String), invalidOperation(String), incompatible, full, localNetworkDenied
    /// Quick play's search ran its time and nobody else turned up (golf and bowling then play with bots).
    case nobodyFound
    var errorDescription: String? {
        switch self {
        case .unavailable(let s), .invalidOperation(let s): return s
        case .incompatible: return "Your friend has a different version of the game. Both of you update to the newest one, then try again."
        case .full: return "The lobby is full (\(PartyLimits.maxPlayers) players)."
        case .nobodyFound: return "Nobody else is playing right now. Try again in a minute."
        case .localNetworkDenied: return "Allow Local Network access for this app in Settings, so phones in the same room can find each other."
        }
    }
}
/// Where a player is, as the party's leader sees it. Only the leader decides it, and it travels in the lobby, so every phone shows the
/// same (2026-10-28 brief: one status per player, one rule each):
/// - here: in the party, and in the match if seated;
/// - away: the app is in the background or the connection dropped. Their place is kept: in a match for awayLimitSeconds (tennis: the
///   CPU plays them; golf: their turns pass; bowling: their ball is waited for), in the party for partyPatienceSeconds;
/// - back: connected again, reloading or setting up the running match: play waits for them (as for anyone who dropped);
/// - gone: out of the running match (away past the limit, or a bowling app that started again): the match ends without them, and
///   they play again from the next one.
enum PlayerStatus: String, Codable, Sendable { case here, away, back, gone }
struct MultiplayerParticipant: Codable, Equatable, Sendable {
    var id: String
    var name: String
    var seat: Int = -1
    var ready = false
    var loaded = false
    /// Tennis: this player's phone has its court direction and centre set (spectators need nothing).
    var calibrated = false
    /// UI progress only; `calibrated` remains the authority for starting a match.
    var setupStep: String? = nil
    /// Tennis setup: the owner has measured this phone's connection and found it steady enough to start (Fair or better for 1.5 s).
    var linkOK = false
    /// 12-02: this phone's round trip to the lobby's owner in milliseconds, from its last connection report (the owner fills it; nil
    /// for the owner, bots, guests on one phone and builds before). The lobby shows it next to the player.
    var rttMs: Int? = nil
    /// This build plays tennis doubles online (12-02; nil from builds before, which would play the match as singles).
    var doublesOK: Bool? = nil
    /// This build plays four-phone doubles (12-03): two people a side, each with their own hero (nil from builds before).
    var doublesTeamsOK: Bool? = nil
    /// This build plays two friends side by side against a CPU team online (12-05: seat 0's phone plays the CPU team; nil from builds before).
    var doublesCpuOK: Bool? = nil
    /// This build plays the 12-04 party modes (elimination golf/bowling: PartyModes) and online tennis's best of 3 games (games 2);
    /// nil from builds before, which would refuse a 2-game match and play an elimination match as a plain game.
    var partyModesOK: Bool? = nil
    /// This phone has a TV or Mac connected (AirPlay or wired).
    var hasScreen = false
    /// Tennis, decided when the match starts: how this phone shows it (nil for spectators and for golf).
    var view: MultiplayerView?
    /// Seconds the TV on this phone shows the game late, as last measured. The shared-TV phone tells it to the controller-only phone,
    /// whose player is judged against the same picture.
    var screenDelay: Double?
    var connected = true
    var female = false
    var left = false
    var invited = true
    var loadout: MultiplayerLoadout?
    var paused: Bool?
    /// The leader's word on where this player is (nil from a build before 2026-10-28).
    var status: PlayerStatus?
    /// Nil for a real device; guests are controlled only by the host that created them.
    var controllerID: String?
    var isGuest: Bool { controllerID != nil }
    /// Phone casting (PLAN_PhoneCasting_GolfBowling.md): this phone is the game's screen, like a TV. It hosts the match, holds no
    /// seat and plays no one; the other phones are the players' controllers. Golf and bowling only (nil from older builds).
    var castScreen: Bool? = nil
    var isCastScreen: Bool { castScreen == true }
    /// A computer player the host adds to fill a lobby (12-02). It is a guest of the host's phone (controllerID = the owner), so every
    /// "not a phone" rule already applies; the host's game plays its turns (golf: NetworkGolfRound's bots; bowling: the CPU bowler).
    /// Golf and bowling only (nil from older builds).
    var bot: Bool? = nil
    var isBot: Bool { bot == true }
    /// SEASONS 12-05: this player's Game Center teamPlayerID, for head-to-head (Rivals.swift). The transports' own ids differ (a launch
    /// UUID nearby, the gamePlayerID online), so each phone says it in its hello. Nil when signed out and from older builds.
    var gcID: String? = nil
    /// Season level, for Giant Slayer (beat a player 30+ levels higher) and versus cards.
    var level: Int? = nil

}
/// Cosmetic data only. Never transmits a saved profile, calibration, mesh, or image.
struct MultiplayerLoadout: Codable, Equatable, Sendable {
    var gear: [String: [String: String]] = [:]
    var skinHex: String
    var colours: [String: String] = [:]
    var emotes: [String]?
    // Flat colour fields are also readable by Unity JsonUtility.
    var shirtHex: String?
    var shortsHex: String?
    // The rest of the locker look, so a golfer looks the same to everyone in the round as alone (hair colour, haircut, shoes).
    var hairHex: String? = nil
    var haircut: Int? = nil
    var shoesHex: String? = nil
    var clubSkin: String? = nil
    var ballSkin: String? = nil
    var accessorySkin: String? = nil
    var tennisAccessorySkin: String? = nil
    // CANDY CANE 11-30: the tennis racket and bowling ball skins (flat, for Unity's JsonUtility; nil = standard)
    var racketSkin: String? = nil
    var bowlingBallSkin: String? = nil
    /// 12-02: the locker's HAT pick ("tennis_visor" / "none"); opponents see it on court (tennis only). nil = older builds, no hat.
    var hat: String? = nil

    func valid() -> Bool {
        func hex(_ s: String) -> Bool { s.utf8.count == 6 && s.allSatisfy { $0.isHexDigit && $0.isASCII } }
        func itemID(_ s: String?) -> Bool { s == nil || (s!.utf8.count <= 64 && !s!.isEmpty && s!.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || ".-_".contains($0)) }) }
        return itemID(clubSkin) && itemID(ballSkin) && itemID(accessorySkin) && itemID(tennisAccessorySkin) && itemID(racketSkin) && itemID(bowlingBallSkin) && itemID(hat) && (shirtHex.map(hex) ?? true) && (shortsHex.map(hex) ?? true) && (hairHex.map(hex) ?? true) && (shoesHex.map(hex) ?? true)
            && (haircut.map { (0..<12).contains($0) } ?? true) && (emotes.map(EmoteCatalog.valid) ?? true) && hex(skinHex) && colours.count <= 4 && colours.allSatisfy {
            ["shirt", "shorts", "accent", "racket"].contains($0.key) && hex($0.value)
        } && gear.count <= 3 && gear.allSatisfy { sport, slots in
            ["tennis", "golf", "bowling"].contains(sport) && slots.count <= 5 && slots.allSatisfy {
                ["skin", "racket", "club", "shoes", "ball", "accessory"].contains($0.key) && !$0.value.isEmpty && $0.value.utf8.count <= 64
            }
        }
    }
}
struct MultiplayerLookUpdate: Codable, Sendable {
    var participantID: String
    var name: String?
    var female: Bool?
    var left: Bool?
    var loadout: MultiplayerLoadout?
}
struct MultiplayerEmote: Codable, Equatable, Sendable, Identifiable {
    var participantID: String
    var emoteID: String
    var startedAt: Double
    var eventID: String?
    var id: String { eventID ?? "\(participantID):\(startedAt)" }
    static let ids = EmoteCatalog.ids
    static let names = EmoteCatalog.names
    static let cooldown = 1.5
}
struct MultiplayerLobby: Codable, Equatable, Sendable {
    var id = UUID().uuidString
    var ownerID: String
    var revision = 0
    var sport: MultiplayerSport = .tennis
    var venue = "resort"
    var sets = 1
    var games = 3
    /// Golf's match settings: optional round twists and challenges. Automatic weather uses the versioned session seed.
    var twistsOff: Bool? = nil
    /// Tennis: two a side (12-02, online doubles): each player swings for whichever of their team is up, a partner beside them.
    /// The leader's choice; played only when every player's build can (`canPlayDoubles`), else singles.
    var doubles: Bool? = nil
    /// Every player in the match can play tennis doubles (builds from 12-02 say so in `doublesOK`).
    var canPlayDoubles: Bool {
        sport == .tennis && !competitors.isEmpty && competitors.allSatisfy { $0.doublesOK == true }
        && (competitors.count <= 2 || canPlayTeams)
    }
    /// Four-phone doubles (12-03): more than two people play (seats 0-3, team = seat % 2, seats 0 and 1 the team leads), and every
    /// build in it can (`doublesTeamsOK`). Each phone shows its own end on its own TV, or (nearby) one phone's TV is split, each half
    /// behind its team, and the others are controllers. A missing fourth is the CPU partner.
    var canPlayTeams: Bool {
        sport == .tennis && (3...4).contains(competitors.count) && competitors.allSatisfy { $0.doublesTeamsOK == true }
        && competitors.contains { $0.seat == 0 } && competitors.contains { $0.seat == 1 }
    }
    /// 12-05: the far team is the CPU (seat 0's phone plays it): two friends side by side, seats 0 and 2, when their doubles queue found
    /// nobody (`seatTeams`). Nil otherwise.
    var cpuTeam: Bool? = nil
    /// The match being set up is two friends (seats 0 and 2) against a CPU team, and both builds can play it.
    var playsCpuTeam: Bool {
        cpuTeam == true && sport == .tennis && doubles == true && competitors.count == 2
            && competitors.allSatisfy { $0.seat % 2 == 0 && $0.doublesCpuOK == true && $0.doublesOK == true && $0.hasScreen }   // (a TV each: each draws its own end)
            && competitors.contains { $0.seat == 0 }
    }
    /// The match being set up is tennis doubles.
    var playsDoubles: Bool { doubles == true && canPlayDoubles }   // (12-03: one shared TV too, each half of the split behind its team)
    var phase: MultiplayerPhase = .lobby
    var participants: [MultiplayerParticipant]
    var queue: [String] = []
    var matchID = ""
    var publicAdmission = false
    /// Explicit same-room play (Nearby or the host's sharing-TV choice). Remote play needs a screen each.
    var sharedScreen: Bool? = nil
    /// A friends' party: the leader picked a game and pressed Start. Everyone playing taps Ready on their phone, and the match starts
    /// the moment the last one does. Nil otherwise (older builds leave it out).
    var readyCheck: Bool? = nil
    /// 12-04: the party mode the leader picked for this game (PartyMode raw value: elimination golf / bowling); nil the usual game.
    /// Played only when every player's build can (`canPlayPartyModes`).
    var mode: String? = nil
    /// Every player in the match runs a build with the 12-04 party modes and best-of-3-games tennis.
    var canPlayPartyModes: Bool { !competitors.isEmpty && competitors.filter { !$0.isBot && !$0.isGuest }.allSatisfy { $0.partyModesOK == true } }
    var competitors: [MultiplayerParticipant] { participants.filter { $0.seat >= 0 && $0.connected }.sorted { $0.seat < $1.seat } }
    /// Tennis: two, or four in doubles (12-03: two people a side).
    var capacity: Int { sport == .tennis ? (doubles == true ? 4 : 2) : sport == .baseball ? 2 : PartyLimits.maxPlayers }
    /// Phone casting: the phone that is the screen (it hosts, holds no seat and plays no one). Golf and bowling only.
    var castScreen: MultiplayerParticipant? { participants.first(where: \.isCastScreen) }
    var hasCastScreen: Bool { castScreen != nil }
    /// The sports a phone can be the screen for: tennis needs a bigger screen (Adnan, 2026-11-20).
    static let castSports: Set<MultiplayerSport> = [.golf, .bowling]
    /// How many seated players a match needs: two, or one when a phone is the screen (one controller and its screen is a game).
    var minimumCompetitors: Int { hasCastScreen ? 1 : 2 }
    var canStart: Bool {
        phase == .lobby && competitors.count >= minimumCompetitors
        && (sport != .baseball || competitors.count == 2) && (sport != .tennis || competitors.count == 2 && (competitors.contains { $0.seat % 2 == 1 } || playsCpuTeam) || playsDoubles && canPlayTeams)
        && participants.filter { $0.seat >= 0 }.allSatisfy(\.connected)
        && competitors.allSatisfy(\.ready)
        && hasScreenForSport
    }
    var hasScreenForSport: Bool {
        // baseball needs a TV on every phone (each draws its own game); tennis can share one
        sport == .baseball ? competitors.allSatisfy(\.hasScreen)
            : sport != .tennis || (sharedScreen == true ? competitors.contains(where: \.hasScreen) : competitors.allSatisfy(\.hasScreen))
    }
    /// Tennis players in one room set up their rackets one after the other, not at once: the court scan points at the TV, and the
    /// flashes and the timing ball are on it. The phone with the TV goes first, then the others in seat order. Returns who `id` is
    /// still waiting for: the first player ahead of it who is connected and not yet through the timing check (step "ready") or Ready.
    /// Nil when nobody is ahead, or when each player has a TV of their own somewhere else (they set up at the same time).
    func setupTurnAhead(of id: String) -> MultiplayerParticipant? {
        guard sport == .tennis, sharedScreen == true || competitors.contains(where: { $0.view == .split }),
              let me = competitors.first(where: { $0.id == id }) else { return nil }
        func order(_ p: MultiplayerParticipant) -> (Int, Int) { (p.view == .split ? 0 : 1, p.seat) }
        return competitors.first { $0.id != id && order($0) < order(me) && !$0.calibrated && !["ready", "quick"].contains($0.setupStep ?? "") }
    }
    /// The tennis setup steps a phone reports (SportsSession.runtimeSetupStep). The 11-20 point-and-hold setup added hold, pointed,
    /// go:<network time> and check:<swings>, and the 11-21 quick start "quick"; the host used to drop all of those, so the shared
    /// TV's start barrier and the players strip never saw them.
    static func isSetupStep(_ step: String) -> Bool {
        if ["next", "direction", "hold", "pointed", "timing", "quick", "ready"].contains(step) { return true }
        guard step.count <= 32 else { return false }
        if step.hasPrefix("go:") { return Double(step.dropFirst(3)).map(\.isFinite) ?? false }
        if step.hasPrefix("check:") { return Int(step.dropFirst(6)) != nil }
        // 11-26: the hold-to-fill circle's steps (SportsGlowStep, 11-22/23) were never added here, so the host dropped every one of them,
        // its own included: on a shared TV no phone ever saw another hold, the circle waited for them forever and setup never finished.
        if step == "glowDone" { return true }
        if step.hasPrefix("glow:") {
            let parts = step.split(separator: ":", omittingEmptySubsequences: false)
            guard parts.count == 2 || parts.count == 3, parts[1] == "on" || parts[1] == "off" else { return false }
            return parts.count == 2 || (Int(parts[2]).map { (0...100).contains($0) } ?? false)
        }
        return false
    }
    mutating func configure(sport: MultiplayerSport, venue: String) {
        self.sport = sport; self.venue = venue
        // (the screen phone never takes a seat: the players are seated in order around it)
        var next = 0
        for i in participants.indices {
            if participants[i].isCastScreen { participants[i].seat = -1 } else { participants[i].seat = next < capacity ? next : -1; next += 1 }
            participants[i].ready = false; participants[i].loaded = false; participants[i].calibrated = false
        }
        queue.removeAll(); revision += 1
    }
    mutating func add(_ player: MultiplayerParticipant) throws {
        guard !participants.contains(where: { $0.id == player.id }) else { return }
        // (a person coming in takes a bot's place: bots only fill what people leave empty)
        if !player.isBot, participants.count >= PartyLimits.maxParticipants || (phase == .lobby && !player.isCastScreen && freeSeat == nil),
           let bot = participants.lastIndex(where: \.isBot) { participants.remove(at: bot) }
        guard participants.count < PartyLimits.maxParticipants else { throw MultiplayerError.full }
        var p = player
        if phase == .lobby && !p.isCastScreen { p.seat = freeSeat ?? -1 }
        else { p.seat = -1 }
        participants.append(p); revision += 1
    }
    /// Tennis doubles on or off (12-03): off, the third and fourth players watch; on, people watching take the free seats (two a side).
    mutating func setDoubles(_ on: Bool) {
        doubles = on ? true : nil; cpuTeam = nil
        if on {
            for i in participants.indices where participants[i].seat < 0 && participants[i].connected && !participants[i].isCastScreen && !participants[i].isBot {
                guard let seat = freeSeat else { break }
                participants[i].seat = seat; participants[i].ready = false; queue.removeAll { $0 == participants[i].id }
            }
        } else {
            for i in participants.indices where participants[i].seat >= 2 { participants[i].seat = -1; participants[i].ready = false }
        }
        readyCheck = nil; revision += 1
    }
    /// 12-05 doubles queue with friends: tennis doubles with `team` (the party, leader first) on one side, seats 0 and 2, and everyone
    /// else (players found online) on the other, seats 1 and 3, in the order they came. A party of three puts its third on the other
    /// side; anyone past four watches. A side with nobody on it cannot play online yet (each side needs a phone: TennisGame.Teams), so
    /// with nobody else in, a party of two plays each other instead (seats 0 and 1, a CPU partner each). `collapse` false (while the
    /// search runs): the party keeps its side, so a player found comes in on the other (`add` takes the lowest free seat, 1).
    /// 12-05: with nobody else in, a party of two whose builds can (`doublesCpuOK`) stays on its side against a CPU team (`cpuTeam`).
    mutating func seatTeams(_ team: [String], collapse: Bool = true) {
        doubles = true; cpuTeam = nil
        let people = participants.filter { !$0.isGuest && !$0.isBot && !$0.isCastScreen && $0.connected }.map(\.id)
        let ours = team.filter { people.contains($0) }
        var near = Array(ours.prefix(2)), far = Array(ours.dropFirst(2))
        far += people.filter { !ours.contains($0) }
        if collapse, far.isEmpty, near.count == 2 {
            // (nobody else: side by side against a CPU team; with a build that cannot, the two play each other)
            let cpuOK = near.allSatisfy { id in participants.first { $0.id == id }?.doublesCpuOK == true }
            if cpuOK { cpuTeam = true } else { far = [near.removeLast()] }
        }
        var seats: [String: Int] = [:]
        for (i, id) in near.enumerated() { seats[id] = 2 * i }
        for (i, id) in far.prefix(2).enumerated() { seats[id] = 2 * i + 1 }
        for i in participants.indices where !participants[i].isGuest && !participants[i].isCastScreen {
            let seat = seats[participants[i].id] ?? -1
            if participants[i].seat != seat { participants[i].seat = seat; if seat < 0 { participants[i].ready = false } }
        }
        queue.removeAll(); readyCheck = nil; revision += 1
    }
    /// The lowest seat nobody holds (nil: every seat of the sport is taken).
    var freeSeat: Int? { (0..<capacity).first { n in !participants.contains { $0.seat == n } } }
    var bots: [MultiplayerParticipant] { participants.filter(\.isBot) }
    /// After the people take their seats (a party's game, quick play): each guest or bot keeps its seat while nobody else has it, or
    /// takes the next free one; a bot left with no seat goes.
    mutating func reseatGuests() {
        for i in participants.indices where participants[i].isGuest {
            let seat = participants[i].seat
            let clash = seat < 0 || seat >= capacity || participants.indices.contains { j in
                j != i && participants[j].seat == seat && (!participants[j].isGuest || j < i)
            }
            if clash { participants[i].seat = -1; participants[i].seat = freeSeat ?? -1 }
        }
        let count = participants.count
        participants.removeAll { $0.isBot && $0.seat < 0 }
        if participants.count != count { revision += 1 }
    }
    /// The sports bots play (tennis has its own CPU opponent in solo play).
    static let botSports: Set<MultiplayerSport> = [.golf, .bowling]
    /// 11-26 (Adnan: "it also identifies both ppl as player 1 to the other person"): two phones still on the default name both read as
    /// "Player 1", so "Waiting for Player 1" could mean either. What the setup shows: a name no one else in the lobby has, as it is; a
    /// shared default "Player N" as "Player <seat>"; any other shared name with its seat after it. Display only: the lobby keeps the names
    /// as the phones sent them (following a friend's screen matches by name, HubSession).
    func displayName(of player: MultiplayerParticipant) -> String {
        let name = player.name.trimmingCharacters(in: .whitespaces)
        let shared = participants.contains { $0.id != player.id && $0.name.trimmingCharacters(in: .whitespaces).lowercased() == name.lowercased() }
        guard shared else { return player.name }
        let seat = player.seat >= 0 ? player.seat + 1 : (participants.firstIndex { $0.id == player.id } ?? 0) + 1
        if name.lowercased().hasPrefix("player "), Int(name.dropFirst(7)) != nil { return "Player \(seat)" }
        return "\(name) \(seat)"
    }
    mutating func assign(_ id: String, seat: Int) throws {
        guard phase == .lobby, (-1..<capacity).contains(seat), let i = participants.firstIndex(where: { $0.id == id }) else {
            throw MultiplayerError.invalidOperation("Seats can change only between matches.")
        }
        guard seat == -1 || !participants.contains(where: { $0.id != id && $0.seat == seat }) else {
            throw MultiplayerError.invalidOperation("That seat is occupied.")
        }
        guard seat == -1 || !participants[i].isCastScreen else { throw MultiplayerError.invalidOperation("The screen phone doesn't play.") }
        participants[i].seat = seat; participants[i].ready = false; queue.removeAll { $0 == id }; revision += 1
    }
    func valid() -> Bool {
        let seats = participants.filter { $0.seat >= 0 }.map(\.seat)
        return participants.count <= PartyLimits.maxParticipants && !participants.isEmpty && participants.contains { $0.id == ownerID }
            && Set(participants.map(\.id)).count == participants.count && Set(seats).count == seats.count
            && participants.allSatisfy { p in
                // a bot belongs to the owner's phone (golf or bowling); a pass-the-phone guest is golf's
                guard let c = p.controllerID else { return !p.isBot }
                return p.isBot ? Self.botSports.contains(sport) && c == ownerID : sport == .golf && guestController(c)
            }
            && participants.allSatisfy { !$0.id.isEmpty && (-1..<capacity).contains($0.seat) }
            && viewsAreConsistent && screenDelaysAreSane && castScreenIsConsistent
            && participants.allSatisfy { $0.id.utf8.count <= 128 && $0.name.count <= 40 && ($0.loadout?.valid() ?? true) }
            && (1...3).contains(sets) && [1,2,3,6].contains(games) && Self.validVenue(venue, sport: sport)   // (12-04: 2 = best of 3 games)
    }
    /// The phone a pass-the-phone guest may play on (golf): the owner's, or with a phone as the screen, a player's own phone (never
    /// the screen, never another guest).
    func guestController(_ id: String) -> Bool {
        guard let phone = participants.first(where: { $0.id == id }), !phone.isGuest, !phone.isCastScreen else { return false }
        return hasCastScreen || id == ownerID
    }
    /// At most one screen phone: the owner (it hosts the match), with no seat and no pass-the-phone guests, in golf or bowling.
    private var castScreenIsConsistent: Bool {
        let screens = participants.filter(\.isCastScreen)
        guard let screen = screens.first else { return true }
        return screens.count == 1 && screen.id == ownerID && screen.seat == -1 && !screen.isGuest && Self.castSports.contains(sport)
            && !participants.contains { $0.controllerID == screen.id && !$0.isBot }
    }
    private var screenDelaysAreSane: Bool { participants.allSatisfy { ($0.screenDelay ?? 0).isFinite && ($0.screenDelay ?? 0) >= 0 && ($0.screenDelay ?? 0) <= 1 } }
    /// Views exist only in tennis. At most one phone is `split`, and when one is, the other competitor is controller-only.
    private var viewsAreConsistent: Bool {
        guard sport == .tennis else { return participants.allSatisfy { $0.view == nil } }
        let split = participants.filter { $0.view == .split }
        return split.count <= 1 && (split.isEmpty || participants.filter { $0.seat >= 0 && $0.view != .split }.allSatisfy { $0.view == .controllerOnly })
    }
    /// The golf courses (Unity's Course keys).
    static let golfVenues = ["cliffside", "wildisles", "magma"]
    /// Still accepted for golf: the shared "resort" default and the old Meadow Run course of earlier lobbies.
    private static let legacyGolfVenues = ["resort", "meadow"]
    static func validVenue(_ venue: String, sport: MultiplayerSport) -> Bool {
        if sport == .bowling { return BowlingVenueChoice.resolve(venue) != nil }
        if sport == .baseball { return venue == "harbor" }
        guard sport == .golf else { return ["resort", "skyscraper", "volcano"].contains(venue) }
        let round = golfRoundParts(venue)
        return round.holes == 0 ? (golfVenues + legacyGolfVenues).contains(round.course) : golfVenues.contains(round.course) && (1...36).contains(round.holes)
    }
    /// "postcards" was folded into Cliffside; saved settings and older lobbies may still carry it.
    static func currentGolfVenue(_ venue: String) -> String { venue == "postcards" ? "cliffside" : venue }
    /// A golf round as a venue: the course's key for its own round, or the longer round played from it, "cliffside+9" going on
    /// into the next courses and "cliffside*9" round the same course again (Unity's Course.RoundKey; Course.ByKey reads it).
    static func golfRound(_ course: String, holes: Int, link: Bool) -> String {
        let course = currentGolfVenue(golfRoundParts(course).course)
        guard golfVenues.contains(course), (1...36).contains(holes), holes != GolfCourseChoice(rawValue: course)?.pars.count || link else { return course }
        return "\(course)\(link ? "+" : "*")\(holes)"
    }
    /// A golf venue's parts: the course it starts on, its holes (0 for the course's own round, -1 for a round key that names
    /// no holes, as Unity's Course.ByKey refuses it) and whether it links courses.
    static func golfRoundParts(_ venue: String) -> (course: String, holes: Int, link: Bool) {
        guard let at = venue.firstIndex(where: { $0 == "+" || $0 == "*" }) else { return (venue, 0, false) }
        let holes = Int(venue[venue.index(after: at)...]) ?? -1
        return (String(venue[..<at]), holes > 0 ? holes : -1, venue[at] == "+")
    }
    var startReason: String {
        if phase != .lobby { return "Return to the lobby first" }
        if let p = participants.first(where: { $0.seat >= 0 && !$0.connected }) { return "Waiting for \(displayName(of: p)) to reconnect" }
        if hasCastScreen && competitors.isEmpty { return "Join from a phone to play: this phone is the screen" }
        if competitors.count < minimumCompetitors { return "Invite another player to play" }
        // (12-05: two friends on one side need the CPU team; a build before cannot play it)
        if sport == .tennis && competitors.count == 2 && !competitors.contains(where: { $0.seat % 2 == 1 }) && !playsCpuTeam {
            if let old = competitors.first(where: { $0.doublesCpuOK != true }) { return "\(displayName(of: old)) must update the app to play this" }   // (12-06: no "CPU" in quick play's words)
            if cpuTeam != true || competitors.allSatisfy(\.hasScreen) { return "Waiting for a player on the other team" }   // (else: a TV each, below)
        }
        if sport == .tennis && competitors.count > 2 && !(playsDoubles && canPlayTeams) {
            if doubles != true { return "Tennis singles is for two: pick Doubles to play four" }
            if let old = competitors.first(where: { $0.doublesTeamsOK != true }) { return "\(displayName(of: old)) must update the app to play four-player doubles" }
            return "Waiting for a player on each team"
        }
        if !hasScreenForSport {
            if sharedScreen == true { return "Connect one phone to a TV (AirPlay) to play" }
            let names = competitors.filter { !$0.hasScreen }.map { displayName(of: $0) }.joined(separator: " and ")
            return "\(names) must connect a TV (AirPlay), or choose Sharing a TV if you're together"
        }
        if let p = competitors.first(where: { !$0.ready }) { return "Waiting for \(displayName(of: p)) to be ready" }
        return "Everyone is ready"
    }
}
struct MultiplayerMatchConfiguration: Codable, Sendable {
    var lobbyID: String
    var matchID: String
    var hostID: String
    var localID: String
    var sport: String
    var venue: String
    var sets: Int
    var games: Int
    var seed: Int
    var participants: [MultiplayerParticipant]
    /// The lobby's golf match settings (Unity's NetworkConfiguration reads them; nil: on).
    var twistsOff: Bool? = nil
    /// Golf: everyone plays each hole at once (12-02, quick play online; Unity's NetworkConfiguration.together). Nil: turns.
    var together: Bool? = nil
    /// Tennis two a side (12-02; Unity's NetworkConfiguration.doubles). Nil: singles.
    var doubles: Bool? = nil
    /// 12-04 party mode (Unity's NetworkConfiguration.mode: "eliminationGolf" / "eliminationBowling"). Nil: the usual game.
    var mode: String? = nil
    /// 12-05 tennis doubles: the far team is the CPU, played on seat 0's phone (Unity's NetworkConfiguration.cpuTeam). Nil: people.
    var cpuTeam: Bool? = nil
    var environmentVersion: Int = 5
    var environmentUtc: Double = Date().timeIntervalSince1970
    var usesHostGolfDisplay: Bool { sport == "golf" && localID != hostID }
    /// How this phone shows a tennis match (nil in golf and for spectators).
    var localView: MultiplayerView? { participants.first { $0.id == localID }?.view }
    /// Phone casting: a phone in the match is the screen (it hosts and plays no one).
    var hasCastScreen: Bool { participants.contains(where: \.isCastScreen) }
    /// This phone is that screen: the game fills it, like a TV, and nobody controls it.
    var castScreenLocal: Bool { participants.first { $0.id == localID }?.isCastScreen == true }
    /// This phone shows no picture of the match itself: golf guests watch the host's TV, and a tennis phone without a TV is only a controller.
    /// With a phone as the screen, every other phone (golf or bowling) is only its player's controller.
    /// Its game still runs, hidden under the controller, to supply the match state.
    var controllerOnly: Bool {
        if hasCastScreen { return !castScreenLocal }
        return sport == "golf" ? localID != hostID : localView == .controllerOnly
    }
    func valid() -> Bool {
        guard let mode = MultiplayerSport(rawValue: sport), !lobbyID.isEmpty, !matchID.isEmpty,
              participants.contains(where: { $0.id == localID }), participants.filter({ $0.seat >= 0 }).count >= (hasCastScreen ? 1 : 2) else { return false }
        var lobby = MultiplayerLobby(id: lobbyID, ownerID: hostID, sport: mode, venue: venue, sets: sets, games: games, participants: participants)
        lobby.doubles = doubles   // (12-03: four-phone doubles seats 2 and 3)
        lobby.cpuTeam = cpuTeam
        return lobby.valid()
    }
}
/// The transport's actual sender overrides the packet's claimed sender before delivery.
struct MultiplayerPacket: Codable, Sendable {
    static let version = 5
    static let maximumBytes = 60_000
    var version = Self.version
    var lobbyID = ""
    var matchID = ""
    var sender = ""
    var sequence: Int64 = 0
    var kind: String
    var reliable = true
    var sentAt: Double = 0
    var payload = ""
    /// The sender app's launch (a new id each time the app starts). A new one means that phone's app was closed and opened again: it
    /// numbers its packets from 1, knows no lobby and runs no match, and the receiver starts over with it (MultiplayerService).
    var launch: String? = nil
    /// A nearby host passing on one guest's game move to the other guests (12-03: nearby links are a star, guests only reach the
    /// host, so with three or four phones in a tennis match the host relays). The guest whose move it is; nil for a phone's own.
    var origin: String? = nil
}
/// Game moves ("peer" packets: tennis versus, bowling) in and out of this phone during a match, and why any were dropped.
struct MoveStats: Equatable {
    var sent = 0, sendFailed = 0, received = 0, relayed = 0
    var dropped: [String: Int] = [:]
    mutating func drop(_ why: String) { dropped[why, default: 0] += 1 }
    var line: String {
        "sent \(sent) (failed \(sendFailed)), received \(received)" + (relayed > 0 ? ", relayed \(relayed)" : "") + ", dropped " + (dropped.isEmpty ? "none" : dropped.sorted { $0.key < $1.key }.map { "\($0.value) \($0.key)" }.joined(separator: ", "))
    }
}
@MainActor
protocol MultiplayerTransport: AnyObject {
    var localID: String { get }
    var peers: [String] { get }
    var onData: ((Data, String) -> Void)? { get set }
    var onPeersChanged: (() -> Void)? { get set }
    var onError: ((Error) -> Void)? { get set }
    func send(_ data: Data, to peers: [String]?, reliable: Bool) throws
    func disconnect()
}
/// A transport a friends' party lives on (the Club Hub relay room; tests' in-memory party links): its lobby is the Plaza party.
@MainActor protocol PartyTransport: MultiplayerTransport {}
/// 11-30 (Adnan: "local play keeps disconnecting the person who joined"): a guest's link that can dial its host again by itself
/// (Nearby). While `rejoining` is true the host is missing but not gone: the guest keeps its lobby, seat and match, and says
/// "Reconnecting…" instead of leaving. When the transport gives up (after `rejoinSeconds`) `rejoining` turns false and the
/// host's absence is final.
@MainActor protocol RejoiningTransport: MultiplayerTransport {
    var rejoining: Bool { get }
    /// How long a guest keeps dialling a host it lost (the lobby: MultiplayerTuning.nearbyRejoinSeconds; a match: the away limit).
    var rejoinSeconds: Double { get set }
    /// The app is open again: a guest still dialling starts its patience afresh and dials at once; a host whose listener died
    /// while the app was suspended listens again (same lobby secret, so its guests find it again).
    func resumeLink()
}

/// Keeps the shared clock steady. A ping/pong gives one sample: `rtt` and `offset` (the owner's clock minus ours).
/// One slow leg skews a single sample by half the extra delay, so keep the samples with the lowest rtt (least
/// queueing) and slew toward their median. Mirrors `ClockFilterModel` in Tools/netsim (the same fixed vector is
/// asserted in MultiplayerTests), where the algorithm is validated against simulated jitter spikes.
struct ClockFilter {
    static let window = 16, best = 3, rttWindow = 8
    static let maxSlew = 0.005, jumpThreshold = 0.1
    private(set) var offset = 0.0
    private(set) var locked = false
    private var samples: [(rtt: Double, offset: Double)] = []
    private var rtts: [Double] = []
    var medianRTT: Double { Self.median(rtts) }

    @discardableResult
    mutating func add(rtt: Double, offset raw: Double) -> Double {
        guard rtt.isFinite, raw.isFinite, rtt >= 0 else { return offset }
        samples.append((rtt: rtt, offset: raw)); if samples.count > Self.window { samples.removeFirst() }
        rtts.append(rtt); if rtts.count > Self.rttWindow { rtts.removeFirst() }
        let lowest = samples.sorted { ($0.rtt, $0.offset) < ($1.rtt, $1.offset) }.prefix(Self.best).map { $0.offset }
        let target = Self.median(lowest)
        if !locked || abs(target - offset) > Self.jumpThreshold { offset = target; locked = true }
        else { offset += max(-Self.maxSlew, min(Self.maxSlew, target - offset)) }
        return offset
    }

    static func median(_ values: [Double]) -> Double {
        guard !values.isEmpty else { return 0 }
        let sorted = values.sorted(), n = sorted.count
        return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2
    }
}

/// Timing rules for noticing that a player's connection has gone quiet (see PLAN_Multiplayer_OnlineLocal.md, P1.4).
enum MultiplayerTuning {
    /// A competitor the owner has heard nothing from (no packet of any kind) for this long pauses the match for everyone; a guest
    /// that hears nothing from the owner for as long holds its own game. (0.4 s paused play on every Wi-Fi hiccup; tennis flights
    /// are 0.9–1.5 s of deterministic ball, so a shorter gap is played through.)
    static let silenceSeconds = 1.5
    /// A nearby (Bonjour/TCP) guest whose connection to the owner breaks mid-match dials it again for this long before the match
    /// ends for it; meanwhile the owner holds its place (and tennis' CPU plays it).
    static let reconnectSeconds = 30.0
    /// 11-30: a Nearby guest that lost its host outside a match (the lobby, while the host picks a course) dials it again for this
    /// long, showing "Reconnecting…", in the lobby and in a match alike; it gets its own seat back.
    /// 12-01 (Adnan: "never do that"): a Nearby guest never gives up on its host by itself; it keeps dialling and says it is
    /// reconnecting (with Leave) until the host is back or the player leaves. The host never frees a dropped friend's place by itself.
    static let nearbyRejoinSeconds = Double.infinity
    /// A first join over peer-to-peer Wi-Fi can take a while to reach the host (both radios have to meet): the guest dials again for
    /// this long before it says the game could not be reached.
    static let nearbyFirstJoinSeconds = 30.0
    /// Nearby link heartbeat (11-30): every connected phone sends an empty frame this often; a link that has carried nothing
    /// for `linkStaleSeconds` is treated as dead (the guest dials again at once, the host drops it and waits). Replaces the
    /// 5 s TCP keepalive, which cut links during ordinary peer-to-peer Wi-Fi stalls and never noticed a stuck one.
    static let linkHeartbeatSeconds = 0.5
    static let linkStaleSeconds = 10.0   // (12-01: a laggy room re-dials less; the seat is kept either way)
    /// Packets heard from a quiet competitor before play resumes.
    static let resumeBeats = 3
    /// How often a competitor's phone tells the owner it is still there during play (10 per second).
    static let heartbeatInterval = 0.1
    /// Seconds after the shared start before silence is judged: the first frames of a freshly loaded scene can stall the app.
    static let silenceGrace = 1.0
    /// 12-04: this phone's own tick coming later than this (a long frame, a hitch) is its own stall, not the others gone quiet: the
    /// packets that came meanwhile are still waiting to be read, so nobody is judged silent for that gap (MultiplayerService.forgiveOwnStall).
    static let ownStallSeconds = 0.5
    /// Apple limits how big an "unreliable" message may be and does not say by how much. Only a refusal of a message bigger
    /// than this makes us send that kind reliably instead; a small one that fails is some other problem and is rethrown.
    static let unreliableSafeBytes = 900
    /// A competitor that comes back mid-match reloads the game and points its phone at the TV again before play resumes
    /// for it; that takes longer than the plain 15 s a dropped connection is given.
    static let recalibrationSeconds = 45.0
    /// A player who leaves the app mid-match (or whose phone goes quiet) can come back and keep playing for this long; meanwhile the
    /// match goes on without them (tennis: the CPU plays their side; golf: their turns pass). After it they are out of the match,
    /// and their own phone leaves the match or party when it opens again (AwayPolicy). Pass-the-phone matches keep the plain 15 s.
    static let awayLimitSeconds = 180.0
    /// A friends' party waits this long for a phone that dropped (the background, Wi-Fi, the app closed and opened again) before it
    /// is over for it: the party link meets again in the leader's group meanwhile (2026-10-27).
    static let partyPatienceSeconds = 600.0
    /// An unfinished setup is mentioned to everyone after this long (nobody is forced to wait: Leave is always there).
    static let calibrationNoticeSeconds = 120.0   // (11-20: point, flashes and the timing drill take most of a minute)
    // Connection check before a tennis match (tuned in the field): pings go out 10 times a second during setup, the last 20 answers
    // are graded, and a phone is "steady" once its grade has been Fair or better for 1.5 s in a row.
    static let linkPingInterval = 0.1, linkReportInterval = 0.25, linkStableSeconds = 1.5
    static let linkGoodRTT = 0.08, linkGoodJitter = 0.03, linkGoodLossPercent = 2.0
    static let linkFairRTT = 0.15, linkFairJitter = 0.06, linkFairLossPercent = 5.0
}

/// How good a connection is. `unknown` until there are enough answers to say.
enum LinkGrade: Int, Comparable, Sendable {
    case unknown, poor, fair, good
    static func < (a: LinkGrade, b: LinkGrade) -> Bool { a.rawValue < b.rawValue }
    var word: String { switch self { case .unknown: "checking"; case .poor: "weak"; case .fair: "fair"; case .good: "good" } }
}

/// One phone's connection to the owner, judged from its last 20 pings: the typical round trip, how much it jumps about, and how many
/// pings got no answer within a second. Thresholds are in MultiplayerTuning.
struct LinkWindow {
    static let size = 20, minimumSamples = 10, lostAfter = 1.0
    /// Round trips in seconds, newest last; nil is a ping that was never answered.
    private(set) var samples: [Double?] = []
    private var outstanding: [Double] = []

    mutating func sent(at time: Double) { outstanding.append(time); if outstanding.count > 40 { outstanding.removeFirst() } }
    mutating func answered(sentAt time: Double, rtt: Double) {
        guard rtt.isFinite, rtt >= 0, let i = outstanding.firstIndex(of: time) else { return }
        outstanding.remove(at: i); add(rtt)
    }
    /// Pings still unanswered after a second count as lost.
    mutating func expire(now: Double) {
        while let oldest = outstanding.first, now - oldest >= Self.lostAfter { outstanding.removeFirst(); add(nil) }
    }
    private mutating func add(_ sample: Double?) { samples.append(sample); if samples.count > Self.size { samples.removeFirst() } }

    var answeredRTTs: [Double] { samples.compactMap { $0 } }
    var medianRTT: Double { ClockFilter.median(answeredRTTs) }
    var jitter: Double {
        let r = answeredRTTs
        return r.count > 1 ? zip(r, r.dropFirst()).map { abs($1 - $0) }.reduce(0, +) / Double(r.count - 1) : 0
    }
    var lossPercent: Double { samples.isEmpty ? 0 : 100 * Double(samples.filter { $0 == nil }.count) / Double(samples.count) }
    var grade: LinkGrade {
        guard samples.count >= Self.minimumSamples else { return .unknown }
        guard !answeredRTTs.isEmpty else { return .poor }
        let typical = medianRTT, spread = jitter, lost = lossPercent
        if typical <= MultiplayerTuning.linkGoodRTT, spread <= MultiplayerTuning.linkGoodJitter, lost <= MultiplayerTuning.linkGoodLossPercent { return .good }
        if typical <= MultiplayerTuning.linkFairRTT, spread <= MultiplayerTuning.linkFairJitter, lost <= MultiplayerTuning.linkFairLossPercent { return .fair }
        return .poor
    }
    /// What the phone tells the owner: grade, then the three numbers behind it.
    var report: String { String(format: "%d|%.4f|%.4f|%.1f", grade.rawValue, medianRTT, jitter, lossPercent) }
    static func parse(report: String) -> (grade: LinkGrade, rtt: Double)? {
        let parts = report.split(separator: "|")
        guard parts.count == 4, let raw = Int(parts[0]), let grade = LinkGrade(rawValue: raw), let rtt = Double(parts[1]), rtt.isFinite else { return nil }
        return (grade, rtt)
    }
    /// The whole report: grade, round trip, jitter (seconds) and loss (percent).
    static func parseFull(report: String) -> (grade: LinkGrade, rtt: Double, jitter: Double, loss: Double)? {
        let parts = report.split(separator: "|")
        guard parts.count == 4, let (grade, rtt) = parse(report: report), let jitter = Double(parts[2]), let loss = Double(parts[3]),
              jitter.isFinite, loss.isFinite else { return nil }
        return (grade, rtt, jitter, loss)
    }
}

// MARK: quick play: who it pairs (12-02)

/// 12-02 (Adnan: "we are making sure ppl are targeting ppl as close to them as possible, and within their country"): where quick play
/// looks for players. Game Center pairs only requests with the same `playerGroup`, so the group names the country, and at first also
/// the phone's time zone band within it: the nearest players are looked for first, then anyone in the country, never abroad.
/// Friends' parties, invites and phones in the same room are not affected (they never use these groups).
struct QuickRegion: Equatable, Sendable {
    /// ISO 3166 code from the phone's Region setting ("US"); "ZZ" when it has none.
    var country: String
    /// The phone's standard (non-daylight-saving) offset from UTC in half hours: New York -10, London 0, India 11, Sydney 20.
    var band: Int

    static var current: QuickRegion { make(region: Locale.current.region?.identifier, timeZone: .current) }
    static func make(region: String?, timeZone: TimeZone, at date: Date = Date()) -> QuickRegion {
        let code = (region ?? "").uppercased()
        let standard = timeZone.secondsFromGMT(for: date) - Int(timeZone.daylightSavingTimeOffset(for: date))
        return QuickRegion(country: code.count == 2 && code.allSatisfy({ $0.isASCII && $0.isLetter }) ? code : "ZZ",
                           band: Int((Double(standard) / 1800).rounded()))
    }
    /// The Game Center group for `sport`: this phone's band within its country (`near`), or the whole country. 0x30000000–0x3FFFFFFF:
    /// apart from the friends' party groups (0x60000000–0x6FFFFFFF) and the older builds' quick play groups (0x4d5002xx), which
    /// paired anyone anywhere.
    /// `doubles` (12-05, tennis only): the 2 v 2 queue, apart from singles, so a singles search never lands in a doubles match (and
    /// builds before it, which only know singles, never find it).
    func group(_ sport: MultiplayerSport, near: Bool, doubles: Bool = false) -> UInt32 {
        let key = "motionclub-quick-v3|\(sport.rawValue)\(doubles && sport == .tennis ? "-2v2" : "")|\(country)" + (near ? "|\(band)" : "")
        var hash: UInt32 = 2_166_136_261   // FNV-1a: the same number on every phone and every launch (Hasher is seeded per launch)
        for byte in key.utf8 { hash = (hash ^ UInt32(byte)) &* 16_777_619 }
        return 0x3000_0000 | (hash & 0x0FFF_FFFF)
    }
}

/// One quick play search, stage by stage: the phone's own time zone band in its country first, then the whole country.
struct QuickSearchPlan: Equatable, Sendable {
    struct Stage: Equatable, Sendable {
        var group: UInt32
        /// How long this stage looks before the next one (nil: until someone is found or the player cancels).
        var seconds: Double?
        var near: Bool
    }
    var stages: [Stage]
    /// Seconds spent looking near before the whole country: tennis waits for its one opponent; golf and bowling fill with bots after
    /// `flexible` seconds in all, so their near stage is a third of that.
    static let nearTennis = 10.0
    /// `doubles` (12-05): tennis doubles' own queue; it looks near as long as singles does (a live game wants the nearest players),
    /// then the whole country for the rest of its `flexible` window.
    static func make(_ sport: MultiplayerSport, region: QuickRegion, flexible: Double?, doubles: Bool = false) -> QuickSearchPlan {
        let doubles = doubles && sport == .tennis
        let near: Double = doubles ? min(nearTennis, max(2, (flexible ?? nearTennis) / 2)) : flexible.map { max(2, min(6, $0 / 3)) } ?? nearTennis
        return QuickSearchPlan(stages: [
            Stage(group: region.group(sport, near: true, doubles: doubles), seconds: near, near: true),
            Stage(group: region.group(sport, near: false, doubles: doubles), seconds: flexible.map { max(2, $0 - near) }, near: false),
        ])
    }
}

/// 12-02 (Adnan: "make sure no one is playing on an unbearable delay unless they are specifically inviting ppl"): quick play's connection
/// check. A stranger's phone measures its round trip to the match's owner (LinkWindow: pings 10 times a second) before the match starts;
/// over the sport's limit it leaves and looks again, and the owner never starts with a phone that has not passed. Friends' parties,
/// invites and phones in the same room are never checked.
enum QuickDelayGate {
    /// Tennis is played live (a shot crosses the court in about a second); golf and bowling take turns, so they bear more.
    static func roundTripLimit(_ sport: MultiplayerSport) -> Double { sport == .tennis ? 0.22 : 0.45 }
    static func jitterLimit(_ sport: MultiplayerSport) -> Double { sport == .tennis ? 0.07 : 0.2 }
    static let lossLimitPercent = 20.0
    /// Seconds a phone measures at most: no answer by then (a link that does not carry pings) is too slow.
    static let patience = 6.0
    /// After a match was turned down, the next search waits this long (two slow phones alone in a country do not spin).
    static let retryPause = 2.0
    /// A player turned down for a slow link is not paired with this phone again for this long.
    static let avoidSeconds = 300.0
    enum Verdict: Equatable { case measuring, ok, tooSlow }
    static func verdict(grade: LinkGrade, rtt: Double, jitter: Double, loss: Double, sport: MultiplayerSport) -> Verdict {
        guard grade != .unknown else { return .measuring }
        if loss > lossLimitPercent || rtt > roundTripLimit(sport) || jitter > jitterLimit(sport) { return .tooSlow }
        return .ok
    }
    static func verdict(_ window: LinkWindow, sport: MultiplayerSport) -> Verdict {
        verdict(grade: window.grade, rtt: window.medianRTT, jitter: window.jitter, loss: window.lossPercent, sport: sport)
    }
    /// What the lobby shows for a round trip: "80 ms" (to the nearest 10).
    static func label(_ ms: Int) -> String { "\(max(10, (ms + 5) / 10 * 10)) ms" }
}

/// Local statistics for tuning once the app is live. Nothing is uploaded: the line goes to SportsDiagnostics.log when a match ends.
struct NetStats {
    private(set) var rtts: [Double] = []
    var pingsSent = 0, pongsHeard = 0, silences = 0, resumes = 0, drops = 0
    var largestPacket = 0, unreliableRefused = 0

    mutating func note(rtt: Double) {
        guard rtt.isFinite, rtt >= 0 else { return }
        pongsHeard += 1; rtts.append(rtt); if rtts.count > 300 { rtts.removeFirst() }
    }
    var medianRTT: Double { ClockFilter.median(rtts) }
    var p95RTT: Double {
        guard !rtts.isEmpty else { return 0 }
        let sorted = rtts.sorted()
        return sorted[min(sorted.count - 1, Int(Double(sorted.count) * 0.95))]
    }
    /// Mean change between successive round trips: a simple measure of how jumpy the link is.
    var jitter: Double {
        guard rtts.count > 1 else { return 0 }
        return zip(rtts, rtts.dropFirst()).map { abs($1 - $0) }.reduce(0, +) / Double(rtts.count - 1)
    }
    var lossPercent: Double { pingsSent == 0 ? 0 : max(0, 100 * Double(pingsSent - pongsHeard) / Double(pingsSent)) }
    var isEmpty: Bool { pingsSent == 0 && rtts.isEmpty && silences == 0 && largestPacket == 0 }
    var summary: String {
        String(format: "rtt median %.0f ms, p95 %.0f ms, jitter %.0f ms, ping loss %.1f%% (%d of %d answered), quiet pauses %d (resumed %d, dropped %d), largest packet %d bytes, unreliable refused %d",
               medianRTT * 1000, p95RTT * 1000, jitter * 1000, lossPercent, pongsHeard, pingsSent, silences, resumes, drops, largestPacket, unreliableRefused)
    }
}
