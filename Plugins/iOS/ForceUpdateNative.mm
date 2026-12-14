#import <Foundation/Foundation.h>

// Returns CFBundleVersion (the iOS build number) for ForceUpdateKit.AppVersionCode.
extern "C" const char* _ForceUpdate_GetBuildNumber()
{
    NSString* build = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"CFBundleVersion"];
    const char* utf8 = build ? [build UTF8String] : "";
    return strdup(utf8);
}
