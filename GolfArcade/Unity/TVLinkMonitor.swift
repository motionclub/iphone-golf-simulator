import Foundation
import Network
import SwiftUI

/// The phone's side of the TV link (2026-11-26). Unity's TVLink keeps the TV picture at what each TV takes (60 fps first, 30 only as the
/// last resort) and reports every change here ("tvLink" events). This writes them to the diagnostics log, checks the network path to an
/// AirPlay TV, and puts one tip on the phone when the TV, not the game, is what holds the picture back.
///
/// The network check is the measurement that found the LG UP7070's trouble: pings from the Mac to the TV stalled for 0.4-0.5 s about
/// once a second (a third of them over 150 ms) while the router answered in 4-13 ms, and the same happened while a football game was
/// AirPlayed to it. No sender can stream smoothly through that. The check times a TCP handshake with the TV's AirPlay port (the TV's
/// network stack answers it, as it answers a ping) four times a second for the first 20 s after the TV connects, then once every 2 s.
/// It runs only when Local Network access was already given (for Local Play): it never makes iOS ask.
@MainActor @Observable
final class TVLinkMonitor {
    static let shared = TVLinkMonitor()

    struct Tip: Equatable, Identifiable {
        enum Cause: String { case network, slowTV, thirty, warm }
        var cause: Cause
        var title: String
        var detail: String
        var id: String { cause.rawValue }
    }

    /// The tip on the phone, or nil.
    private(set) var tip: Tip?
    /// The TV picture as Unity has it: level name, why, frame rate, drawn and streamed lines.
    private(set) var level = "full"
    private(set) var reason = ""
    private(set) var fps = 60
    private(set) var drawnLines = 1080
    private(set) var streamLines = 1080
    private(set) var tvName = ""
    private(set) var kind = "unknown"
    /// The network check's verdict for the connected TV: nil until it has enough samples.
    private(set) var networkUnstable: Bool?
    /// Share of the recent handshakes over `slowMs` (or that never finished).
    private(set) var slowShare = 0.0

    nonisolated static let slowMs = 150.0, unstableShare = 0.15, steadyShare = 0.05, windowSamples = 40
    nonisolated static let fastProbeSeconds = 20.0, fastInterval = 0.25, slowInterval = 2.0, probeTimeout = 1.0
    /// A tip is shown once per TV and cause in this long.
    static let tipQuiet: TimeInterval = 12 * 3600
    private static let tipKey = "tvlink.tips.v1"

    @ObservationIgnored private var browser: NWBrowser?
    @ObservationIgnored private var probe: Task<Void, Never>?
    @ObservationIgnored private var samples: [Double] = []
    @ObservationIgnored private var tipHide: Task<Void, Never>?
    @ObservationIgnored private var connected = false

    private init() {}

    // MARK: Unity's reports

    /// "level|reason|fps|drawn lines|stream lines|kind|tv name" (TVLink.cs Report).
    func receive(_ message: String) {
        let parts = message.split(separator: "|", maxSplits: 6, omittingEmptySubsequences: false).map(String.init)
        guard parts.count >= 7 else { SportsDiagnostics.write("tvlink ? \(message)"); return }
        level = parts[0]; reason = parts[1]; fps = Int(parts[2]) ?? fps; drawnLines = Int(parts[3]) ?? drawnLines
        streamLines = Int(parts[4]) ?? streamLines; kind = parts[5]; tvName = parts[6]
        SportsDiagnostics.write("tvlink \(level) \(fps) fps \(drawnLines)/\(streamLines) lines (\(reason)) \(kind) \"\(tvName)\"")
        if reason == "attach" { if kind == "airplay" { startNetworkCheck() } else { stopNetworkCheck() } }
        updateTip()
    }

    /// SportsDisplays: a TV came or went.
    func displayChanged(connected: Bool) {
        guard connected != self.connected else { return }
        self.connected = connected
        if !connected { stopNetworkCheck(); hideTip(); level = "full"; reason = "" }
    }

    // MARK: Network check

    private var mayUseLocalNetwork: Bool {
        let hub = HubSession.shared
        return hub.permissions.localPlayAsked && !hub.partyService.localNetworkDenied
    }

    private func startNetworkCheck() {
        stopNetworkCheck()
        guard mayUseLocalNetwork else { SportsDiagnostics.write("tvlink network check skipped (no Local Network access yet)"); return }
        let name = tvName
        let params = NWParameters.tcp; params.includePeerToPeer = false   // the home network only: peer-to-peer Wi-Fi is one of the troubles
        let b = NWBrowser(for: .bonjour(type: "_airplay._tcp", domain: nil), using: params)
        b.browseResultsChangedHandler = { [weak self] results, _ in
            let match = results.first { result in
                guard case .service(let service, _, _, _) = result.endpoint else { return false }
                return Self.sameTV(service, name)
            }
            guard let endpoint = match?.endpoint else { return }
            Task { @MainActor in self?.found(endpoint) }
        }
        browser = b; b.start(queue: .main)
    }

    /// The AirPlay route's name is the TV's Bonjour name ("[LG] webOS TV UP7070PUD"); a route name iOS shortened still matches by prefix.
    nonisolated static func sameTV(_ service: String, _ route: String) -> Bool {
        let a = service.trimmingCharacters(in: .whitespaces).lowercased(), b = route.trimmingCharacters(in: .whitespaces).lowercased()
        guard !a.isEmpty, !b.isEmpty else { return false }
        return a == b || a.hasPrefix(b) || b.hasPrefix(a)
    }

    private func found(_ endpoint: NWEndpoint) {
        guard probe == nil else { return }
        browser?.cancel(); browser = nil
        samples = []; networkUnstable = nil
        SportsDiagnostics.write("tvlink network check: \(endpoint)")
        probe = Task { [weak self] in
            var target = endpoint
            let started = Date()
            while !Task.isCancelled {
                let (ms, resolved) = await Self.handshake(target)
                if let resolved { target = resolved }   // the TV's address once known: no Bonjour lookup in every sample
                guard let self, !Task.isCancelled else { return }
                self.add(ms)
                let fast = Date().timeIntervalSince(started) < Self.fastProbeSeconds
                try? await Task.sleep(for: .seconds(fast ? Self.fastInterval : Self.slowInterval))
            }
        }
    }

    /// One TCP handshake with the TV: milliseconds to ready (the timeout when it never got there), and the resolved address.
    nonisolated private static func handshake(_ endpoint: NWEndpoint) async -> (Double, NWEndpoint?) {
        await withCheckedContinuation { (done: CheckedContinuation<(Double, NWEndpoint?), Never>) in
            let params = NWParameters.tcp; params.includePeerToPeer = false
            let one = Handshake(connection: NWConnection(to: endpoint, using: params), done: done)
            one.connection.stateUpdateHandler = { state in
                switch state {
                case .ready: one.finish(one.elapsedMs, one.connection.currentPath?.remoteEndpoint)
                case .failed, .cancelled: one.finish(probeTimeout * 1000, nil)
                default: break
                }
            }
            one.connection.start(queue: .global(qos: .utility))
            DispatchQueue.global(qos: .utility).asyncAfter(deadline: .now() + probeTimeout) { one.finish(probeTimeout * 1000, nil) }
        }
    }

    /// One handshake's state, finished exactly once from whichever queue gets there first.
    private final class Handshake: @unchecked Sendable {
        let connection: NWConnection
        private let done: CheckedContinuation<(Double, NWEndpoint?), Never>
        private let start = DispatchTime.now()
        private let lock = NSLock()
        private var finished = false
        init(connection: NWConnection, done: CheckedContinuation<(Double, NWEndpoint?), Never>) { self.connection = connection; self.done = done }
        var elapsedMs: Double { Double(DispatchTime.now().uptimeNanoseconds - start.uptimeNanoseconds) / 1e6 }
        func finish(_ ms: Double, _ resolved: NWEndpoint?) {
            lock.lock(); let first = !finished; finished = true; lock.unlock()
            guard first else { return }
            connection.cancel(); done.resume(returning: (ms, resolved))
        }
    }

    private func add(_ ms: Double) {
        samples.append(ms)
        if samples.count > Self.windowSamples { samples.removeFirst(samples.count - Self.windowSamples) }
        guard samples.count >= 16 else { return }
        let share = Double(samples.filter { $0 > Self.slowMs }.count) / Double(samples.count)
        slowShare = share
        let verdict = Self.verdict(share: share, was: networkUnstable)
        guard verdict != networkUnstable else { return }
        networkUnstable = verdict
        let sorted = samples.sorted()
        SportsDiagnostics.write(String(format: "tvlink network to \"%@\": %@ (%.0f%% of handshakes over %.0f ms, median %.0f ms, worst %.0f ms)",
                                       tvName, verdict ? "drops out" : "steady", share * 100, Self.slowMs, sorted[sorted.count / 2], sorted.last ?? 0))
        let session = SportsSession.shared
        if session.active { session.command("tvNetwork", value: verdict ? 1 : 0) } else { HubSession.shared.sendTVNetwork(unstable: verdict) }
        updateTip()
    }

    /// Unstable from 15 % slow handshakes, steady again under 5 % (in between, the verdict stays).
    nonisolated static func verdict(share: Double, was: Bool?) -> Bool {
        if share >= unstableShare { return true }
        if share <= steadyShare { return false }
        return was ?? false
    }

    private func stopNetworkCheck() {
        browser?.cancel(); browser = nil
        probe?.cancel(); probe = nil
        samples = []; networkUnstable = nil; slowShare = 0
    }

    // MARK: The tip

    /// The cause that holds the picture back, most fixable first: the TV's Wi-Fi, a warm phone, a TV that cannot take 60, a slow TV.
    nonisolated static func cause(level: String, reason: String, kind: String, networkUnstable: Bool?) -> Tip.Cause? {
        if networkUnstable == true { return .network }
        if reason == "thermal" { return .warm }
        guard kind == "airplay" else { return nil }
        if level == "steady30" { return .thirty }
        if level == "lean" { return .slowTV }
        return nil
    }

    nonisolated static func tip(for cause: Tip.Cause) -> Tip {
        switch cause {
        case .network:
            return Tip(cause: cause, title: "Your TV's Wi-Fi keeps dropping out",
                       detail: "That makes any AirPlay picture skip. A network cable from the TV to your router fixes it; moving the router closer or putting the TV on the router's 5 GHz network helps.")
        case .warm:
            return Tip(cause: cause, title: "Your phone is warm",
                       detail: "The TV picture is a little lighter until it cools, to stay at 60 fps.")
        case .thirty:
            return Tip(cause: cause, title: "This TV can't keep up with 60 fps over AirPlay",
                       detail: "The game runs at a steady 30 on it. An Apple TV or a USB-C to HDMI cable plays at 60.")
        case .slowTV:
            return Tip(cause: cause, title: "This TV is slow to take AirPlay",
                       detail: "The game draws a lighter picture to keep 60 fps. An Apple TV or a USB-C to HDMI cable gives the sharpest picture.")
        }
    }

    private func updateTip() {
        guard connected, let cause = Self.cause(level: level, reason: reason, kind: kind, networkUnstable: networkUnstable) else { return }
        if tip?.cause == cause { return }
        let key = "\(tvName)|\(cause.rawValue)"
        var shown = UserDefaults.standard.dictionary(forKey: Self.tipKey) as? [String: Double] ?? [:]
        let now = Date().timeIntervalSince1970
        guard now - (shown[key] ?? 0) > Self.tipQuiet else { return }
        shown[key] = now; UserDefaults.standard.set(shown, forKey: Self.tipKey)
        tip = Self.tip(for: cause)
        SportsDiagnostics.write("tvlink tip: \(cause.rawValue)")
        tipHide?.cancel()
        tipHide = Task { [weak self] in
            try? await Task.sleep(for: .seconds(12))
            guard !Task.isCancelled else { return }
            self?.tip = nil
        }
    }

    func hideTip() { tipHide?.cancel(); tip = nil }
}

/// The tip card at the top of the phone (SportsHome), over the controller or the menu.
struct TVLinkTipBanner: View {
    let tip: TVLinkMonitor.Tip
    var body: some View {
        Button { TVLinkMonitor.shared.hideTip() } label: {
            MapStatusCard(skin: .current, title: tip.title, detail: tip.detail) {
                Image(systemName: tip.cause == .warm ? "thermometer.medium" : tip.cause == .network ? "wifi.exclamationmark" : "tv")
                    .font(.system(size: 15, weight: .bold))
            }
        }
        .buttonStyle(.plain)
        .accessibilityHint("Dismisses the tip")
        .accessibilityIdentifier("tvlink-tip-\(tip.cause.rawValue)")
    }
}
