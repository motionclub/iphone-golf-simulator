#import "SportsPointRecorder.h"
#import "SportsSessionRecorder.h"
#import <objc/runtime.h>
#import "UnityAppController.h"
#import "Unity/DisplayManager.h"
#include "Unity/IUnityInterface.h"
#include "Unity/IUnityGraphics.h"
#include "Unity/IUnityGraphicsMetal.h"
#include "Unity/UnityInterface.h"
#include <atomic>
#include <cmath>

static IUnityGraphicsMetalV2 *pointMetal;
// Unity's render-delegate callback has no display/command-buffer arguments.
// Scope it to DisplayConnection.presentWith: (a Unity class, not an Apple API).
static thread_local __unsafe_unretained DisplayConnection *presentingDisplay;
static thread_local __unsafe_unretained id<MTLCommandBuffer> presentingBuffer;
// One flag per recorder and per present: a frame is captured at most once by each recorder.
static thread_local bool capturedPoint;
static thread_local bool capturedSession;
static thread_local bool capturedCast;
static void (*originalPresent)(id,SEL,id<MTLCommandBuffer>);
static void PointPresent(id connection,SEL selector,id<MTLCommandBuffer> buffer) {
    presentingDisplay=connection; presentingBuffer=buffer; capturedPoint=false; capturedSession=false; capturedCast=false;
    originalPresent(connection,selector,buffer);
    presentingDisplay=nil; presentingBuffer=nil;
}
// Unity 6000.3 presents each display with -presentWith:toMainScreen: (DisplayConnection no longer has -presentWith:, so the hook
// above attached to nothing and both recorders saw 0 frames: "recording is just stuck at 0 seconds", 2026-11-16).
static void (*originalPresentTo)(id,SEL,id<MTLCommandBuffer>,BOOL);
static void PointPresentTo(id connection,SEL selector,id<MTLCommandBuffer> buffer,BOOL mainScreen) {
    presentingDisplay=connection; presentingBuffer=buffer; capturedPoint=false; capturedSession=false; capturedCast=false;
    originalPresentTo(connection,selector,buffer,mainScreen);
    presentingDisplay=nil; presentingBuffer=nil;
}
static void UNITY_INTERFACE_API PointPluginLoad(IUnityInterfaces *interfaces) { pointMetal=interfaces->Get<IUnityGraphicsMetalV2>(); }
static void UNITY_INTERFACE_API PointPluginUnload() { pointMetal=nullptr; }
extern "C" void SportsRegisterPointCapture() {
    UnityRegisterPlugin(PointPluginLoad,PointPluginUnload);
    static dispatch_once_t once; dispatch_once(&once,^{
        Method to=class_getInstanceMethod(DisplayConnection.class,@selector(presentWith:toMainScreen:));
        if(to) originalPresentTo=(void(*)(id,SEL,id<MTLCommandBuffer>,BOOL))method_setImplementation(to,(IMP)PointPresentTo);
        Method method=to ? nil : class_getInstanceMethod(DisplayConnection.class,@selector(presentWith:));
        if(method) originalPresent=(void(*)(id,SEL,id<MTLCommandBuffer>))method_setImplementation(method,(IMP)PointPresent);
        if(!to && !method) NSLog(@"[SessionCapture] no DisplayConnection present method to hook: recording will see no frames");
    });
}

// The companion screen uses the same resolved game surface as the recorders. The
// small, bounded capture queue never waits on the renderer or touches the UIKit UI.
typedef void (^ScreenCastHandler)(CVPixelBufferRef, double);
static ScreenCastHandler screenCastHandler;
static NSObject *ScreenCastLock() {
    static NSObject *lock;
    static dispatch_once_t once;
    dispatch_once(&once, ^{ lock = [NSObject new]; });
    return lock;
}
extern "C" __attribute__((visibility("default"), used)) void SportsSetScreenCast(ScreenCastHandler handler) {
    @synchronized (ScreenCastLock()) { screenCastHandler = [handler copy]; }
}
static ScreenCastHandler CurrentScreenCastHandler() {
    @synchronized (ScreenCastLock()) { return screenCastHandler; }
}
static void CastResolvedFrame(id<MTLTexture> source, id<MTLCommandBuffer> buffer, double now, ScreenCastHandler handler) {
    static double previous = 0;
    static std::atomic<int> pending(0);
    static id<MTLRenderPipelineState> pipeline;
    static CVMetalTextureCacheRef cache;
    static CVPixelBufferPoolRef pool;
    static const size_t width = 1280, height = 720;
    if (!buffer || source.framebufferOnly || source.width < source.height || now - previous < .032 || pending.load() >= 2) return;
    if (!pipeline) {
        NSString *shader = @"#include <metal_stdlib>\nusing namespace metal;\n"
            "struct V { float4 p [[position]]; float2 uv; };"
            "vertex V screenV(uint i [[vertex_id]]) { float2 p=float2((i<<1)&2,i&2);"
            "return {float4(p*float2(2,-2)+float2(-1,1),0,1),p}; }"
            "fragment half4 screenF(V in [[stage_in]], texture2d<half> src [[texture(0)]],"
            "constant float &gamma [[buffer(0)]]) { constexpr sampler s(filter::linear);"
            "half4 c=src.sample(s,in.uv); if(gamma>0) c.rgb=select(c.rgb*12.92h,1.055h*pow(c.rgb,half3(0.416667h))-0.055h,c.rgb>0.0031308h);"
            "return half4(c.rgb,1); }";
        id<MTLLibrary> library = [source.device newLibraryWithSource:shader options:nil error:nullptr];
        if (!library) return;
        MTLRenderPipelineDescriptor *descriptor = [MTLRenderPipelineDescriptor new];
        descriptor.vertexFunction = [library newFunctionWithName:@"screenV"];
        descriptor.fragmentFunction = [library newFunctionWithName:@"screenF"];
        descriptor.colorAttachments[0].pixelFormat = MTLPixelFormatBGRA8Unorm;
        pipeline = [source.device newRenderPipelineStateWithDescriptor:descriptor error:nullptr];
        if (!pipeline) return;
        CVMetalTextureCacheCreate(nil, nil, source.device, nil, &cache);
        NSDictionary *attributes = @{
            (NSString *)kCVPixelBufferWidthKey: @(width), (NSString *)kCVPixelBufferHeightKey: @(height),
            (NSString *)kCVPixelBufferPixelFormatTypeKey: @(kCVPixelFormatType_32BGRA),
            (NSString *)kCVPixelBufferMetalCompatibilityKey: @YES, (NSString *)kCVPixelBufferIOSurfacePropertiesKey: @{}
        };
        CVPixelBufferPoolCreate(nil, nil, (__bridge CFDictionaryRef)attributes, &pool);
    }
    if (!pool || !cache) return;
    CVPixelBufferRef pixel = nil;
    if (CVPixelBufferPoolCreatePixelBuffer(nil, pool, &pixel) != kCVReturnSuccess) return;
    CVMetalTextureRef mapped = nil;
    if (CVMetalTextureCacheCreateTextureFromImage(nil, cache, pixel, nil, MTLPixelFormatBGRA8Unorm,
                                                 width, height, 0, &mapped) != kCVReturnSuccess) {
        CVPixelBufferRelease(pixel);
        return;
    }
    MTLRenderPassDescriptor *pass = [MTLRenderPassDescriptor renderPassDescriptor];
    pass.colorAttachments[0].texture = CVMetalTextureGetTexture(mapped);
    pass.colorAttachments[0].loadAction = MTLLoadActionClear;
    pass.colorAttachments[0].storeAction = MTLStoreActionStore;
    pass.colorAttachments[0].clearColor = MTLClearColorMake(0,0,0,1);
    id<MTLRenderCommandEncoder> encoder = [buffer renderCommandEncoderWithDescriptor:pass];
    if (!encoder) { CFRelease(mapped); CVPixelBufferRelease(pixel); return; }
    double scale = fmin(double(width) / source.width, double(height) / source.height);
    double fitWidth = source.width * scale, fitHeight = source.height * scale;
    [encoder setViewport:(MTLViewport){(width-fitWidth)*.5,(height-fitHeight)*.5,fitWidth,fitHeight,0,1}];
    float gamma = source.pixelFormat == MTLPixelFormatBGRA8Unorm_sRGB || source.pixelFormat == MTLPixelFormatRGBA8Unorm_sRGB;
    [encoder setRenderPipelineState:pipeline];
    [encoder setFragmentTexture:source atIndex:0];
    [encoder setFragmentBytes:&gamma length:sizeof(gamma) atIndex:0];
    [encoder drawPrimitives:MTLPrimitiveTypeTriangle vertexStart:0 vertexCount:3];
    [encoder endEncoding];
    previous = now;
    pending++;
    [buffer addCompletedHandler:^(id<MTLCommandBuffer> result) {
        if (result.status == MTLCommandBufferStatusCompleted && handler == CurrentScreenCastHandler()) handler(pixel, now);
        CFRelease(mapped);
        CVPixelBufferRelease(pixel);
        pending--;
    }];
}

@interface SportsPointRenderDelegate : RenderPluginDelegate
@end
// Same display selection for both recorders: 0 = Unity's main display, otherwise the first non-main display.
static DisplayConnection *SportsConnectionForDisplay(int display) {
    if(display==0) return [DisplayManager Instance].mainDisplay;
    __block DisplayConnection *connection=nil;
    [[DisplayManager Instance] enumerateNonMainDisplaysWithBlock:^(DisplayConnection *candidate) { if(!connection) connection=candidate; }];
    return connection;
}
extern "C" bool SportsCaptureMetalReady() { return pointMetal!=nullptr; }
@implementation SportsPointRenderDelegate
- (void)onFrameResolved {
    SportsPointRecorder *point=SportsPointRecorder.shared;
    SportsSessionRecorder *session=SportsSessionRecorder.shared;
    BOOL wantPoint=!capturedPoint && point.needsFrames, wantSession=!capturedSession && session.needsFrames;
    if (!pointMetal || !presentingDisplay) return;
    ScreenCastHandler cast = CurrentScreenCastHandler();
    BOOL castHere = cast && !capturedCast && presentingDisplay == [DisplayManager Instance].mainDisplay && presentingDisplay.surface;
    if (!wantPoint && !wantSession && !castHere) return;
    BOOL pointHere=NO, sessionHere=NO;
    if(wantPoint) { DisplayConnection *connection=SportsConnectionForDisplay(point.display); pointHere=connection==presentingDisplay && connection.surface; }
    if(wantSession) { DisplayConnection *connection=SportsConnectionForDisplay(session.display); sessionHere=connection==presentingDisplay && connection.surface; }
    if(!pointHere && !sessionHere && !castHere) return;
    UnityDisplaySurfaceMTL *surface=(UnityDisplaySurfaceMTL *)presentingDisplay.surface;
    // Read the resolved Unity color target, including the gameplay HUD, before presentation.
    // The TV target is distinct from UIKit's phone controller window.
    // Unity 6000.3 on iOS renders straight into the drawable (targetColorRB is only a proxy that acquires one on use): asking for
    // the proxy's texture here, inside the present, acquired a drawable and crashed (EXC_BAD_ACCESS in AcquireSwapchainDrawable,
    // 2026-11-16 20:42). Read the drawable this frame was drawn into; no drawable yet, no frame.
    id<MTLTexture> texture=surface->swapchain.drawableTexture;
    if(!texture) return;
    // Encode into Unity's still-open buffer so the capture follows scene/HUD
    // rendering, and completes before Unity presents/reuses the drawable.
    pointMetal->EndCurrentCommandEncoder();
    double now=NSProcessInfo.processInfo.systemUptime;
    if(pointHere) { capturedPoint=true; [point captureTexture:texture commandBuffer:presentingBuffer timestamp:now]; }
    if(sessionHere) { capturedSession=true; [session captureTexture:texture commandBuffer:presentingBuffer timestamp:now]; }
    if(castHere) { capturedCast=true; CastResolvedFrame(texture, presentingBuffer, now, cast); }
}
- (void)willResignActive:(NSNotification *)notification { [SportsPointRecorder.shared setPaused:YES]; }
@end
extern "C" id SportsMakePointRenderDelegate(id existing) {
    id recorder=[SportsPointRenderDelegate new];
    if(!existing) return recorder;
    RenderPluginArrayDelegate *combined=[RenderPluginArrayDelegate new]; combined.delegateArray=@[existing,recorder]; return combined;
}
extern "C" {
void SportsRecorderConfigure(const char *session,int display) {
    [SportsPointRecorder.shared configureSession:session?[NSString stringWithUTF8String:session]:@"" display:display];
    [SportsSessionRecorder.shared gameDisplayChanged:display];   // a running take follows the game to its display
}
void SportsRecorderEnable(bool enabled) { [SportsPointRecorder.shared setEnabled:enabled]; }
void SportsRecorderPause(bool paused) { [SportsPointRecorder.shared setPaused:paused]; }
void SportsRecorderBeginPoint() { [SportsPointRecorder.shared beginPoint]; }
void SportsRecorderEndPoint() { [SportsPointRecorder.shared endPoint]; }
void SportsRecorderSave() { [SportsPointRecorder.shared saveLastPoint]; }
void SportsRecorderAudio(const float *samples,int count,int channels,int rate,double timestamp) {
    @autoreleasepool {
        [SportsPointRecorder.shared captureAudio:samples count:count channels:channels rate:rate timestamp:timestamp];
        // The full-session recorder takes the same game mix; its clock does not depend on these callbacks.
        [SportsSessionRecorder.shared captureGameAudio:samples count:count channels:channels rate:rate];
    }
}
void SportsRecorderStop() { [SportsPointRecorder.shared stop]; }
}
