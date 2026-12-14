using System;
using System.Threading.Tasks;
using Firebase;
using Firebase.RemoteConfig;
using UnityEngine;

namespace ForceUpdateKit.Integrations
{
    /// <summary>
    /// Reads the force-update key from Firebase Remote Config without touching the game's own
    /// Remote Config code:
    /// <list type="bullet">
    /// <item>It never sets defaults or config settings, and never fetches or activates the default instance.</item>
    /// <item>In <see cref="FirebaseReadMode.IsolatedInstance"/> mode it fetches through a separate, named
    /// FirebaseApp that has its own cache.</item>
    /// <item>By default it does not initialise Firebase; it waits until the game has done so.</item>
    /// </list>
    /// Compiled only when the FORCE_UPDATE_FIREBASE scripting define is set.
    /// </summary>
    public sealed class FirebaseForceUpdateConfigSource : IForceUpdateConfigSource
    {
        private const int PollMilliseconds = 200;

        /// <summary>How long to keep waiting for the game's Firebase init / fetch.</summary>
        private const float GiveUpSeconds = 120f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            ForceUpdateChecker.RegisterDefaultSource(new FirebaseForceUpdateConfigSource());
        }

        public void Fetch(ForceUpdateSettings settings, Action<string> onDone)
        {
            // Started from the main thread, so every await resumes on the main thread.
            RunAsync(settings, onDone);
        }

        private static async void RunAsync(ForceUpdateSettings settings, Action<string> onDone)
        {
            string result = null;
            try
            {
                FirebaseApp defaultApp = await GetDefaultAppAsync(settings);
                if (defaultApp == null)
                {
                    ForceUpdateChecker.Log(settings, "Firebase is not available");
                }
                else if (settings.firebaseReadMode == FirebaseReadMode.IsolatedInstance)
                {
                    result = await FetchIsolatedAsync(settings, defaultApp);
                }
                else
                {
                    result = await ReadDefaultInstanceAsync(settings, defaultApp);
                }
            }
            catch (Exception ex)
            {
                ForceUpdateChecker.Log(settings, "Firebase config read failed: " + ex.Message);
            }

            if (Application.isPlaying)
            {
                onDone(result);
            }
        }

        private static async Task<FirebaseApp> GetDefaultAppAsync(ForceUpdateSettings settings)
        {
            if (!settings.waitForGameFirebaseInit)
            {
                DependencyStatus status = await FirebaseApp.CheckDependenciesAsync();
                return status == DependencyStatus.Available ? FirebaseApp.DefaultInstance : null;
            }

            // GetInstance only looks the app up; it never creates it. The lookup throws while the
            // game's own dependency check is still running, which simply means "not ready yet".
            float giveUpAt = Time.realtimeSinceStartup + GiveUpSeconds;
            while (Application.isPlaying && Time.realtimeSinceStartup < giveUpAt)
            {
                try
                {
                    FirebaseApp app = FirebaseApp.GetInstance(FirebaseApp.DefaultName);
                    if (app != null)
                    {
                        return app;
                    }
                }
                catch (Exception)
                {
                    // Not ready yet.
                }

                await Task.Delay(PollMilliseconds);
            }

            return null;
        }

        private static async Task<string> FetchIsolatedAsync(ForceUpdateSettings settings, FirebaseApp defaultApp)
        {
            string appName = string.IsNullOrWhiteSpace(settings.firebaseAppName) ? "force_update" : settings.firebaseAppName.Trim();

            FirebaseApp app = FirebaseApp.GetInstance(appName) ?? FirebaseApp.Create(defaultApp.Options, appName);
            FirebaseRemoteConfig remoteConfig = FirebaseRemoteConfig.GetInstance(app);

            bool fresh = Application.isEditor || Debug.isDebugBuild;
            TimeSpan cache = fresh ? TimeSpan.Zero : TimeSpan.FromSeconds(Mathf.Max(0, settings.fetchIntervalSeconds));

            try
            {
                await remoteConfig.FetchAsync(cache);
                await remoteConfig.ActivateAsync();
            }
            catch (Exception ex)
            {
                // Offline or throttled: fall through and use what this instance activated earlier.
                ForceUpdateChecker.Log(settings, "Fetch failed, using the cached value if any: " + ex.Message);
            }

            ForceUpdateChecker.Log(settings, "Isolated fetch status = " + remoteConfig.Info.LastFetchStatus);
            return ReadValue(remoteConfig, settings.remoteConfigKey);
        }

        private static async Task<string> ReadDefaultInstanceAsync(ForceUpdateSettings settings, FirebaseApp defaultApp)
        {
            FirebaseRemoteConfig remoteConfig = FirebaseRemoteConfig.GetInstance(defaultApp);

            // Give the game time to finish its own fetch for this session, then read what it activated.
            DateTime before = remoteConfig.Info.FetchTime;
            float waitUntil = Time.realtimeSinceStartup + Mathf.Max(1f, settings.fetchTimeoutSeconds - 1f);
            while (Application.isPlaying && Time.realtimeSinceStartup < waitUntil && remoteConfig.Info.FetchTime == before)
            {
                await Task.Delay(PollMilliseconds);
            }

            await Task.Delay(500);
            return ReadValue(remoteConfig, settings.remoteConfigKey);
        }

        private static string ReadValue(FirebaseRemoteConfig remoteConfig, string key)
        {
            ConfigValue value = remoteConfig.GetValue(key);
            return value.Source == ValueSource.StaticValue ? null : value.StringValue;
        }
    }
}
