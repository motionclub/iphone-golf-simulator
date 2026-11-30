import Foundation
import UIKit
import CryptoKit
import MetricKit

/// The app's analytics: every event goes to the local diagnostics log, and, when `Telemetry.appID` is set and the player has
/// not turned sharing off (`analytics.share`), to TelemetryDeck (anonymous; no name, Game Center ID, camera or voice ever leaves
/// the phone). The player is a random ID made on this phone, hashed before it is sent.
enum Analytics {
    @MainActor private static let installedElapsed = max(0, Date().timeIntervalSince1970 - OnboardingStore().installedAt)
    @MainActor private static let began = ProcessInfo.processInfo.systemUptime
    @MainActor static var secondsSinceInstall: Double { installedElapsed + max(0, ProcessInfo.processInfo.systemUptime - began) }
    @MainActor static func track(_ name: String, _ props: [String: String] = [:]) {
        let time = secondsSinceInstall
        func escaped(_ value: String) -> String { value.addingPercentEncoding(withAllowedCharacters: .alphanumerics) ?? "" }
        let fields = props.sorted { $0.key < $1.key }.map { "\(escaped($0.key))=\(escaped($0.value))" }.joined(separator: " ")
        let line = "analytics \(name) t=\(String(format: "%.3f", time))\(fields.isEmpty ? "" : " " + fields)"
        SportsDiagnostics.write(line)
        #if DEBUG
        events = Array((events + [line]).suffix(200))
        #endif
        Telemetry.shared.send(name, props)
    }
    /// Something went wrong (TelemetryDeck's Errors view). `id`: a short stable name; `category`: thrown-exception, user-input
    /// or app-state; `message`: shown with it (trimmed, never personal data).
    @MainActor static func error(_ id: String, category: String = "app-state", message: String = "", _ props: [String: String] = [:]) {
        var p = props
        p["TelemetryDeck.Error.id"] = id
        p["TelemetryDeck.Error.category"] = category
        if !message.isEmpty { p["TelemetryDeck.Error.message"] = String(message.prefix(200)) }
        track("TelemetryDeck.Error.occurred", p)
    }
    /// A menu screen changed (TelemetryDeck's navigation views).
    @MainActor static func screen(_ to: String) {
        guard !to.isEmpty, to != lastScreen else { return }
        let from = lastScreen ?? ""
        lastScreen = to
        track("TelemetryDeck.Navigation.pathChanged", ["TelemetryDeck.Navigation.schemaVersion": "1",
              "TelemetryDeck.Navigation.identifier": "\(from) -> \(to)",
              "TelemetryDeck.Navigation.sourcePath": from, "TelemetryDeck.Navigation.destinationPath": to])
    }
    @MainActor private static var lastScreen: String?
    /// Sessions, crash reports and sending: once, at launch.
    @MainActor static func start() { Telemetry.shared.start() }
    /// The player's choice (Settings): share anonymous usage data. On by default.
    @MainActor static var sharing: Bool {
        get { UserDefaults.standard.object(forKey: "analytics.share") as? Bool ?? true }
        set { UserDefaults.standard.set(newValue, forKey: "analytics.share"); if !newValue { Telemetry.shared.discardQueue() } }
    }
    #if DEBUG
    @MainActor private(set) static var events: [String] = []
    @MainActor static func clearEvents() { events = [] }
    #endif
}

/// TelemetryDeck over its Ingest API v2 (no SDK: nothing added to the Xcode projects). Events are queued, kept on disk until
/// sent, and sent in batches every 30 s, at 25 queued, and when the app goes to the background.
@MainActor final class Telemetry {
    static let shared = Telemetry()
    /// TelemetryDeck → Apps → this app → App ID. Empty: nothing is sent (events still go to the local log).
    static let appID = ""
    /// TelemetryDeck → the organisation's namespace, if the dashboard shows one. Empty: the plain v2 endpoint.
    static let namespace = ""
    /// Supabase (the live dashboard's table, public.motionsports_events): the project's URL and its publishable key, which
    /// may only add rows to that table (no reads). Empty: not sent there.
    static let supabaseURL = "https://nbzoipxipqpeivqsfflh.supabase.co"
    static let supabaseKey = "sb_publishable_Ou_I1adqYFB7WnX-i3-GWw_E3ycQDSX"
    /// Extra salt for the player hash (any fixed string; changing it makes every player look new).
    private static let salt = "motionsports-analytics-v1"
    private static let sessionTimeout: TimeInterval = 5 * 60

    private let defaults = UserDefaults.standard
    private var queue: [[String: Any]] = []
    private var sessionID = UUID().uuidString
    private var sessionBegan = Date()
    private var backgroundAt: Date?
    private var started = false
    private var sending = false
    private var timer: Timer?
    private lazy var base: [String: String] = Self.baseParameters()
    private lazy var user: String = {
        let id: String
        if let saved = defaults.string(forKey: "analytics.clientUser") { id = saved }
        else { id = UUID().uuidString; defaults.set(id, forKey: "analytics.clientUser"); newInstall = true }
        return SHA256.hash(data: Data((id + Self.salt).utf8)).map { String(format: "%02x", $0) }.joined()
    }()
    private var newInstall = false
    private let metrics = CrashReports()

    private var currentAppID: String {
        #if DEBUG
        if let testAppID { return testAppID }
        #endif
        return Self.appID
    }
    private var toTelemetryDeck: Bool { !currentAppID.isEmpty }
    private var toSupabase: Bool {
        #if DEBUG
        if testAppID != nil { return false }
        #endif
        return !Self.supabaseURL.isEmpty && !Self.supabaseKey.isEmpty
    }
    private var enabled: Bool { (toTelemetryDeck || toSupabase) && Analytics.sharing && !ProcessInfo.processInfo.arguments.contains("--no-analytics") }
    #if DEBUG
    /// Tests: an app ID that queues events but never sends them.
    var testAppID: String?
    var queued: [[String: Any]] { queue }
    #endif
    private static var queueURL: URL {
        FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0].appendingPathComponent("analytics-queue.json")
    }

    func start() {
        guard !started else { return }; started = true
        if let data = try? Data(contentsOf: Self.queueURL), let saved = try? JSONSerialization.jsonObject(with: data) as? [[String: Any]] { queue = saved }
        _ = user
        if newInstall { send("TelemetryDeck.Acquisition.newInstallDetected") }
        beginSession()
        MXMetricManager.shared.add(metrics)
        let center = NotificationCenter.default
        center.addObserver(forName: UIApplication.didEnterBackgroundNotification, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated { Telemetry.shared.wentToBackground() }
        }
        center.addObserver(forName: UIApplication.willEnterForegroundNotification, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated { Telemetry.shared.cameToForeground() }
        }
        center.addObserver(forName: ProcessInfo.thermalStateDidChangeNotification, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated {
                let state = ProcessInfo.processInfo.thermalState
                guard state == .serious || state == .critical else { return }
                Analytics.track("thermal_state", ["state": state == .critical ? "critical" : "serious", "in_match": String(SportsSession.shared.active),
                                                  "sport": SportsSession.shared.active ? SportsSession.shared.sport : ""])
            }
        }
        let t = Timer(timeInterval: 30, repeats: true) { _ in MainActor.assumeIsolated { Telemetry.shared.flush() } }
        timer = t; RunLoop.main.add(t, forMode: .common)
    }

    func send(_ type: String, _ props: [String: String] = [:]) {
        guard enabled else { return }
        var payload = base
        payload["session_seconds"] = String(Int(Date().timeIntervalSince(sessionBegan)))
        payload["tv_connected"] = String(UIScreen.screens.count > 1)
        for (k, v) in props { payload[k] = v }
        var event: [String: Any] = ["appID": currentAppID, "clientUser": user, "sessionID": sessionID, "type": type,
                                    "payload": payload, "isTestMode": Self.testMode ? "true" : "false"]
        if let seconds = props["seconds"].flatMap(Double.init) { event["floatValue"] = seconds }
        queue.append(event)
        if queue.count > 500 { queue.removeFirst(queue.count - 500) }
        if queue.count >= 25 { flush() }
    }

    func discardQueue() { queue.removeAll(); try? FileManager.default.removeItem(at: Self.queueURL) }

    private func beginSession() {
        sessionID = UUID().uuidString; sessionBegan = Date()
        send("TelemetryDeck.Session.started")
        // the player's settings, once a session (after launch, when the session's state is loaded)
        DispatchQueue.main.async { MainActor.assumeIsolated { Analytics.track("settings", SportsSession.shared.analyticsSettings()) } }
    }
    private func wentToBackground() {
        backgroundAt = Date()
        SportsSession.shared.pausePlayTime()
        Analytics.track("app_background", ["seconds": String(Int(Date().timeIntervalSince(sessionBegan)))])
        save()
        let task = BackgroundTask()
        task.id = UIApplication.shared.beginBackgroundTask(withName: "analytics") { task.end() }
        flush { task.end() }
    }
    private func cameToForeground() {
        if let away = backgroundAt, Date().timeIntervalSince(away) > Self.sessionTimeout { beginSession() }
        else { Analytics.track("app_foreground") }
        backgroundAt = nil
        SportsSession.shared.resumePlayTime()
    }
    private func save() {
        if queue.isEmpty { try? FileManager.default.removeItem(at: Self.queueURL); return }
        if let data = try? JSONSerialization.data(withJSONObject: queue) { try? data.write(to: Self.queueURL, options: .atomic) }
    }

    func flush(_ done: (@MainActor @Sendable () -> Void)? = nil) {
        #if DEBUG
        if testAppID != nil { done?(); return }
        #endif
        guard enabled, !sending, !queue.isEmpty else { save(); done?(); return }
        let batch = Array(queue.prefix(100))
        let count = batch.count
        // TelemetryDeck: best effort beside Supabase (which decides what leaves the queue); alone, it decides.
        if toTelemetryDeck, let body = try? JSONSerialization.data(withJSONObject: batch) {
            let path = Self.namespace.isEmpty ? "v2/" : "v2/namespace/\(Self.namespace)/"
            let request = Self.post("https://nom.telemetrydeck.com/\(path)", body: body, headers: [:])
            if !toSupabase {
                sending = true
                URLSession.shared.dataTask(with: request) { _, response, error in
                    let code = (response as? HTTPURLResponse)?.statusCode ?? 0, failure = error?.localizedDescription
                    Task { @MainActor in Telemetry.shared.sent(count, code: code, failure: failure); done?() }
                }.resume()
                return
            }
            URLSession.shared.dataTask(with: request).resume()
        }
        let rows: [[String: Any]] = batch.map { event in
            let payload = event["payload"] as? [String: String] ?? [:]
            var row: [String: Any] = ["client_user": event["clientUser"] as? String ?? "", "session_id": event["sessionID"] as? String ?? "",
                                      "type": event["type"] as? String ?? "", "test_mode": (event["isTestMode"] as? String) == "true",
                                      "app_version": payload["TelemetryDeck.AppInfo.versionAndBuildNumber"] ?? ""]
            // (the device fields once per row, without TelemetryDeck's long prefixes)
            var short: [String: String] = [:]
            for (k, v) in payload { short[k.hasPrefix("TelemetryDeck.") ? String(k.split(separator: ".").last ?? "") : k] = v }
            if let value = event["floatValue"] { short["floatValue"] = "\(value)" }
            row["payload"] = short
            return row
        }
        guard let body = try? JSONSerialization.data(withJSONObject: rows) else { queue.removeFirst(count); done?(); return }
        let request = Self.post("\(Self.supabaseURL)/rest/v1/motionsports_events", body: body,
                                headers: ["apikey": Self.supabaseKey, "Authorization": "Bearer \(Self.supabaseKey)", "Prefer": "return=minimal"])
        sending = true
        URLSession.shared.dataTask(with: request) { _, response, error in
            let code = (response as? HTTPURLResponse)?.statusCode ?? 0, failure = error?.localizedDescription
            Task { @MainActor in Telemetry.shared.sent(count, code: code, failure: failure); done?() }
        }.resume()
    }
    private static func post(_ url: String, body: Data, headers: [String: String]) -> URLRequest {
        var request = URLRequest(url: URL(string: url)!)
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        for (k, v) in headers { request.setValue(v, forHTTPHeaderField: k) }
        request.httpBody = body
        request.timeoutInterval = 20
        return request
    }
    private func sent(_ count: Int, code: Int, failure: String?) {
        sending = false
        // 2xx: delivered. 4xx (bad request): would never go through, so drop it rather than retry forever.
        if (200..<500).contains(code) {
            queue.removeFirst(min(count, queue.count))
            if !(200..<300).contains(code) { SportsDiagnostics.write("analytics: analytics server refused a batch (HTTP \(code))") }
        } else {
            SportsDiagnostics.write("analytics: send failed (\(failure ?? "HTTP \(code)")); \(queue.count) kept")
        }
        save()
    }

    private static var testMode: Bool {
        #if DEBUG
        return true
        #else
        #if targetEnvironment(simulator)
        return true
        #else
        return false
        #endif
        #endif
    }
    private static var isTestFlight: Bool { Bundle.main.appStoreReceiptURL?.lastPathComponent == "sandboxReceipt" }
    private static func baseParameters() -> [String: String] {
        let info = Bundle.main.infoDictionary ?? [:]
        let version = info["CFBundleShortVersionString"] as? String ?? "?"
        let build = info["CFBundleVersion"] as? String ?? "?"
        var system = utsname(); uname(&system)
        let model = withUnsafeBytes(of: &system.machine) { String(decoding: $0.prefix { $0 != 0 }, as: UTF8.self) }
        let os = ProcessInfo.processInfo.operatingSystemVersion
        let screen = UIScreen.main.nativeBounds.size
        #if targetEnvironment(simulator)
        let simulator = true
        #else
        let simulator = false
        #endif
        #if DEBUG
        let debug = true
        #else
        let debug = false
        #endif
        return [
            "TelemetryDeck.AppInfo.version": version,
            "TelemetryDeck.AppInfo.buildNumber": build,
            "TelemetryDeck.AppInfo.versionAndBuildNumber": "\(version) (build \(build))",
            "TelemetryDeck.Device.modelName": model,
            "TelemetryDeck.Device.operatingSystem": "iOS",
            "TelemetryDeck.Device.platform": "iOS",
            "TelemetryDeck.Device.systemVersion": "iOS \(os.majorVersion).\(os.minorVersion).\(os.patchVersion)",
            "TelemetryDeck.Device.systemMajorVersion": "iOS \(os.majorVersion)",
            "TelemetryDeck.Device.systemMajorMinorVersion": "iOS \(os.majorVersion).\(os.minorVersion)",
            "TelemetryDeck.Device.screenResolutionWidth": String(Int(screen.width)),
            "TelemetryDeck.Device.screenResolutionHeight": String(Int(screen.height)),
            "TelemetryDeck.Device.timeZone": TimeZone.current.identifier,
            "TelemetryDeck.RunContext.isSimulator": String(simulator),
            "TelemetryDeck.RunContext.isDebug": String(debug),
            "TelemetryDeck.RunContext.isTestFlight": String(isTestFlight && !debug),
            "TelemetryDeck.RunContext.isAppStore": String(!isTestFlight && !debug && !simulator),
            "TelemetryDeck.RunContext.language": Locale.preferredLanguages.first ?? "",
            "TelemetryDeck.RunContext.locale": Locale.current.identifier,
            "TelemetryDeck.UserPreference.language": Locale.current.language.languageCode?.identifier ?? "",
            "TelemetryDeck.UserPreference.region": Locale.current.region?.identifier ?? "",
            "TelemetryDeck.SDK.name": "MotionSportsTelemetry",
        ]
    }
}

/// How smoothly a match draws: frames counted on the main thread (Unity draws there) from the end of loading to the end of the
/// match, with hitches (a frame over 50 ms) and the hottest the phone got. Time in the background is left out.
@MainActor final class FrameMeter: NSObject {
    static let shared = FrameMeter()
    private var link: CADisplayLink?
    private var frames = 0, hitches = 0
    private var last: CFTimeInterval = 0, active: CFTimeInterval = 0
    private var hottest = ProcessInfo.ThermalState.nominal
    func start() {
        link?.invalidate()
        frames = 0; hitches = 0; last = 0; active = 0; hottest = ProcessInfo.processInfo.thermalState
        let l = CADisplayLink(target: self, selector: #selector(tick(_:)))
        l.add(to: .main, forMode: .common); link = l
    }
    @objc private func tick(_ l: CADisplayLink) {
        let t = l.timestamp
        if last > 0 {
            let dt = t - last
            if dt < 1 { active += dt; frames += 1; if dt > 0.05 { hitches += 1 } }   // (a gap over 1 s is the background)
        }
        last = t
        let state = ProcessInfo.processInfo.thermalState
        if state.rawValue > hottest.rawValue { hottest = state }
    }
    /// The match's numbers, or nil when it never drew long enough to say.
    func stop() -> [String: String]? {
        guard let l = link else { return nil }
        l.invalidate(); link = nil
        guard active > 5 else { return nil }
        let names: [ProcessInfo.ThermalState: String] = [.nominal: "nominal", .fair: "fair", .serious: "serious", .critical: "critical"]
        return ["avg_fps": String(format: "%.1f", Double(frames) / active), "hitches_per_min": String(format: "%.1f", Double(hitches) / active * 60),
                "measured_seconds": String(Int(active)), "thermal_max": names[hottest] ?? "unknown"]
    }
}

/// A background-time grant that ends once, whichever comes first: the send finishing or iOS's deadline.
private final class BackgroundTask: @unchecked Sendable {
    var id = UIBackgroundTaskIdentifier.invalid
    private let lock = NSLock()
    func end() {
        lock.lock(); let current = id; id = .invalid; lock.unlock()
        if current != .invalid { DispatchQueue.main.async { UIApplication.shared.endBackgroundTask(current) } }
    }
}

/// MetricKit's crash and hang reports (delivered the launch after they happen): one event each, with the crash's kind.
private final class CrashReports: NSObject, MXMetricManagerSubscriber {
    func didReceive(_ payloads: [MXDiagnosticPayload]) {
        var found: [[String: String]] = []
        for payload in payloads {
            for crash in payload.crashDiagnostics ?? [] {
                found.append(["kind": "crash", "exception": crash.exceptionType.map { "\($0)" } ?? "", "signal": crash.signal.map { "\($0)" } ?? "",
                              "termination": String((crash.terminationReason ?? "").prefix(120)),
                              "version": crash.applicationVersion])
            }
            for hang in payload.hangDiagnostics ?? [] {
                found.append(["kind": "hang", "seconds": String(format: "%.1f", hang.hangDuration.converted(to: .seconds).value), "version": hang.applicationVersion])
            }
            for disk in payload.diskWriteExceptionDiagnostics ?? [] { found.append(["kind": "disk_writes", "version": disk.applicationVersion]) }
        }
        guard !found.isEmpty else { return }
        Task { @MainActor in
            for props in found {
                Analytics.error("app_\(props["kind"] ?? "crash")", category: "thrown-exception", message: props["termination"] ?? "", props)
            }
        }
    }
    func didReceive(_ payloads: [MXMetricPayload]) {
        // daily performance: launch time, memory peak, hang rate (Xcode Organizer shows the full picture)
        var found: [[String: String]] = []
        for payload in payloads {
            var p: [String: String] = ["version": payload.latestApplicationVersion]
            if let peak = payload.memoryMetrics?.peakMemoryUsage { p["peak_memory_mb"] = String(Int(peak.converted(to: .megabytes).value)) }
            if let exits = payload.applicationExitMetrics?.backgroundExitData {
                p["background_memory_kills"] = String(exits.cumulativeMemoryResourceLimitExitCount)
            }
            if let exits = payload.applicationExitMetrics?.foregroundExitData {
                p["foreground_memory_kills"] = String(exits.cumulativeMemoryResourceLimitExitCount)
                p["foreground_crashes"] = String(exits.cumulativeBadAccessExitCount + exits.cumulativeAbnormalExitCount + exits.cumulativeIllegalInstructionExitCount)
            }
            found.append(p)
        }
        Task { @MainActor in for p in found { Analytics.track("daily_metrics", p) } }
    }
}
