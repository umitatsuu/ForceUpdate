using UnityEngine;
using UnityEngine.SceneManagement;

namespace ForceUpdateKit
{
    /// <summary>
    /// The camera of ForceUpdateScene. It only clears the screen when the scene runs on its own;
    /// next to the game's cameras and audio listener it switches itself off.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class ForceUpdateSceneCamera : MonoBehaviour
    {
        private Camera _camera;
        private AudioListener _listener;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _listener = GetComponent<AudioListener>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneChanged;
            Refresh();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneChanged;
        }

        private void OnSceneChanged(Scene scene, LoadSceneMode mode)
        {
            Refresh();
        }

        private void Refresh()
        {
            bool otherCamera = false;
            foreach (var camera in ForceUpdatePopup.FindAll<Camera>())
            {
                if (camera != _camera && camera.isActiveAndEnabled)
                {
                    otherCamera = true;
                    break;
                }
            }

            _camera.enabled = !otherCamera;

            if (_listener == null)
            {
                return;
            }

            bool otherListener = false;
            foreach (var listener in ForceUpdatePopup.FindAll<AudioListener>())
            {
                if (listener != _listener && listener.isActiveAndEnabled)
                {
                    otherListener = true;
                    break;
                }
            }

            _listener.enabled = !otherListener;
        }
    }
}
