import Darwin
import Foundation

/// 11-25 (tennis "froze for a good second" between points; the perf probe showed the time was spent outside Unity's player loop,
/// on the main thread it shares with Swift). A watchdog thread pings the main queue every 50 ms; when a ping goes unanswered
/// for 250 ms it interrupts the main thread (SIGUSR2) and records the main thread's call stack, up to three samples per freeze,
/// into SportsDiagnostics.log as "hang ..." lines (symbol + image offset, so a stripped frame can still be looked up in the dSYM).
enum MainHangSampler {
    nonisolated(unsafe) static var mainThread = pthread_self()
    nonisolated(unsafe) static let frames = UnsafeMutablePointer<UnsafeMutableRawPointer?>.allocate(capacity: 64)
    nonisolated(unsafe) static var depth: Int32 = 0
    nonisolated(unsafe) static var started = false
    private static let lock = NSLock()
    nonisolated(unsafe) private static var waiting = false
    nonisolated(unsafe) private static var pingedAt = 0.0

    /// Call once on the main thread.
    static func start() {
        guard !started else { return }
        started = true
        mainThread = pthread_self()
        signal(SIGUSR2) { _ in MainHangSampler.depth = backtrace(MainHangSampler.frames, 64) }
        let thread = Thread { watch() }
        thread.name = "MainHangSampler"; thread.qualityOfService = .userInitiated
        thread.start()
    }

    private static func now() -> Double { ProcessInfo.processInfo.systemUptime }

    private static func watch() {
        var samples = 0, logged = 0
        while true {
            usleep(50_000)
            lock.lock(); let busy = waiting; let since = pingedAt; lock.unlock()
            if !busy {
                if samples > 0 { samples = 0 }
                lock.lock(); waiting = true; pingedAt = now(); lock.unlock()
                let sent = pingedAt
                DispatchQueue.main.async {
                    let held = now() - sent
                    lock.lock(); waiting = false; lock.unlock()
                    if held > 0.25 { SportsDiagnostics.write(String(format: "hang ended %.0fms", held * 1000)) }
                }
                continue
            }
            let held = now() - since
            // samples at ~0.25, ~0.5 and ~0.8 s into one freeze; at most 60 per launch
            guard logged < 60, samples < 3, held > 0.25 + Double(samples) * 0.27 else { continue }
            depth = 0
            pthread_kill(mainThread, SIGUSR2)
            for _ in 0..<20 where depth == 0 { usleep(2_000) }
            samples += 1; logged += 1
            SportsDiagnostics.write(String(format: "hang %.0fms sample %d: ", held * 1000, samples) + describe(Int(depth)))
        }
    }

    private static func describe(_ count: Int) -> String {
        guard count > 2 else { return "(no stack)" }
        var parts: [String] = []
        // frames 0-1 are this handler and the signal trampoline
        for i in 2..<count {
            guard let address = frames[i] else { continue }
            var info = Dl_info()
            if dladdr(address, &info) != 0 {
                let image = info.dli_fname.map { String(cString: $0).split(separator: "/").last.map(String.init) ?? "?" } ?? "?"
                let offset = Int(bitPattern: address) - Int(bitPattern: info.dli_fbase)
                let symbol = info.dli_sname.map { String(cString: $0) } ?? "?"
                parts.append("\(image)+0x\(String(offset, radix: 16)) \(symbol.prefix(90))")
            } else {
                parts.append(String(describing: address))
            }
        }
        return parts.joined(separator: " | ")
    }
}
