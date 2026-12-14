using System;
using UnityEngine;

namespace ForceUpdateKit
{
    /// <summary>Opens the store page of this app.</summary>
    public static class StoreOpener
    {
        public static string PlayStoreMarketUrl
        {
            get { return "market://details?id=" + Application.identifier; }
        }

        public static string PlayStoreWebUrl
        {
            get { return "https://play.google.com/store/apps/details?id=" + Application.identifier; }
        }

        /// <summary>The URL the update button opens first on the current platform.</summary>
        public static string GetStoreUrl(ForceUpdateConfig config, ForceUpdateSettings settings)
        {
            if (ForceUpdateConfig.IsIosPlatform)
            {
                return FirstNonEmpty(config != null ? config.StoreUrlIos : null, settings.iosStoreUrl);
            }

            return FirstNonEmpty(config != null ? config.StoreUrlAndroid : null, settings.androidStoreUrl, PlayStoreMarketUrl);
        }

        public static void Open(ForceUpdateConfig config, ForceUpdateSettings settings)
        {
            string url = GetStoreUrl(config, settings);
            ForceUpdateChecker.Log(settings, "Opening store: " + url);

            if (string.IsNullOrEmpty(url))
            {
                Debug.LogWarning("[ForceUpdate] No store URL is configured for this platform.");
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (url.StartsWith("market://", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryOpenMarket(url))
                {
                    Application.OpenURL(PlayStoreWebUrl);
                }

                return;
            }
#elif UNITY_EDITOR
            if (url.StartsWith("market://", StringComparison.OrdinalIgnoreCase))
            {
                // The Editor cannot open market:// links.
                url = PlayStoreWebUrl;
            }
#endif
            Application.OpenURL(url);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Application.OpenURL does not report a missing Play Store, so the intent is started by hand.
        private static bool TryOpenMarket(string url)
        {
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", url))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW", uri))
                {
                    const int FlagActivityNewTask = 0x10000000;
                    intent.Call<AndroidJavaObject>("addFlags", FlagActivityNewTask).Dispose();
                    activity.Call("startActivity", intent);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.Log("[ForceUpdate] market:// could not be opened, using the web link. " + ex.Message);
                return false;
            }
        }
#endif

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            return null;
        }
    }
}
