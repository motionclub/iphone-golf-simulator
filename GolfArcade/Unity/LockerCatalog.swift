import SwiftUI

/// What a player can equip, per sport. Gear is data: the locker shelf draws `LockerCatalog.items(...)` and a `Player`
/// stores stable item ids (`Player.loadout`). Party skins add original equipment silhouettes and surface finishes —
/// the shelf, the slots and the save format exist, but no gear ships yet. Adding gear later means adding rows here
/// (and the matching asset on the Unity side); no screen or save format changes.
enum LockerSlot: String, CaseIterable, Identifiable, Codable, Sendable {
    /// A whole-character costume (the kit). Not the skin tone — that is a colour on the Customize tab.
    case skin
    case racket, club, ball, accessory
    case shoes
    var id: String { rawValue }
    func title(for sport: Sport) -> String {
        switch self {
        case .skin: "Skin"
        case .racket: "Racket"
        case .club: "Club"
        case .ball: "Ball"
        case .accessory: "Extras"
        case .shoes: "Shoes"
        }
    }
    var icon: String {
        switch self {
        case .skin: "tshirt.fill"
        case .racket: "tennis.racket"
        case .club: "figure.golf"
        case .ball: "circle.hexagongrid.fill"
        case .accessory: "baseballcap.fill"
        case .shoes: "shoeprints.fill"
        }
    }
    /// The continuous-colour key (`Player.look`) an equipped item of this slot is tinted with; nil = colours are edited elsewhere.
    var colourSlot: String? {
        switch self {
        case .skin: "shirt"
        case .racket, .club: "racket"
        case .shoes: "accent"
        case .ball, .accessory: nil
        }
    }
}

struct LockerItem: Identifiable, Equatable, Sendable {
    let id: String
    let slot: LockerSlot
    let name: String
    /// Sports that can equip it.
    let sports: Set<Sport>
    /// Whether the locker offers a colour row for it.
    let tintable: Bool
    var isStandard: Bool { id == LockerCatalog.standardID }
}

enum LockerCatalog {
    static let standardID = "standard"
    static let golfKitID = "golf-classic-kit"
    static let golfShoesID = "golf-spikeless"
    static let bowlingKitID = "bowling-camp-kit"
    static let bowlingShoesID = "bowling-saddle"
    static func defaultID(sport: Sport, slot: LockerSlot) -> String {
        switch (sport, slot) {
        case (.golf, .skin): return golfKitID
        case (.golf, .shoes): return golfShoesID
        case (.bowling, .skin): return bowlingKitID
        case (.bowling, .shoes): return bowlingShoesID
        default: return standardID
        }
    }
    /// The slots the locker's shelf offers (12-02, Adnan: accessories are for equipment, not hats and what's on the back): `slots(for:)`
    /// without the Extras slot. Loadouts still carry every slot, so a pick made before stays worn.
    static func shelfSlots(for sport: Sport) -> [LockerSlot] { slots(for: sport).filter { $0 != .accessory } }

    /// Sports with a locker (and a gear shelf).
    static let sports: [Sport] = [.tennis, .golf, .bowling]

    /// Slots a sport shows, in shelf order. Bowling's held gear is the ball (the club ball, or a skin of it).
    static func slots(for sport: Sport) -> [LockerSlot] {
        switch sport {
        case .golf: [.skin, .club, .ball, .accessory, .shoes]
        case .bowling: [.skin, .ball, .shoes]
        default: [.skin, .racket, .accessory, .shoes]
        }
    }

    /// Free original party cosmetics; existing defaults and saved IDs retain their meaning.
    static let all: [LockerItem] = [
        LockerItem(id: standardID, slot: .ball, name: "Classic", sports: [.golf], tintable: false),
        LockerItem(id: standardID, slot: .accessory, name: "Classic", sports: [.tennis, .golf], tintable: false),
        // CANDY CANE (11-30): looks only; each plays exactly like the standard club / racket / ball (same grip, hit and physics)
        LockerItem(id: "party.candycane", slot: .club, name: "Candy Cane", sports: [.golf], tintable: false),
        LockerItem(id: "racket.candycane", slot: .racket, name: "Candy Cane", sports: [.tennis], tintable: false),
        LockerItem(id: standardID, slot: .ball, name: "Club Ball", sports: [.bowling], tintable: false),
        LockerItem(id: "bowl.candycane", slot: .ball, name: "Candy Cane", sports: [.bowling], tintable: false),
        LockerItem(id: "ball.orbit", slot: .ball, name: "Orbit", sports: [.golf], tintable: false),
        LockerItem(id: "ball.melon", slot: .ball, name: "Watermelon", sports: [.golf], tintable: false),
        LockerItem(id: "ball.checker", slot: .ball, name: "Race Day", sports: [.golf], tintable: false),
        LockerItem(id: "ball.sunset", slot: .ball, name: "Sunset", sports: [.golf], tintable: false),
        LockerItem(id: "skin.coastal", slot: .skin, name: "Coastal Club", sports: [.tennis, .golf, .bowling], tintable: false),
        LockerItem(id: "skin.arcade", slot: .skin, name: "Arcade Nights", sports: [.tennis, .golf, .bowling], tintable: false),
        LockerItem(id: "skin.citrus", slot: .skin, name: "Citrus Rally", sports: [.tennis, .golf, .bowling], tintable: false),
        LockerItem(id: "extra.mint", slot: .accessory, name: "Mint Condition", sports: [.tennis, .golf], tintable: false),
        LockerItem(id: "extra.neon", slot: .accessory, name: "Neon League", sports: [.tennis, .golf], tintable: false),
        LockerItem(id: "extra.caramel", slot: .accessory, name: "Caramel Club", sports: [.tennis, .golf], tintable: false),

        LockerItem(id: standardID, slot: .skin, name: "Standard", sports: [.tennis], tintable: false),
        LockerItem(id: golfKitID, slot: .skin, name: "Golf Polo", sports: [.golf], tintable: true),
        LockerItem(id: standardID, slot: .racket, name: "Standard", sports: [.tennis], tintable: false),
        LockerItem(id: standardID, slot: .club, name: "Standard", sports: [.golf], tintable: false),
        LockerItem(id: standardID, slot: .shoes, name: "Standard", sports: [.tennis], tintable: true),
        LockerItem(id: golfShoesID, slot: .shoes, name: "Spikeless", sports: [.golf], tintable: true),
        LockerItem(id: bowlingKitID, slot: .skin, name: "Bowling Shirt", sports: [.bowling], tintable: true),
        LockerItem(id: bowlingShoesID, slot: .shoes, name: "Saddle Shoes", sports: [.bowling], tintable: true),
    ]

    static func items(sport: Sport, slot: LockerSlot) -> [LockerItem] {
        let pool = all.filter { $0.slot == slot && $0.sports.contains(sport) }
        let fallback = defaultID(sport: sport, slot: slot)
        return pool.filter { $0.id == fallback } + pool.filter { $0.id != fallback }
    }

    /// The item for an id, or the slot's Standard item when the catalog no longer has it (saves outlive catalog changes).
    static func item(id: String?, sport: Sport, slot: LockerSlot) -> LockerItem {
        let pool = items(sport: sport, slot: slot)
        let fallback = defaultID(sport: sport, slot: slot)
        let resolved = id == nil || id == standardID ? fallback : id
        return pool.first { $0.id == resolved } ?? pool.first { $0.id == fallback } ?? LockerItem(id: fallback, slot: slot, name: "Standard", sports: [sport], tintable: false)
    }
}

extension Player {
    var multiplayerLoadout: MultiplayerLoadout {
        // gear for tennis and golf only: older builds reject a loadout naming another sport, and bowling has one kit per slot (its colours travel below)
        MultiplayerLoadout(gear: Dictionary(uniqueKeysWithValues: [Sport.tennis, .golf].map { ($0.rawValue, loadoutPayload(sport: $0).filter { !["ball", "accessory"].contains($0.key) }) }),
                           skinHex: skinHex, colours: Dictionary(uniqueKeysWithValues: Player.outfitSlots.compactMap { slot in outfitHex(slot).map { (slot, $0) } }), emotes: equippedEmotes, shirtHex: outfitHex("shirt"), shortsHex: outfitHex("shorts"),
                           hairHex: hairHex, haircut: haircut, shoesHex: outfitHex("accent"), clubSkin: equipped(.club, sport: .golf).id, ballSkin: equipped(.ball, sport: .golf).id, accessorySkin: equipped(.accessory, sport: .golf).id, tennisAccessorySkin: equipped(.accessory, sport: .tennis).id,
                           racketSkin: equipped(.racket, sport: .tennis).id, bowlingBallSkin: equipped(.ball, sport: .bowling).id, hat: hat.accessoryID)
    }
    func equipped(_ slot: LockerSlot, sport: Sport) -> LockerItem {
        LockerCatalog.item(id: loadout?[sport.rawValue]?[slot.rawValue], sport: sport, slot: slot)
    }
    mutating func equip(_ item: LockerItem, sport: Sport) {
        var all = loadout ?? [:]
        var forSport = all[sport.rawValue] ?? [:]
        if item.isStandard { forSport[item.slot.rawValue] = nil } else { forSport[item.slot.rawValue] = item.id }
        all[sport.rawValue] = forSport.isEmpty ? nil : forSport
        loadout = all.isEmpty ? nil : all
        if item.slot == .skin {
            let palette: [String]?
            switch item.id {
            case "skin.coastal": palette = ["36BDB0", "183248", "FFF4DC"]
            case "skin.arcade": palette = ["8048D6", "252343", "FF73AA"]
            case "skin.citrus": palette = ["FF8B36", "234C44", "F6F0D8"]
            default: palette = nil
            }
            if let palette { for (slot, hex) in zip(["shirt", "shorts", "accent"], palette) { setOutfitHex(slot, hex) } }
        }
    }
    /// What the launch message carries for a sport: slot -> item id for every slot (Standard included), so the game never guesses.
    func loadoutPayload(sport: Sport) -> [String: String] {
        Dictionary(uniqueKeysWithValues: LockerCatalog.slots(for: sport).map { ($0.rawValue, equipped($0, sport: sport).id) })
    }
}

extension MultiplayerParticipant {
    /// A transient locker profile for the preview; each peer supplies cosmetic values only.
    var lobbyPlayer: Player {
        var p = Player(id:UUID(uuidString:id) ?? UUID(uuidString:"00000000-0000-0000-0000-000000000000")!,name:name,colorIndex:0,handedness:left ? .left : .right)
        p.standardFemale = female
        if let loadout {
            p.emoteIDs = loadout.emotes
            p.loadout = loadout.gear
            if let id = loadout.clubSkin { p.equip(LockerCatalog.item(id: id, sport: .golf, slot: .club), sport: .golf) }
            if let id = loadout.ballSkin { p.equip(LockerCatalog.item(id: id, sport: .golf, slot: .ball), sport: .golf) }
            if let id = loadout.accessorySkin { p.equip(LockerCatalog.item(id: id, sport: .golf, slot: .accessory), sport: .golf) }
            if let id = loadout.tennisAccessorySkin { p.equip(LockerCatalog.item(id: id, sport: .tennis, slot: .accessory), sport: .tennis) }
            if let id = loadout.racketSkin { p.equip(LockerCatalog.item(id: id, sport: .tennis, slot: .racket), sport: .tennis) }
            if let id = loadout.bowlingBallSkin { p.equip(LockerCatalog.item(id: id, sport: .bowling, slot: .ball), sport: .bowling) }
            let skin = LockerColor.rgb(loadout.skinHex)
            p.look["skin"] = [0,skin.0,skin.1,skin.2]
            for (slot,hex) in loadout.colours { p.setOutfitHex(slot,hex) }
        }
        return p
    }
}

/// THE ITEM SHOP (12-03, Adnan: "they have to 'purchase' it in the item shop aka just click claim, then they get it in their locker, same
/// with cigar"). Everything in it is free: CLAIM puts the item on this phone's locker shelves for every player on it. Until it is claimed the
/// locker does not list it (an item someone already wears stays listed). Peers' gear always draws: this only gates the shelves.
@MainActor
enum ItemShop {
    struct Offer: Equatable, Sendable { let id, name, kind, picture: String }
    /// In shop order. `id` is the LockerCatalog item id (or "cigar", the FaceChoice); `picture` is Unity's Resources/Shop cut-out render (its in-game clip is the matching fx_*).
    static let offers: [Offer] = [
        Offer(id: "racket.candycane", name: "Candy Cane Racket", kind: "TENNIS RACKET", picture: "item_racket_candycane"),
        Offer(id: "party.candycane", name: "Candy Cane Club", kind: "GOLF CLUB", picture: "item_club_candycane"),
        Offer(id: "bowl.candycane", name: "Candy Cane Ball", kind: "BOWLING BALL", picture: "item_bowl_candycane"),
        Offer(id: FaceChoice.cigar.rawValue, name: "Cigar", kind: "FACE ITEM", picture: "item_cigar"),
    ]
    static let key = "shop.claimed.v1"
    static var defaults: UserDefaults = .standard

    static var claimed: Set<String> { Set(defaults.stringArray(forKey: key) ?? []) }
    static func isClaimed(_ id: String) -> Bool { claimed.contains(id) }
    /// Whether the locker may list `id`: anything the shop does not sell, or a claimed offer.
    static func owns(_ id: String) -> Bool { !offers.contains { $0.id == id } || isClaimed(id) }
    /// Free items still waiting (the loading screens' notice shows while there are any).
    static var unclaimedCount: Int { offers.filter { !isClaimed($0.id) }.count }
    /// Claims an offer; false for an unknown id or one already claimed.
    @discardableResult static func claim(_ id: String) -> Bool {
        guard offers.contains(where: { $0.id == id }), !isClaimed(id) else { return false }
        defaults.set(Array(claimed.union([id])).sorted(), forKey: key)
        return true
    }
    /// Tests only: forget the claims.
    static func resetForTesting() { defaults.removeObject(forKey: key) }

    struct ShopItem: Encodable { let id, name, kind, picture: String; let claimed: Bool }
    struct ShopState: Encodable { let items: [ShopItem]; let unclaimed: Int }
    /// What the TV's SHOP screen draws (MenuHud.Shop).
    static func json() -> String? {
        let s = ShopState(items: offers.map { ShopItem(id: $0.id, name: $0.name, kind: $0.kind, picture: $0.picture, claimed: isClaimed($0.id)) }, unclaimed: unclaimedCount)
        guard let data = try? JSONEncoder().encode(s) else { return nil }
        return String(data: data, encoding: .utf8)
    }
}

extension LockerCatalog {
    /// The locker shelf: `items(sport:slot:)` the player owns (shop items once claimed), plus whatever they already wear.
    @MainActor static func shelf(sport: Sport, slot: LockerSlot, wearing: String? = nil) -> [LockerItem] {
        items(sport: sport, slot: slot).filter { ItemShop.owns($0.id) || $0.id == wearing }
    }
}
