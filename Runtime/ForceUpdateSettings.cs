using UnityEngine;

namespace ForceUpdateKit
{
    /// <summary>How the Firebase integration reads the remote config value.</summary>
    public enum FirebaseReadMode
    {
        /// <summary>
        /// Fetches through a separate, named FirebaseApp. The game's own Remote Config instance
        /// (defaults, fetch, activate, listeners) is never touched.
        /// </summary>
        IsolatedInstance = 0,

        /// <summary>
        /// Only reads the value from the game's default Remote Config instance after the game has
        /// fetched and activated it. Never fetches, activates or sets defaults.
        /// </summary>
        DefaultInstanceReadOnly = 1
    }

    /// <summary>Editor-only switch for testing the flow without touching the real remote config.</summary>
    public enum EditorTestMode
    {
        /// <summary>Use the real config source, same as on a device.</summary>
        RealConfig = 0,

        /// <summary>Always behave as if the installed version is too old.</summary>
        ForceOutdated = 1,

        /// <summary>Use <see cref="ForceUpdateSettings.editorOverrideJson"/> instead of the config source.</summary>
        OverrideJson = 2
    }

    /// <summary>
    /// Project settings of the force-update package. Lives at
    /// <c>Assets/ForceUpdate/Resources/ForceUpdateSettings.asset</c> in the project (created by the editor
    /// tools, also when the package itself is installed under Packages/).
    /// </summary>
    public sealed class ForceUpdateSettings : ScriptableObject
    {
        public const string ResourceName = "ForceUpdateSettings";

        [Header("General")]
        [Tooltip("Master switch. When off the package does nothing.")]
        public bool enabled = true;

        [Tooltip("Run the check by itself when the app starts. Turn off to call ForceUpdateChecker.Check() yourself.")]
        public bool autoCheckOnStartup = true;

        [Tooltip("Scene that shows the blocking popup. Must be in Build Settings. It is loaded additively.")]
        public string sceneName = "ForceUpdateScene";

        [Tooltip("While the popup is up, freeze the game behind it (Time.timeScale = 0) and mute its audio.")]
        public bool pauseGameWhileBlocked = true;

        [Header("Remote config")]
        [Tooltip("Remote config key holding the JSON, e.g. {\"min_version_code\": 5}.")]
        public string remoteConfigKey = "force_update";

        [Tooltip("How the Firebase integration reads the key.")]
        public FirebaseReadMode firebaseReadMode = FirebaseReadMode.IsolatedInstance;

        [Tooltip("Name of the separate FirebaseApp used in IsolatedInstance mode.")]
        public string firebaseAppName = "force_update";

        [Tooltip("On: wait for the game to initialise Firebase and never initialise it from this package " +
                 "(safest, the game's own init is left alone). Off: the package checks the Firebase " +
                 "dependencies itself; only for projects where nothing else starts Firebase.")]
        public bool waitForGameFirebaseInit = true;

        [Tooltip("Seconds the startup check waits for the config before letting the player in. " +
                 "A result that arrives later still blocks an outdated app.")]
        [Min(1f)] public float fetchTimeoutSeconds = 10f;

        [Tooltip("Minimum seconds between two fetches in release builds (IsolatedInstance mode). " +
                 "Editor and development builds always fetch fresh.")]
        [Min(0)] public int fetchIntervalSeconds = 300;

        [Header("Popup texts, English (used when the remote config has none)")]
        public string defaultTitle = "Update required";

        [TextArea(2, 4)]
        public string defaultMessage = "A new version of the game is available. Please update to keep playing.";

        public string defaultButtonText = "Update";

        [Tooltip("Show the installed version in small print under the button.")]
        public bool showVersionLabel = true;

        [Header("Store")]
        [Tooltip("Optional. Empty = market://details?id=<package id>, falling back to the Play Store web page.")]
        public string androidStoreUrl = "";

        [Tooltip("App Store page, e.g. itms-apps://apps.apple.com/app/id1234567890")]
        public string iosStoreUrl = "";

        [Header("Google Play In-App Update (Android)")]
        [Tooltip("Try the Play immediate update flow before the player uses the popup. " +
                 "Needs com.google.play.appupdate and the FORCE_UPDATE_PLAY_APPUPDATE define.")]
        public bool tryPlayInAppUpdate = true;

        [Header("Debug")]
        [Tooltip("Editor only. Has no effect in builds.")]
        public EditorTestMode editorTestMode = EditorTestMode.RealConfig;

        [Tooltip("Editor only. JSON used when Editor Test Mode is OverrideJson. Empty = missing config.")]
        [TextArea(2, 6)]
        public string editorOverrideJson = "{\"min_version_code\": 999999}";

        [Tooltip("Log every step of the check.")]
        public bool verboseLogging = true;

        private static ForceUpdateSettings _cached;

        /// <summary>The settings asset, or built-in defaults when the asset does not exist.</summary>
        public static ForceUpdateSettings Load()
        {
            if (_cached != null)
            {
                return _cached;
            }

            _cached = Resources.Load<ForceUpdateSettings>(ResourceName);
            if (_cached == null)
            {
                _cached = CreateInstance<ForceUpdateSettings>();
                _cached.name = ResourceName + " (defaults)";
            }

            return _cached;
        }

        internal static void ClearCache()
        {
            _cached = null;
        }
    }
}
