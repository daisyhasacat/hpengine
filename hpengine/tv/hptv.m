// hptv: the game on an Apple TV (nxnative's libnxtv, dm/tvlib/nxtv.h), a small library for hpengine/TvStream.cs.
//
// SDL's GPU API gives out no Metal objects, so the frame is taken where SDL hands it to the window: its command buffer's
// presentDrawable: comes after the frame's commands and before the commit, which is where the copy for the TV belongs.
// While a TV has the game the window is transparent, its layer has the TV's size and nothing is presented on the Mac.
#import <AppKit/AppKit.h>
#import <Metal/Metal.h>
#import <QuartzCore/QuartzCore.h>
#import <objc/runtime.h>
#include <stdatomic.h>
#include "nxtv.h"

static NSWindow *g_window;
static CAMetalLayer *g_layer;
static _Atomic int g_on;
static CGSize g_size, g_window_size;   // the TV's picture; what SDL last asked for, for the Mac's own
static BOOL g_sync = YES;

@interface HpTvLayer : CAMetalLayer   // SDL's layer becomes one (object_setClass): no instance variables
@end
@implementation HpTvLayer
- (void)setDrawableSize:(CGSize)s { g_window_size = s; [super setDrawableSize:g_on ? g_size : s]; }
- (void)setDisplaySyncEnabled:(BOOL)on { g_sync = on; [super setDisplaySyncEnabled:g_on ? NO : on]; }
- (void)tvChanged { [super setDrawableSize:g_on ? g_size : g_window_size]; [super setDisplaySyncEnabled:g_on ? NO : g_sync]; }
@end

static void (*g_present)(id, SEL, id<MTLDrawable>);
static void present(id<MTLCommandBuffer> cb, SEL s, id<MTLDrawable> d) {
    if (!g_on || ![d conformsToProtocol:@protocol(CAMetalDrawable)] || ((id<CAMetalDrawable>)d).layer != g_layer) { g_present(cb, s, d); return; }
    nxtv_frame((__bridge void *)cb, (__bridge void *)((id<CAMetalDrawable>)d).texture);
    [cb addCompletedHandler:^(id<MTLCommandBuffer> c) { (void)c; (void)d; }];   // not presented: the layer must not reuse it before the GPU is done
}

static CAMetalLayer *metal_layer(NSView *v) {
    if ([v.layer isKindOfClass:CAMetalLayer.class]) return (CAMetalLayer *)v.layer;
    for (NSView *c in v.subviews) { CAMetalLayer *l = metal_layer(c); if (l) return l; }
    return nil;
}

static void take_size(void) { int w, h; if (nxtv_size(&w, &h) && w > 0 && h > 0) g_size = CGSizeMake(w, h); }
static void watching(void *user, int on) {   // main thread
    (void)user;
    if (on) take_size();
    g_on = on && g_size.width > 0 && nxtv_hide_window((__bridge void *)g_window, 1);
    if (!g_on) nxtv_hide_window((__bridge void *)g_window, 0);
    [(HpTvLayer *)g_layer tvChanged];
}

// Main thread, after SDL claimed the window for its GPU device. 0: no streaming (the reason is on stderr)
int hptv_start(void *ns_window, const char *game) {
    g_window = (__bridge NSWindow *)ns_window;
    g_layer = metal_layer(g_window.contentView);
    if (!g_layer || !g_layer.device) { fprintf(stderr, "[TV] the window has no Metal layer\n"); return 0; }
    g_window_size = g_layer.drawableSize; g_sync = g_layer.displaySyncEnabled;
    g_layer.framebufferOnly = NO;   // the copy reads the drawable
    object_setClass(g_layer, HpTvLayer.class);
    Method m = class_getInstanceMethod([[[g_layer.device newCommandQueue] commandBuffer] class], @selector(presentDrawable:));
    if (!m) { fprintf(stderr, "[TV] Metal's command buffer has no presentDrawable:\n"); return 0; }
    g_present = (void (*)(id, SEL, id<MTLDrawable>))method_setImplementation(m, (IMP)present);
    nxtv_config c = { .game = game, .watching = watching };
    return nxtv_start(&c);
}
// Main thread: until a TV has the game, at most so long
void hptv_wait(double seconds) {
    NSDate *end = [NSDate dateWithTimeIntervalSinceNow:seconds];
    while (!g_on && end.timeIntervalSinceNow > 0) [NSRunLoop.mainRunLoop runUntilDate:[NSDate dateWithTimeIntervalSinceNow:0.02]];
}
void hptv_stop(void) { nxtv_stop(); }
// 1 while a TV has the game: the picture's size (it may change with the TV). Main thread
int hptv_on(int *w, int *h) {
    if (!g_on) return 0;
    CGSize was = g_size; take_size();
    if (!CGSizeEqualToSize(was, g_size)) [(HpTvLayer *)g_layer tvChanged];
    *w = (int)g_size.width; *h = (int)g_size.height;
    return 1;
}
void hptv_pace(void) { nxtv_pace(); }
int hptv_audio(const float *stereo, int frames, int rate) { return nxtv_audio(stereo, frames, rate); }
int hptv_pad(nxtv_pad *p) {   // the first controller at the TV
    for (int i = 0; i < NXTV_PADS; i++) { nxtv_get_pad(i, p); if (p->connected) return 1; }
    return 0;
}
