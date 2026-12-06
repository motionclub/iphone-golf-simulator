import Foundation

/// The TV menu's match setup (Adnan 10-26: map selection and match options on the TV, not the phone). Unity's MenuHud draws the
/// screen from the description here (`state`), sends each change back (`set`) and START (`start`); the phone keeps the options where
/// they always lived (TennisMenu, SportsSession) and launches the match the way its own screens did, so nothing else changes.
@MainActor
enum MenuSetup {
    /// Bays that set up on the TV (tennis, golf and bowling alike: the court / course / lane strip, the options, START).
    static let modes: Set<String> = ["bay-tennis-exhibition", "bay-tennis-training", "bay-golf-round", "bay-golf-pass",
                                  "bay-bowling-play", "bay-bowling-exhibition", "bay-bowling-pass"]
    /// The bowling alleys' badge colours (the tennis map each one stands on: Sky Tower lavender, resort teal, crater orange).
    static let bowlingTagHex: [BowlingVenueChoice: String] = [.rooftop: "A592E0", .beachcourt: "35DCCB", .crater: "FF8B2B"]
    /// Local golf's and bowling's player count, picked on the TV's players screen before the course / lane setup.
    static var passPlayers = 2
    /// 11-30 (Adnan: "have a choice between one phone local play and multi phone local play for other sports"): golf's and bowling's
    /// LOCAL PLAY asks on its setup screen whether everyone plays on this one phone, passed round, or each on their own phone (this
    /// phone hosts a game nearby that friends join from their banner). Remembered between launches; "Everyone's phone" by default,
    /// as LOCAL PLAY always offered friends' phones first. Tennis is always one phone per player.
    /// (Unity draws two choices as half-width segments, ~320 px at 28 pt: the labels are kept short enough to stay on one line)
    static let phonesChoices = ["One phone (pass it)", "Everyone's phone"]
    static var everyonesPhone: Bool {
        get { UserDefaults.standard.object(forKey: "localPlay.everyonesPhone") as? Bool ?? true }
        set { UserDefaults.standard.set(newValue, forKey: "localPlay.everyonesPhone") }
    }
    static func phonesRow() -> Row { Row(key: "phones", label: "Play on", choices: phonesChoices, value: everyonesPhone ? 1 : 0) }
    /// 12-04 PLAY flow: LOCAL PLAY opens straight on its setup (no players screen first), so one phone passed round picks how many here.
    static let passCounts = [2, 3, 4]
    static func passCountRow() -> Row { Row(key: "passCount", label: "Players", choices: passCounts.map { "\($0) players" }, value: max(0, min(passCounts.count - 1, passPlayers - 2))) }
    /// LOCAL PLAY's rows: Play on, and (one phone) how many pass it.
    static func localRows() -> [Row] { everyonesPhone ? [phonesRow()] : [phonesRow(), passCountRow()] }
    /// The setup's second line for LOCAL PLAY: what the phone choice means right now.
    static func localLine(_ pick: String) -> String {
        guard everyonesPhone else { return "Pass this phone round · " + pick.lowercased() }
        return HubSession.shared.localPlayNames.isEmpty ? "Friends: open Local play on your phones to join" : pick
    }
    /// The TV's Match length row, shortest first (12-04: "Bo3 games" = first to 2 games, the online length, D's TennisMatchLength), as
    /// TennisMenu.quickLength indices; short labels, four segments fit the row.
    static let lengthOrder = [3, 0, 1, 2]
    static let lengths = ["Bo3 games", "3 games", "1 set", "Bo3 sets"]
    /// 12-02 DOUBLES: the exhibition's format (doubles: you and a CPU partner against two CPUs).
    static let formats = ["Singles", "Doubles"]
    /// The court badges' colours (TennisVenueChoice.tint: Club.sky / violet / coral).
    static let tagHex: [TennisVenueChoice: String] = [.resort: "3FA9F5", .skyscraper: "8A4FFF", .volcano: "FF6B4A"]

    struct Map: Encodable { let id, title, detail, tag, tagHex: String }
    struct Row: Encodable { let key, label: String; let choices: [String]; let value: Int }
    struct State: Encodable { let mode, sport, title, line2, start, map: String; let maps: [Map]; let rows: [Row] }

    static func state(_ mode: String) -> State? {
        let menu = TennisMenu.shared, session = SportsSession.shared
        let tennisMaps = TennisVenueChoice.allCases.map { Map(id: $0.rawValue, title: $0.title, detail: $0.tagline + ".", tag: $0.badge, tagHex: tagHex[$0] ?? "3FA9F5") }
        let golfMaps = GolfCourseChoice.allCases.map { Map(id: $0.rawValue, title: $0.title, detail: $0.detail + " · " + $0.card.lowercased(), tag: $0.theme, tagHex: "3FA9F5") }
        let bowlingMaps = BowlingVenueChoice.allCases.map { Map(id: $0.rawValue, title: $0.title, detail: $0.tagline + ".", tag: $0.badge, tagHex: bowlingTagHex[$0] ?? "3FA9F5") }
        let levels = TennisMenu.trainingLevels.map(\.name)
        let ownHoles = GolfCourseChoice(rawValue: session.golfCourse)?.pars.count ?? 5   // "This course" said as its own count: it fits the row
        let holes = SportsSession.golfRoundLengths.map { "\($0 == 0 ? ownHoles : $0) holes" }
        let holeIndex = SportsSession.golfRoundLengths.firstIndex(of: session.golfHoles) ?? 0
        switch mode {
        case "bay-tennis-exhibition":
            return State(mode: mode, sport: "tennis", title: "Exhibition", line2: "Pick a court", start: "START MATCH", map: session.tennisVenue, maps: tennisMaps, rows: [
                Row(key: "opponent", label: "CPU opponent", choices: TennisCampaign.draw.map { "\($0.name) · \($0.nickname)" }, value: menu.quickOpponent),
                Row(key: "difficulty", label: "Difficulty", choices: levels, value: menu.quickDifficulty),
                Row(key: "length", label: "Match length", choices: lengths, value: lengthOrder.firstIndex(of: menu.quickLength) ?? 0),
                Row(key: "format", label: "Format", choices: formats, value: menu.quickDoubles ? 1 : 0)])
        case "bay-tennis-training":
            return State(mode: mode, sport: "tennis", title: "Training", line2: "Pick a court", start: "START TRAINING", map: session.tennisVenue, maps: tennisMaps, rows: [
                Row(key: "level", label: "Coach level", choices: levels, value: menu.trainingLevel)])
        case "bay-golf-round", "bay-golf-pass":
            let pass = mode == "bay-golf-pass"
            return State(mode: mode, sport: "golf", title: pass ? localTitle : "Golf", line2: pass ? localLine("Pick a course") : "Pick a course", start: "TEE OFF",
                         map: session.golfCourse, maps: golfMaps, rows: (pass ? localRows() : []) + [
                Row(key: "holes", label: "Holes", choices: holes, value: holeIndex)])
        case "bay-bowling-play":
            return State(mode: mode, sport: "bowling", title: "Bowling", line2: "Pick a lane", start: "START GAME", map: session.bowlingVenue, maps: bowlingMaps, rows: [])
        case "bay-bowling-exhibition":
            return State(mode: mode, sport: "bowling", title: "Exhibition", line2: "Pick a lane", start: "START GAME", map: session.bowlingVenue, maps: bowlingMaps, rows: [
                Row(key: "opponent", label: "CPU opponent", choices: BowlingOpponent.allCases.map(\.name), value: session.bowlingOpponent.rawValue)])
        case "bay-bowling-pass":
            return State(mode: mode, sport: "bowling", title: localTitle, line2: localLine("Pick a lane"), start: "START GAME", map: session.bowlingVenue, maps: bowlingMaps, rows: localRows())
        default: return nil
        }
    }

    /// LOCAL PLAY's heading: how many will pass this phone, or (friends' phones joined: HubSession.localPlayNames) who is playing.
    static var localTitle: String {
        let names = HubSession.shared.localPlayNames
        guard everyonesPhone else { return "Local play · \(passPlayers) players, one phone" }
        guard !names.isEmpty else { return "Local play · waiting for friends' phones" }
        // (a friend dialling back keeps their place: "Sam (reconnecting)", the name cut, never the marker)
        let marker = " (reconnecting)"
        let shown = names.prefix(4).map { $0.hasSuffix(marker) ? String($0.dropLast(marker.count).prefix(12)) + marker : String($0.prefix(12)) }
        return "Local play · " + shown.joined(separator: " · ")
    }

    /// The JSON Unity reads (JsonUtility: plain fields, arrays of objects).
    static func json(_ mode: String) -> String? {
        guard let s = state(mode), let data = try? JSONEncoder().encode(s) else { return nil }
        return String(data: data, encoding: .utf8)
    }

    /// One change from the TV ("key|value": map|resort, difficulty|2, players|3 ...).
    static func set(_ mode: String, _ message: String) {
        let f = message.split(separator: "|", maxSplits: 1, omittingEmptySubsequences: false).map(String.init)
        guard f.count == 2 else { return }
        let menu = TennisMenu.shared, session = SportsSession.shared
        let index = Int(f[1]) ?? 0
        switch f[0] {
        case "map":
            if mode.contains("golf") { if GolfCourseChoice(rawValue: f[1]) != nil { session.golfCourse = f[1] } }
            else if mode.contains("bowling") { if let v = BowlingVenueChoice.resolve(f[1]) { session.bowlingVenue = v.rawValue } }
            else if TennisVenueChoice(rawValue: f[1]) != nil { session.tennisVenue = f[1] }
        case "opponent":
            if mode.contains("bowling") { session.bowlingOpponent = BowlingOpponent(rawValue: min(max(0, index), BowlingOpponent.allCases.count - 1)) ?? .sam }
            else { menu.quickOpponent = min(max(0, index), TennisCampaign.draw.count - 1) }
        case "difficulty": menu.quickDifficulty = min(max(0, index), TennisMenu.trainingLevels.count - 1)
        case "length": menu.quickLength = lengthOrder[min(max(0, index), lengthOrder.count - 1)]
        case "format": menu.quickDoubles = index == 1
        case "level":
            menu.trainingLevel = min(max(0, index), TennisMenu.trainingLevels.count - 1)
            session.tennisDifficulty = TennisMenu.trainingLevels[menu.trainingLevel].difficulty
        case "holes": session.golfHoles = SportsSession.golfRoundLengths[min(max(0, index), SportsSession.golfRoundLengths.count - 1)]
        case "players": passPlayers = min(max(2, index), 4)
        case "passCount": passPlayers = passCounts[min(max(0, index), passCounts.count - 1)]
        case "phones": everyonesPhone = index == 1   // (HubSession.localPlayTick starts or stops hosting on its next tick)
        default: break
        }
    }

    /// START on the TV: the match the mode's own phone screen would have started, with the court / course already picked.
    static func start(_ mode: String) {
        guard PlayFlow.shared.ensureSelectedScreenForLaunch() else { return }
        let menu = TennisMenu.shared
        // Everyone's phone with nobody in yet: say how friends join, and wait (it never turns into a one-phone game by itself)
        if (mode == "bay-golf-pass" || mode == "bay-bowling-pass"), everyonesPhone, !HubSession.shared.localPlayHasFriends {
            HubSession.shared.noFriendsJoinedYet(mode == "bay-golf-pass" ? .golf : .bowling); return
        }
        HubSession.shared.startFromMenu(mode) {
            switch mode {
            case "bay-tennis-exhibition":
                var match = MenuLaunch(mode: .exhibition, round: menu.quickOpponent)
                match.difficulty = TennisMenu.trainingLevels[menu.quickDifficulty].difficulty
                let length = TennisMenu.matchLength(menu.quickLength); match.sets = length.sets; match.games = length.games
                match.doubles = menu.quickDoubles
                menu.openFromPlaza(.exhibition); menu.begin(match, skipMap: true)
            case "bay-tennis-training":
                menu.openFromPlaza(.training); menu.begin(MenuLaunch(mode: .training), skipMap: true)
            case "bay-golf-round":
                menu.openFromPlaza(.main); menu.begin(MenuLaunch(sport: .golf, mode: .round), skipMap: true)
            case "bay-golf-pass":
                // (Everyone's phone: their game, everyone on their own phone; One phone: pass this one round)
                if everyonesPhone, HubSession.shared.startLocalPlay(.golf, players: passPlayers) { return }
                HubSession.shared.stopLocalPlay(); HubSession.shared.endNearbyGroup("playing on one phone")
                menu.openFromPlaza(.localPlayers); menu.startPassThePhone(passPlayers)
            case "bay-bowling-play":
                menu.openFromPlaza(.main); menu.begin(MenuLaunch(sport: .bowling, mode: .round), skipMap: true)
            case "bay-bowling-exhibition":
                menu.openFromPlaza(.main); menu.begin(MenuLaunch(sport: .bowling, mode: .exhibition), skipMap: true)
            case "bay-bowling-pass":
                if everyonesPhone, HubSession.shared.startLocalPlay(.bowling, players: passPlayers) { return }
                HubSession.shared.stopLocalPlay(); HubSession.shared.endNearbyGroup("playing on one phone")
                menu.openFromPlaza(.localPlayers); menu.startBowlingPassThePhone(passPlayers)
            default: break
            }
        }
    }
}
