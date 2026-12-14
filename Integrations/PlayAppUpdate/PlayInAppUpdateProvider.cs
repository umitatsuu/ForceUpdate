using System;
using System.Collections;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using Google.Play.AppUpdate;
#endif

namespace ForceUpdateKit.Integrations
{
    /// <summary>
    /// Google Play In-App Update, IMMEDIATE flow. Compiled only when the
    /// FORCE_UPDATE_PLAY_APPUPDATE scripting define is set.
    /// </summary>
    public sealed class PlayInAppUpdateProvider : IInAppUpdateProvider
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            ForceUpdateChecker.RegisterInAppUpdateProvider(new PlayInAppUpdateProvider());
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private AppUpdateManager _manager;

        public IEnumerator StartImmediateUpdate(bool resumeOnly, Action<bool> onDone)
        {
            AppUpdateRequest request = null;
            bool failed = false;

            // The Play plugin throws when the app was not installed from Google Play.
            IEnumerator flow = Flow(resumeOnly, r => request = r);
            while (true)
            {
                object current;
                try
                {
                    if (!flow.MoveNext())
                    {
                        break;
                    }

                    current = flow.Current;
                }
                catch (Exception ex)
                {
                    Debug.Log("[ForceUpdate] Play in-app update is not available: " + ex.Message);
                    failed = true;
                    break;
                }

                yield return current;
            }

            onDone(!failed && request != null && request.Error == AppUpdateErrorCode.NoError &&
                   request.Status != AppUpdateStatus.Canceled && request.Status != AppUpdateStatus.Failed);
        }

        private IEnumerator Flow(bool resumeOnly, Action<AppUpdateRequest> onRequest)
        {
            if (_manager == null)
            {
                _manager = new AppUpdateManager();
            }

            var infoOperation = _manager.GetAppUpdateInfo();
            yield return infoOperation;

            if (!infoOperation.IsSuccessful)
            {
                Debug.Log("[ForceUpdate] Play update info failed: " + infoOperation.Error);
                yield break;
            }

            AppUpdateInfo info = infoOperation.GetResult();
            AppUpdateOptions options = AppUpdateOptions.ImmediateAppUpdateOptions();

            bool inProgress = info.UpdateAvailability == UpdateAvailability.DeveloperTriggeredUpdateInProgress;
            bool available = info.UpdateAvailability == UpdateAvailability.UpdateAvailable && info.IsUpdateTypeAllowed(options);

            if (resumeOnly ? !inProgress : !(inProgress || available))
            {
                yield break;
            }

            AppUpdateRequest request = _manager.StartUpdate(info, options);
            onRequest(request);
            yield return request;
        }
#else
        public IEnumerator StartImmediateUpdate(bool resumeOnly, Action<bool> onDone)
        {
            onDone(false);
            yield break;
        }
#endif
    }
}
