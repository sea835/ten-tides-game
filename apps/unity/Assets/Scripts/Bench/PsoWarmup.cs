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
        private bool _traceSaved;
        private string _customPsoPath;

        public bool IsReady { get; private set; }
        public bool IsRecordingPso => _recordMode;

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

            _activePsoCollection = ResolvePsoCollection();
            bool hasShaderVariants = shaderVariantCollection != null && shaderVariantCollection.variantCount > 0 && !shaderVariantCollection.isWarmedUp;
            bool hasPsoStates = _activePsoCollection != null && _activePsoCollection.totalGraphicsStateCount > 0 && !_activePsoCollection.isWarmedUp;

            if (hasShaderVariants || hasPsoStates)
            {
                IsReady = false;
                _stage = WarmupStage.ShowWaitScreen;
                if (showWaitOverlay)
                {
                    CreateWaitOverlay();
                }
            }
            else
            {
                IsReady = true;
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
                    SetWaitText("Warming up shaders & PSOs...");
                    _stage = WarmupStage.WarmingShaderVariants;
                    break;

                case WarmupStage.WarmingShaderVariants:
                    if (shaderVariantCollection != null && shaderVariantCollection.variantCount > 0 && !shaderVariantCollection.isWarmedUp)
                    {
                        bool finished = shaderVariantCollection.WarmUpProgressively(Mathf.Max(1, shaderVariantsPerFrame));
                        SetWaitText($"Warming up shader variants ({shaderVariantCollection.warmedUpVariantCount}/{shaderVariantCollection.variantCount})...");
                        if (!finished)
                        {
                            return;
                        }
                        Debug.Log($"[PsoWarmup] ShaderVariantCollection warmed up ({shaderVariantCollection.variantCount} variants).");
                    }
                    _stage = WarmupStage.WarmingGraphicsStates;
                    break;

                case WarmupStage.WarmingShadersAll:
                    _stage = WarmupStage.WarmingGraphicsStates;
                    break;

                case WarmupStage.WarmingGraphicsStates:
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
                        SetWaitText($"Warming up graphics PSOs ({completed}/{total})...");

                        if (!_activePsoCollection.isWarmedUp && completed < total)
                        {
                            _psoJobHandle = _activePsoCollection.WarmUpProgressively(Mathf.Max(1, psoStatesPerFrame));
                            _hasPendingPsoJob = true;
                            return;
                        }

                        Debug.Log($"[PsoWarmup] GraphicsStateCollection warmed up ({completed}/{total} states, {_activePsoCollection.variantCount} variants).");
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
                _waitUiDoc.panelSettings = _runtimePanelSettings;
            }

            VisualElement root = _waitUiDoc.rootVisualElement;
            if (root == null)
            {
                return;
            }

            root.pickingMode = PickingMode.Ignore;
            _waitRoot = new VisualElement();
            _waitRoot.pickingMode = PickingMode.Ignore;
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

            _waitLabel = new Label("Warming up shaders & PSOs...");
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
