using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace CognitiveShot.Bootstrap
{
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField]
        [FormerlySerializedAs("settings")]
        private BootstrapSettings _settings = new BootstrapSettings();

        private static GameBootstrap _instance;

        private CancellationTokenSource _lifetime;

        private PatchStore _store;

        private UpdateService _updates;

        private SelectedRelease _selected;

        private bool _isReady;

        private bool _isChecking;

        private bool _hasBootFailed;

        private bool _areDetailsExpanded;

        private Text _statusLabel;

        private Button _retryButton;

        private Button _quitButton;

        private Button _retryRejectedButton;

        private Button _detailsButton;

        private Button _continueButton;

        private GameObject _updatePanel;

        private GameObject _bootstrapEvents;

        private string _status = "Starting…";

        public BootstrapSettings Settings => _settings;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            CreateUpdateUI();
            InitializeLifetime();
        }

        private async void Start()
        {
            if (_instance != this)
            {
                return;
            }

            try
            {
                await BootAsync();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                SyncEventSystem();
                _hasBootFailed = true;
                _status = "Unable to enter battle. Restart to recover the previous version.";
                if (_selected != null)
                {
                    try
                    {
                        _store.Reject(_selected);
                    }
                    catch (Exception saveError)
                    {
                        Debug.LogException(saveError);
                    }
                }

                Debug.LogException(exception);
            }
        }

        private void Update()
        {
            if (_updatePanel == null)
            {
                return;
            }

            _updatePanel.SetActive(!_isReady || _updates != null);
            bool isExpanded = !_isReady || _areDetailsExpanded;
            _updatePanel.GetComponent<RectTransform>().sizeDelta = new Vector2(480, isExpanded ? 195 : 68);
            _statusLabel.rectTransform.sizeDelta = new Vector2(456, isExpanded ? 92 : 52);
            _detailsButton.gameObject.SetActive(_isReady && _updates != null);
            _continueButton.gameObject.SetActive(_isReady && isExpanded);
            _retryRejectedButton.gameObject.SetActive(_isReady && isExpanded && _updates != null);
            _retryRejectedButton.interactable = !_isChecking;
            _statusLabel.text = "Package " + _settings.PackageBaseline + (_selected == null ? "" : " · Business " + _selected.Manifest.ContentVersion) + "\n" + _status;
            _retryButton.gameObject.SetActive(_isReady && isExpanded && _updates != null);
            _retryButton.interactable = !_isChecking;
            _quitButton.gameObject.SetActive(_hasBootFailed);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneManager_SceneLoaded;
            Application.quitting -= Application_Quitting;
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            if (_instance == this)
            {
                _instance = null;
            }
        }

        public async Task BootAsync()
        {
            CancellationToken sessionCancellation = _lifetime.Token;
            var loader = new HotUpdateLoader();
            if (_bootstrapEvents != null)
            {
                _bootstrapEvents.SetActive(false);
            }

#if UNITY_EDITOR
            _status = "Starting Editor business…";
            await loader.StartAsync(null, true);
            sessionCancellation.ThrowIfCancellationRequested();
            _isReady = true;
            _status = "Editor business ready";
#else
            string cache = Path.Combine(Application.persistentDataPath, "HotUpdate", _settings.PackageBaseline, _settings.Platform);
            _store = new PatchStore(cache, Path.Combine(Application.streamingAssetsPath, "HotUpdate"), _settings.PackageBaseline, _settings.Platform);
            _selected = _store.Select();
            _store.BeginBoot(_selected);
            _status = "Loading business " + _selected.Manifest.ContentVersion;
            Debug.Log("[HotUpdate] package=" + _settings.PackageBaseline + " content=" + _selected.Manifest.ContentVersion + " manifest=" + _selected.ManifestHash + " root=" + _selected.Root);
            await loader.StartAsync(_selected, false);
            sessionCancellation.ThrowIfCancellationRequested();
            _store.Confirm(_selected);
            _isReady = true;
            _updates = new UpdateService(_settings, _store, cache);
            _status = "Business " + _selected.Manifest.ContentVersion + " _isReady";
            if (_settings.CheckUpdatesAfterReady)
            {
                await CheckForUpdatesAsync();
            }
#endif
        }

        public async Task CheckForUpdatesAsync(bool isExplicitRetry = false)
        {
            if (!_isReady || _updates == null || _isChecking)
            {
                return;
            }

            _isChecking = true;
            try
            {
                _status = "Checking local update server…";
                SelectedRelease staged = await _updates.DownloadAsync(_selected.Manifest.ContentVersion, progress =>
                {
                    _status = "Downloading update " + Mathf.RoundToInt(progress * 100) + "%";
                }, _lifetime.Token, isExplicitRetry);
                _status = staged == null ? "Current version is ready" : "Version " + staged.Manifest.ContentVersion + " downloaded. Restart to apply.";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                _status = "Update unavailable. Current version is ready; retry when the server is available.";
                Debug.LogWarning("[HotUpdate] " + exception);
            }
            finally
            {
                _isChecking = false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private void InitializeLifetime()
        {
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            _lifetime = new CancellationTokenSource();
            _isReady = false;
            _isChecking = false;
            _hasBootFailed = false;
            _areDetailsExpanded = false;
            _store = null;
            _updates = null;
            _selected = null;
            _status = "Starting…";
            SceneManager.sceneLoaded -= SceneManager_SceneLoaded;
            SceneManager.sceneLoaded += SceneManager_SceneLoaded;
            Application.quitting -= Application_Quitting;
            Application.quitting += Application_Quitting;
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResumeEditorWithoutSceneReload()
        {
            GameBootstrap existing = FindFirstObjectByType<GameBootstrap>();
            if (existing == null || existing._lifetime == null)
            {
                return;
            }

            _instance = existing;
            existing.InitializeLifetime();
            existing.Start();
        }

#endif

        private void Application_Quitting()
        {
            _lifetime?.Cancel();
        }

        private async void CheckUpdate()
        {
            await CheckForUpdatesAsync();
        }

        private async void RetryRejectedUpdate()
        {
            await CheckForUpdatesAsync(true);
        }

        private void CreateUpdateUI()
        {
            var canvasObject = new GameObject("Update status", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            _updatePanel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            _updatePanel.transform.SetParent(canvasObject.transform, false);
            RectTransform rectTransform = _updatePanel.GetComponent<RectTransform>();
            rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 1);
            rectTransform.pivot = new Vector2(0, 1);
            rectTransform.anchoredPosition = new Vector2(12, -12);
            rectTransform.sizeDelta = new Vector2(480, 195);
            _updatePanel.GetComponent<Image>().raycastTarget = false;
            _updatePanel.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.1f, 0.96f);
            _statusLabel = AddText(_updatePanel.transform, "Status", new Vector2(12, -8), new Vector2(456, 92));
            _retryButton = AddButton(_updatePanel.transform, "Check updates", new Vector2(12, -105), CheckUpdate);
            _retryRejectedButton = AddButton(_updatePanel.transform, "Retry rejected release", new Vector2(250, -105), RetryRejectedUpdate);
            _continueButton = AddButton(_updatePanel.transform, "Continue playing", new Vector2(12, -149), () => _areDetailsExpanded = false);
            _detailsButton = AddButton(canvasObject.transform, "Updates", Vector2.zero, () => _areDetailsExpanded = !_areDetailsExpanded);
            RectTransform detailsRect = _detailsButton.GetComponent<RectTransform>();
            detailsRect.anchorMin = detailsRect.anchorMax = detailsRect.pivot = new Vector2(1, 1);
            detailsRect.anchoredPosition = new Vector2(-12, -12);
            detailsRect.sizeDelta = new Vector2(120, 36);
            Text detailsLabel = _detailsButton.GetComponentInChildren<Text>();
            detailsLabel.rectTransform.sizeDelta = new Vector2(104, 28);
            _quitButton = AddButton(_updatePanel.transform, "Quit and recover", new Vector2(250, -149), () => Application.Quit());
            if (EventSystem.current == null)
            {
                _bootstrapEvents = new GameObject("Bootstrap EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                _bootstrapEvents.transform.SetParent(transform, false);
            }
        }

        private void SceneManager_SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SyncEventSystem();
        }

        private void SyncEventSystem()
        {
            if (_bootstrapEvents == null)
            {
                return;
            }

            bool hasSceneEvents = false;
            foreach (var events in FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
            {
                if (events.gameObject != _bootstrapEvents && events.isActiveAndEnabled)
                {
                    hasSceneEvents = true;
                }
            }

            _bootstrapEvents.SetActive(!hasSceneEvents);
        }

        private static Text AddText(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(Text));
            gameObject.transform.SetParent(parent, false);
            RectTransform rectTransform = gameObject.GetComponent<RectTransform>();
            rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 1);
            rectTransform.pivot = new Vector2(0, 1);
            rectTransform.anchoredPosition = position;
            rectTransform.sizeDelta = size;
            Text text = gameObject.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 16;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private static Button AddButton(Transform parent, string caption, Vector2 position, UnityAction action)
        {
            var gameObject = new GameObject(caption, typeof(RectTransform), typeof(Image), typeof(Button));
            gameObject.transform.SetParent(parent, false);
            RectTransform rectTransform = gameObject.GetComponent<RectTransform>();
            rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 1);
            rectTransform.pivot = new Vector2(0, 1);
            rectTransform.anchoredPosition = position;
            rectTransform.sizeDelta = new Vector2(220, 36);
            gameObject.GetComponent<Image>().color = new Color(0.2f, 0.24f, 0.3f);
            Text label = AddText(gameObject.transform, "Label", new Vector2(8, -6), new Vector2(204, 28));
            label.alignment = TextAnchor.MiddleCenter;
            label.text = caption;
            Button button = gameObject.GetComponent<Button>();
            button.onClick.AddListener(action);
            return button;
        }
    }
}
