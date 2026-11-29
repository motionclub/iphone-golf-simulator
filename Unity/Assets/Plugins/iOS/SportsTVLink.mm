// The TV link (2026-11-26, "the game is insanely laggy AirPlaying to the LG, perfect AirPlaying to the MacBook").
//
// What the phone can see of a TV picture, and the one thing it can do about a TV that takes frames late:
//
// 1. Every TV frame starts with -[CAMetalLayer nextDrawable] on the TV's layer. When AirPlay (or a slow TV, or a Wi-Fi stall on the way)
//    has not let go of the earlier frames, that call blocks: up to a second (CAMetalLayer's timeout). The whole game loop waits with it,
//    the phone controller and the sound included. Each call is timed here (`waits`).
// 2. Each TV drawable gets a presented handler: when the TV screen showed it (`presentedTime`), or 0 when the system threw it away. The
//    intervals between shown frames say how evenly the TV picture moves, whatever the game loop did (`interval buckets`).
// 3. A frame is skipped for the TV, instead of waiting, when the TV still holds all but one of its drawables. This only helps when Unity
//    draws the TV picture into its own buffer first and copies it to the drawable at present: then skipping the present means the
//    drawable is never asked for. Unity does that when the TV's drawing size differs from its screen size (MetalHelper.mm
//    CreateUnityRenderBuffers, `needInterimColor`), which is why TVLink.cs draws every guarded level at a size other than the screen's.
//    At the full level (drawing size = screen size) Unity draws straight into the drawable and nothing here can skip it.
//
// All counters are read and cleared once a window by Unity (`SportsTVLinkRead`). Launch with `-sportsTVLink NO` to switch the whole
// TV link off (no skipping, Unity keeps 1080p60 as before), or `-sportsTVSkip NO` to keep the measuring but never skip.
#import <objc/runtime.h>
#import <objc/message.h>
#import <QuartzCore/QuartzCore.h>
#import <Metal/Metal.h>
#import <AVFoundation/AVFoundation.h>
#import "UnityAppController.h"
#import "Unity/DisplayManager.h"
#include "Unity/UnityRendering.h"
#include <atomic>
#include <os/lock.h>

static __weak CAMetalLayer *tvLayer;
static __weak UIScreen *tvScreen;
static std::atomic<int> inFlight{0}, maxInFlight{0};
static std::atomic<unsigned> acquires{0}, waits8{0}, waits25{0}, maxWaitUs{0}, presented{0}, thrownAway{0}, skipped{0};
static std::atomic<bool> handlersSeen{false};
// shown-frame intervals in ms: <12, 12-20, 20-28, 28-40, 40-70, 70+
static const double bucketEdges[] = { 12, 20, 28, 40, 70 };
static const int bucketCount = 6;
static unsigned buckets[bucketCount];
static double intervalSum; static unsigned intervalCount; static double lastShown;
static os_unfair_lock intervalLock = OS_UNFAIR_LOCK_INIT;
static int consecutiveSkips;
static const int maxConsecutiveSkips = 6;   // a count that went stale (a handler that never fired) holds the TV for at most ~0.1 s

static bool Flag(NSString *key) {
    id value = [NSUserDefaults.standardUserDefaults objectForKey:key];
    return value ? [NSUserDefaults.standardUserDefaults boolForKey:key] : true;
}

static void Shown(id<MTLDrawable> drawable) {
    handlersSeen = true;
    int left = --inFlight; if (left < 0) inFlight = 0;
    CFTimeInterval at = drawable.presentedTime;
    if (at <= 0) { thrownAway++; return; }
    presented++;
    os_unfair_lock_lock(&intervalLock);
    if (lastShown > 0 && at > lastShown) {
        double ms = (at - lastShown) * 1000.0;
        int b = 0; while (b < bucketCount - 1 && ms >= bucketEdges[b]) b++;
        buckets[b]++; intervalSum += ms; intervalCount++;
    }
    lastShown = at;
    os_unfair_lock_unlock(&intervalLock);
}

// Every CAMetalLayer's nextDrawable goes through here; only the TV's is measured (one pointer compare for the phone's).
static id<CAMetalDrawable> (*originalNextDrawable)(id, SEL);
static id<CAMetalDrawable> TVNextDrawable(id layer, SEL selector) {
    if (layer != tvLayer) return originalNextDrawable(layer, selector);
    CFTimeInterval started = CACurrentMediaTime();
    id<CAMetalDrawable> drawable = originalNextDrawable(layer, selector);
    unsigned us = (unsigned)((CACurrentMediaTime() - started) * 1e6);
    acquires++;
    if (us > 8000) waits8++;
    if (us > 25000) waits25++;
    unsigned seen = maxWaitUs.load(); while (us > seen && !maxWaitUs.compare_exchange_weak(seen, us)) {}
    if (drawable) {
        int now = ++inFlight; int top = maxInFlight.load(); while (now > top && !maxInFlight.compare_exchange_weak(top, now)) {}
        [drawable addPresentedHandler:^(id<MTLDrawable> shown) { Shown(shown); }];
    }
    return drawable;
}

static bool ShouldSkip(DisplayConnection *connection) {
    static bool enabled = Flag(@"sportsTVLink") && Flag(@"sportsTVSkip");
    CAMetalLayer *layer = tvLayer;
    if (!enabled || !layer || !handlersSeen) return false;
    UnityDisplaySurfaceBase *base = connection.surface;
    if (!base || base->api != apiMetal) return false;
    UnityDisplaySurfaceMTL *surface = (UnityDisplaySurfaceMTL*)base;
    if (surface->swapchain.layer != layer) return false;
    if (!surface->targetColorRB) return false;           // drawn straight into the drawable: it is already held, skipping saves nothing
    if (surface->swapchain.drawable) return false;       // already acquired this frame
    if (inFlight < (int)layer.maximumDrawableCount - 1 || consecutiveSkips >= maxConsecutiveSkips) { consecutiveSkips = 0; return false; }
    consecutiveSkips++; skipped++;
    return true;
}

static void (*originalPresentTo)(id, SEL, id<MTLCommandBuffer>, BOOL);
static void TVPresentTo(DisplayConnection *connection, SEL selector, id<MTLCommandBuffer> buffer, BOOL mainScreen) {
    if (!mainScreen && ShouldSkip(connection)) return;
    originalPresentTo(connection, selector, buffer, mainScreen);
}

extern "C" void SportsRegisterTVLink() {
    if (!Flag(@"sportsTVLink")) { NSLog(@"[TVLink] off (-sportsTVLink NO)"); return; }
    static dispatch_once_t once; dispatch_once(&once, ^{
        Method next = class_getInstanceMethod(CAMetalLayer.class, @selector(nextDrawable));
        if (next) originalNextDrawable = (id<CAMetalDrawable>(*)(id, SEL))method_setImplementation(next, (IMP)TVNextDrawable);
        Method present = class_getInstanceMethod(DisplayConnection.class, @selector(presentWith:toMainScreen:));
        if (present) originalPresentTo = (void(*)(id, SEL, id<MTLCommandBuffer>, BOOL))method_setImplementation(present, (IMP)TVPresentTo);
        NSLog(@"[TVLink] hooks nextDrawable=%d present=%d", next != nil, present != nil);
    });
}

/// The TV's layer and screen, from SportsPrepareExternalDisplay (every time a TV is set up).
extern "C" void SportsTVLinkAttach(CAMetalLayer *layer, UIScreen *screen) {
    tvLayer = layer; tvScreen = screen;
    inFlight = 0; maxInFlight = 0; handlersSeen = false; consecutiveSkips = 0;
    os_unfair_lock_lock(&intervalLock); lastShown = 0; os_unfair_lock_unlock(&intervalLock);
    NSLog(@"[TVLink] attached layer=%p drawables=%lu max fps=%ld", layer, (unsigned long)layer.maximumDrawableCount, (long)screen.maximumFramesPerSecond);
}

/// One window of counters, then they start again. out: [0] acquires [1] waits > 8 ms [2] waits > 25 ms [3] longest wait ms [4] frames
/// shown [5] frames thrown away [6] frames skipped [7] mean shown interval ms [8..13] shown-interval buckets (<12, 12-20, 20-28,
/// 28-40, 40-70, 70+ ms) [14] handlers seen [15] most drawables in flight [16] TV max fps [17] thermal state (0 nominal .. 3 critical)
/// [18] TV attached. Returns how many were written.
extern "C" int SportsTVLinkRead(float *out, int count) {
    if (!out || count < 19) return 0;
    out[0] = acquires.exchange(0); out[1] = waits8.exchange(0); out[2] = waits25.exchange(0); out[3] = maxWaitUs.exchange(0) / 1000.f;
    out[4] = presented.exchange(0); out[5] = thrownAway.exchange(0); out[6] = skipped.exchange(0);
    os_unfair_lock_lock(&intervalLock);
    out[7] = intervalCount ? (float)(intervalSum / intervalCount) : 0;
    for (int b = 0; b < bucketCount; b++) { out[8 + b] = buckets[b]; buckets[b] = 0; }
    intervalSum = 0; intervalCount = 0;
    os_unfair_lock_unlock(&intervalLock);
    out[14] = handlersSeen ? 1 : 0; out[15] = maxInFlight.exchange(inFlight.load());
    UIScreen *screen = tvScreen;
    out[16] = screen ? screen.maximumFramesPerSecond : 0;
    out[17] = (float)NSProcessInfo.processInfo.thermalState;
    out[18] = tvLayer ? 1 : 0;
    return 19;
}

/// The TV's name as the phone's audio route has it ("[LG] webOS TV UP7070PUD", "Living Room"), and how it is connected
/// (1 AirPlay, 2 cable, 0 unknown). Unity frees the string.
extern "C" const char *SportsTVLinkName(int *kind) {
    AVAudioSessionPortDescription *port = nil;
    for (AVAudioSessionPortDescription *output in AVAudioSession.sharedInstance.currentRoute.outputs) {
        if ([output.portType isEqualToString:AVAudioSessionPortAirPlay]) { port = output; if (kind) *kind = 1; break; }
        if ([output.portType isEqualToString:AVAudioSessionPortHDMI]) { port = output; if (kind) *kind = 2; }
    }
    if (!port && kind) *kind = 0;
    NSString *name = port.portName.length ? port.portName : @"";
    return strdup(name.UTF8String ?: "");
}

extern "C" int SportsTVLinkEnabled() { return Flag(@"sportsTVLink") ? 1 : 0; }

/// A launch argument (`-sportsPhoneClass A14`, `-sportsLoadMs 25`) or an app default as text, "" when unset (PhoneClass.cs). Unity frees it.
extern "C" const char *SportsLaunchString(const char *key) {
    if (!key) return strdup("");
    id value = [NSUserDefaults.standardUserDefaults objectForKey:@(key)];
    NSString *text = [value isKindOfClass:NSString.class] ? value : [value respondsToSelector:@selector(stringValue)] ? [value stringValue] : @"";
    return strdup(text.UTF8String ?: "");
}
