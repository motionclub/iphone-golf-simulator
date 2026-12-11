#import "UnityAppController.h"
#import <AVFoundation/AVFoundation.h>
#import "Unity/DisplayManager.h"
#import "Unity/UnityInterface.h"
#import "UnityAppController+Rendering.h"
#include <atomic>

// SportsTVLink.mm: TV frame measuring (log only).
extern "C" void SportsRegisterTVLink();
extern "C" void SportsTVLinkAttach(CAMetalLayer *layer, UIScreen *screen);

// Unity-internal method implemented in its exported DisplayManager.mm.
@interface DisplayManager (SportsSceneRegistration)
- (void)registerScreen:(UIScreen*)screen;
@end

// Unity-internal method implemented in UnityAppController+Rendering.mm.
@interface UnityAppController (SportsRenderingRegistration)
- (void)callbackFramerateChange:(int)targetFPS;
@end

@interface SportsUnityAppController : UnityAppController
- (void)sportsDriveLoopFromScreen:(UIScreen*)screen;
@end

@interface SportsExternalRendererController : UIViewController
@end
@implementation SportsExternalRendererController
// Landscape only while it is on the TV's scene. A TV that went away leaves this controller in a window with no TV scene, where the
// app asks for portrait: "no common orientation" aborted the app at its next snapshot (crash 2026-11-16 20:26, going to the background).
- (UIInterfaceOrientationMask)supportedInterfaceOrientations {
    UIWindowScene *scene = self.view.window.windowScene;
    if (!scene || scene.session.role != UIWindowSceneSessionRoleExternalDisplayNonInteractive) return UIInterfaceOrientationMaskAll;
    return UIInterfaceOrientationMaskLandscape;
}
@end

// Unity creates its secondary UIWindow with a raw subview and no controller.
// Give that same render surface a scene-owned controller before the host hides
// its waiting window. Never move the phone's primary surface to the TV.
// AirPlay compresses and streams whatever mode the TV screen is in, and Unity picks the
// preferred (largest) one: 4K on a 4K Apple TV. Four times the pixels to render, encode, send
// and decode, for a picture the player sits across the room from. Stream at 1080p at most.
static __weak UIScreen *sportsTVScreen;   // the TV screen set up last (SportsPrepareExternalDisplay)
static int sportsTVClockOn;              // the game loop runs on the TV's clock (`-sportsTVClock YES` only)

// 11-30: always 1080 at most (the 11-26 720-line stream for a TV that struggled is gone with the rest of the automatic adaptation).
// 12-10 (user: "lags a lot on the TV", all sports, "choppy / stutters"): the phone's own loop held a steady 60 (perf_probe p99 17 ms)
// while the AirPlay picture stuttered and the link to the TV dropped mid-game, so the frames were lost in the stream, not drawn late.
// Over AirPlay the TV is now streamed at 720 lines, still at 60 fps, every time (not adaptive): less than half the pixels to encode
// and send over Wi-Fi. A cable (HDMI) keeps 1080. `-sportsTVLines 1080` brings the AirPlay stream back to 1080 to compare.
static bool SportsTVOnCable() {
    for (AVAudioSessionPortDescription *output in AVAudioSession.sharedInstance.currentRoute.outputs)
        if ([output.portType isEqualToString:AVAudioSessionPortHDMI]) return true;
    return false;
}
extern "C" int SportsTVStreamLines() {
    NSInteger asked = [NSUserDefaults.standardUserDefaults integerForKey:@"sportsTVLines"];
    if (asked >= 720 && asked <= 1080) return (int)asked;
    return SportsTVOnCable() ? 1080 : 720;
}
static void SportsCapExternalMode(UIScreen *screen) {
    UIScreenMode *best = nil;
    const CGFloat maxH = SportsTVStreamLines(), maxW = maxH * 16 / 9;
    // A screen already set up (the menu moving into a match) keeps its mode.
    if (screen == sportsTVScreen && screen.currentMode.size.height <= maxH) return;
    for (UIScreenMode *mode in screen.availableModes) {
        CGSize size = mode.size;
        if (size.width > maxW || size.height > maxH) continue;
        if (!best || size.width * size.height > best.size.width * best.size.height) best = mode;
    }
    NSLog(@"[SportsDisplay] external stream cap %.0f lines (%@), modes %lu", maxH, SportsTVOnCable() ? @"cable" : @"AirPlay", (unsigned long)screen.availableModes.count);
    if (!best || [screen.currentMode isEqual:best]) return;
    NSLog(@"[SportsDisplay] external mode %@ -> %@", NSStringFromCGSize(screen.currentMode.size), NSStringFromCGSize(best.size));
    screen.currentMode = best;
}

// The TV layer's queue. Latency plan P1 (B4, 10-24) cut it to two drawables, the least Metal allows, to save a refresh of picture
// delay. But the game loop runs on the phone's clock while the TV shows frames on its own: with two drawables, whenever AirPlay takes
// a frame late there is no free surface and the whole game waits for one, a stall the phone's own screen never has (11-22 smoothness
// audit, "it cuts on the TV, phone-only is smooth"). Three, CAMetalLayer's default, absorbs that; the tennis timing check measures the
// TV's delay with it included. Launch with `-sportsTVQueuedFrames 2` to compare on a device.
static void SportsCapExternalQueue(UIView *view) {
    if (![view.layer isKindOfClass:CAMetalLayer.class]) return;
    NSInteger frames = [NSUserDefaults.standardUserDefaults integerForKey:@"sportsTVQueuedFrames"];
    CAMetalLayer *layer = (CAMetalLayer*)view.layer;
    layer.maximumDrawableCount = frames == 2 ? 2 : 3;
    NSLog(@"[SportsDisplay] external queued frames %lu", (unsigned long)layer.maximumDrawableCount);
}

// Scene connection and Unity's UIScreen notification cache can arrive in either order.
// Build the display cache from live scenes, keeping the phone at zero, then initialize
// the exact external screen. Merely calling Display.Activate(1) on a stale cache leaves
// connection.window and connection.view nil and never produces a frame.
extern "C" __attribute__((visibility("default"))) int SportsPrepareExternalDisplay() {
    DisplayManager *manager = [DisplayManager Instance];
    if (!manager) return -1;
    UIWindowScene *externalScene = nil;
    void *screens[8];
    screens[0] = (__bridge void*)manager.mainDisplay.screen;
    int count = 1;
    for (UIScene *candidate in UIApplication.sharedApplication.connectedScenes) {
        if (![candidate isKindOfClass:UIWindowScene.class] ||
            ![candidate.session.role isEqualToString:UIWindowSceneSessionRoleExternalDisplayNonInteractive]) continue;
        UIWindowScene *scene = (UIWindowScene*)candidate;
        if (scene.activationState == UISceneActivationStateUnattached || scene.screen == manager.mainDisplay.screen) continue;
        if (!externalScene) externalScene = scene;
        if (count < 8) { [manager registerScreen:scene.screen]; screens[count++] = (__bridge void*)scene.screen; }
    }
    if (!externalScene) return -1;
    SportsCapExternalMode(externalScene.screen);
    // (what the TV takes: a receiver at 50 or 30 would make the 60 fps loop wait every other frame; the device log says which)
    NSLog(@"[SportsDisplay] external refresh max=%ld fps mode=%@", (long)externalScene.screen.maximumFramesPerSecond, NSStringFromCGSize(externalScene.screen.currentMode.size));
    UnityUpdateDisplayListCache(screens, count);
    UnityActivateScreenForRendering((__bridge void*)externalScene.screen);
    DisplayConnection *connection = manager[externalScene.screen];
    UIWindow *window = connection.window;
    UIView *view = connection.view;
    if (!window || !view || connection == manager.mainDisplay) return -1;
    window.windowScene = externalScene;
    window.frame = externalScene.coordinateSpace.bounds;
    if (!window.rootViewController) {
        SportsExternalRendererController *controller = [SportsExternalRendererController new];
        [view removeFromSuperview];
        controller.view = view;
        window.rootViewController = controller;
    }
    view.frame = window.bounds;
    view.autoresizingMask = UIViewAutoresizingFlexibleWidth | UIViewAutoresizingFlexibleHeight;
    window.hidden = NO;
    [window layoutIfNeeded];
    SportsCapExternalQueue(view);
    if ([view.layer isKindOfClass:CAMetalLayer.class]) SportsTVLinkAttach((CAMetalLayer*)view.layer, externalScene.screen);
    sportsTVScreen = externalScene.screen;
    // Experiment (P1, B4), off unless launched with `-sportsTVClock YES`: pace the game loop by the TV's refresh, not the phone's.
    if ([NSUserDefaults.standardUserDefaults boolForKey:@"sportsTVClock"]) {
        sportsTVClockOn = 1;
        [(SportsUnityAppController*)GetAppController() sportsDriveLoopFromScreen:externalScene.screen];
    }
    NSLog(@"[SportsDisplay] external ready index=1 screen=%@ window=%@ view=%@ scene=%@ bounds=%@", externalScene.screen, window, view, window.windowScene, NSStringFromCGRect(window.bounds));
    return window.windowScene == externalScene && !window.hidden ? 1 : -1;
}

// Unity's default picker accepts any foreground scene, including the TV scene.
// DisplayManager still treats the phone as display 0, so always initialize there.
extern "C" void SportsRegisterPointCapture();
extern "C" id SportsMakePointRenderDelegate(id existing);
@implementation SportsUnityAppController
- (void)preStartUnity { [super preStartUnity]; SportsRegisterPointCapture(); SportsRegisterTVLink(); }
- (void)shouldAttachRenderDelegate {
    [super shouldAttachRenderDelegate];
    self.renderDelegate=SportsMakePointRenderDelegate(self.renderDelegate);
}
- (UIWindowScene*)pickStartupWindowScene:(NSSet<UIScene*>*)scenes {
    for (UIScene *scene in scenes) {
        if ([scene isKindOfClass:UIWindowScene.class] &&
            [scene.session.role isEqualToString:UIWindowSceneSessionRoleApplication]) {
            NSLog(@"[SportsDisplay] Unity primary renderer assigned to phone scene");
            return (UIWindowScene*)scene;
        }
    }
    return nil;
}
- (BOOL)shouldUseMetalDisplayLink { return NO; }

// The game loop is driven by the phone's display link, so frames reach the TV on the phone's clock: up to a frame of
// jitter on top of everything else. This swaps in the TV screen's own link (nil: back to the phone's, as Unity made it),
// and goes back by itself if the TV goes away, so the loop never waits on a screen that is gone.
- (void)sportsDriveLoopFromScreen:(UIScreen*)screen {
    CADisplayLink *link = screen ? [screen displayLinkWithTarget:self selector:@selector(repaintDisplayLink)]
                                 : [CADisplayLink displayLinkWithTarget:self selector:@selector(repaintDisplayLink)];
    if (!link || !_displayLink) return;
    link.paused = _displayLink.paused;
    [_displayLink invalidate];
    _displayLink = link;
    [self callbackFramerateChange:-1];
    [_displayLink addToRunLoop:NSRunLoop.mainRunLoop forMode:NSRunLoopCommonModes];
    NSLog(@"[SportsDisplay] game loop clock: %@", screen ? @"TV" : @"phone");
    static id sceneGone;
    if (sceneGone) { [NSNotificationCenter.defaultCenter removeObserver:sceneGone]; sceneGone = nil; }
    if (!screen) return;
    // Any TV scene going away counts: by then its `screen` may already be gone too.
    __weak SportsUnityAppController *weakSelf = self;
    sceneGone = [NSNotificationCenter.defaultCenter addObserverForName:UISceneDidDisconnectNotification object:nil
        queue:NSOperationQueue.mainQueue usingBlock:^(NSNotification *note) {
            UIScene *scene = note.object;
            if (![scene.session.role isEqualToString:UIWindowSceneSessionRoleExternalDisplayNonInteractive]) return;
            sportsTVClockOn = 0;
            [weakSelf sportsDriveLoopFromScreen:nil];
        }];
}
@end

IMPL_APP_CONTROLLER_SUBCLASS(SportsUnityAppController)
