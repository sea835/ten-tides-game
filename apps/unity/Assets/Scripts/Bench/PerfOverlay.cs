using System;
using System.Text;
using TenTides.Input;
using TenTides.Net;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TenTides.Bench
{
    /// <summary>
    /// In-game performance overlay toggled by Input System action "Player/ToggleStats" (F3),
    /// mirroring the web F3 perfStats panel without per-frame allocations.
    /// </summary>
    public class PerfOverlay : MonoBehaviour
    {
        private const int SampleCapacity = 4096;
        private const float RefreshIntervalSeconds = 0.25f;
        private const float WindowSeconds = 1.0f;
        private const float PingIntervalSeconds = 2.0f;

        private struct FrameSample
        {
            public float Time;
            public float DeltaMs;
            public long GcAllocBytes;
        }

        [Header("UI Toolkit")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private PanelSettings panelSettings;
        [SerializeField] private bool startVisible;

        private readonly FrameSample[] _samples = new FrameSample[SampleCapacity];
        private readonly FrameTiming[] _frameTimings = new FrameTiming[1];
        private readonly StringBuilder _sb = new StringBuilder(512);

        private TenTidesInput _input;
        private InputAction _toggleAction;

        private PanelSettings _runtimePanelSettings;
        private Font _monoFont;
        private VisualElement _panel;
        private Label _headerLabel;
        private Label _bodyLabel;

        private ProfilerRecorder _drawCallsRecorder;
        private ProfilerRecorder _batchesRecorder;
        private ProfilerRecorder _setPassRecorder;
        private ProfilerRecorder _trianglesRecorder;
        private ProfilerRecorder _cpuMainRecorder;
        private ProfilerRecorder _cpuRenderRecorder;
        private ProfilerRecorder _gcAllocRecorder;

        private bool _visible;
        private bool _recordersActive;
        private int _sampleHead;
        private int _sampleCount;
        private float _lastRefreshTime;
        private int _lastGc0;
        private int _lastGc1;
        private int _lastGc2;
        private int _gcSessionTotal;
        private bool _gcInitialized;
        private NetClient _netClient;
        private float _nextPingTime;

        public bool IsVisible => _visible;

        private void Awake()
        {
            _visible = startVisible;

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-perf", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "-stats", StringComparison.OrdinalIgnoreCase))
                {
                    _visible = true;
                    break;
                }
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
                    _runtimePanelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                    _runtimePanelSettings.sortingOrder = 100;
                    // PanelSettings tạo bằng mã không có theme nên cần gắn theme mặc định (assembly không tham chiếu TenTides.UI.Frame).
                    _runtimePanelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("TenTidesTheme");
                    uiDocument.panelSettings = _runtimePanelSettings;
                }
            }

            _input = new TenTidesInput();
            InputRebindStore.ApplySavedOverrides(_input);
            _toggleAction = _input.Player.ToggleStats;
        }

        private void OnEnable()
        {
            if (_toggleAction != null)
            {
                _toggleAction.performed += OnToggleStatsPerformed;
                _toggleAction.Enable();
            }

            BuildUi();
            ApplyVisibility();

            if (_visible)
            {
                StartRecorders();
                _lastRefreshTime = Time.realtimeSinceStartup - RefreshIntervalSeconds;
            }
        }

        private void OnDisable()
        {
            if (_toggleAction != null)
            {
                _toggleAction.performed -= OnToggleStatsPerformed;
                _toggleAction.Disable();
            }

            DisposeRecorders();
            _panel = null;
            _headerLabel = null;
            _bodyLabel = null;
        }

        private void OnDestroy()
        {
            DisposeRecorders();

            if (_input != null)
            {
                if (Application.isPlaying)
                {
                    _input.Dispose();
                }
                else
                {
                    DestroyImmediate(_input.asset);
                }
                _input = null;
                _toggleAction = null;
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

        public void SetVisible(bool visible)
        {
            if (_visible == visible)
            {
                return;
            }

            _visible = visible;
            ApplyVisibility();

            if (_visible)
            {
                StartRecorders();
                _lastRefreshTime = Time.realtimeSinceStartup - RefreshIntervalSeconds;
            }
            else
            {
                DisposeRecorders();
            }
        }

        public void Toggle()
        {
            SetVisible(!_visible);
        }

        private void OnToggleStatsPerformed(InputAction.CallbackContext _)
        {
            Toggle();
        }

        private void Update()
        {
            if (!_visible)
            {
                return;
            }

            FrameTimingManager.CaptureFrameTimings();

            float now = Time.realtimeSinceStartup;
            float dtMs = Time.unscaledDeltaTime * 1000f;
            long gcAllocBytes = _gcAllocRecorder.Valid ? _gcAllocRecorder.LastValue : 0L;

            _samples[_sampleHead] = new FrameSample
            {
                Time = now,
                DeltaMs = dtMs,
                GcAllocBytes = gcAllocBytes
            };
            _sampleHead = (_sampleHead + 1) % SampleCapacity;
            if (_sampleCount < SampleCapacity)
            {
                _sampleCount++;
            }

            int gc0 = GC.CollectionCount(0);
            int gc1 = GC.CollectionCount(1);
            int gc2 = GC.CollectionCount(2);
            if (!_gcInitialized)
            {
                _lastGc0 = gc0;
                _lastGc1 = gc1;
                _lastGc2 = gc2;
                _gcInitialized = true;
            }
            else
            {
                int delta = (gc0 - _lastGc0) + (gc1 - _lastGc1) + (gc2 - _lastGc2);
                if (delta > 0)
                {
                    _gcSessionTotal += delta;
                }
                _lastGc0 = gc0;
                _lastGc1 = gc1;
                _lastGc2 = gc2;
            }

            PingServerIfDue(now);

            if (now - _lastRefreshTime >= RefreshIntervalSeconds)
            {
                _lastRefreshTime = now;
                RefreshText(now, gcAllocBytes);
            }
        }

        // Netgraph: ping bằng Room.Ping mỗi 2 s (chỉ khi overlay đang hiện và đã kết nối).
        private void PingServerIfDue(float now)
        {
            if (now < _nextPingTime)
            {
                return;
            }

            _nextPingTime = now + PingIntervalSeconds;
            if (_netClient == null)
            {
                _netClient = FindFirstObjectByType<NetClient>();
            }

            if (_netClient != null)
            {
                _netClient.RequestPing();
            }
        }

        private void BuildUi()
        {
            if (uiDocument == null)
            {
                return;
            }

            VisualElement root = uiDocument.rootVisualElement;
            if (root == null)
            {
                return;
            }

            root.pickingMode = PickingMode.Ignore;
            root.Clear();

            if (_monoFont == null)
            {
                _monoFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Menlo", "SF Mono", "Consolas", "DejaVu Sans Mono", "Courier New" },
                    12);
            }

            _panel = new VisualElement();
            _panel.pickingMode = PickingMode.Ignore;
            _panel.style.position = Position.Absolute;
            _panel.style.left = 14f;
            _panel.style.top = 14f;
            _panel.style.paddingLeft = 10f;
            _panel.style.paddingRight = 10f;
            _panel.style.paddingTop = 8f;
            _panel.style.paddingBottom = 8f;
            _panel.style.backgroundColor = new Color(0f, 0f, 0f, 0.74f);
            _panel.style.borderTopLeftRadius = 8f;
            _panel.style.borderTopRightRadius = 8f;
            _panel.style.borderBottomLeftRadius = 8f;
            _panel.style.borderBottomRightRadius = 8f;

            _headerLabel = new Label("0 FPS");
            _headerLabel.pickingMode = PickingMode.Ignore;
            _headerLabel.style.fontSize = 15f;
            _headerLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _headerLabel.style.color = new Color(0.624f, 0.910f, 0.439f, 1f);
            _headerLabel.style.marginBottom = 2f;
            _headerLabel.style.paddingLeft = 0f;
            _headerLabel.style.paddingRight = 0f;
            _headerLabel.style.paddingTop = 0f;
            _headerLabel.style.paddingBottom = 0f;

            _bodyLabel = new Label();
            _bodyLabel.pickingMode = PickingMode.Ignore;
            _bodyLabel.style.fontSize = 12f;
            _bodyLabel.style.color = new Color(0.847f, 0.961f, 0.784f, 1f);
            _bodyLabel.style.whiteSpace = WhiteSpace.Pre;
            _bodyLabel.style.paddingLeft = 0f;
            _bodyLabel.style.paddingRight = 0f;
            _bodyLabel.style.paddingTop = 0f;
            _bodyLabel.style.paddingBottom = 0f;

            if (_monoFont != null)
            {
                var fontDef = new StyleFontDefinition(_monoFont);
                _headerLabel.style.unityFontDefinition = fontDef;
                _bodyLabel.style.unityFontDefinition = fontDef;
            }

            _panel.Add(_headerLabel);
            _panel.Add(_bodyLabel);
            root.Add(_panel);
        }

        private void ApplyVisibility()
        {
            if (_panel != null)
            {
                _panel.style.display = _visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void RefreshText(float now, long lastGcAllocBytes)
        {
            if (_headerLabel == null || _bodyLabel == null)
            {
                return;
            }

            float cutoff = now - WindowSeconds;
            int count = 0;
            double sumMs = 0.0;
            float worstMs = 0f;
            long peakGcBytes = 0L;

            for (int i = 0; i < _sampleCount; i++)
            {
                int idx = (_sampleHead - 1 - i + SampleCapacity) % SampleCapacity;
                FrameSample s = _samples[idx];
                if (s.Time < cutoff)
                {
                    break;
                }

                count++;
                sumMs += s.DeltaMs;
                if (s.DeltaMs > worstMs)
                {
                    worstMs = s.DeltaMs;
                }
                if (s.GcAllocBytes > peakGcBytes)
                {
                    peakGcBytes = s.GcAllocBytes;
                }
            }

            double avgMs = count > 0 ? sumMs / count : 0.0;
            double fps = sumMs > 0.0 ? (count * 1000.0) / sumMs : 0.0;

            double cpuMainMs = -1.0;
            double cpuRenderMs = -1.0;
            double gpuMs = -1.0;

            uint timingCount = FrameTimingManager.GetLatestTimings(1, _frameTimings);
            if (timingCount > 0)
            {
                if (_frameTimings[0].cpuMainThreadFrameTime > 0.0)
                {
                    cpuMainMs = _frameTimings[0].cpuMainThreadFrameTime;
                }
                if (_frameTimings[0].cpuRenderThreadFrameTime > 0.0)
                {
                    cpuRenderMs = _frameTimings[0].cpuRenderThreadFrameTime;
                }
                if (_frameTimings[0].gpuFrameTime > 0.0)
                {
                    gpuMs = _frameTimings[0].gpuFrameTime;
                }
            }

            if (cpuMainMs <= 0.0 && _cpuMainRecorder.Valid && _cpuMainRecorder.LastValue > 0)
            {
                cpuMainMs = _cpuMainRecorder.LastValue * 1e-6;
            }
            if (cpuRenderMs <= 0.0 && _cpuRenderRecorder.Valid && _cpuRenderRecorder.LastValue > 0)
            {
                cpuRenderMs = _cpuRenderRecorder.LastValue * 1e-6;
            }

            long draws = _drawCallsRecorder.Valid ? _drawCallsRecorder.LastValue : -1;
            long batches = _batchesRecorder.Valid ? _batchesRecorder.LastValue : -1;
            long setPass = _setPassRecorder.Valid ? _setPassRecorder.LastValue : -1;
            long tris = _trianglesRecorder.Valid ? _trianglesRecorder.LastValue : -1;

            _sb.Clear();
            _sb.Append(Mathf.RoundToInt((float)fps));
            _sb.Append(" FPS  (cap ");
            if (Application.targetFrameRate > 0)
            {
                _sb.Append(Application.targetFrameRate);
            }
            else
            {
                _sb.Append("inf");
            }
            _sb.Append(')');
            _headerLabel.text = _sb.ToString();

            _sb.Clear();
            _sb.Append("frame ");
            AppendFixed(_sb, avgMs, 1);
            _sb.Append(" ms · worst 1s ");
            AppendFixed(_sb, worstMs, 1);
            _sb.Append(" ms\n");

            _sb.Append("CPU main ");
            AppendMsOrNa(_sb, cpuMainMs);
            _sb.Append(" · render ");
            AppendMsOrNa(_sb, cpuRenderMs);
            _sb.Append(" · GPU ");
            AppendMsOrNa(_sb, gpuMs);
            _sb.Append('\n');

            _sb.Append("draw ");
            AppendCompactOrNa(_sb, draws);
            _sb.Append(" · batch ");
            AppendCompactOrNa(_sb, batches);
            _sb.Append(" · SetPass ");
            AppendCompactOrNa(_sb, setPass);
            _sb.Append(" · tris ");
            AppendCompactOrNa(_sb, tris);
            _sb.Append('\n');

            _sb.Append("GC alloc ");
            if (_gcAllocRecorder.Valid)
            {
                AppendBytes(_sb, lastGcAllocBytes);
                _sb.Append("/f (peak 1s ");
                AppendBytes(_sb, peakGcBytes);
                _sb.Append(')');
            }
            else
            {
                _sb.Append("n/a");
            }
            _sb.Append(" · GC x");
            _sb.Append(_gcSessionTotal);
            _sb.Append(" (");
            _sb.Append(_lastGc0);
            _sb.Append('/');
            _sb.Append(_lastGc1);
            _sb.Append('/');
            _sb.Append(_lastGc2);
            _sb.Append(')');

            if (_netClient != null && _netClient.IsConnected)
            {
                _sb.Append('\n');
                _netClient.Graph.AppendSummary(_sb, Time.realtimeSinceStartupAsDouble, NetInterp.INTERP_DELAY);
            }

            _bodyLabel.text = _sb.ToString();
        }

        private void StartRecorders()
        {
            if (_recordersActive)
            {
                return;
            }

            _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            _setPassRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _cpuMainRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Main Thread Frame Time");
            _cpuRenderRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Render Thread Frame Time");
            _gcAllocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _recordersActive = true;
        }

        private void DisposeRecorders()
        {
            if (!_recordersActive)
            {
                return;
            }

            if (_drawCallsRecorder.Valid) _drawCallsRecorder.Dispose();
            if (_batchesRecorder.Valid) _batchesRecorder.Dispose();
            if (_setPassRecorder.Valid) _setPassRecorder.Dispose();
            if (_trianglesRecorder.Valid) _trianglesRecorder.Dispose();
            if (_cpuMainRecorder.Valid) _cpuMainRecorder.Dispose();
            if (_cpuRenderRecorder.Valid) _cpuRenderRecorder.Dispose();
            if (_gcAllocRecorder.Valid) _gcAllocRecorder.Dispose();
            _recordersActive = false;
        }

        private static void AppendMsOrNa(StringBuilder sb, double ms)
        {
            if (ms < 0.0)
            {
                sb.Append("n/a");
                return;
            }
            AppendFixed(sb, ms, 2);
            sb.Append(" ms");
        }

        private static void AppendCompactOrNa(StringBuilder sb, long value)
        {
            if (value < 0)
            {
                sb.Append("n/a");
                return;
            }
            if (value >= 1_000_000L)
            {
                AppendFixed(sb, value / 1_000_000.0, 2);
                sb.Append('M');
            }
            else if (value >= 1_000L)
            {
                AppendFixed(sb, value / 1_000.0, 1);
                sb.Append('k');
            }
            else
            {
                sb.Append(value);
            }
        }

        private static void AppendBytes(StringBuilder sb, long bytes)
        {
            if (bytes >= 1024L * 1024L)
            {
                AppendFixed(sb, bytes / (1024.0 * 1024.0), 2);
                sb.Append(" MB");
            }
            else if (bytes >= 1024L)
            {
                AppendFixed(sb, bytes / 1024.0, 1);
                sb.Append(" KB");
            }
            else
            {
                sb.Append(bytes);
                sb.Append(" B");
            }
        }

        private static void AppendFixed(StringBuilder sb, double value, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                sb.Append("0");
                return;
            }

            if (value < 0.0)
            {
                sb.Append('-');
                value = -value;
            }

            long scale = decimals == 1 ? 10L : 100L;
            long scaled = (long)Math.Round(value * scale, MidpointRounding.AwayFromZero);
            long whole = scaled / scale;
            long frac = scaled % scale;

            sb.Append(whole);
            sb.Append('.');
            if (decimals == 2 && frac < 10)
            {
                sb.Append('0');
            }
            sb.Append(frac);
        }
    }
}
