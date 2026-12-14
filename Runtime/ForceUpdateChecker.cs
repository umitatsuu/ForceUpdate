using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ForceUpdateKit
{
    public enum ForceUpdateState
    {
        NotChecked = 0,
        Checking = 1,

        /// <summary>The installed version is new enough.</summary>
        UpToDate = 2,

        /// <summary>The installed version is below the minimum; the blocking popup is shown.</summary>
        UpdateRequired = 3,

        /// <summary>No usable answer (disabled, no config, offline, timeout). The player is let in.</summary>
        Skipped = 4
    }

    /// <summary>
    /// Entry point of the package. By default it runs by itself after the first scene has loaded;
    /// nothing in the game has to call it.
    /// </summary>
    public static class ForceUpdateChecker
    {
        private const string LogPrefix = "[ForceUpdate] ";

        /// <summary>Seconds a result may still arrive after the timeout and block an outdated app.</summary>
        private const float LateResultWindowSeconds = 120f;

        /// <summary>Set this to use your own remote config instead of the built-in Firebase reader.</summary>
        public static IForceUpdateConfigSource ConfigSource;

        /// <summary>Set by the Google Play integration. Null when it is not installed.</summary>
        public static IInAppUpdateProvider InAppUpdateProvider { get; private set; }

        public static ForceUpdateState State { get; private set; }

        /// <summary>Why the last check was skipped, for logs and analytics.</summary>
        public static string SkipReason { get; private set; }

        /// <summary>The config that triggered <see cref="ForceUpdateState.UpdateRequired"/>.</summary>
        public static ForceUpdateConfig Config { get; private set; }

        public static long InstalledVersionCode { get; private set; } = -1;

        /// <summary>True once the blocking popup has been requested. It stays true until the app restarts.</summary>
        public static bool IsBlocking { get; private set; }

        /// <summary>
        /// Raised whenever <see cref="State"/> settles. After a timeout it can fire a second time
        /// with <see cref="ForceUpdateState.UpdateRequired"/> when the config arrives late.
        /// </summary>
        public static event Action<ForceUpdateState> StateChanged;

        private static IForceUpdateConfigSource _defaultSource;
        private static readonly List<Action<ForceUpdateState>> Waiters = new List<Action<ForceUpdateState>>();
        private static Runner _runner;
        private static bool _started;

        private sealed class Runner : MonoBehaviour
        {
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            // Keeps the package correct when "Enter Play Mode Options" skips the domain reload.
            State = ForceUpdateState.NotChecked;
            SkipReason = null;
            Config = null;
            InstalledVersionCode = -1;
            IsBlocking = false;
            ConfigSource = null;
            StateChanged = null;
            Waiters.Clear();
            _runner = null;
            _started = false;
            ForceUpdateSettings.ClearCache();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            var settings = ForceUpdateSettings.Load();
            if (settings.enabled && settings.autoCheckOnStartup)
            {
                Check();
            }
        }

        /// <summary>Called by integration assemblies. A source set on <see cref="ConfigSource"/> wins.</summary>
        public static void RegisterDefaultSource(IForceUpdateConfigSource source)
        {
            _defaultSource = source;
        }

        /// <summary>Called by integration assemblies.</summary>
        public static void RegisterInAppUpdateProvider(IInAppUpdateProvider provider)
        {
            InAppUpdateProvider = provider;
        }

        /// <summary>
        /// Starts the check, or joins the one already running. <paramref name="onDone"/> is called
        /// once on the main thread. On <see cref="ForceUpdateState.UpdateRequired"/> the update scene
        /// is loaded by the package; the caller only has to stop its own startup flow.
        /// </summary>
        public static void Check(Action<ForceUpdateState> onDone = null)
        {
            if (_started && State != ForceUpdateState.Checking)
            {
                onDone?.Invoke(State);
                return;
            }

            if (onDone != null)
            {
                Waiters.Add(onDone);
            }

            if (_started)
            {
                return;
            }

            _started = true;
            State = ForceUpdateState.Checking;
            EnsureRunner().StartCoroutine(Run());
        }

        /// <summary>Coroutine helper: <c>yield return ForceUpdateChecker.WaitForCheck();</c></summary>
        public static IEnumerator WaitForCheck()
        {
            bool done = false;
            Check(_ => done = true);
            while (!done)
            {
                yield return null;
            }
        }

        private static Runner EnsureRunner()
        {
            if (_runner == null)
            {
                var go = new GameObject("[ForceUpdate]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _runner = go.AddComponent<Runner>();
            }

            return _runner;
        }

        private static IEnumerator Run()
        {
            // One frame, so the first scene's Awake/Start can still assign ConfigSource.
            yield return null;

            var settings = ForceUpdateSettings.Load();

            if (!settings.enabled)
            {
                Settle(ForceUpdateState.Skipped, "disabled in settings");
                yield break;
            }

            InstalledVersionCode = AppVersionCode.Get();
            if (InstalledVersionCode < 0)
            {
                Settle(ForceUpdateState.Skipped, "installed version code is unknown");
                yield break;
            }

            Log(settings, "Checking. Installed version code = " + InstalledVersionCode);

#if UNITY_EDITOR
            if (settings.editorTestMode == EditorTestMode.ForceOutdated)
            {
                Log(settings, "Editor test mode: ForceOutdated");
                Config = new ForceUpdateConfig { MinVersionCode = InstalledVersionCode + 1 };
                Settle(ForceUpdateState.UpdateRequired, null);
                yield break;
            }

            if (settings.editorTestMode == EditorTestMode.OverrideJson)
            {
                Log(settings, "Editor test mode: OverrideJson");
                Evaluate(settings, settings.editorOverrideJson);
                yield break;
            }
#endif

            var source = ConfigSource ?? _defaultSource;
            if (source == null)
            {
                Settle(ForceUpdateState.Skipped, "no config source (Firebase integration not enabled?)");
                yield break;
            }

            bool done = false;
            string raw = null;
            try
            {
                source.Fetch(settings, json =>
                {
                    raw = json;
                    done = true;
                });
            }
            catch (Exception ex)
            {
                Settle(ForceUpdateState.Skipped, "config source failed: " + ex.Message);
                yield break;
            }

            float deadline = Time.realtimeSinceStartup + Mathf.Max(1f, settings.fetchTimeoutSeconds);
            while (!done && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            if (!done)
            {
                // Let the player in now, but keep listening: an outdated app is still blocked
                // when the answer comes in late.
                Settle(ForceUpdateState.Skipped, "timed out waiting for the config");

                float lateDeadline = Time.realtimeSinceStartup + LateResultWindowSeconds;
                while (!done && Time.realtimeSinceStartup < lateDeadline)
                {
                    yield return null;
                }

                if (!done)
                {
                    yield break;
                }

                Log(settings, "Config arrived after the timeout");
            }

            Evaluate(settings, raw);
        }

        private static void Evaluate(ForceUpdateSettings settings, string raw)
        {
            if (!ForceUpdateConfig.TryParse(raw, out var config, out string error))
            {
                Settle(ForceUpdateState.Skipped, error);
                return;
            }

            if (config.MinVersionCode <= 0)
            {
                Settle(ForceUpdateState.Skipped, "config has no minimum version code");
                return;
            }

            Log(settings, "Minimum version code = " + config.MinVersionCode);

            if (InstalledVersionCode < config.MinVersionCode)
            {
                Config = config;
                Settle(ForceUpdateState.UpdateRequired, null);
            }
            else
            {
                Settle(ForceUpdateState.UpToDate, null);
            }
        }

        private static void Settle(ForceUpdateState state, string skipReason)
        {
            // A late answer may only tighten the result, never undo a block.
            if (State == ForceUpdateState.UpdateRequired)
            {
                return;
            }

            bool changed = State != state;
            State = state;
            SkipReason = skipReason;

            var settings = ForceUpdateSettings.Load();
            switch (state)
            {
                case ForceUpdateState.Skipped:
                    Log(settings, "Skipped, player is let in: " + skipReason);
                    break;
                case ForceUpdateState.UpToDate:
                    Log(settings, "Up to date");
                    break;
                case ForceUpdateState.UpdateRequired:
                    Debug.Log(LogPrefix + "Update required: installed " + InstalledVersionCode +
                              " < minimum " + (Config != null ? Config.MinVersionCode : 0));
                    break;
            }

            if (state == ForceUpdateState.UpdateRequired)
            {
                ShowUpdateScene();
            }

            if (Waiters.Count > 0)
            {
                var waiters = Waiters.ToArray();
                Waiters.Clear();
                foreach (var waiter in waiters)
                {
                    Invoke(waiter, state);
                }
            }

            if (changed && StateChanged != null)
            {
                foreach (var handler in StateChanged.GetInvocationList())
                {
                    Invoke((Action<ForceUpdateState>)handler, state);
                }
            }
        }

        private static void Invoke(Action<ForceUpdateState> callback, ForceUpdateState state)
        {
            try
            {
                callback(state);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        /// <summary>
        /// Shows the blocking popup. The scene is loaded additively so nothing of the game is
        /// destroyed while its own startup code is still running; the popup then keeps itself alive
        /// across the game's scene changes and covers the whole screen.
        /// </summary>
        public static void ShowUpdateScene()
        {
            if (IsBlocking)
            {
                return;
            }

            string sceneName = ForceUpdateSettings.Load().sceneName;
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError(LogPrefix + "Scene '" + sceneName + "' is not in Build Settings, the player is let in. " +
                               "Use Tools > Force Update > Add Scene To Build Settings.");
                return;
            }

            IsBlocking = true;
            if (!SceneManager.GetSceneByName(sceneName).isLoaded)
            {
                SceneManager.LoadScene(sceneName, LoadSceneMode.Additive);
            }
        }

        /// <summary>Logs when verbose logging is on. Used by the integration assemblies too.</summary>
        public static void Log(ForceUpdateSettings settings, string message)
        {
            if (settings == null || settings.verboseLogging)
            {
                Debug.Log(LogPrefix + message);
            }
        }
    }
}
