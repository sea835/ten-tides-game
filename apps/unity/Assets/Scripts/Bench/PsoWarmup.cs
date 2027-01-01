using System;
using System.IO;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UIElements;

namespace TenTides.Bench
{
    /// <summary>
    /// Handles startup shader/PSO warmup using Unity 6 GraphicsStateCollection and ShaderVariantCollection,
    /// and supports "-recordpso" to trace graphics states during a bench run for subsequent builds.
    /// </summary>
    public class PsoWarmup : MonoBehaviour
    {
        public const string DefaultPsoFileName = "TenTidesBench.graphicsstate";
        public const string RecommendedAssetPath = "Assets/Settings/TenTidesBench.graphicsstate";

        private enum WarmupStage
        {
            ShowWaitScreen,
            WarmingShaderVariants,
            WarmingShadersAll,
            WarmingGraphicsStates,
            SettleAfterWarmup,
            Done
        }

        [Header("Warmup Assets")]
        [SerializeField] private GraphicsStateCollection graphicsStateCollection;
        [SerializeField] private ShaderVariantCollection shaderVariantCollection;
        [SerializeField] private PanelSettings waitPanelSettings;

        [Header("Budget & Behavior")]
        [SerializeField] private int shaderVariantsPerFrame = 8;
        [SerializeField] private int psoStatesPerFrame = 16;
        [SerializeField] private int postWarmupSettleFrames = 3;
        [SerializeField] private bool showWaitOverlay = true;

        private GraphicsStateCollection _recordingCollection;
        private GraphicsStateCollection _runtimeLoadedCollection;
        private GraphicsStateCollection _activePsoCollection;
        private JobHandle _psoJobHandle;
        private bool _hasPendingPsoJob;

        private UIDocument _waitUiDoc;
        private PanelSettings _runtimePanelSettings;
        private VisualElement _waitRoot;
        private Label _waitLabel;
        private Font _monoFont;

        private WarmupStage _stage = WarmupStage.Done;
        private int _settleFramesRemaining;
        private bool _recordMode;
        private bool _skipWarmup;
        private bool _traceSaved;
        private string _customPsoPath;

        /// <summary>
        /// Bật khi một màn tải riêng (TenTides.UI.Battle.MapLoadingScreen) đã lo phần hiển thị: PsoWarmup chỉ báo tiến độ,
        /// không tự dựng khung chữ chờ của nó nữa.
        /// </summary>
        public static bool ExternalOverlay;

        public bool IsReady { get; private set; }
        public bool IsRecordingPso => _recordMode;
        /// <summary>Tiến độ làm nóng 0–1 (shader biến thể 40%, trạng thái đồ hoạ 60%; thiếu một loại thì loại kia chiếm hết).</summary>
        public float Progress01 { get; private set; }
        /// <summary>Dòng mô tả bước đang chạy (tiếng Việt), rỗng khi xong.</summary>
        public string StageText { get; private set; } = string.Empty;
        private float _variantsFraction;
        private float _statesFraction;
        private bool _hasVariants;
        private bool _hasStates;

        /// <summary>Gộp hai phần tiến độ thành một số 0–1 (hàm thuần để test).</summary>
        public static float CombineProgress(bool hasVariants, float variants01, bool hasStates, float states01)
        {
            if (!hasVariants && !hasStates)
            {
                return 1f;
            }

            if (!hasStates)
            {
                return Mathf.Clamp01(variants01);
            }

            if (!hasVariants)
            {
                return Mathf.Clamp01(states01);
            }

            return Mathf.Clamp01(variants01) * 0.4f + Mathf.Clamp01(states01) * 0.6f;
        }

        public string GetRuntimePsoPath()
        {
            if (!string.IsNullOrEmpty(_customPsoPath))
            {
                return _customPsoPath;
            }
            return Path.Combine(Application.persistentDataPath, DefaultPsoFileName);
        }

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-recordpso", StringComparison.OrdinalIgnoreCase))
                {
                    _recordMode = true;
                }
                else if (string.Equals(args[i], "-nowarmup", StringComparison.OrdinalIgnoreCase))
                {
                    // Để đo so sánh: bỏ làm nóng, vào trận như chưa có bộ ghi trạng thái.
                    _skipWarmup = true;
                }
                else if (string.Equals(args[i], "-psofile", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _customPsoPath = args[i + 1];
                }
            }

            if (_recordMode)
            {
                _recordingCollection = new GraphicsStateCollection();
                bool started = _recordingCollection.BeginTrace();
                Debug.Log($"[PsoWarmup] -recordpso active (BeginTrace={started}). Will save to {GetRuntimePsoPath()}");
                IsReady = true;
                _stage = WarmupStage.Done;
                return;
            }

            if (_skipWarmup)
            {
                Debug.Log("[PsoWarmup] -nowarmup: bỏ qua làm nóng.");
                IsReady = true;
                _stage = WarmupStage.Done;
                return;
            }

            _activePsoCollection = ResolvePsoCollection();
            bool hasShaderVariants = shaderVariantCollection != null && shaderVariantCollection.variantCount > 0 && !shaderVariantCollection.isWarmedUp;
            bool hasPsoStates = _activePsoCollection != null && _activePsoCollection.totalGraphicsStateCount > 0 && !_activePsoCollection.isWarmedUp;

            if (hasShaderVariants || hasPsoStates)
            {
                IsReady = false;
                _hasVariants = hasShaderVariants;
                _hasStates = hasPsoStates;
                Progress01 = 0f;
                StageText = "Đang làm nóng shader…";
                _stage = WarmupStage.ShowWaitScreen;
                if (showWaitOverlay && !ExternalOverlay)
                {
                    CreateWaitOverlay();
                }
            }
            else
            {
                IsReady = true;
                Progress01 = 1f;
                _stage = WarmupStage.Done;
            }
        }

        private void Update()
        {
            if (IsReady || _stage == WarmupStage.Done)
            {
                return;
            }

            switch (_stage)
            {
                case WarmupStage.ShowWaitScreen:
                    // Let one frame render the waiting screen before blocking on shader/PSO warmup.
                    SetWaitText("Đang làm nóng shader…");
                    _stage = WarmupStage.WarmingShaderVariants;
                    break;

                case WarmupStage.WarmingShaderVariants:
                    if (shaderVariantCollection != null && shaderVariantCollection.variantCount > 0 && !shaderVariantCollection.isWarmedUp)
                    {
                        bool finished = shaderVariantCollection.WarmUpProgressively(Mathf.Max(1, shaderVariantsPerFrame));
                        _variantsFraction = shaderVariantCollection.variantCount > 0 ? shaderVariantCollection.warmedUpVariantCount / (float)shaderVariantCollection.variantCount : 1f;
                        StageText = $"Đang làm nóng biến thể shader ({shaderVariantCollection.warmedUpVariantCount}/{shaderVariantCollection.variantCount})…";
                        Progress01 = CombineProgress(_hasVariants, finished ? 1f : _variantsFraction, _hasStates, 0f);
                        SetWaitText(StageText);
                        if (!finished)
                        {
                            return;
                        }
                        Debug.Log($"[PsoWarmup] ShaderVariantCollection warmed up ({shaderVariantCollection.variantCount} variants).");
                    }
                    _variantsFraction = 1f;
                    _stage = WarmupStage.WarmingGraphicsStates;
                    break;

                case WarmupStage.WarmingShadersAll:
                    _stage = WarmupStage.WarmingGraphicsStates;
                    break;

                case WarmupStage.WarmingGraphicsStates:
                    TenTides.Core.HitchLog.Mark("pso");
                    if (_activePsoCollection != null && _activePsoCollection.totalGraphicsStateCount > 0)
                    {
                        if (_hasPendingPsoJob)
                        {
                            if (!_psoJobHandle.IsCompleted)
                            {
                                return;
                            }
                            _psoJobHandle.Complete();
                            _hasPendingPsoJob = false;
                        }

                        int total = _activePsoCollection.totalGraphicsStateCount;
                        int completed = _activePsoCollection.completedWarmupCount;
                        _statesFraction = total > 0 ? completed / (float)total : 1f;
                        StageText = $"Đang làm nóng trạng thái đồ hoạ ({completed}/{total})…";
                        Progress01 = CombineProgress(_hasVariants, 1f, _hasStates, _statesFraction);
                        SetWaitText(StageText);

                        if (!_activePsoCollection.isWarmedUp && completed < total)
                        {
                            _psoJobHandle = _activePsoCollection.WarmUpProgressively(Mathf.Max(1, psoStatesPerFrame));
                            _hasPendingPsoJob = true;
                            return;
                        }

                        Debug.Log($"[PsoWarmup] GraphicsStateCollection warmed up ({completed}/{total} states, {_activePsoCollection.variantCount} variants) at t={Time.realtimeSinceStartup:F2}s.");
                    }

                    _settleFramesRemaining = Mathf.Max(0, postWarmupSettleFrames);
                    _stage = WarmupStage.SettleAfterWarmup;
                    break;

                case WarmupStage.SettleAfterWarmup:
                    if (_settleFramesRemaining > 0)
                    {
                        _settleFramesRemaining--;
                        return;
                    }
                    CompleteWarmup();
                    break;
            }
        }

        public void FinishRecordingIfActive()
        {
            if (!_recordMode || _traceSaved || _recordingCollection == null)
            {
                return;
            }

            _traceSaved = true;
            if (_recordingCollection.isTracing)
            {
                _recordingCollection.EndTrace();
            }

            string outPath = GetRuntimePsoPath();
            try
            {
                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                bool saved = _recordingCollection.SaveToFile(outPath);
                Debug.Log($"[PsoWarmup] Saved PSO trace (saved={saved}, variants={_recordingCollection.variantCount}, states={_recordingCollection.totalGraphicsStateCount}) -> {outPath}");
                Debug.Log($"[PsoWarmup] To bake into build: copy \"{outPath}\" -> \"apps/unity/{RecommendedAssetPath}\" and rebuild TenTides/Build Bench (Mac).");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[PsoWarmup] Failed to save PSO trace to {outPath}: {ex}");
            }
        }

        private void OnApplicationQuit()
        {
            FinishRecordingIfActive();
        }

        private void OnDestroy()
        {
            if (_hasPendingPsoJob)
            {
                _psoJobHandle.Complete();
                _hasPendingPsoJob = false;
            }

            FinishRecordingIfActive();

            if (_recordingCollection != null)
            {
                Destroy(_recordingCollection);
                _recordingCollection = null;
            }
            if (_runtimeLoadedCollection != null)
            {
                Destroy(_runtimeLoadedCollection);
                _runtimeLoadedCollection = null;
            }
            CleanupWaitOverlay();
        }

        private GraphicsStateCollection ResolvePsoCollection()
        {
            if (graphicsStateCollection != null && graphicsStateCollection.totalGraphicsStateCount > 0)
            {
                Debug.Log($"[PsoWarmup] Using serialized GraphicsStateCollection ({graphicsStateCollection.totalGraphicsStateCount} states, {graphicsStateCollection.variantCount} variants).");
                return graphicsStateCollection;
            }

            string runtimePath = GetRuntimePsoPath();
            if (File.Exists(runtimePath))
            {
                _runtimeLoadedCollection = new GraphicsStateCollection();
                if (_runtimeLoadedCollection.LoadFromFile(runtimePath) && _runtimeLoadedCollection.totalGraphicsStateCount > 0)
                {
                    Debug.Log($"[PsoWarmup] Loaded runtime GraphicsStateCollection from {runtimePath} ({_runtimeLoadedCollection.totalGraphicsStateCount} states, {_runtimeLoadedCollection.variantCount} variants).");
                    return _runtimeLoadedCollection;
                }
                Destroy(_runtimeLoadedCollection);
                _runtimeLoadedCollection = null;
            }

            return null;
        }

        private void CompleteWarmup()
        {
            _stage = WarmupStage.Done;
            IsReady = true;
            Progress01 = 1f;
            StageText = string.Empty;
            CleanupWaitOverlay();
        }

        private void CreateWaitOverlay()
        {
            if (_waitUiDoc != null)
            {
                return;
            }

            var go = new GameObject("PsoWarmupOverlay");
            go.transform.SetParent(transform, false);
            _waitUiDoc = go.AddComponent<UIDocument>();

            if (waitPanelSettings != null)
            {
                _waitUiDoc.panelSettings = waitPanelSettings;
            }
            else
            {
                _runtimePanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                _runtimePanelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                _runtimePanelSettings.sortingOrder = 200;
                // PanelSettings tạo bằng mã không có theme nên cần gắn theme mặc định (assembly không tham chiếu TenTides.UI.Frame).
                _runtimePanelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("TenTidesTheme");
                _waitUiDoc.panelSettings = _runtimePanelSettings;
            }

            VisualElement root = _waitUiDoc.rootVisualElement;
            if (root == null)
            {
                return;
            }

            root.pickingMode = PickingMode.Ignore;
            _waitRoot = new VisualElement();
            // Chặn chuột/phím xuống sảnh trong lúc làm nóng (người chơi không bấm Tạo phòng giữa chừng).
            _waitRoot.pickingMode = PickingMode.Position;
            _waitRoot.style.position = Position.Absolute;
            _waitRoot.style.left = 0f;
            _waitRoot.style.right = 0f;
            _waitRoot.style.top = 0f;
            _waitRoot.style.bottom = 0f;
            _waitRoot.style.alignItems = Align.Center;
            _waitRoot.style.justifyContent = Justify.Center;
            _waitRoot.style.backgroundColor = new Color(0.03f, 0.05f, 0.07f, 0.72f);

            _monoFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Menlo", "SF Mono", "Consolas", "Courier New" },
                16);

            _waitLabel = new Label("Đang làm nóng shader…");
            _waitLabel.pickingMode = PickingMode.Ignore;
            _waitLabel.style.fontSize = 18f;
            _waitLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _waitLabel.style.color = new Color(0.847f, 0.961f, 0.784f, 1f);
            _waitLabel.style.paddingLeft = 18f;
            _waitLabel.style.paddingRight = 18f;
            _waitLabel.style.paddingTop = 10f;
            _waitLabel.style.paddingBottom = 10f;
            _waitLabel.style.backgroundColor = new Color(0f, 0f, 0f, 0.8f);
            _waitLabel.style.borderTopLeftRadius = 8f;
            _waitLabel.style.borderTopRightRadius = 8f;
            _waitLabel.style.borderBottomLeftRadius = 8f;
            _waitLabel.style.borderBottomRightRadius = 8f;
            if (_monoFont != null)
            {
                _waitLabel.style.unityFontDefinition = new StyleFontDefinition(_monoFont);
            }

            _waitRoot.Add(_waitLabel);
            root.Add(_waitRoot);
        }

        private void SetWaitText(string text)
        {
            if (_waitLabel != null)
            {
                _waitLabel.text = text;
            }
        }

        private void CleanupWaitOverlay()
        {
            if (_waitUiDoc != null)
            {
                Destroy(_waitUiDoc.gameObject);
                _waitUiDoc = null;
                _waitRoot = null;
                _waitLabel = null;
            }
            if (_runtimePanelSettings != null)
            {
                Destroy(_runtimePanelSettings);
                _runtimePanelSettings = null;
            }
            if (_monoFont != null)
            {
                Destroy(_monoFont);
                _monoFont = null;
            }
        }
    }
}
