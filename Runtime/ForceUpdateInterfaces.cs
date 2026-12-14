using System;
using System.Collections;

namespace ForceUpdateKit
{
    /// <summary>
    /// Where the force-update JSON comes from. Implement this to plug in your own remote config,
    /// then assign it to <see cref="ForceUpdateChecker.ConfigSource"/> in the first scene's Awake or Start.
    /// </summary>
    public interface IForceUpdateConfigSource
    {
        /// <summary>
        /// Gets the raw config text and passes it to <paramref name="onDone"/> on the main thread.
        /// Pass null or empty when there is no config; the player is then let in.
        /// </summary>
        void Fetch(ForceUpdateSettings settings, Action<string> onDone);
    }

    /// <summary>Config source backed by a delegate, for one-line integrations.</summary>
    public sealed class DelegateConfigSource : IForceUpdateConfigSource
    {
        private readonly Func<string> _getJson;

        public DelegateConfigSource(Func<string> getJson)
        {
            _getJson = getJson;
        }

        public void Fetch(ForceUpdateSettings settings, Action<string> onDone)
        {
            onDone(_getJson != null ? _getJson() : null);
        }
    }

    /// <summary>Optional store-native update flow (Google Play In-App Update).</summary>
    public interface IInAppUpdateProvider
    {
        /// <summary>
        /// Starts the immediate update flow. With <paramref name="resumeOnly"/> it only continues an
        /// update that is already in progress. <paramref name="onDone"/> gets false when the flow
        /// did not start or the player backed out.
        /// </summary>
        IEnumerator StartImmediateUpdate(bool resumeOnly, Action<bool> onDone);
    }
}
