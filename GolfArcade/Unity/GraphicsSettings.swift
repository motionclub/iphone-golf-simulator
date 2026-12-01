import Foundation

/// Settings → Display → Quality (2026-11-30, Adnan: "Game fps optimization works terrible, game skips a lot. Reverse what we did to this,
/// just have fps and quality settings in game, we auto set it once someone loads in and they can change it themselves, should always be
/// 60fps no matter what and try our best to be at 1080p 60 fps").
///
/// - Frame rate: 60 on every screen (the phone's own, handheld play, a TV). No other value is offered: the measured iPhone 17 Pro Max
///   needs 15-16.5 ms of GPU for a golf or bowling frame, so no phone can hold 120, and 30 is what Adnan ruled out.
/// - Quality: a preset (drawing size + effects). "Auto" until the player picks one: the preset this phone's model is projected to hold at
///   60 (`autoQuality`). The player's pick is stored and wins from then on; "Auto" again goes back to the table.
/// - The preset is sent with every menu and match load and when it changes here; Unity (GameGraphics.cs) never changes it by itself.
enum GraphicsQuality: String, CaseIterable, Sendable {
    case low, medium, high, ultra

    var title: String {
        switch self { case .low: "Low"; case .medium: "Medium"; case .high: "High"; case .ultra: "Ultra" }
    }
    /// Lines across the short side of the phone's screen, or a TV's height (1080 at most: a 4K TV streams 1080).
    var lines: Int {
        switch self { case .low: 720; case .medium: 900; case .high, .ultra: 1080 }
    }
    var effects: String {
        switch self { case .low: "light effects"; case .medium, .high: "standard effects"; case .ultra: "every effect" }
    }
    /// "1080p · every effect"
    var summary: String { "\(lines)p · \(effects)" }
}

enum GraphicsSettings {
    static let fps = 60
    static let key = "sports.graphicsQuality"
    /// What Settings stores before the player picks: the phone-model table decides.
    static let auto = "auto"

    /// The stored choice: "auto" or a preset's raw value.
    static func storedChoice(_ defaults: UserDefaults = .standard) -> String {
        let value = defaults.string(forKey: key) ?? auto
        return value == auto || GraphicsQuality(rawValue: value) != nil ? value : auto
    }

    static func store(_ choice: String, in defaults: UserDefaults = .standard) {
        defaults.set(choice == auto || GraphicsQuality(rawValue: choice) != nil ? choice : auto, forKey: key)
    }

    /// The preset in use: the player's own when they picked one, else this phone's from the table.
    static func resolved(choice: String, model: String = deviceModel) -> GraphicsQuality {
        GraphicsQuality(rawValue: choice) ?? autoQuality(model: model)
    }

    /// The first-load pick from the hardware model ("iPhone18,2"), by the GPU of its chip against the A19 Pro's (3DMark Wild Life Extreme;
    /// work/device-spec-1126). The measured 17 Pro Max draws bowling, the heaviest sport, in 14.9 of its 16.7 ms at 1080 lines with every
    /// effect, so only an A19 Pro gets Ultra; each step down trades effects first, then lines. Same table as Unity's GameGraphics.AutoFor
    /// (GameGraphicsTests checks the same rows).
    static func autoQuality(model: String) -> GraphicsQuality {
        guard let share = gpuShare(model: model) else { return .high }   // the simulator, a Mac, an iPad: as the Editor
        if share >= 0.95 { return .ultra }
        if share >= 0.7 { return .high }
        if share >= 0.5 { return .medium }
        return .low
    }

    /// The chip's GPU against the A19 Pro's (Unity PhoneClass.GpuShare), nil off an iPhone.
    static func gpuShare(model: String) -> Double? {
        guard model.hasPrefix("iPhone"), let comma = model.firstIndex(of: ","),
              let major = Int(model[model.index(model.startIndex, offsetBy: 6)..<comma]),
              let minor = Int(model[model.index(after: comma)...]) else { return nil }
        switch major {
        case ...11: return 0.22                                          // XS, XR and older (A12)
        case 12: return 0.28                                             // 11, SE 2 (A13)
        case 13: return 0.34                                             // 12 (A14)
        case 14: return [4, 5, 6].contains(minor) ? 0.38 : 0.45          // 13 mini / 13 / SE 3 (A15 4-core) : 13 Pro, 14 (A15 5-core)
        case 15: return 0.51                                             // 14 Pro, 15 (A16)
        case 16: return 0.55                                             // 15 Pro (A17 Pro)
        case 17: return minor <= 2 ? 0.76 : minor == 5 ? 0.48 : 0.61     // 16 Pro (A18 Pro) : 16e (A18 4-core) : 16 (A18)
        case 18: return minor <= 2 ? 1.0 : minor == 4 ? 0.85 : 0.72      // 17 Pro (A19 Pro) : Air (A19 Pro 5-core) : 17 (A19)
        default: return 1.0                                              // newer
        }
    }

    /// This phone's hardware model identifier ("iPhone18,2"); the simulator's is "arm64".
    static let deviceModel: String = {
        var info = utsname(); uname(&info)
        return withUnsafeBytes(of: &info.machine) { String(decoding: $0.prefix { $0 != 0 }, as: UTF8.self) }
    }()

    /// Settings' choices in order, "auto" first.
    static let choices = [auto] + GraphicsQuality.allCases.map(\.rawValue)

    static func title(choice: String, model: String = deviceModel) -> String {
        choice == auto ? "Auto · \(autoQuality(model: model).title)" : resolved(choice: choice, model: model).title
    }
}
