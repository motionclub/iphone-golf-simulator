import Foundation

/// The phone's side of the TV picture: Unity's TVLink reports each time the picture is set up on a TV (or the Graphics preset changes
/// there) and this writes it to the diagnostics log.
///
/// 2026-11-30 (Adnan: "Game fps optimization works terrible, game skips a lot. Reverse what we did"): the 11-26 network check (TCP
/// handshakes with the TV's AirPlay port, four a second, sent to Unity to steer the TV picture) and the tips that named a TV level are
/// gone with Unity's TV levels. The TV is drawn at the player's Graphics preset at 60 fps (GraphicsSettings.swift), nothing more.
@MainActor @Observable
final class TVLinkMonitor {
    static let shared = TVLinkMonitor()

    /// The TV picture as Unity set it up: the Graphics preset, why, frame rate and drawn lines.
    private(set) var quality = ""
    private(set) var reason = ""
    private(set) var fps = 60
    private(set) var drawnLines = 1080
    private(set) var tvName = ""
    private(set) var kind = "unknown"
    private(set) var connected = false

    private init() {}

    /// "quality|reason|fps|drawn lines|kind|tv name" (TVLink.cs Apply).
    func receive(_ message: String) {
        // Unity's 10 s summary of the TV's frames (TVLink.Tick): shown, thrown away and the gaps between shown frames.
        if message.hasPrefix("stats ") { SportsDiagnostics.write("tvlink \(message)"); return }
        let parts = message.split(separator: "|", maxSplits: 5, omittingEmptySubsequences: false).map(String.init)
        guard parts.count >= 6 else { SportsDiagnostics.write("tvlink ? \(message)"); return }
        quality = parts[0]; reason = parts[1]; fps = Int(parts[2]) ?? fps; drawnLines = Int(parts[3]) ?? drawnLines
        kind = parts[4]; tvName = parts[5]
        SportsDiagnostics.write("tvlink \(quality) \(fps) fps \(drawnLines) lines (\(reason)) \(kind) \"\(tvName)\"")
    }

    /// SportsDisplays: a TV came or went.
    func displayChanged(connected: Bool) {
        guard connected != self.connected else { return }
        self.connected = connected
        if !connected { reason = "" }
    }
}
