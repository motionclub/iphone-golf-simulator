import CloudKit
import Foundation
import GameKit
import Observation

// PROFILE STORE (PLAN_Season_Progression_1205.md §2): the one place progress lives.
//   • The owner is the Game Center player (teamPlayerID). Before Game Center signs in, progress builds up as "local" and joins the
//     first Game Center player who signs in on this phone.
//   • Saved three ways: a file on the phone (cache), the player's iCloud (CloudKit private DB, record "profile-<teamPlayerID>", the
//     source of truth) and Game Center scores (season XP, career XP), so a reinstall comes back even with iCloud off.
//   • Season XP is a counter per install (`deviceID`, new on every install): two phones, or a reinstall, add up and never double.

/// The iCloud side, behind a protocol so tests run without it.
@MainActor protocol ProgressCloud: AnyObject {
    func available() async -> Bool
    func fetch(owner: String) async throws -> SeasonProfile?
    func save(_ profile: SeasonProfile) async throws
}

/// The Game Center side: scores as a backup, and our own entry read back on a reinstall.
@MainActor protocol ProgressScores: AnyObject {
    func submit(seasonXP: Int, season: Season, streak: Int, careerXP: Int) async
    /// Our own season and career XP as Game Center has them (nil when not there).
    func restore(season: Season) async -> (seasonXP: Int?, careerXP: Int?)
    /// Every other stat board (ProgressBoards.values: board id → score).
    func submitStats(_ values: [String: Int]) async
}

@MainActor @Observable
final class ProfileStore {
    static let shared = ProfileStore(directory: ProfileStore.defaultDirectory, defaults: .standard,
                                     cloud: CloudKitProgress(), scores: GameCenterProgressScores())

    private(set) var profile: SeasonProfile
    /// This install's counter key (a reinstall starts a new one; the old one comes back from iCloud and still counts).
    let deviceID: String

    @ObservationIgnored private let directory: URL
    @ObservationIgnored private let defaults: UserDefaults
    @ObservationIgnored private let cloud: ProgressCloud?
    @ObservationIgnored private let scores: ProgressScores?
    @ObservationIgnored var now: () -> Date = { Date() }
    /// The signed-in Game Center player (teamPlayerID), nil when not signed in.
    @ObservationIgnored var gameCenterID: @MainActor () -> String? = { GKLocalPlayer.local.isAuthenticated ? GKLocalPlayer.local.teamPlayerID : nil }
    @ObservationIgnored private var syncTask: Task<Void, Never>?
    @ObservationIgnored private var started = false

    static var defaultDirectory: URL {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first ?? FileManager.default.temporaryDirectory
        return base.appendingPathComponent("season", isDirectory: true)
    }
    private static let deviceKey = "season.device.v1", legacyKey = "sports.progression.v1"
    static let localOwner = "local"

    init(directory: URL, defaults: UserDefaults, cloud: ProgressCloud?, scores: ProgressScores?) {
        self.directory = directory; self.defaults = defaults; self.cloud = cloud; self.scores = scores
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        if let id = defaults.string(forKey: Self.deviceKey) { deviceID = id } else {
            let id = UUID().uuidString; defaults.set(id, forKey: Self.deviceKey); deviceID = id
        }
        let owner = defaults.string(forKey: "season.owner.v1") ?? Self.localOwner
        profile = Self.read(directory, owner) ?? SeasonProfile(owner: owner)
        // anyone who played before seasons (the old per-phone levels) is a Founding Member
        if !profile.founder, let data = defaults.data(forKey: Self.legacyKey), data.count > 2 { profile.founder = true }
        FlairCatalog.evaluateUnlocks(profile: &profile, season: SeasonCalendar.current(at: now()))
    }

    // MARK: files

    private static func file(_ dir: URL, _ owner: String) -> URL {
        dir.appendingPathComponent("profile-" + owner.replacingOccurrences(of: "/", with: "_") + ".json")
    }
    private static func read(_ dir: URL, _ owner: String) -> SeasonProfile? {
        guard let data = try? Data(contentsOf: file(dir, owner)) else { return nil }
        return try? JSONDecoder().decode(SeasonProfile.self, from: data)
    }
    private func writeLocal() {
        guard let data = try? JSONEncoder().encode(profile) else { return }
        try? data.write(to: Self.file(directory, profile.owner), options: .atomic)
        defaults.set(profile.owner, forKey: "season.owner.v1")
    }

    // MARK: Game Center sign-in

    /// Listen for Game Center sign-in (and bind to whoever is signed in now).
    func start() {
        guard !started else { return }
        started = true
        NotificationCenter.default.addObserver(forName: .GKPlayerAuthenticationDidChangeNotificationName, object: nil, queue: .main) { _ in
            Task { @MainActor in await ProfileStore.shared.bindToGameCenter() }
        }
        Task { await bindToGameCenter() }
    }

    /// Make the signed-in Game Center player the owner: their file, plus any "local" progress (once), plus iCloud, plus Game Center.
    func bindToGameCenter() async {
        guard let id = gameCenterID() else { return }
        if profile.owner != id {
            var mine = Self.read(directory, id) ?? SeasonProfile(owner: id)
            if profile.owner == Self.localOwner {
                // progress made before signing in joins this player once
                var pending = profile; pending.owner = id
                mine = SeasonProfile.merged(mine, pending)
                try? FileManager.default.removeItem(at: Self.file(directory, Self.localOwner))
            }
            mine.owner = id
            profile = mine
            writeLocal()
        }
        await pull()
        await push()
    }

    /// Bring in iCloud's copy, or (no iCloud copy) what Game Center holds.
    func pull() async {
        guard profile.owner != Self.localOwner else { return }
        let owner = profile.owner
        var fromCloud: SeasonProfile?
        if let cloud, await cloud.available() {
            do { fromCloud = try await cloud.fetch(owner: owner) } catch { NSLog("[ProfileStore] iCloud fetch failed: %@", String(describing: error)) }
        }
        guard owner == profile.owner else { return }
        if let fromCloud { profile = SeasonProfile.merged(profile, fromCloud) }
        // Game Center's scores never fall behind what was submitted: anything they hold that we don't is put back as "restored" XP
        if let scores {
            let season = SeasonCalendar.current(at: now())
            let backup = await scores.restore(season: season)
            guard owner == profile.owner else { return }
            restore(backup, season: season)
        }
        writeLocal()
    }

    /// Top up from Game Center's numbers (iCloud off, or a fresh install before iCloud answers).
    func restore(_ backup: (seasonXP: Int?, careerXP: Int?), season: Season) {
        if let gc = backup.seasonXP {
            var s = profile.season(season)
            let others = s.xpByDevice.filter { $0.key != "restored" }.values.reduce(0, +)
            if gc > others { s.xpByDevice["restored"] = max(s.xpByDevice["restored"] ?? 0, gc - others) }
            profile.seasons[season.key] = s
        }
        if let gc = backup.careerXP {
            let others = profile.career.xpByDevice.filter { $0.key != "restored" }.values.reduce(0, +)
            if gc > others { profile.career.xpByDevice["restored"] = max(profile.career.xpByDevice["restored"] ?? 0, gc - others) }
        }
    }

    /// Save to iCloud and Game Center (soon after a change; changes close together go as one).
    func push() async {
        guard profile.owner != Self.localOwner else { return }
        if let cloud, await cloud.available() {
            do { try await cloud.save(profile) } catch { NSLog("[ProfileStore] iCloud save failed: %@", String(describing: error)) }
        }
        let season = SeasonCalendar.current(at: now())
        await scores?.submit(seasonXP: profile.season(season).total, season: season,
                             streak: profile.streak.current(on: SeasonDay.day(of: now())), careerXP: profile.career.xp)
        await scores?.submitStats(ProgressBoards.values(profile, season: season, day: SeasonDay.day(of: now())))
    }

    // MARK: changes

    /// Change the profile: saved on the phone at once, and to iCloud + Game Center a moment later.
    @discardableResult
    func change<T>(_ edit: (inout SeasonProfile) -> T) -> T {
        let result = edit(&profile)
        FlairCatalog.evaluateUnlocks(profile: &profile, season: season)
        profile.updated = now()
        writeLocal()
        syncTask?.cancel()
        syncTask = Task { [weak self] in
            try? await Task.sleep(for: .seconds(2))
            guard !Task.isCancelled else { return }
            await self?.push()
        }
        return result
    }

    // MARK: what screens read

    var season: Season { SeasonCalendar.current(at: now()) }
    var seasonState: SeasonState { profile.season(season) }
    var level: LevelProgress { seasonState.progress }
    var today: Int { SeasonDay.day(of: now()) }
    var tierIndex: Int { FlairTier.forLevel(level.level).index }
    var equippedBanner: String { FlairCatalog.resolvedBanner(for: profile, season: season) }
    var canRerollToday: Bool { seasonState.rerolls[today] == nil }

    /// Personal daily quest reroll (one per Eastern day; swaps an unfinished today quest for a non-tennis same-tier quest).
    @discardableResult
    func rerollQuest(id questID: String? = nil) -> QuestDef? {
        let day = today, sKey = season.key
        return change { p in
            var st = p.seasons[sKey] ?? SeasonState()
            guard st.rerolls[day] == nil else { return nil }
            let dealt = DailyQuests.dealt(on: day)
            let target: QuestDef?
            if let questID, !questID.isEmpty {
                target = dealt.first { $0.id == questID && !st.questsDone.contains(DailyQuests.key(day, $0.id)) }
            } else {
                target = dealt.first { !st.questsDone.contains(DailyQuests.key(day, $0.id)) }
            }
            guard let old = target,
                  let replacement = DailyQuests.replacement(for: old, on: day, excluding: dealt.map(\.id)) else { return nil }
            st.rerolls[day] = old.id + ">" + replacement.id
            p.seasons[sKey] = st
            return replacement
        }
    }

    // MARK: rested XP (per install: "days away" are this phone's)

    /// Match XP doubles while the bank lasts. Call once per game with the game's match XP; returns the bonus.
    func takeRested(matchXP: Int) -> Int {
        let day = today
        var bank = defaults.integer(forKey: "season.rested.bank")
        let last = defaults.integer(forKey: "season.rested.last")
        if last > 0 && day > last {
            let away = max(0, SeasonDay.daysBetween(last, day) - 1)
            bank = min(SeasonTuning.restedPerDay * SeasonTuning.restedDaysCap, bank + away * SeasonTuning.restedPerDay)
        }
        let bonus = min(bank, max(0, matchXP))
        defaults.set(bank - bonus, forKey: "season.rested.bank")
        defaults.set(day, forKey: "season.rested.last")
        return bonus
    }
    /// What the bank holds now (for "2× XP waiting").
    var restedBank: Int {
        let day = today, last = defaults.integer(forKey: "season.rested.last")
        var bank = defaults.integer(forKey: "season.rested.bank")
        if last > 0 && day > last { bank = min(SeasonTuning.restedPerDay * SeasonTuning.restedDaysCap, bank + max(0, SeasonDay.daysBetween(last, day) - 1) * SeasonTuning.restedPerDay) }
        return bank
    }

    // MARK: daily cap (per install, sanity only)

    func capped(_ xp: Int) -> Int {
        let day = today
        let used = defaults.integer(forKey: "season.cap.day") == day ? defaults.integer(forKey: "season.cap.xp") : 0
        let allowed = max(0, min(xp, SeasonTuning.dailyCap - used))
        defaults.set(day, forKey: "season.cap.day"); defaults.set(used + allowed, forKey: "season.cap.xp")
        return allowed
    }
}

// MARK: - iCloud (CloudKit private database)

/// Record "Profile" in the private database's default zone, named "profile-<teamPlayerID>": the whole profile as JSON bytes.
/// (CloudKit console: deploy the Profile type to Production — PLAN §8 phase 0.)
@MainActor final class CloudKitProgress: ProgressCloud {
    /// The same container as ClubCloud (SportsInfo.plist `ClubCloudContainer`); none in unit tests.
    private lazy var container: CKContainer? = {
        let info = ProcessInfo.processInfo
        guard let id = Bundle.main.object(forInfoDictionaryKey: "ClubCloudContainer") as? String, !id.isEmpty,
              info.environment["XCTestConfigurationFilePath"] == nil else { return nil }
        return CKContainer(identifier: id)
    }()
    private var db: CKDatabase? { container?.privateCloudDatabase }
    private static func id(_ owner: String) -> CKRecord.ID { CKRecord.ID(recordName: "profile-" + owner) }

    func available() async -> Bool {
        guard let container else { return false }
        return (try? await container.accountStatus()) == .available
    }

    func fetch(owner: String) async throws -> SeasonProfile? {
        guard let db else { return nil }
        do {
            let r = try await db.record(for: Self.id(owner))
            guard let data = r["json"] as? Data else { return nil }
            return try JSONDecoder().decode(SeasonProfile.self, from: data)
        } catch let e as CKError where e.code == .unknownItem { return nil }
    }

    func save(_ profile: SeasonProfile) async throws {
        guard let db else { return }
        let rid = Self.id(profile.owner)
        var record = (try? await db.record(for: rid)) ?? CKRecord(recordType: "Profile", recordID: rid)
        var merged = profile
        if let data = record["json"] as? Data, let theirs = try? JSONDecoder().decode(SeasonProfile.self, from: data) {
            merged = SeasonProfile.merged(profile, theirs)      // another phone saved since: keep both
        }
        record["json"] = try JSONEncoder().encode(merged) as CKRecordValue
        record["season"] = SeasonCalendar.current().id as CKRecordValue
        record["level"] = merged.season(SeasonCalendar.current()).progress.level as CKRecordValue
        do { _ = try await db.save(record) }
        catch let e as CKError where e.code == .serverRecordChanged {
            if let server = e.serverRecord { record = server; record["json"] = try JSONEncoder().encode(merged) as CKRecordValue; _ = try await db.save(record) }
        }
    }
}

// MARK: - Game Center scores (backup)

@MainActor final class GameCenterProgressScores: ProgressScores {
    func submit(seasonXP: Int, season: Season, streak: Int, careerXP: Int) async {
        guard GKLocalPlayer.local.isAuthenticated else { return }
        do {
            try await GKLeaderboard.submitScore(seasonXP, context: max(0, streak), player: GKLocalPlayer.local, leaderboardIDs: [season.xpBoard])
            try await GKLeaderboard.submitScore(careerXP, context: 0, player: GKLocalPlayer.local, leaderboardIDs: [ProgressBoards.careerXP])
        } catch { NSLog("[ProfileStore] Game Center submit failed: %@", String(describing: error)) }
    }

    func restore(season: Season) async -> (seasonXP: Int?, careerXP: Int?) {
        guard GKLocalPlayer.local.isAuthenticated else { return (nil, nil) }
        func mine(_ id: String) async -> Int? {
            guard let board = try? await GKLeaderboard.loadLeaderboards(IDs: [id]).first else { return nil }
            let entries = try? await board.loadEntries(for: [GKLocalPlayer.local], timeScope: .allTime)
            return entries?.0?.score
        }
        return (await mine(season.xpBoard), await mine(ProgressBoards.careerXP))
    }

    /// What each board last got from this install, so an unchanged stat isn't sent again.
    private var sent: [String: Int] = (UserDefaults.standard.dictionary(forKey: "season.boards.sent.v1") as? [String: Int]) ?? [:]
    func submitStats(_ values: [String: Int]) async {
        guard GKLocalPlayer.local.isAuthenticated else { return }
        let day = SeasonDay.day(of: Date())
        for (id, score) in values.sorted(by: { $0.key < $1.key }) {
            // (a recurring board starts over: its stat goes again the first time each day)
            let key = ProgressBoards.recurring.contains(id) ? "\(id)@\(day)" : id
            guard sent[key] != score else { continue }
            do {
                try await GKLeaderboard.submitScore(score, context: 0, player: GKLocalPlayer.local, leaderboardIDs: [id])
                sent[key] = score
            } catch { NSLog("[ProfileStore] board %@ submit failed: %@", id, String(describing: error)) }
        }
        sent = sent.filter { !$0.key.contains("@") || $0.key.hasSuffix("@\(day)") }
        UserDefaults.standard.set(sent, forKey: "season.boards.sent.v1")
    }
}
