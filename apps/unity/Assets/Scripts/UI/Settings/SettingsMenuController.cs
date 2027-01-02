using System;
using System.Collections.Generic;
using TenTides.Audio.Mix;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace TenTides.UI.Settings
{
    public enum SettingsTab
    {
        Controls = 0,
        Graphics = 1,
        Audio = 2,
        Keys = 3,
        Accessibility = 4,
        General = 5
    }

    /// <summary>
    /// Màn hình Cài đặt trong game (UI Toolkit): 6 tab (Điều khiển, Đồ hoạ, Âm thanh, Phím, Trợ năng, Chung = ngôn ngữ),
    /// áp dụng & lưu tức thì, nút Mặc định, đổi phím Input System kèm phát hiện trùng phím,
    /// điều khiển TenTides.mixer qua [SerializeField] AudioMixer và hỗ trợ điều hướng bàn phím/tay cầm.
    /// </summary>
    public sealed class SettingsMenuController : MonoBehaviour
    {
        private sealed class KeyRowUi
        {
            public KeybindEntrySpec Spec;
            public InputAction Action;
            public int KeyboardBindingIndex;
            public int GamepadBindingIndex;
            public VisualElement Row;
            public Label ConflictBadge;
            public Button KeyboardButton;
            public Button GamepadButton;
            public Button ResetButton;
        }

        private sealed class PendingConflictInfo
        {
            public InputAction TargetAction;
            public int TargetBindingIndex;
            public string PreviousPath;
            public string NewPath;
            public List<BindingConflict> Conflicts;
        }

        [Header("UI Toolkit")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private VisualTreeAsset settingsLayout;
        [SerializeField] private PanelSettings panelSettings;
        [SerializeField] private StyleSheet accessibilityStyleSheet;

        [Header("Audio")]
        [SerializeField] private AudioMixer audioMixer;

        private VisualElement _overlay;
        private ScrollView _scrollView;
        private readonly Button[] _tabButtons = new Button[6];
        private readonly VisualElement[] _tabPages = new VisualElement[6];

        // Controls tab
        private Slider _sensSlider;
        private Label _sensVal;
        private Slider _adsSensSlider;
        private Label _adsSensVal;
        private Slider _scopeSensSlider;
        private Label _scopeSensVal;
        private Toggle _invertYToggle;
        private Label _invertYVal;
        private Toggle _toggleAimToggle;
        private Label _toggleAimVal;
        private Slider _fovSlider;
        private Label _fovVal;
        private Slider _smoothingSlider;
        private Label _smoothingVal;
        private Slider _headBobSlider;
        private Label _headBobVal;

        // Graphics tab
        private Button _qLowBtn;
        private Button _qMedBtn;
        private Button _qHighBtn;
        private Button _fsBorderlessBtn;
        private Button _fsExclusiveBtn;
        private Button _fsWindowedBtn;
        private Button _resPrevBtn;
        private Button _resNextBtn;
        private Label _resVal;
        private Toggle _vsyncToggle;
        private Label _vsyncVal;
        private VisualElement _fpsRow;
        private Slider _fpsSlider;
        private Label _fpsVal;
        private VisualElement _renderScaleRow;
        private Slider _renderScaleSlider;
        private Label _renderScaleVal;
        private VisualElement _stpRow;
        private Toggle _stpToggle;
        private Label _stpVal;
        private Toggle _taaToggle;
        private Label _taaVal;
        private readonly FeelSettingsPanel _feelPanel = new FeelSettingsPanel(); // hiệu ứng cảm giác (gun-feel)

        // Audio tab
        private Toggle _mutedToggle;
        private Label _mutedVal;
        private Toggle _tinnitusToggle;
        private Label _tinnitusVal;
        private Slider _masterSlider;
        private Label _masterVal;
        private Slider _sfxSlider;
        private Label _sfxVal;
        private Slider _ambienceSlider;
        private Label _ambienceVal;
        private Toggle _musicEnabledToggle;
        private Label _musicEnabledVal;
        private VisualElement _musicRow;
        private Slider _musicSlider;
        private Label _musicVal;
        private Slider _uiSlider;
        private Label _uiVal;

        // Keys tab
        private VisualElement _conflictBanner;
        private Label _conflictText;
        private Button _conflictSwapBtn;
        private Button _conflictClearBtn;
        private Button _conflictKeepBtn;
        private Button _conflictUndoBtn;
        private Button _keysResetAllBtn;
        private VisualElement _keysList;
        private readonly List<KeyRowUi> _keyRows = new List<KeyRowUi>();

        // Accessibility tab
        private Toggle _colorblindToggle;
        private Label _colorblindVal;
        private Button _cbDeutBtn;
        private Button _cbProtBtn;
        private Button _cbTritBtn;
        private VisualElement _accAllyDot;
        private VisualElement _accEnemyDot;
        private Toggle _captionsToggle;
        private Label _captionsVal;
        private Toggle _soundDirToggle;
        private Label _soundDirVal;
        private Slider _hudFontScaleSlider;
        private Label _hudFontScaleVal;
        private VisualElement _accPreviewBox;
        private Label _accEnemySwatchLabel;
        private Label _accFontPreview;
        private Toggle _noShakeToggle;
        private Label _noShakeVal;
        private Toggle _bloodToggle;
        private Toggle _minimapNorthToggle;
        private Label _minimapNorthVal;
        private readonly Button[] _minimapZoomBtns = new Button[3];
        private Label _bloodVal;
        private Toggle _limbToggle;
        private Label _limbVal;

        // General tab (ngôn ngữ)
        private Button _langViBtn;
        private Button _langEnBtn;

        // Footer & header
        private Button _closeBtn;
        private Button _resetTabBtn;
        private Button _resetAllBtn;
        private Button _doneBtn;

        private readonly List<ResolutionOption> _resolutions = new List<ResolutionOption>();
        private TenTidesInput _input;
        private bool _ownsInput;
        private InputActionRebindingExtensions.RebindingOperation _activeRebind;
        private PendingConflictInfo _pendingConflict;
        private Font _uiFont;
        private PanelSettings _runtimePanelSettings;
        private SettingsTab _activeTab = SettingsTab.Controls;
        private bool _isOpen;
        private bool _isBound;
        private bool _syncingUi;
        private float _nextLobbyBindCheck;
        private float _nextAccessibilitySweep;
        private readonly HashSet<int> _boundLobbyDocIds = new HashSet<int>();

        public bool IsOpen => _isOpen;
        public SettingsTab ActiveTab => _activeTab;
        public bool IsRebinding => _activeRebind != null;
        public AudioMixer Mixer => audioMixer;
        public StyleSheet AccessibilityStyleSheet => accessibilityStyleSheet;

        private void Awake()
        {
            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>();
            }
        }

        private void OnEnable()
        {
            EnsureInput();
            _input.UI.Enable();
            _input.UI.Cancel.performed += OnCancelPerformed;

            SettingsMenuBridge.OpenRequested += HandleOpenRequested;
            SettingsMenuBridge.CloseRequested += HandleCloseRequested;
            GameSettings.Changed += HandleSettingsChanged;
            InputRebindStore.OverridesChanged += HandleOverridesChanged;
            Loc.Changed += SyncLanguageChips;

            EnsureInitialized();
            SyncAllFromSettings(GameSettings.Current);
            ApplyAudioAndAccessibility(GameSettings.Current);
            BindLobbyButtons();
        }

        private void OnDisable()
        {
            CancelActiveRebind();

            if (_input != null)
            {
                _input.UI.Cancel.performed -= OnCancelPerformed;
                _input.UI.Disable();
            }

            SettingsMenuBridge.OpenRequested -= HandleOpenRequested;
            SettingsMenuBridge.CloseRequested -= HandleCloseRequested;
            GameSettings.Changed -= HandleSettingsChanged;
            InputRebindStore.OverridesChanged -= HandleOverridesChanged;
            Loc.Changed -= SyncLanguageChips;
            SettingsMenuBridge.IsOpen = false;
            SettingsMenuBridge.IsRebinding = false;
        }

        private void OnDestroy()
        {
            Loc.Changed -= SyncLanguageChips;
            CancelActiveRebind();

            if (_ownsInput && _input != null)
            {
                _input.UI.Disable();
                if (Application.isPlaying)
                {
                    _input.Dispose();
                }
                else
                {
                    DestroyImmediate(_input.asset);
                }
                _input = null;
                _ownsInput = false;
            }

            if (_runtimePanelSettings != null)
            {
                if (Application.isPlaying) Destroy(_runtimePanelSettings);
                else DestroyImmediate(_runtimePanelSettings);
                _runtimePanelSettings = null;
            }

            if (_uiFont != null)
            {
                if (Application.isPlaying) Destroy(_uiFont);
                else DestroyImmediate(_uiFont);
                _uiFont = null;
            }
        }

        private void Update()
        {
            if (Application.isPlaying && Time.unscaledTime >= _nextLobbyBindCheck)
            {
                _nextLobbyBindCheck = Time.unscaledTime + 0.5f;
                BindLobbyButtons();
            }

            if (Application.isPlaying && Time.unscaledTime >= _nextAccessibilitySweep)
            {
                _nextAccessibilitySweep = Time.unscaledTime + 0.5f;
                ApplyAccessibilityToSceneHuds(GameSettings.Current, scaleFonts: true);
            }

            if (!_isOpen || IsRebinding)
            {
                return;
            }

            HandleTabShortcuts();
            HandleFallbackNavigation();
        }

        public void EnsureInitialized()
        {
            if (_isBound && _overlay != null)
            {
                return;
            }

            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>();
            }

            if (uiDocument == null)
            {
                uiDocument = gameObject.AddComponent<UIDocument>();
            }

            if (uiDocument.panelSettings == null)
            {
                if (panelSettings != null)
                {
                    uiDocument.panelSettings = panelSettings;
                }
                else
                {
                    _runtimePanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                    _runtimePanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                    _runtimePanelSettings.referenceResolution = new Vector2Int(1920, 1080);
                    _runtimePanelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                    _runtimePanelSettings.match = 0.5f;
                    TacticalUi.EnsureTheme(_runtimePanelSettings);
                    uiDocument.panelSettings = _runtimePanelSettings;
                }
            }

            if (uiDocument.visualTreeAsset == null && settingsLayout != null)
            {
                uiDocument.visualTreeAsset = settingsLayout;
            }

            VisualElement root = uiDocument.rootVisualElement;
            if (root == null)
            {
                return;
            }

            if (root.Q<VisualElement>("settings-overlay") == null && settingsLayout != null)
            {
                root.Clear();
                settingsLayout.CloneTree(root);
            }

            if (root.Q<VisualElement>("settings-overlay") != null)
            {
                BindRoot(root, _input);
            }
        }

        /// <summary>Gắn controller vào gốc UXML có sẵn (dùng được trực tiếp trong EditMode test).</summary>
        public void BindRoot(VisualElement root, TenTidesInput inputOverride = null)
        {
            if (root == null)
            {
                return;
            }

            if (inputOverride != null)
            {
                _input = inputOverride;
                _ownsInput = false;
            }
            else
            {
                EnsureInput();
            }

            root.pickingMode = PickingMode.Ignore;
            _overlay = root.Q<VisualElement>("settings-overlay") ?? root;
            EnsureVietnameseFont(_overlay);
            TacticalUi.Apply(_overlay);

            _scrollView = _overlay.Q<ScrollView>("settings-scroll");

            _tabButtons[0] = _overlay.Q<Button>("tab-controls");
            _tabButtons[1] = _overlay.Q<Button>("tab-graphics");
            _tabButtons[2] = _overlay.Q<Button>("tab-audio");
            _tabButtons[3] = _overlay.Q<Button>("tab-keys");
            _tabButtons[4] = _overlay.Q<Button>("tab-accessibility");
            _tabButtons[5] = _overlay.Q<Button>("tab-general");

            _tabPages[0] = _overlay.Q<VisualElement>("page-controls");
            _tabPages[1] = _overlay.Q<VisualElement>("page-graphics");
            _tabPages[2] = _overlay.Q<VisualElement>("page-audio");
            _tabPages[3] = _overlay.Q<VisualElement>("page-keys");
            _tabPages[4] = _overlay.Q<VisualElement>("page-accessibility");
            _tabPages[5] = _overlay.Q<VisualElement>("page-general");

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] != null)
                {
                    int tabIdx = i;
                    _tabButtons[i].clicked += () => SelectTab((SettingsTab)tabIdx);
                }
            }

            BindControlsTab();
            BindGraphicsTab();
            BindAudioTab();
            BindKeysTab();
            BindAccessibilityTab();
            BindGeneralTab();
            BindFooterAndHeader();

            _overlay.RegisterCallback<NavigationMoveEvent>(OnNavigationMove);
            _overlay.RegisterCallback<NavigationCancelEvent>(OnNavigationCancel);

            _isBound = true;
            SelectTab(_activeTab);
            SyncAllFromSettings(GameSettings.Current);
            SetOpen(_isOpen);
        }

        public void Open()
        {
            EnsureInitialized();
            if (!_isBound)
            {
                return;
            }

            SetOpen(true);
            SyncAllFromSettings(GameSettings.Current);
            FocusFirstControlInTab();
        }

        public void Close()
        {
            CancelActiveRebind();
            SetOpen(false);
        }

        public void SelectTab(SettingsTab tab)
        {
            _activeTab = tab;
            int idx = (int)tab;
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                bool on = i == idx;
                _tabButtons[i]?.EnableInClassList("on", on);
                _tabPages[i]?.EnableInClassList("on", on);
            }

            if (_scrollView != null)
            {
                _scrollView.scrollOffset = Vector2.zero;
            }

            if (_isOpen)
            {
                FocusFirstControlInTab();
            }
        }

        public void ResetCurrentTab()
        {
            CancelActiveRebind();
            GameSettingsData d = GameSettingsData.CreateDefault();
            switch (_activeTab)
            {
                case SettingsTab.Controls:
                    GameSettings.Update((ref GameSettingsData cur) =>
                    {
                        cur.sensitivity = d.sensitivity;
                        cur.adsSensitivity = d.adsSensitivity;
                        cur.scopeSensitivity = d.scopeSensitivity;
                        cur.invertY = d.invertY;
                        cur.toggleAim = d.toggleAim;
                        cur.fov = d.fov;
                        cur.smoothing = d.smoothing;
                        cur.headBob = d.headBob;
                    });
                    break;
                case SettingsTab.Graphics:
                    GameSettings.Update((ref GameSettingsData cur) =>
                    {
                        cur.quality = d.quality;
                        cur.fullscreenMode = d.fullscreenMode;
                        cur.resolutionWidth = d.resolutionWidth;
                        cur.resolutionHeight = d.resolutionHeight;
                        cur.vsync = d.vsync;
                        cur.fpsCap = d.fpsCap;
                        cur.renderScale = d.renderScale;
                        cur.stpUpscaling = d.stpUpscaling;
                        cur.taaEnabled = d.taaEnabled;
                        FeelSettingsPanel.ResetToDefaults(ref cur, in d);
                    });
                    break;
                case SettingsTab.Audio:
                    ResetTinnitusPref();
                    GameSettings.Update((ref GameSettingsData cur) =>
                    {
                        cur.muted = d.muted;
                        cur.musicEnabled = d.musicEnabled;
                        cur.masterVolume = d.masterVolume;
                        cur.sfxVolume = d.sfxVolume;
                        cur.ambienceVolume = d.ambienceVolume;
                        cur.musicVolume = d.musicVolume;
                        cur.uiVolume = d.uiVolume;
                    });
                    break;
                case SettingsTab.Keys:
                    ResetAllKeybindings();
                    break;
                case SettingsTab.Accessibility:
                    GameSettings.Update((ref GameSettingsData cur) =>
                    {
                        cur.colorblindMode = d.colorblindMode;
                        cur.colorblindKind = d.colorblindKind;
                        cur.captionsEnabled = d.captionsEnabled;
                        cur.soundDirectionEnabled = d.soundDirectionEnabled;
                        cur.hudFontScale = d.hudFontScale;
                        cur.screenShakeDisabled = d.screenShakeDisabled;
                        cur.bloodReduced = d.bloodReduced;
                        cur.limbLossHidden = d.limbLossHidden;
                        cur.minimapNorthUp = d.minimapNorthUp;
                        cur.minimapZoom = d.minimapZoom;
                    });
                    break;
                case SettingsTab.General:
                    // Mặc định = theo ngôn ngữ hệ điều hành (nút "Mặc định tất cả" không đụng ngôn ngữ).
                    Loc.ResetToSystem();
                    break;
            }
        }

        /// <summary>Ù tai về mặc định (bật). Chỉ ghi khi đang tắt để khỏi đụng PlayerPrefs vô ích.</summary>
        private void ResetTinnitusPref()
        {
            if (!AudioMixPrefs.Tinnitus) AudioMixPrefs.Tinnitus = true;
            // Đặt lại không đổi GameSettings nên không có sự kiện Changed kéo theo đồng bộ giao diện: cập nhật công tắc tại đây.
            SetToggle(_tinnitusToggle, _tinnitusVal, true);
        }

        public void ResetAllDefaults()
        {
            CancelActiveRebind();
            ResetTinnitusPref();
            GameSettings.ResetToDefaults();
            ResetAllKeybindings();
        }

        public void ResetAllKeybindings()
        {
            CancelActiveRebind();
            _pendingConflict = null;
            UpdateConflictBanner();
            if (_input != null)
            {
                InputRebindStore.ResetAllOverrides(_input.asset);
            }
            RefreshKeyRows();
        }

        private void SetOpen(bool open)
        {
            _isOpen = open;
            SettingsMenuBridge.IsOpen = open;
            if (_overlay != null)
            {
                _overlay.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                _overlay.pickingMode = open ? PickingMode.Position : PickingMode.Ignore;
            }

            if (open && Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void HandleOpenRequested() => Open();
        private void HandleCloseRequested() => Close();

        private void OnCancelPerformed(InputAction.CallbackContext ctx)
        {
            if (!_isOpen || IsRebinding)
            {
                return;
            }

            Close();
        }

        private void HandleSettingsChanged(GameSettingsData data)
        {
            SyncAllFromSettings(data);
            ApplyAudioAndAccessibility(data);
        }

        private void HandleOverridesChanged(string json)
        {
            if (_input != null && _input.asset != null)
            {
                InputRebindStore.ApplyJsonToAsset(_input.asset, json);
                RefreshKeyRows();
            }
        }

        private void ApplyAudioAndAccessibility(in GameSettingsData data)
        {
            AudioMixerVolume.ApplyToMixer(audioMixer, in data);
            AccessSettingsBridge.Apply(in data); // U4-ACCESS: bảng màu + phụ đề + chỉ báo hướng (trạng thái tĩnh của TenTides.UI)
            ApplyAccessibilityToSceneHuds(in data, scaleFonts: true);
        }

        private void ApplyAccessibilityToSceneHuds(in GameSettingsData data, bool scaleFonts)
        {
            UIDocument[] docs = FindObjectsByType<UIDocument>(FindObjectsSortMode.None);
            for (int i = 0; i < docs.Length; i++)
            {
                UIDocument doc = docs[i];
                if (doc == null || doc == uiDocument || doc.rootVisualElement == null)
                {
                    continue;
                }

                if (doc.rootVisualElement.Q<VisualElement>("settings-overlay") != null)
                {
                    continue;
                }

                HudAccessibilityApplier.ApplyToRoot(doc.rootVisualElement, in data, accessibilityStyleSheet, scaleFonts);
            }
        }

        private void BindLobbyButtons()
        {
            UIDocument[] docs = FindObjectsByType<UIDocument>(FindObjectsSortMode.None);
            for (int i = 0; i < docs.Length; i++)
            {
                UIDocument doc = docs[i];
                if (doc == null || doc == uiDocument || doc.rootVisualElement == null)
                {
                    continue;
                }

                int id = doc.GetInstanceID();
                if (_boundLobbyDocIds.Contains(id))
                {
                    continue;
                }

                Button entryBtn = doc.rootVisualElement.Q<Button>("lobby-entry-settings");
                Button roomBtn = doc.rootVisualElement.Q<Button>("lobby-room-settings");
                if (entryBtn != null)
                {
                    entryBtn.clicked += Open;
                }
                if (roomBtn != null)
                {
                    roomBtn.clicked += Open;
                }

                if (entryBtn != null || roomBtn != null)
                {
                    _boundLobbyDocIds.Add(id);
                }
            }
        }

        // ------------------------------------------------------------------ Binding Tabs

        private void BindControlsTab()
        {
            _sensSlider = _overlay.Q<Slider>("ctrl-sensitivity");
            _sensVal = _overlay.Q<Label>("ctrl-sensitivity-val");
            _adsSensSlider = _overlay.Q<Slider>("ctrl-ads-sensitivity");
            _adsSensVal = _overlay.Q<Label>("ctrl-ads-sensitivity-val");
            _scopeSensSlider = _overlay.Q<Slider>("ctrl-scope-sensitivity");
            _scopeSensVal = _overlay.Q<Label>("ctrl-scope-sensitivity-val");
            _invertYToggle = _overlay.Q<Toggle>("ctrl-invert-y");
            _invertYVal = _overlay.Q<Label>("ctrl-invert-y-val");
            _toggleAimToggle = _overlay.Q<Toggle>("ctrl-toggle-aim");
            _toggleAimVal = _overlay.Q<Label>("ctrl-toggle-aim-val");
            _fovSlider = _overlay.Q<Slider>("ctrl-fov");
            _fovVal = _overlay.Q<Label>("ctrl-fov-val");
            _smoothingSlider = _overlay.Q<Slider>("ctrl-smoothing");
            _smoothingVal = _overlay.Q<Label>("ctrl-smoothing-val");
            _headBobSlider = _overlay.Q<Slider>("ctrl-headbob");
            _headBobVal = _overlay.Q<Label>("ctrl-headbob-val");

            RegisterFloatSlider(_sensSlider, 0.05f, (ref GameSettingsData d, float v) => d.sensitivity = v);
            RegisterFloatSlider(_adsSensSlider, 0.05f, (ref GameSettingsData d, float v) => d.adsSensitivity = v);
            RegisterFloatSlider(_scopeSensSlider, 0.05f, (ref GameSettingsData d, float v) => d.scopeSensitivity = v);
            RegisterToggle(_invertYToggle, (ref GameSettingsData d, bool v) => d.invertY = v);
            RegisterToggle(_toggleAimToggle, (ref GameSettingsData d, bool v) => d.toggleAim = v);
            RegisterFloatSlider(_fovSlider, 1f, (ref GameSettingsData d, float v) => d.fov = Mathf.Round(v));
            RegisterFloatSlider(_smoothingSlider, 0.05f, (ref GameSettingsData d, float v) => d.smoothing = v);
            RegisterFloatSlider(_headBobSlider, 0.05f, (ref GameSettingsData d, float v) => d.headBob = v);
        }

        private void BindGraphicsTab()
        {
            _qLowBtn = _overlay.Q<Button>("gfx-quality-low");
            _qMedBtn = _overlay.Q<Button>("gfx-quality-medium");
            _qHighBtn = _overlay.Q<Button>("gfx-quality-high");
            _fsBorderlessBtn = _overlay.Q<Button>("gfx-fs-borderless");
            _fsExclusiveBtn = _overlay.Q<Button>("gfx-fs-exclusive");
            _fsWindowedBtn = _overlay.Q<Button>("gfx-fs-windowed");
            _resPrevBtn = _overlay.Q<Button>("gfx-res-prev");
            _resNextBtn = _overlay.Q<Button>("gfx-res-next");
            _resVal = _overlay.Q<Label>("gfx-res-val");
            _vsyncToggle = _overlay.Q<Toggle>("gfx-vsync");
            _vsyncVal = _overlay.Q<Label>("gfx-vsync-val");
            _fpsRow = _overlay.Q<VisualElement>("gfx-fps-row");
            _fpsSlider = _overlay.Q<Slider>("gfx-fps-cap");
            _fpsVal = _overlay.Q<Label>("gfx-fps-cap-val");
            _renderScaleRow = _overlay.Q<VisualElement>("gfx-render-scale-row");
            _renderScaleSlider = _overlay.Q<Slider>("gfx-render-scale");
            _renderScaleVal = _overlay.Q<Label>("gfx-render-scale-val");
            _stpRow = _overlay.Q<VisualElement>("gfx-stp-row");
            _stpToggle = _overlay.Q<Toggle>("gfx-stp");
            _stpVal = _overlay.Q<Label>("gfx-stp-val");
            _taaToggle = _overlay.Q<Toggle>("gfx-taa");
            _taaVal = _overlay.Q<Label>("gfx-taa-val");

            if (_qLowBtn != null) _qLowBtn.clicked += () => UpdateQuality(GraphicsQuality.Low);
            if (_qMedBtn != null) _qMedBtn.clicked += () => UpdateQuality(GraphicsQuality.Medium);
            if (_qHighBtn != null) _qHighBtn.clicked += () => UpdateQuality(GraphicsQuality.High);

            if (_fsBorderlessBtn != null) _fsBorderlessBtn.clicked += () => UpdateFullscreenMode(FullScreenMode.FullScreenWindow);
            if (_fsExclusiveBtn != null) _fsExclusiveBtn.clicked += () => UpdateFullscreenMode(FullScreenMode.ExclusiveFullScreen);
            if (_fsWindowedBtn != null) _fsWindowedBtn.clicked += () => UpdateFullscreenMode(FullScreenMode.Windowed);

            if (_resPrevBtn != null) _resPrevBtn.clicked += () => StepResolution(-1);
            if (_resNextBtn != null) _resNextBtn.clicked += () => StepResolution(1);

            RegisterToggle(_vsyncToggle, (ref GameSettingsData d, bool v) => d.vsync = v);

            if (_fpsSlider != null)
            {
                _fpsSlider.RegisterValueChangedCallback(evt =>
                {
                    if (_syncingUi) return;
                    int raw = Mathf.RoundToInt(evt.newValue);
                    int cap = raw < GameSettings.MinFpsCap ? 0 : Mathf.RoundToInt(raw / 5f) * 5;
                    cap = cap <= 0 ? 0 : Mathf.Clamp(cap, GameSettings.MinFpsCap, GameSettings.MaxFpsCap);
                    GameSettings.Update((ref GameSettingsData d) => d.fpsCap = cap);
                });
            }

            if (_renderScaleSlider != null)
            {
                _renderScaleSlider.RegisterValueChangedCallback(evt =>
                {
                    if (_syncingUi) return;
                    float v = evt.newValue;
                    float snapped = v < 0.49f ? 0f : Mathf.Round(v * 20f) / 20f;
                    GameSettings.Update((ref GameSettingsData d) => d.renderScale = snapped);
                });
            }

            RegisterToggle(_stpToggle, (ref GameSettingsData d, bool v) => d.stpUpscaling = v);
            RegisterToggle(_taaToggle, (ref GameSettingsData d, bool v) => d.taaEnabled = v);
            _feelPanel.Bind(_overlay, () => _syncingUi);
        }

        private void BindAudioTab()
        {
            _mutedToggle = _overlay.Q<Toggle>("aud-muted");
            _mutedVal = _overlay.Q<Label>("aud-muted-val");
            _masterSlider = _overlay.Q<Slider>("aud-master");
            _masterVal = _overlay.Q<Label>("aud-master-val");
            _sfxSlider = _overlay.Q<Slider>("aud-sfx");
            _sfxVal = _overlay.Q<Label>("aud-sfx-val");
            _ambienceSlider = _overlay.Q<Slider>("aud-ambience");
            _ambienceVal = _overlay.Q<Label>("aud-ambience-val");
            _musicEnabledToggle = _overlay.Q<Toggle>("aud-music-enabled");
            _musicEnabledVal = _overlay.Q<Label>("aud-music-enabled-val");
            _musicRow = _overlay.Q<VisualElement>("aud-music-row");
            _musicSlider = _overlay.Q<Slider>("aud-music");
            _musicVal = _overlay.Q<Label>("aud-music-val");
            _uiSlider = _overlay.Q<Slider>("aud-ui");
            _uiVal = _overlay.Q<Label>("aud-ui-val");

            RegisterToggle(_mutedToggle, (ref GameSettingsData d, bool v) => d.muted = v);

            // Ù tai là tuỳ chọn của lớp trộn (PlayerPrefs), không nằm trong GameSettingsData.
            _tinnitusToggle = _overlay.Q<Toggle>("aud-tinnitus");
            _tinnitusVal = _overlay.Q<Label>("aud-tinnitus-val");
            _tinnitusToggle?.RegisterValueChangedCallback(evt =>
            {
                if (_syncingUi) return;
                AudioMixPrefs.Tinnitus = evt.newValue;
                SetToggle(_tinnitusToggle, _tinnitusVal, evt.newValue);
            });
            RegisterFloatSlider(_masterSlider, 0.05f, (ref GameSettingsData d, float v) => d.masterVolume = v);
            RegisterFloatSlider(_sfxSlider, 0.05f, (ref GameSettingsData d, float v) => d.sfxVolume = v);
            RegisterFloatSlider(_ambienceSlider, 0.05f, (ref GameSettingsData d, float v) => d.ambienceVolume = v);
            RegisterToggle(_musicEnabledToggle, (ref GameSettingsData d, bool v) => d.musicEnabled = v);
            RegisterFloatSlider(_musicSlider, 0.05f, (ref GameSettingsData d, float v) => d.musicVolume = v);
            RegisterFloatSlider(_uiSlider, 0.05f, (ref GameSettingsData d, float v) => d.uiVolume = v);
        }

        private void BindKeysTab()
        {
            _conflictBanner = _overlay.Q<VisualElement>("keys-conflict-banner");
            _conflictText = _overlay.Q<Label>("keys-conflict-text");
            _conflictSwapBtn = _overlay.Q<Button>("keys-conflict-swap");
            _conflictClearBtn = _overlay.Q<Button>("keys-conflict-clear");
            _conflictKeepBtn = _overlay.Q<Button>("keys-conflict-keep");
            _conflictUndoBtn = _overlay.Q<Button>("keys-conflict-undo");
            _keysResetAllBtn = _overlay.Q<Button>("keys-reset-all-btn");
            _keysList = _overlay.Q<VisualElement>("keys-list");

            if (_conflictSwapBtn != null) _conflictSwapBtn.clicked += ResolveConflictSwap;
            if (_conflictClearBtn != null) _conflictClearBtn.clicked += ResolveConflictClearOld;
            if (_conflictKeepBtn != null) _conflictKeepBtn.clicked += ResolveConflictKeepBoth;
            if (_conflictUndoBtn != null) _conflictUndoBtn.clicked += ResolveConflictUndo;
            if (_keysResetAllBtn != null) _keysResetAllBtn.clicked += ResetAllKeybindings;

            BuildKeyRows();
            UpdateConflictBanner();
        }

        private void BindAccessibilityTab()
        {
            _colorblindToggle = _overlay.Q<Toggle>("acc-colorblind");
            _colorblindVal = _overlay.Q<Label>("acc-colorblind-val");
            _cbDeutBtn = _overlay.Q<Button>("acc-cb-deut");
            _cbProtBtn = _overlay.Q<Button>("acc-cb-prot");
            _cbTritBtn = _overlay.Q<Button>("acc-cb-trit");
            _captionsToggle = _overlay.Q<Toggle>("acc-captions");
            _captionsVal = _overlay.Q<Label>("acc-captions-val");
            _soundDirToggle = _overlay.Q<Toggle>("acc-sound-direction");
            _soundDirVal = _overlay.Q<Label>("acc-sound-direction-val");
            _hudFontScaleSlider = _overlay.Q<Slider>("acc-hud-font-scale");
            _hudFontScaleVal = _overlay.Q<Label>("acc-hud-font-scale-val");
            _accPreviewBox = _overlay.Q<VisualElement>("acc-preview-box");
            _accAllyDot = _accPreviewBox?.Q<VisualElement>(className: "ally");
            _accEnemyDot = _accPreviewBox?.Q<VisualElement>(className: "enemy");
            _accEnemySwatchLabel = _overlay.Q<Label>("acc-enemy-swatch-label");
            _accFontPreview = _overlay.Q<Label>("acc-font-preview");
            _noShakeToggle = _overlay.Q<Toggle>("acc-no-shake");
            _noShakeVal = _overlay.Q<Label>("acc-no-shake-val");
            _bloodToggle = _overlay.Q<Toggle>("acc-blood-reduced");
            _bloodVal = _overlay.Q<Label>("acc-blood-reduced-val");
            _limbToggle = _overlay.Q<Toggle>("acc-limb-hidden");
            _limbVal = _overlay.Q<Label>("acc-limb-hidden-val");

            RegisterToggle(_colorblindToggle, (ref GameSettingsData d, bool v) => d.colorblindMode = v);
            RegisterToggle(_captionsToggle, (ref GameSettingsData d, bool v) => d.captionsEnabled = v);
            RegisterToggle(_soundDirToggle, (ref GameSettingsData d, bool v) => d.soundDirectionEnabled = v);
            // Bấm một kiểu mù màu thì chọn kiểu đó và bật chế độ luôn; công tắc phía trên tắt / bật lại mà giữ kiểu đã chọn.
            if (_cbDeutBtn != null) _cbDeutBtn.clicked += () => UpdateColorblindKind(ColorblindKind.Deuteranopia);
            if (_cbProtBtn != null) _cbProtBtn.clicked += () => UpdateColorblindKind(ColorblindKind.Protanopia);
            if (_cbTritBtn != null) _cbTritBtn.clicked += () => UpdateColorblindKind(ColorblindKind.Tritanopia);
            RegisterFloatSlider(_hudFontScaleSlider, 0.05f, (ref GameSettingsData d, float v) => d.hudFontScale = v);
            RegisterToggle(_noShakeToggle, (ref GameSettingsData d, bool v) => d.screenShakeDisabled = v);
            RegisterToggle(_bloodToggle, (ref GameSettingsData d, bool v) => d.bloodReduced = v);
            RegisterToggle(_limbToggle, (ref GameSettingsData d, bool v) => d.limbLossHidden = v);

            _minimapNorthToggle = _overlay.Q<Toggle>("acc-minimap-north");
            _minimapNorthVal = _overlay.Q<Label>("acc-minimap-north-val");
            RegisterToggle(_minimapNorthToggle, (ref GameSettingsData d, bool v) => d.minimapNorthUp = v);
            for (int i = 0; i < _minimapZoomBtns.Length; i++)
            {
                int zoom = i;
                _minimapZoomBtns[i] = _overlay.Q<Button>("acc-minimap-zoom-" + i);
                if (_minimapZoomBtns[i] != null) _minimapZoomBtns[i].clicked += () => GameSettings.Update((ref GameSettingsData d) => d.minimapZoom = zoom);
            }
        }

        private void BindGeneralTab()
        {
            _langViBtn = _overlay.Q<Button>("gen-lang-vi");
            _langEnBtn = _overlay.Q<Button>("gen-lang-en");
            if (_langViBtn != null) _langViBtn.clicked += () => Loc.SetLanguage(Loc.Vi);
            if (_langEnBtn != null) _langEnBtn.clicked += () => Loc.SetLanguage(Loc.En);
            // OnEnable không chạy ở Edit mode (test, công cụ chụp ảnh) nên đăng ký lại ở đây; -= trước để không đăng ký đôi.
            Loc.Changed -= SyncLanguageChips;
            Loc.Changed += SyncLanguageChips;
            SyncLanguageChips();
        }

        /// <summary>Tô nút ngôn ngữ đang dùng (chạy lại mỗi khi Loc đổi ngôn ngữ).</summary>
        private void SyncLanguageChips()
        {
            _langViBtn?.EnableInClassList("on", Loc.Language == Loc.Vi);
            _langEnBtn?.EnableInClassList("on", Loc.Language == Loc.En);
        }

        private void BindFooterAndHeader()
        {
            _closeBtn = _overlay.Q<Button>("settings-close-btn");
            _resetTabBtn = _overlay.Q<Button>("settings-reset-tab-btn");
            _resetAllBtn = _overlay.Q<Button>("settings-reset-all-btn");
            _doneBtn = _overlay.Q<Button>("settings-done-btn");

            if (_closeBtn != null) _closeBtn.clicked += Close;
            if (_doneBtn != null) _doneBtn.clicked += Close;
            if (_resetTabBtn != null) _resetTabBtn.clicked += ResetCurrentTab;
            if (_resetAllBtn != null) _resetAllBtn.clicked += ResetAllDefaults;
        }

        // ------------------------------------------------------------------ Sync UI <- GameSettings

        public void SyncAllFromSettings(in GameSettingsData data)
        {
            if (!_isBound)
            {
                return;
            }

            _syncingUi = true;
            try
            {
                // Controls
                SetSlider(_sensSlider, data.sensitivity);
                if (_sensVal != null) _sensVal.text = $"{data.sensitivity:F2}×";

                SetSlider(_adsSensSlider, data.adsSensitivity);
                if (_adsSensVal != null) _adsSensVal.text = $"{data.adsSensitivity:F2}×";

                SetSlider(_scopeSensSlider, data.scopeSensitivity);
                if (_scopeSensVal != null) _scopeSensVal.text = $"{data.scopeSensitivity:F2}×";

                SetToggle(_invertYToggle, _invertYVal, data.invertY);
                SetToggle(_toggleAimToggle, _toggleAimVal, data.toggleAim);

                SetSlider(_fovSlider, data.fov);
                if (_fovVal != null)
                {
                    float aspect = _overlay != null && _overlay.layout.height > 10f && _overlay.layout.width > 10f
                        ? _overlay.layout.width / _overlay.layout.height
                        : (Screen.height > 0 && Screen.width >= Screen.height ? (float)Screen.width / Screen.height : 16f / 9f);
                    float hFov = 2f * Mathf.Atan(Mathf.Tan(data.fov * 0.5f * Mathf.Deg2Rad) * aspect) * Mathf.Rad2Deg;
                    _fovVal.text = $"{Mathf.RoundToInt(data.fov)}° (~{Mathf.RoundToInt(hFov)}°)";
                }

                SetSlider(_smoothingSlider, data.smoothing);
                if (_smoothingVal != null) _smoothingVal.text = data.smoothing <= 0.001f ? Loc.Tr("Tắt") : $"{Mathf.RoundToInt(data.smoothing * 100f)}%";

                SetSlider(_headBobSlider, data.headBob);
                if (_headBobVal != null) _headBobVal.text = data.headBob <= 0.001f ? Loc.Tr("Tắt") : $"{Mathf.RoundToInt(data.headBob * 100f)}%";

                // Graphics
                _qLowBtn?.EnableInClassList("on", data.quality == GraphicsQuality.Low);
                _qMedBtn?.EnableInClassList("on", data.quality == GraphicsQuality.Medium);
                _qHighBtn?.EnableInClassList("on", data.quality == GraphicsQuality.High);

                _fsBorderlessBtn?.EnableInClassList("on", data.fullscreenMode == FullScreenMode.FullScreenWindow || data.fullscreenMode == FullScreenMode.MaximizedWindow);
                _fsExclusiveBtn?.EnableInClassList("on", data.fullscreenMode == FullScreenMode.ExclusiveFullScreen);
                _fsWindowedBtn?.EnableInClassList("on", data.fullscreenMode == FullScreenMode.Windowed);

                RefreshResolutionsList(data.resolutionWidth, data.resolutionHeight);
                if (_resVal != null)
                {
                    _resVal.text = data.resolutionWidth > 0 && data.resolutionHeight > 0
                        ? $"{data.resolutionWidth} × {data.resolutionHeight}"
                        : Loc.Tr("Theo màn hình");
                }

                SetToggle(_vsyncToggle, _vsyncVal, data.vsync);
                _fpsRow?.EnableInClassList("disabled", data.vsync);
                _fpsSlider?.SetEnabled(!data.vsync);
                SetSlider(_fpsSlider, data.fpsCap <= 0 ? 0f : data.fpsCap);
                if (_fpsVal != null)
                {
                    _fpsVal.text = data.vsync ? Loc.Tr("Theo VSync") : (data.fpsCap <= 0 ? Loc.Tr("Không giới hạn") : $"{data.fpsCap} FPS");
                }

                bool pipelineExtrasAllowed = data.quality != GraphicsQuality.High;
                _renderScaleRow?.EnableInClassList("disabled", !pipelineExtrasAllowed);
                _renderScaleSlider?.SetEnabled(pipelineExtrasAllowed);
                SetSlider(_renderScaleSlider, data.renderScale <= 0f ? 0.45f : data.renderScale);
                if (_renderScaleVal != null)
                {
                    _renderScaleVal.text = !pipelineExtrasAllowed
                        ? Loc.Tr("Mặc định (Cao)")
                        : (data.renderScale <= 0f ? Loc.Tr("Mặc định") : $"{Mathf.RoundToInt(data.renderScale * 100f)}%");
                }

                _stpRow?.EnableInClassList("disabled", !pipelineExtrasAllowed);
                _stpToggle?.SetEnabled(pipelineExtrasAllowed);
                SetToggle(_stpToggle, _stpVal, data.stpUpscaling);
                SetToggle(_taaToggle, _taaVal, data.taaEnabled);
                _feelPanel.Sync(in data);

                // Audio
                SetToggle(_mutedToggle, _mutedVal, data.muted);
                SetToggle(_tinnitusToggle, _tinnitusVal, AudioMixPrefs.Tinnitus);
                SetAudioSlider(_masterSlider, _masterVal, data.masterVolume, GameSettings.BaseMasterGain, !data.muted);
                SetAudioSlider(_sfxSlider, _sfxVal, data.sfxVolume, GameSettings.BaseSfxGain, true);
                SetAudioSlider(_ambienceSlider, _ambienceVal, data.ambienceVolume, GameSettings.BaseAmbienceGain, true);
                SetToggle(_musicEnabledToggle, _musicEnabledVal, data.musicEnabled);
                _musicRow?.EnableInClassList("disabled", !data.musicEnabled);
                _musicSlider?.SetEnabled(data.musicEnabled);
                SetAudioSlider(_musicSlider, _musicVal, data.musicVolume, GameSettings.BaseMusicGain, data.musicEnabled);
                SetAudioSlider(_uiSlider, _uiVal, data.uiVolume, GameSettings.BaseUiGain, true);

                // Accessibility
                SetToggle(_colorblindToggle, _colorblindVal, data.colorblindMode);
                float fontScale = GameSettings.GetEffectiveHudFontScale(in data);
                SetSlider(_hudFontScaleSlider, fontScale);
                if (_hudFontScaleVal != null) _hudFontScaleVal.text = $"{Mathf.RoundToInt(fontScale * 100f)}%";
                _cbDeutBtn?.EnableInClassList("on", data.colorblindMode && data.colorblindKind == ColorblindKind.Deuteranopia);
                _cbProtBtn?.EnableInClassList("on", data.colorblindMode && data.colorblindKind == ColorblindKind.Protanopia);
                _cbTritBtn?.EnableInClassList("on", data.colorblindMode && data.colorblindKind == ColorblindKind.Tritanopia);
                SetToggle(_captionsToggle, _captionsVal, data.captionsEnabled);
                SetToggle(_soundDirToggle, _soundDirVal, data.soundDirectionEnabled);
                ColorblindMode cbMode = AccessSettingsBridge.ModeOf(in data);
                PaletteColors cbPal = ColorblindPalette.For(cbMode);
                _accPreviewBox?.EnableInClassList("cb", cbMode != ColorblindMode.Off);
                if (_accAllyDot != null) _accAllyDot.style.backgroundColor = cbPal.Friend;
                if (_accEnemyDot != null) _accEnemyDot.style.backgroundColor = cbPal.Enemy;
                if (_accEnemySwatchLabel != null)
                {
                    bool orange = cbMode == ColorblindMode.Deuteranopia || cbMode == ColorblindMode.Protanopia;
                    _accEnemySwatchLabel.text = orange ? Loc.Tr("Phe Cam / Địch") : Loc.Tr("Phe Đỏ / Địch");
                }
                if (_accFontPreview != null)
                {
                    _accFontPreview.style.fontSize = 14f * fontScale;
                }
                SetToggle(_noShakeToggle, _noShakeVal, data.screenShakeDisabled);
                SetToggle(_bloodToggle, _bloodVal, data.bloodReduced);
                SetToggle(_limbToggle, _limbVal, data.limbLossHidden);
                SetToggle(_minimapNorthToggle, _minimapNorthVal, data.minimapNorthUp);
                for (int i = 0; i < _minimapZoomBtns.Length; i++) _minimapZoomBtns[i]?.EnableInClassList("on", data.minimapZoom == i);
            }
            finally
            {
                _syncingUi = false;
            }
        }

        // ------------------------------------------------------------------ Keybindings UI

        private void BuildKeyRows()
        {
            if (_keysList == null)
            {
                return;
            }

            _keysList.Clear();
            _keyRows.Clear();

            if (_input == null)
            {
                return;
            }

            string currentCategory = null;
            for (int i = 0; i < SettingsCatalog.KeybindSpecs.Length; i++)
            {
                KeybindEntrySpec spec = SettingsCatalog.KeybindSpecs[i];
                InputActionMap map = _input.asset.FindActionMap(spec.MapName);
                InputAction action = map?.FindAction(spec.ActionName);
                if (action == null)
                {
                    continue;
                }

                int kbIdx = SettingsCatalog.FindBindingIndex(action, wantGamepad: false, spec.CompositePart);
                int gpIdx = SettingsCatalog.FindBindingIndex(action, wantGamepad: true, spec.CompositePart);
                if (kbIdx < 0 && gpIdx < 0)
                {
                    continue;
                }

                if (!string.Equals(currentCategory, spec.Category, StringComparison.Ordinal))
                {
                    currentCategory = spec.Category;
                    var header = new Label(SettingsCatalog.DisplayCategory(currentCategory));
                    header.AddToClassList("st-section-head");
                    if (_keyRows.Count == 0) header.AddToClassList("first");
                    _keysList.Add(header);
                }

                var row = new VisualElement();
                row.AddToClassList("st-key-row");

                var nameLbl = new Label(SettingsCatalog.DisplayLabel(in spec));
                nameLbl.AddToClassList("st-key-name");
                row.Add(nameLbl);

                var badge = new Label(Loc.Tr("TRÙNG PHÍM"));
                badge.AddToClassList("st-key-badge");
                row.Add(badge);

                var ui = new KeyRowUi
                {
                    Spec = spec,
                    Action = action,
                    KeyboardBindingIndex = kbIdx,
                    GamepadBindingIndex = gpIdx,
                    Row = row,
                    ConflictBadge = badge
                };

                if (kbIdx >= 0)
                {
                    var kbBtn = new Button { text = InputRebindStore.FormatBindingDisplay(action, kbIdx) };
                    kbBtn.AddToClassList("st-key-btn");
                    kbBtn.clicked += () => BeginRebind(ui, isGamepad: false);
                    row.Add(kbBtn);
                    ui.KeyboardButton = kbBtn;
                }

                if (gpIdx >= 0)
                {
                    var gpBtn = new Button { text = "GP: " + InputRebindStore.FormatBindingDisplay(action, gpIdx) };
                    gpBtn.AddToClassList("st-key-btn");
                    gpBtn.clicked += () => BeginRebind(ui, isGamepad: true);
                    row.Add(gpBtn);
                    ui.GamepadButton = gpBtn;
                }

                var resetBtn = new Button { text = Loc.Tr("Mặc định") };
                resetBtn.AddToClassList("st-key-reset");
                resetBtn.clicked += () => ResetRowBindings(ui);
                row.Add(resetBtn);
                ui.ResetButton = resetBtn;

                _keysList.Add(row);
                _keyRows.Add(ui);
            }

            RefreshKeyRows();
        }

        private void RefreshKeyRows()
        {
            for (int i = 0; i < _keyRows.Count; i++)
            {
                KeyRowUi ui = _keyRows[i];
                bool kbOverridden = ui.KeyboardBindingIndex >= 0 && InputRebindStore.HasOverride(ui.Action, ui.KeyboardBindingIndex);
                bool gpOverridden = ui.GamepadBindingIndex >= 0 && InputRebindStore.HasOverride(ui.Action, ui.GamepadBindingIndex);

                if (ui.KeyboardButton != null)
                {
                    ui.KeyboardButton.text = InputRebindStore.FormatBindingDisplay(ui.Action, ui.KeyboardBindingIndex);
                    ui.KeyboardButton.EnableInClassList("overridden", kbOverridden);
                    ui.KeyboardButton.RemoveFromClassList("listening");
                }

                if (ui.GamepadButton != null)
                {
                    ui.GamepadButton.text = "GP: " + InputRebindStore.FormatBindingDisplay(ui.Action, ui.GamepadBindingIndex);
                    ui.GamepadButton.EnableInClassList("overridden", gpOverridden);
                    ui.GamepadButton.RemoveFromClassList("listening");
                }

                ui.ResetButton?.SetEnabled(kbOverridden || gpOverridden);

                // Show conflict badge only when an overridden binding conflicts with another action
                bool hasConflict = false;
                if (kbOverridden)
                {
                    hasConflict |= InputRebindStore.FindConflictsForBinding(ui.Action, ui.KeyboardBindingIndex).Count > 0;
                }
                if (gpOverridden)
                {
                    hasConflict |= InputRebindStore.FindConflictsForBinding(ui.Action, ui.GamepadBindingIndex).Count > 0;
                }
                ui.Row.EnableInClassList("conflict", hasConflict);
            }
        }

        private void BeginRebind(KeyRowUi ui, bool isGamepad)
        {
            int bindingIndex = isGamepad ? ui.GamepadBindingIndex : ui.KeyboardBindingIndex;
            if (bindingIndex < 0 || ui.Action == null)
            {
                return;
            }

            CancelActiveRebind();

            string previousPath = ui.Action.bindings[bindingIndex].effectivePath;
            Button btn = isGamepad ? ui.GamepadButton : ui.KeyboardButton;
            if (btn != null)
            {
                btn.text = Loc.Tr("Nhấn phím… (Esc huỷ)");
                btn.AddToClassList("listening");
            }

            SettingsMenuBridge.IsRebinding = true;
            _activeRebind = InputRebindStore.StartInteractiveRebind(
                ui.Action,
                bindingIndex,
                isGamepad,
                newPath =>
                {
                    _activeRebind = null;
                    SettingsMenuBridge.IsRebinding = false;
                    OnRebindCompleted(ui.Action, bindingIndex, previousPath, newPath);
                },
                () =>
                {
                    _activeRebind = null;
                    SettingsMenuBridge.IsRebinding = false;
                    RefreshKeyRows();
                });
        }

        private void OnRebindCompleted(InputAction action, int bindingIndex, string previousPath, string newPath)
        {
            InputRebindStore.SaveOverrides(_input.asset);
            List<BindingConflict> conflicts = InputRebindStore.FindConflicts(_input.asset, action, bindingIndex, newPath);
            if (conflicts.Count > 0)
            {
                _pendingConflict = new PendingConflictInfo
                {
                    TargetAction = action,
                    TargetBindingIndex = bindingIndex,
                    PreviousPath = previousPath,
                    NewPath = newPath,
                    Conflicts = conflicts
                };
            }
            else
            {
                _pendingConflict = null;
            }

            UpdateConflictBanner();
            RefreshKeyRows();
        }

        private void CancelActiveRebind()
        {
            if (_activeRebind != null)
            {
                var op = _activeRebind;
                _activeRebind = null;
                SettingsMenuBridge.IsRebinding = false;
                op.Cancel();
                RefreshKeyRows();
            }
        }

        private void ResetRowBindings(KeyRowUi ui)
        {
            CancelActiveRebind();
            if (ui.KeyboardBindingIndex >= 0)
            {
                InputRebindStore.ResetBindingOverride(ui.Action, ui.KeyboardBindingIndex, _input.asset);
            }
            if (ui.GamepadBindingIndex >= 0)
            {
                InputRebindStore.ResetBindingOverride(ui.Action, ui.GamepadBindingIndex, _input.asset);
            }
            _pendingConflict = null;
            UpdateConflictBanner();
            RefreshKeyRows();
        }

        private void UpdateConflictBanner()
        {
            if (_conflictBanner == null)
            {
                return;
            }

            bool show = _pendingConflict != null && _pendingConflict.Conflicts != null && _pendingConflict.Conflicts.Count > 0;
            _conflictBanner.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show || _conflictText == null)
            {
                return;
            }

            BindingConflict first = _pendingConflict.Conflicts[0];
            string keyName = InputRebindStore.FormatBindingDisplay(_pendingConflict.TargetAction, _pendingConflict.TargetBindingIndex);
            string targetLabel = SettingsCatalog.GetActionLabel(_pendingConflict.TargetAction.actionMap?.name, _pendingConflict.TargetAction.name);
            string conflictLabel = SettingsCatalog.GetActionLabel(first.ActionMapName, first.ActionName);
            string extra = _pendingConflict.Conflicts.Count > 1 ? Loc.Tr(" (+{0} lệnh khác)", _pendingConflict.Conflicts.Count - 1) : "";
            _conflictText.text = Loc.Tr("Trùng phím [{0}]: \"{1}\" trùng với \"{2}\"{3}.", keyName, targetLabel, conflictLabel, extra);
            _conflictSwapBtn?.SetEnabled(_pendingConflict.Conflicts.Count == 1 && !string.IsNullOrEmpty(_pendingConflict.PreviousPath));
        }

        private void ResolveConflictSwap()
        {
            if (_pendingConflict == null || _pendingConflict.Conflicts.Count != 1)
            {
                return;
            }

            BindingConflict c = _pendingConflict.Conflicts[0];
            InputAction other = _input.asset.FindActionMap(c.ActionMapName)?.FindAction(c.ActionName);
            if (other != null && !string.IsNullOrEmpty(_pendingConflict.PreviousPath))
            {
                other.ApplyBindingOverride(c.BindingIndex, _pendingConflict.PreviousPath);
                InputRebindStore.SaveOverrides(_input.asset);
            }

            _pendingConflict = null;
            UpdateConflictBanner();
            RefreshKeyRows();
        }

        private void ResolveConflictClearOld()
        {
            if (_pendingConflict == null)
            {
                return;
            }

            for (int i = 0; i < _pendingConflict.Conflicts.Count; i++)
            {
                BindingConflict c = _pendingConflict.Conflicts[i];
                InputAction other = _input.asset.FindActionMap(c.ActionMapName)?.FindAction(c.ActionName);
                other?.ApplyBindingOverride(c.BindingIndex, string.Empty);
            }

            InputRebindStore.SaveOverrides(_input.asset);
            _pendingConflict = null;
            UpdateConflictBanner();
            RefreshKeyRows();
        }

        private void ResolveConflictKeepBoth()
        {
            _pendingConflict = null;
            UpdateConflictBanner();
        }

        private void ResolveConflictUndo()
        {
            if (_pendingConflict != null && _pendingConflict.TargetAction != null)
            {
                _pendingConflict.TargetAction.ApplyBindingOverride(_pendingConflict.TargetBindingIndex, _pendingConflict.PreviousPath);
                InputRebindStore.SaveOverrides(_input.asset);
            }

            _pendingConflict = null;
            UpdateConflictBanner();
            RefreshKeyRows();
        }

        // ------------------------------------------------------------------ Helpers & Navigation

        private delegate void FieldUpdater<T>(ref GameSettingsData data, T value);

        private void RegisterFloatSlider(Slider slider, float step, FieldUpdater<float> setter)
        {
            if (slider == null) return;
            slider.RegisterValueChangedCallback(evt =>
            {
                if (_syncingUi) return;
                float val = step > 0f ? Mathf.Round(evt.newValue / step) * step : evt.newValue;
                val = Mathf.Clamp(val, slider.lowValue, slider.highValue);
                GameSettings.Update((ref GameSettingsData d) => setter(ref d, val));
            });
        }

        private void RegisterToggle(Toggle toggle, FieldUpdater<bool> setter)
        {
            if (toggle == null) return;
            toggle.RegisterValueChangedCallback(evt =>
            {
                if (_syncingUi) return;
                bool val = evt.newValue;
                GameSettings.Update((ref GameSettingsData d) => setter(ref d, val));
            });
        }

        private static void UpdateQuality(GraphicsQuality q)
        {
            GameSettings.Update((ref GameSettingsData d) => d.quality = q);
        }

        private static void UpdateColorblindKind(ColorblindKind kind)
        {
            GameSettings.Update((ref GameSettingsData d) =>
            {
                d.colorblindKind = kind;
                d.colorblindMode = true;
            });
        }

        private static void UpdateFullscreenMode(FullScreenMode mode)
        {
            GameSettings.Update((ref GameSettingsData d) => d.fullscreenMode = mode);
        }

        private void StepResolution(int dir)
        {
            GameSettingsData cur = GameSettings.Current;
            RefreshResolutionsList(cur.resolutionWidth, cur.resolutionHeight);
            if (_resolutions.Count == 0) return;

            int idx = _resolutions.FindIndex(r => r.Width == cur.resolutionWidth && r.Height == cur.resolutionHeight);
            if (idx < 0) idx = 0;
            int next = (idx + dir + _resolutions.Count) % _resolutions.Count;
            ResolutionOption picked = _resolutions[next];
            GameSettings.Update((ref GameSettingsData d) =>
            {
                d.resolutionWidth = picked.Width;
                d.resolutionHeight = picked.Height;
            });
        }

        private void RefreshResolutionsList(int w, int h)
        {
            _resolutions.Clear();
            _resolutions.AddRange(SettingsCatalog.BuildResolutionOptions(w, h));
        }

        private static void SetSlider(Slider slider, float value)
        {
            slider?.SetValueWithoutNotify(value);
        }

        private static void SetToggle(Toggle toggle, Label stateLabel, bool on)
        {
            toggle?.SetValueWithoutNotify(on);
            if (stateLabel != null)
            {
                stateLabel.text = on ? Loc.Tr("Bật") : Loc.Tr("Tắt");
            }
        }

        private static void SetAudioSlider(Slider slider, Label valLabel, float volume01, float baseGain, bool enabled)
        {
            SetSlider(slider, volume01);
            if (valLabel == null) return;
            if (!enabled || volume01 <= 0.001f)
            {
                valLabel.text = Loc.Tr("Tắt (-80 dB)");
            }
            else
            {
                float db = AudioMixerVolume.ComputeBusDb(volume01, baseGain, true);
                valLabel.text = $"{Mathf.RoundToInt(volume01 * 100f)}% ({db:F1} dB)";
            }
        }

        private void HandleTabShortcuts()
        {
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;

            bool prevTab = (kb != null && kb.qKey.wasPressedThisFrame) || (gp != null && gp.leftShoulder.wasPressedThisFrame);
            bool nextTab = (kb != null && kb.eKey.wasPressedThisFrame) || (gp != null && gp.rightShoulder.wasPressedThisFrame);

            if (prevTab)
            {
                int idx = ((int)_activeTab - 1 + _tabButtons.Length) % _tabButtons.Length;
                SelectTab((SettingsTab)idx);
            }
            else if (nextTab)
            {
                int idx = ((int)_activeTab + 1) % _tabButtons.Length;
                SelectTab((SettingsTab)idx);
            }
        }

        private void HandleFallbackNavigation()
        {
            // Hỗ trợ điều hướng bàn phím/tay cầm ngay cả khi scene chưa đặt EventSystem riêng.
            if (_overlay == null || _overlay.panel == null)
            {
                return;
            }

            if (_input == null)
            {
                return;
            }

            if (_input.UI.Submit.WasPressedThisFrame())
            {
                Focusable focused = _overlay.panel.focusController?.focusedElement;
                if (focused is Toggle toggle)
                {
                    toggle.value = !toggle.value;
                }
            }
        }

        private void OnNavigationMove(NavigationMoveEvent evt)
        {
            if (!_isOpen || IsRebinding)
            {
                return;
            }

            Focusable focused = _overlay?.panel?.focusController?.focusedElement;
            if (focused is Slider slider && (evt.direction == NavigationMoveEvent.Direction.Left || evt.direction == NavigationMoveEvent.Direction.Right))
            {
                float span = Mathf.Max(0.01f, slider.highValue - slider.lowValue);
                float step = span <= 2f ? 0.05f : (span <= 50f ? 1f : 10f);
                float delta = evt.direction == NavigationMoveEvent.Direction.Right ? step : -step;
                slider.value = Mathf.Clamp(slider.value + delta, slider.lowValue, slider.highValue);
                evt.StopPropagation();
            }
        }

        private void OnNavigationCancel(NavigationCancelEvent evt)
        {
            if (!_isOpen || IsRebinding)
            {
                return;
            }

            Close();
            evt.StopPropagation();
        }

        private void FocusFirstControlInTab()
        {
            VisualElement page = _tabPages[(int)_activeTab];
            if (page == null)
            {
                return;
            }

            VisualElement target = page.Query<VisualElement>().Where(e => e.focusable && e.enabledInHierarchy).First();
            if (target != null)
            {
                target.Focus();
            }
            else
            {
                _tabButtons[(int)_activeTab]?.Focus();
            }
        }

        private void EnsureVietnameseFont(VisualElement root)
        {
            if (_uiFont == null)
            {
                _uiFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Helvetica Neue", "Arial", "Segoe UI", "Liberation Sans", "DejaVu Sans" },
                    14);
            }

            if (_uiFont != null && root != null)
            {
                root.style.unityFontDefinition = new StyleFontDefinition(_uiFont);
            }
        }

        private void EnsureInput()
        {
            if (_input == null)
            {
                _input = new TenTidesInput();
                InputRebindStore.ApplySavedOverrides(_input);
                _ownsInput = true;
            }
        }
    }
}
