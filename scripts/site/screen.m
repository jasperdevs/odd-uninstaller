// For mac.sh, on a Mac that nobody uses.
//   screen terminal <file> <script>   writes a profile of Terminal that starts a script
//   screen window <app>               says the number of the front window of an app, and where it is
//   screen ground <color>             gives that Mac a screen with fine pixels, as those of GitHub have none, and lies behind all
//                                     windows in one color, so that no glass has another. That goes on until it is stopped.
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
}

/// The first screen is where new windows open. Some Macs only listen after a while, and some only when the others show the same.
static void placeScreen(int attempt) {
    if (!screen || CGMainDisplayID() == screen.displayID) return;
    CGDisplayConfigRef change;
    CGBeginDisplayConfiguration(&change);
    CGConfigureDisplayOrigin(change, screen.displayID, 0, 0);
    uint32_t count = 0;
    CGDirectDisplayID all[8];
    CGGetActiveDisplayList(8, all, &count);
    for (uint32_t i = 0; i < count; i++)
        if (all[i] != screen.displayID) {
            if (attempt < 3) CGConfigureDisplayOrigin(change, all[i], 1440, 0);
            else CGConfigureDisplayMirrorOfDisplay(change, all[i], screen.displayID);
        }
    printf("placed: %d, %d\n", attempt, CGCompleteDisplayConfiguration(change, kCGConfigureForSession));
}

static NSData *packed(id what) { return [NSKeyedArchiver archivedDataWithRootObject:what requiringSecureCoding:NO error:nil]; }

int main(int count, char **words) {
    @autoreleasepool {
        setbuf(stdout, NULL);
        if (count == 4 && !strcmp(words[1], "terminal")) {
            NSDictionary *profile = @{
                @"name": @"Pictures", @"type": @"Window Settings", @"ProfileCurrentVersion": @2.07, @"CommandString": @(words[3]), @"RunCommandAsShell": @YES,
                @"columnCount": @84, @"rowCount": @25, @"Font": packed([NSFont monospacedSystemFontOfSize:13 weight:NSFontWeightRegular]), @"FontAntialias": @YES,
                @"BackgroundColor": packed([NSColor colorWithSRGBRed:0.118 green:0.118 blue:0.122 alpha:1]), @"TextColor": packed([NSColor colorWithWhite:0.93 alpha:1]), @"TextBoldColor": packed(NSColor.whiteColor),
                @"ShowActiveProcessInTitle": @NO, @"ShowCommandKeyInTitle": @NO, @"ShowDimensionsInTitle": @NO, @"ShowShellCommandInTitle": @NO, @"ShowTTYNameInTitle": @NO, @"ShowWindowSettingsNameInTitle": @NO,
            };
            return ![[NSPropertyListSerialization dataWithPropertyList:profile format:NSPropertyListXMLFormat_v1_0 options:0 error:nil] writeToFile:@(words[2]) atomically:YES];
        }
        if (count == 3 && !strcmp(words[1], "window")) {
            NSArray *all = CFBridgingRelease(CGWindowListCopyWindowInfo(kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, kCGNullWindowID));
            for (NSDictionary *one in all) {
                NSDictionary *at = one[@"kCGWindowBounds"];
                if (![one[@"kCGWindowOwnerName"] isEqual:@(words[2])] || [at[@"Height"] intValue] < 100) continue;
                printf("%d %d,%d,%d,%d\n", [one[@"kCGWindowNumber"] intValue], [at[@"X"] intValue], [at[@"Y"] intValue], [at[@"Width"] intValue], [at[@"Height"] intValue]);
                return 0;
            }
            for (NSDictionary *one in all) fprintf(stderr, "%s %s\n", [one[@"kCGWindowOwnerName"] UTF8String], [[one[@"kCGWindowBounds"] description] UTF8String]);
            return 1;
        }
        unsigned color = count == 3 ? (unsigned)strtoul(words[2], NULL, 16) : 0x26272B;
        [NSApplication sharedApplication].activationPolicy = NSApplicationActivationPolicyAccessory;
        makeScreen();
        for (int i = 0; i < 6; i++)
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, i * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ placeScreen(i); });
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 8 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
            for (NSScreen *one in NSScreen.screens) {
                printf("%s, %.0f x %.0f, %.0f pixels per point\n", one.localizedName.UTF8String, one.frame.size.width, one.frame.size.height, one.backingScaleFactor);
                NSWindow *ground = [[NSWindow alloc] initWithContentRect:one.frame styleMask:NSWindowStyleMaskBorderless backing:NSBackingStoreBuffered defer:NO];
                ground.releasedWhenClosed = NO;
                ground.backgroundColor = [NSColor colorWithSRGBRed:(color >> 16) / 255.0 green:(color >> 8 & 255) / 255.0 blue:(color & 255) / 255.0 alpha:1];
                ground.level = -1;
                [ground setFrame:one.frame display:YES];
                [ground orderFrontRegardless];
            }
        });
        [NSApp run];
    }
}
