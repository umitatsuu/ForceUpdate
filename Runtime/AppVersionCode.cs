using System;
using System.Globalization;
using UnityEngine;

namespace ForceUpdateKit
{
    /// <summary>Reads the installed build's version code (Android versionCode / iOS CFBundleVersion).</summary>
    public static class AppVersionCode
    {
        /// <summary>The installed version code, or -1 when it cannot be read.</summary>
        public static long Get()
        {
            try
            {
                return Read();
            }
            catch (Exception ex)
            {
                Debug.Log("[ForceUpdate] Could not read the version code: " + ex.Message);
                return -1;
            }
        }

#if UNITY_EDITOR
        private static long Read()
        {
#if UNITY_IOS
            return ParseBuildNumber(UnityEditor.PlayerSettings.iOS.buildNumber);
#else
            return UnityEditor.PlayerSettings.Android.bundleVersionCode;
#endif
        }
#elif UNITY_ANDROID
        private static long Read()
        {
            using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var packageManager = activity.Call<AndroidJavaObject>("getPackageManager"))
            {
                string packageName = activity.Call<string>("getPackageName");
                using (var info = packageManager.Call<AndroidJavaObject>("getPackageInfo", packageName, 0))
                using (var buildVersion = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    int sdk = buildVersion.GetStatic<int>("SDK_INT");
                    return sdk >= 28 ? info.Call<long>("getLongVersionCode") : info.Get<int>("versionCode");
                }
            }
        }
#elif UNITY_IOS
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern string _ForceUpdate_GetBuildNumber();

        private static long Read()
        {
            return ParseBuildNumber(_ForceUpdate_GetBuildNumber());
        }
#else
        private static long Read()
        {
            return -1;
        }
#endif

        /// <summary>Accepts "12"; anything that is not a whole number counts as unknown.</summary>
        internal static long ParseBuildNumber(string text)
        {
            if (!string.IsNullOrWhiteSpace(text) &&
                long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
            {
                return value;
            }

            return -1;
        }
    }
}
