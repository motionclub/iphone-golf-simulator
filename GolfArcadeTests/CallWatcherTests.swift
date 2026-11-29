import AVFAudio
import XCTest
@testable import GolfArcade

/// 11-26: calls are seen without CallKit (App Review), from the audio session's interruption notices.
final class CallWatcherTests: XCTestCase {
    func testAnInterruptionStartsAndEndsTheCall() {
        XCTAssertEqual(CallWatcher.interruptionBegan([AVAudioSessionInterruptionTypeKey: AVAudioSession.InterruptionType.began.rawValue]), true)
        XCTAssertEqual(CallWatcher.interruptionBegan([AVAudioSessionInterruptionTypeKey: AVAudioSession.InterruptionType.ended.rawValue]), false)
    }

    func testAnUnreadableNoticeChangesNothing() {
        XCTAssertNil(CallWatcher.interruptionBegan(nil))
        XCTAssertNil(CallWatcher.interruptionBegan([AVAudioSessionInterruptionTypeKey: "began"]))
    }
}
