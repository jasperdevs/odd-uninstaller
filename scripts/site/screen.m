// For mac.sh, on a Mac that nobody uses. It gives that Mac a screen with fine pixels, as those of GitHub have none, and lies
// behind all windows in one dark grey, so that no glass has a color. It goes on until it is stopped.
//
// What makes the screen is not in Apple's documents. If a macOS does not have it any more, the pictures are only less sharp.
#import <AppKit/AppKit.h>

@interface CGVirtualDisplayDescriptor : NSObject
@property(retain) dispatch_queue_t queue;
@property(retain) NSString *name;
@property unsigned int maxPixelsHigh, maxPixelsWide, productID, vendorID, serialNum;
@property CGSize sizeInMillimeters;
@property(copy) void (^terminationHandler)(id, id);
@end
@interface CGVirtualDisplayMode : NSObject
- (instancetype)initWithWidth:(unsigned int)width height:(unsigned int)height refreshRate:(double)rate;
@end
@interface CGVirtualDisplaySettings : NSObject
@property(retain) NSArray *modes;
@property unsigned int hiDPI;
@end
@interface CGVirtualDisplay : NSObject
- (instancetype)initWithDescriptor:(CGVirtualDisplayDescriptor *)descriptor;
- (BOOL)applySettings:(CGVirtualDisplaySettings *)settings;
@property(readonly) unsigned int displayID;
@end

static CGVirtualDisplay *screen;

static void makeScreen(void) {
    Class descriptors = NSClassFromString(@"CGVirtualDisplayDescriptor");
    if (!descriptors) { puts("There is no virtual screen in this macOS."); return; }
    CGVirtualDisplayDescriptor *what = [descriptors new];
    what.queue = dispatch_get_main_queue();
    what.name = @"Pictures";
    what.maxPixelsWide = 2880;
    what.maxPixelsHigh = 1800;
    what.sizeInMillimeters = CGSizeMake(331, 207);
    what.productID = 0x1234;
    what.vendorID = 0x3456;
    what.serialNum = 1;
    screen = [[NSClassFromString(@"CGVirtualDisplay") alloc] initWithDescriptor:what];
    CGVirtualDisplaySettings *settings = [NSClassFromString(@"CGVirtualDisplaySettings") new];
    settings.hiDPI = 1;
    settings.modes = @[[[NSClassFromString(@"CGVirtualDisplayMode") alloc] initWithWidth:1440 height:900 refreshRate:60]];
    printf("virtual screen %u, %s\n", screen.displayID, [screen applySettings:settings] ? "ready" : "refused");
    // The first screen is where new windows open.
    CGDisplayConfigRef change;
    CGBeginDisplayConfiguration(&change);
    CGConfigureDisplayOrigin(change, screen.displayID, 0, 0);
    uint32_t count = 0;
    CGDirectDisplayID all[8];
    CGGetActiveDisplayList(8, all, &count);
    for (uint32_t i = 0; i < count; i++)
        if (all[i] != screen.displayID) CGConfigureDisplayOrigin(change, all[i], 1440, 0);
    printf("placed: %d\n", CGCompleteDisplayConfiguration(change, kCGConfigureForSession));
}

int main(void) {
    @autoreleasepool {
        setbuf(stdout, NULL);
        [NSApplication sharedApplication].activationPolicy = NSApplicationActivationPolicyAccessory;
        makeScreen();
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 3 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
            for (NSScreen *one in NSScreen.screens) {
                printf("%s, %.0f x %.0f, %.0f pixels per point\n", one.localizedName.UTF8String, one.frame.size.width, one.frame.size.height, one.backingScaleFactor);
                NSWindow *ground = [[NSWindow alloc] initWithContentRect:one.frame styleMask:NSWindowStyleMaskBorderless backing:NSBackingStoreBuffered defer:NO];
                ground.releasedWhenClosed = NO;
                ground.backgroundColor = [NSColor colorWithSRGBRed:0x26 / 255.0 green:0x27 / 255.0 blue:0x2B / 255.0 alpha:1];
                ground.level = -1;
                [ground setFrame:one.frame display:YES];
                [ground orderFrontRegardless];
            }
        });
        [NSApp run];
    }
}
