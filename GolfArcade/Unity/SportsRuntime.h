#import <UIKit/UIKit.h>
#import <CoreVideo/CoreVideo.h>
NS_ASSUME_NONNULL_BEGIN
/// One motion sample, passed to Unity as plain memory. It used to travel as JSON text at
/// 100Hz, which made Unity allocate a string and an object for every sample -- steady
/// garbage that surfaces as periodic collection hitches. Layout must match
/// `NativeSportsSession.Sample` exactly (sequential, natural alignment).
typedef struct SportsSample {
    int32_t version;        // SportsSampleVersion
    int32_t session;        // token from the start message
    double time;
    float target, power, aim;
    int32_t swing, swingStart, swingAbort, flags;
    float handSide, lift, strokeFacing;
    float qx, qy, qz, qw, rx, ry, rz, gx, gy, gz;
    double onsetTime, confirmationTime, abortTime;
} SportsSample;
/// MenuPointer: a pointer-menu sample (target/aim = cursor x/y in -1..1, power > 0 = shown, swing = Select held,
/// swingStart = Select press count). Touch: the same, from a finger on the phone screen (no TV).
/// Flags: tracking valid, tracking degraded, and swing prediction on (the stroke detector confirms strong swings at their
/// peak; Unity may then let a stroke that proves itself strike before its confirmation, TennisRules.ProvenRate).
enum { SportsSampleVersion = 3, SportsSampleValid = 1, SportsSampleDegraded = 2, SportsSamplePrediction = 4, SportsSampleMenuPointer = 8, SportsSampleTouch = 16 };
@interface SportsRuntime : NSObject
+ (instancetype)shared;
- (BOOL)loadInWindow:(UIWindow*)window error:(NSError**)error;
- (BOOL)loadInWindow:(UIWindow*)window controllerReplica:(BOOL)controllerReplica error:(NSError**)error;
- (void)attachToWindow:(UIWindow*)window;
/// Unity's view back in Unity's own window (after it was lent to a phone window: the Plaza on a phone with no TV).
- (void)restoreUnityWindow;
/// Same, only if Unity's view is lent to `window` (a window about to be dropped).
- (void)restoreUnityWindowFrom:(UIWindow*)window;
/// Golf: puts Unity's own phone window (the controller sheet) in front of the app, or hides it again.
- (void)showUnityOnPhone:(BOOL)visible;
- (void)send:(NSString*)json;
- (void)push:(NSString*)json;
- (void)pushSample:(SportsSample)sample;
- (BOOL)pushNetwork:(NSString*)json;
- (nullable NSString*)pollNetwork;
/// Drops the last match's queued network packets (both directions); a sport session's inputs are untouched.
- (void)clearNetwork;
- (BOOL)multiplayerAvailable;
- (nullable NSString*)pollEvent;
- (nullable NSString*)tennisResult;
- (void)clearTennisResult;
- (double)clock;
- (void)pause:(BOOL)paused;
- (void)setForeground:(BOOL)foreground;
/// YES during an online match: the app only covered (inactive: a banner, Control Center, the AirPlay picker) keeps Unity running,
/// so the other phone never hears a connected player whose game has stopped. The background still pauses it.
@property (nonatomic) BOOL keepPlayingWhenInactive;
#if DEBUG
/// Bounded trace for lifecycle regression tests (the same edges forwarded to Unity).
- (NSArray<NSString*>*)debugLifecycleEvents;
#endif

// MARK: TV session recording (Unity-side recorder; this app only starts/stops it and feeds voice).
// All of these are safe no-ops (NO / nothing) when Unity is absent, e.g. on the simulator.
/// YES when Unity is loaded and exports all five SportsCapture* functions.
- (BOOL)captureAvailable;
/// `configJSON`: width, height, fps (30|60), bitrateMbps, gameAudio, voice, mic, display, gainGame, gainVoice, gainMic.
/// YES when recording started; NO when refused (an event with the reason is delivered to the handler).
- (BOOL)startCapture:(NSString*)configJSON;
/// Finalizes asynchronously; a "finished" or "failed" event always follows.
- (void)stopCapture;
- (BOOL)captureActive;
/// Mono float samples; callable from a real-time audio thread. source 0 = remote party voice, 1 = own microphone.
- (void)captureVoice:(const float*)samples frames:(int)frames rate:(int)rate source:(int)source;
/// Receives each capture event as JSON on the main queue. Pass nil to stop receiving.
/// May be set before Unity has loaded; it is registered as soon as the symbols resolve.
- (void)setCaptureHandler:(nullable void (^)(NSString *eventJSON))handler;
/// Sends only Unity's resolved game surface, before the native controller UI is drawn.
- (BOOL)screenCastAvailable;
- (BOOL)startScreenCast:(void (^)(CVPixelBufferRef pixel, double timestamp))handler;
- (void)stopScreenCast;
@end
NS_ASSUME_NONNULL_END
