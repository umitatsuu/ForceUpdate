using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ForceUpdateKit
{
    /// <summary>
    /// The blocking popup in ForceUpdateScene. It has no close button and does not react to the
    /// back key, so the only way forward is the store. Once the app is blocked it survives the
    /// game's scene changes and stays on top.
    /// </summary>
    public sealed class ForceUpdatePopup : MonoBehaviour
    {
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _message;
        [SerializeField] private TMP_Text _buttonLabel;
        [SerializeField] private TMP_Text _versionLabel;
        [SerializeField] private Button _updateButton;
        [SerializeField] private RectTransform _card;

        private ForceUpdateSettings _settings;
        private ForceUpdateConfig _config;
        private GameObject _ownEventSystem;
        private bool _blockingApplied;
        private bool _inAppUpdateRunning;
        private bool _started;

        private bool _pausedGame;
        private float _previousTimeScale;
        private bool _previousAudioPause;

        private void Awake()
        {
            _settings = ForceUpdateSettings.Load();
            ApplyTexts();

            if (_updateButton != null)
            {
                _updateButton.onClick.AddListener(OnUpdateClicked);
            }
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            RefreshEventSystem();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void Start()
        {
            _started = true;
            ApplyBlockingIfNeeded();

            if (_card != null)
            {
                StartCoroutine(PopIn());
            }

            TryInAppUpdate(false);
        }

        private void LateUpdate()
        {
            ApplyBlockingIfNeeded();

            // The game may reset these on its own scene loads; keep it frozen while blocked.
            if (_pausedGame)
            {
                if (Time.timeScale != 0f)
                {
                    Time.timeScale = 0f;
                }

                if (!AudioListener.pause)
                {
                    AudioListener.pause = true;
                }
            }
        }

        private void OnDestroy()
        {
            // Only reached when the app quits or Play mode ends in the Editor.
            if (_pausedGame)
            {
                Time.timeScale = _previousTimeScale;
                AudioListener.pause = _previousAudioPause;
                _pausedGame = false;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            // Back from the store or from the Play update screen: stay blocked, and pick up an
            // immediate update that was interrupted.
            if (!paused && _started)
            {
                TryInAppUpdate(true);
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RefreshEventSystem();
        }

        private void ApplyBlockingIfNeeded()
        {
            if (_blockingApplied || !ForceUpdateChecker.IsBlocking)
            {
                return;
            }

            _blockingApplied = true;
            _config = ForceUpdateChecker.Config;
            ApplyTexts();

            // Outlive the game's scene changes instead of fighting them.
            transform.SetParent(null, false);
            DontDestroyOnLoad(gameObject);

            if (_settings.pauseGameWhileBlocked)
            {
                _previousTimeScale = Time.timeScale;
                _previousAudioPause = AudioListener.pause;
                _pausedGame = true;
                Time.timeScale = 0f;
                AudioListener.pause = true;
            }

            if (_started)
            {
                TryInAppUpdate(false);
            }
        }

        private void ApplyTexts()
        {
            SetText(_title, Pick(_config != null ? _config.Title : null, _settings.defaultTitle));
            SetText(_message, Pick(_config != null ? _config.Message : null, _settings.defaultMessage));
            SetText(_buttonLabel, Pick(_config != null ? _config.ButtonText : null, _settings.defaultButtonText));

            if (_versionLabel != null)
            {
                long code = ForceUpdateChecker.InstalledVersionCode >= 0
                    ? ForceUpdateChecker.InstalledVersionCode
                    : AppVersionCode.Get();
                _versionLabel.gameObject.SetActive(_settings.showVersionLabel);
                SetText(_versionLabel, "v" + Application.version + " (" + code + ")");
            }
        }

        private static void SetText(TMP_Text label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }

        private static string Pick(string preferred, string fallback)
        {
            return string.IsNullOrWhiteSpace(preferred) ? fallback : preferred;
        }

        private void OnUpdateClicked()
        {
            StoreOpener.Open(_config, _settings);
        }

        private void TryInAppUpdate(bool resumeOnly)
        {
            var provider = ForceUpdateChecker.InAppUpdateProvider;
            if (provider == null || !_settings.tryPlayInAppUpdate || _inAppUpdateRunning || !ForceUpdateChecker.IsBlocking)
            {
                return;
            }

            _inAppUpdateRunning = true;
            StartCoroutine(provider.StartImmediateUpdate(resumeOnly, started =>
            {
                _inAppUpdateRunning = false;
                ForceUpdateChecker.Log(_settings, "In-app update " + (started ? "finished" : "not started or cancelled") +
                                                  (resumeOnly ? " (resume)" : ""));
            }));
        }

        private IEnumerator PopIn()
        {
            const float duration = 0.22f;
            float time = 0f;
            while (time < duration)
            {
                time += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(time / duration);
                float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                _card.localScale = Vector3.one * Mathf.LerpUnclamped(0.86f, 1f, eased);
                yield return null;
            }

            _card.localScale = Vector3.one;
        }

        // The popup brings its own EventSystem only while the game has none, so there are never two.
        private void RefreshEventSystem()
        {
            bool otherExists = false;
            foreach (var system in FindAll<EventSystem>())
            {
                if (system != null && system.gameObject != _ownEventSystem && system.isActiveAndEnabled)
                {
                    otherExists = true;
                    break;
                }
            }

            if (otherExists)
            {
                if (_ownEventSystem != null)
                {
                    _ownEventSystem.SetActive(false);
                }

                return;
            }

            if (_ownEventSystem == null)
            {
                _ownEventSystem = new GameObject("EventSystem", typeof(EventSystem));
                _ownEventSystem.transform.SetParent(transform, false);
                AddInputModule(_ownEventSystem);
            }

            _ownEventSystem.SetActive(true);
        }

        private static void AddInputModule(GameObject target)
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            var moduleType = System.Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (moduleType != null)
            {
                target.AddComponent(moduleType);
                return;
            }
#endif
            target.AddComponent<StandaloneInputModule>();
        }

        internal static T[] FindAll<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return FindObjectsOfType<T>();
#endif
        }
    }
}
