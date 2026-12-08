using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Bench
{
    /// <summary>
    /// Runs a 3-angle fixed-camera benchmark (settle + 10s measure per angle),
    /// logs one "[Bench]" summary line per angle plus "[Bench] spikes" summary,
    /// and writes bench.json (including spikes > 12 ms) to persistentDataPath.
    /// </summary>
    public class Bench : MonoBehaviour
    {
        [Serializable]
        public struct CameraAngle
        {
            public string name;
            public Vector3 position;
            public Vector3 lookAt;
        }

        [Serializable]
        private class AngleResult
        {
            public int index;
            public string name;
            public int frames;
            public float durationSec;
            public float avgFps;
            public float p50Ms;
            public float p99Ms;
            public float worstMs;
            public double cpuMainMs;
            public double gpuMs;
            public long drawCalls;
            public long batches;
            public long setPassCalls;
            public long triangles;
        }

        [Serializable]
        private class SpikeEntry
        {
            public int angleIndex;
            public string angleName;
            public float timeSec;
            public float totalTimeSec;
            public float frameMs;
            public double cpuMainMs;
            public double cpuRenderMs;
            public double gpuMs;
            public long gcAllocBytes;
            public int gcCollections;
            public int shaderCompileCount;
            public double shaderCompileMs;
        }

        [Serializable]
        private class BenchReport
        {
            public string timestampUtc;
            public string unityVersion;
            public string platform;
            public string deviceModel;
            public string processorType;
            public string graphicsDeviceName;
            public int screenWidth;
            public int screenHeight;
            public int soldierCount;
            public float firstAngleSettleSeconds;
            public float settleSeconds;
            public float measureSeconds;
            public float spikeThresholdMs;
            public int totalSpikes;
            public float maxSpikeMs;
            public AngleResult[] angles;
            public SpikeEntry[] spikes;
        }

        private enum State
        {
            Idle,
            WarmingUp,
            Settling,
            Measuring
        }

        [Header("Scene References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private FreeCam freeCam;
        [SerializeField] private CrowdSim crowdSim;
        [SerializeField] private Terrain terrain;
        [SerializeField] private PsoWarmup psoWarmup;

        [Header("Timing")]
        [SerializeField] private float firstAngleSettleSeconds = 5f;
        [SerializeField] private float settleSeconds = 2.5f;
        [SerializeField] private float measureSeconds = 10f;

        [Header("Spike Recording")]
        [SerializeField] private float spikeThresholdMs = 12f;
        [SerializeField] private int maxRecordedSpikes = 50;

        [Header("Camera Angles")]
        [SerializeField] private CameraAngle[] angles;

        private readonly List<float> _frameTimesMs = new List<float>(16384);
        private readonly FrameTiming[] _frameTimings = new FrameTiming[1];
        private readonly List<AngleResult> _results = new List<AngleResult>(3);
        private readonly List<SpikeEntry> _spikes = new List<SpikeEntry>(50);

        private ProfilerRecorder _drawCallsRecorder;
        private ProfilerRecorder _batchesRecorder;
        private ProfilerRecorder _setPassRecorder;
        private ProfilerRecorder _trianglesRecorder;
        private ProfilerRecorder _gcAllocRecorder;
        private ProfilerRecorder _cpuMainRecorder;
        private ProfilerRecorder _cpuRenderRecorder;
        private ProfilerRecorder _shaderCreateRecorder;
        private ProfilerRecorder _shaderParseRecorder;
        private ProfilerRecorder _psoCreateRecorder;

        private State _state = State.Idle;
        private int _angleIndex;
        private float _phaseElapsed;
        private float _currentSettleTarget;
        private float _totalMeasureElapsed;
        private int _skipFrames;
        private bool _quitOnFinish;
        private bool _recordersStarted;

        private int _prevVSync;
        private int _prevTargetFps;
        private bool _prevFreeCamEnabled;
        private bool _prevRunInBackground;

        private double _cpuSumMs;
        private int _cpuSamples;
        private double _gpuSumMs;
        private int _gpuSamples;
        private long _drawSum;
        private long _batchSum;
        private long _setPassSum;
        private long _triSum;
        private int _renderSamples;

        private int _prevGc0;
        private int _prevGc1;
        private int _prevGc2;
        private int _totalSpikes;
        private float _maxSpikeMs;
        private int _shaderSpikeCount;
        private int _gcSpikeCount;

        public bool IsRunning => _state != State.Idle;

        private void Reset()
        {
            EnsureDefaultAngles();
        }

        private void Awake()
        {
            // -quality <chỉ số|tên> (Low/Medium/High): đo cùng mức đồ hoạ giữa các lần, mặc định project là Medium.
            string[] cli = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < cli.Length; i++)
            {
                if (!string.Equals(cli[i], "-quality", StringComparison.OrdinalIgnoreCase)) continue;
                int level = int.TryParse(cli[i + 1], out int n) ? n : Array.FindIndex(QualitySettings.names, q => string.Equals(q, cli[i + 1], StringComparison.OrdinalIgnoreCase));
                if (level >= 0 && level < QualitySettings.names.Length) QualitySettings.SetQualityLevel(level, true);
                Debug.Log($"[Bench] quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            }
            if (targetCamera == null)
            {
                targetCamera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            }
            if (freeCam == null && targetCamera != null)
            {
                freeCam = targetCamera.GetComponent<FreeCam>();
            }
            if (crowdSim == null)
            {
                crowdSim = FindFirstObjectByType<CrowdSim>();
            }
            if (terrain == null)
            {
                terrain = Terrain.activeTerrain != null ? Terrain.activeTerrain : FindFirstObjectByType<Terrain>();
            }
            if (psoWarmup == null)
            {
                psoWarmup = GetComponent<PsoWarmup>();
                if (psoWarmup == null)
                {
                    psoWarmup = FindFirstObjectByType<PsoWarmup>();
                }
            }

            if (angles == null || angles.Length == 0)
            {
                EnsureDefaultAngles();
            }
        }

        private void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-bench", StringComparison.OrdinalIgnoreCase))
                {
                    StartBench(quitOnFinish: true);
                    break;
                }
            }
        }

        private void OnDestroy()
        {
            DisposeRecorders();
        }

        private void EnsureDefaultAngles()
        {
            float centerY = 9.5f;
            float baseBlueY = 2.0f;
            float hillY = 28.55f;

            if (terrain != null)
            {
                float tBaseY = terrain.transform.position.y;
                centerY = terrain.SampleHeight(new Vector3(-54f, 0f, 178f)) + tBaseY;
                baseBlueY = terrain.SampleHeight(new Vector3(254f, 0f, -6f)) + tBaseY;
                hillY = terrain.SampleHeight(new Vector3(-210f, 0f, 168f)) + tBaseY;
            }

            angles = new[]
            {
                new CameraAngle
                {
                    name = "BlueBase",
                    position = new Vector3(254f, baseBlueY + 7.5f, -6f),
                    lookAt = new Vector3(0f, 6.5f, 0f)
                },
                new CameraAngle
                {
                    name = "CenterCrowd",
                    position = new Vector3(-42f, centerY + 3.2f, 164f),
                    lookAt = new Vector3(-54f, centerY + 1.1f, 178f)
                },
                new CameraAngle
                {
                    name = "HighHillOverview",
                    position = new Vector3(-210f, hillY + 15f, 168f),
                    lookAt = new Vector3(0f, 6.5f, 0f)
                }
            };
        }

        public void StartBench(bool quitOnFinish = false)
        {
            if (_state != State.Idle)
            {
                return;
            }

            if (targetCamera == null)
            {
                targetCamera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            }
            if (targetCamera == null)
            {
                Debug.LogError("[Bench] No Camera found.");
                return;
            }

            if (angles == null || angles.Length == 0)
            {
                EnsureDefaultAngles();
            }

            _quitOnFinish = quitOnFinish;
            _prevVSync = QualitySettings.vSyncCount;
            _prevTargetFps = Application.targetFrameRate;
            _prevRunInBackground = Application.runInBackground;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;

            if (freeCam != null)
            {
                _prevFreeCamEnabled = freeCam.enabled;
                freeCam.enabled = false;
            }

            StartRecorders();
            _results.Clear();
            _spikes.Clear();
            _totalSpikes = 0;
            _maxSpikeMs = 0f;
            _shaderSpikeCount = 0;
            _gcSpikeCount = 0;
            _totalMeasureElapsed = 0f;
            _prevGc0 = GC.CollectionCount(0);
            _prevGc1 = GC.CollectionCount(1);
            _prevGc2 = GC.CollectionCount(2);

            if (psoWarmup != null && !psoWarmup.IsReady)
            {
                _state = State.WarmingUp;
                Debug.Log("[Bench] Waiting for shader/PSO warmup before starting...");
            }
            else
            {
                BeginBenchAngles();
            }
        }

        private void BeginBenchAngles()
        {
            BeginAngle(0);
            Debug.Log($"[Bench] Started ({angles.Length} angles, firstSettle={Mathf.Max(settleSeconds, firstAngleSettleSeconds):F1}s, settle={settleSeconds:F1}s, measure={measureSeconds:F1}s, quitOnFinish={_quitOnFinish})");
        }

        private void Update()
        {
            if (_state == State.Idle)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.f9Key.wasPressedThisFrame)
                {
                    StartBench(quitOnFinish: false);
                }
                return;
            }

            if (_state == State.WarmingUp)
            {
                if (psoWarmup == null || psoWarmup.IsReady)
                {
                    BeginBenchAngles();
                }
                return;
            }

            FrameTimingManager.CaptureFrameTimings();

            if (_skipFrames > 0)
            {
                _skipFrames--;
                // Keep GC baseline synced across skipped transition frames.
                _prevGc0 = GC.CollectionCount(0);
                _prevGc1 = GC.CollectionCount(1);
                _prevGc2 = GC.CollectionCount(2);
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _phaseElapsed += dt;

            if (_state == State.Settling)
            {
                if (_phaseElapsed >= _currentSettleTarget)
                {
                    BeginMeasuring();
                }
                return;
            }

            if (_state == State.Measuring)
            {
                float frameMs = dt * 1000f;
                _totalMeasureElapsed += dt;
                _frameTimesMs.Add(frameMs);

                double cpuMainMs = -1.0;
                double cpuRenderMs = -1.0;
                double gpuMs = -1.0;

                uint timingCount = FrameTimingManager.GetLatestTimings(1, _frameTimings);
                if (timingCount > 0)
                {
                    if (_frameTimings[0].cpuMainThreadFrameTime > 0.0)
                    {
                        cpuMainMs = _frameTimings[0].cpuMainThreadFrameTime;
                        _cpuSumMs += cpuMainMs;
                        _cpuSamples++;
                    }
                    if (_frameTimings[0].cpuRenderThreadFrameTime > 0.0)
                    {
                        cpuRenderMs = _frameTimings[0].cpuRenderThreadFrameTime;
                    }
                    if (_frameTimings[0].gpuFrameTime > 0.0)
                    {
                        gpuMs = _frameTimings[0].gpuFrameTime;
                        _gpuSumMs += gpuMs;
                        _gpuSamples++;
                    }
                }

                if (cpuMainMs <= 0.0 && _cpuMainRecorder.Valid && _cpuMainRecorder.LastValue > 0)
                {
                    cpuMainMs = _cpuMainRecorder.LastValue * 1e-6;
                    _cpuSumMs += cpuMainMs;
                    _cpuSamples++;
                }
                if (cpuRenderMs <= 0.0 && _cpuRenderRecorder.Valid && _cpuRenderRecorder.LastValue > 0)
                {
                    cpuRenderMs = _cpuRenderRecorder.LastValue * 1e-6;
                }

                if (_drawCallsRecorder.Valid) _drawSum += _drawCallsRecorder.LastValue;
                if (_batchesRecorder.Valid) _batchSum += _batchesRecorder.LastValue;
                if (_setPassRecorder.Valid) _setPassSum += _setPassRecorder.LastValue;
                if (_trianglesRecorder.Valid) _triSum += _trianglesRecorder.LastValue;
                _renderSamples++;

                int gc0 = GC.CollectionCount(0);
                int gc1 = GC.CollectionCount(1);
                int gc2 = GC.CollectionCount(2);
                int gcDelta = (gc0 - _prevGc0) + (gc1 - _prevGc1) + (gc2 - _prevGc2);
                _prevGc0 = gc0;
                _prevGc1 = gc1;
                _prevGc2 = gc2;

                if (frameMs > spikeThresholdMs)
                {
                    RecordSpike(frameMs, cpuMainMs, cpuRenderMs, gpuMs, gcDelta);
                }

                if (_phaseElapsed >= measureSeconds)
                {
                    FinishCurrentAngle();
                }
            }
        }

        private void RecordSpike(float frameMs, double cpuMainMs, double cpuRenderMs, double gpuMs, int gcDelta)
        {
            _totalSpikes++;
            if (frameMs > _maxSpikeMs)
            {
                _maxSpikeMs = frameMs;
            }

            long gcAllocBytes = _gcAllocRecorder.Valid ? _gcAllocRecorder.LastValue : -1L;

            bool anyShaderRecorderValid = _shaderCreateRecorder.Valid || _shaderParseRecorder.Valid || _psoCreateRecorder.Valid;
            int shaderCount = anyShaderRecorderValid ? 0 : -1;
            double shaderMs = anyShaderRecorderValid ? 0.0 : -1.0;

            AccumulateMarker(_shaderCreateRecorder, ref shaderCount, ref shaderMs);
            AccumulateMarker(_shaderParseRecorder, ref shaderCount, ref shaderMs);
            AccumulateMarker(_psoCreateRecorder, ref shaderCount, ref shaderMs);

            if (shaderCount > 0 || shaderMs > 0.1)
            {
                _shaderSpikeCount++;
            }
            if (gcDelta > 0)
            {
                _gcSpikeCount++;
            }

            if (_spikes.Count < maxRecordedSpikes)
            {
                CameraAngle angle = angles[_angleIndex];
                _spikes.Add(new SpikeEntry
                {
                    angleIndex = _angleIndex + 1,
                    angleName = angle.name,
                    timeSec = _phaseElapsed,
                    totalTimeSec = _totalMeasureElapsed,
                    frameMs = frameMs,
                    cpuMainMs = cpuMainMs,
                    cpuRenderMs = cpuRenderMs,
                    gpuMs = gpuMs,
                    gcAllocBytes = gcAllocBytes,
                    gcCollections = gcDelta,
                    shaderCompileCount = shaderCount,
                    shaderCompileMs = shaderMs
                });
            }
        }

        private static void AccumulateMarker(in ProfilerRecorder recorder, ref int totalCount, ref double totalMs)
        {
            if (!recorder.Valid || recorder.Count <= 0)
            {
                return;
            }
            ProfilerRecorderSample sample = recorder.GetSample(0);
            if (totalCount >= 0)
            {
                totalCount += (int)sample.Count;
            }
            if (totalMs >= 0.0)
            {
                totalMs += sample.Value * 1e-6;
            }
        }

        private void BeginAngle(int index)
        {
            _angleIndex = index;
            CameraAngle angle = angles[_angleIndex];
            targetCamera.transform.position = angle.position;
            targetCamera.transform.LookAt(angle.lookAt, Vector3.up);

            _currentSettleTarget = index == 0
                ? Mathf.Max(settleSeconds, firstAngleSettleSeconds)
                : settleSeconds;
            _phaseElapsed = 0f;
            // Skip the immediate frame after teleporting the camera so transition cost does not skew settle timing.
            _skipFrames = 1;
            _state = State.Settling;
        }

        private void BeginMeasuring()
        {
            _phaseElapsed = 0f;
            _skipFrames = 1;
            _frameTimesMs.Clear();
            _cpuSumMs = 0.0;
            _cpuSamples = 0;
            _gpuSumMs = 0.0;
            _gpuSamples = 0;
            _drawSum = 0;
            _batchSum = 0;
            _setPassSum = 0;
            _triSum = 0;
            _renderSamples = 0;
            _prevGc0 = GC.CollectionCount(0);
            _prevGc1 = GC.CollectionCount(1);
            _prevGc2 = GC.CollectionCount(2);
            _state = State.Measuring;
        }

        private void FinishCurrentAngle()
        {
            int count = _frameTimesMs.Count;
            float duration = Mathf.Max(0.0001f, _phaseElapsed);
            float avgFps = count / duration;

            float p50 = 0f;
            float p99 = 0f;
            float worst = 0f;
            if (count > 0)
            {
                _frameTimesMs.Sort();
                p50 = _frameTimesMs[(int)(0.50f * (count - 1))];
                int p99Idx = Mathf.Clamp(Mathf.CeilToInt(0.99f * count) - 1, 0, count - 1);
                p99 = _frameTimesMs[p99Idx];
                worst = _frameTimesMs[count - 1];
            }

            double cpuAvg = _cpuSamples > 0 ? _cpuSumMs / _cpuSamples : -1.0;
            double gpuAvg = _gpuSamples > 0 ? _gpuSumMs / _gpuSamples : -1.0;

            long draws = (_drawCallsRecorder.Valid && _renderSamples > 0) ? _drawSum / _renderSamples : -1;
            long batches = (_batchesRecorder.Valid && _renderSamples > 0) ? _batchSum / _renderSamples : -1;
            long setPass = (_setPassRecorder.Valid && _renderSamples > 0) ? _setPassSum / _renderSamples : -1;
            long tris = (_trianglesRecorder.Valid && _renderSamples > 0) ? _triSum / _renderSamples : -1;

            CameraAngle angle = angles[_angleIndex];
            var result = new AngleResult
            {
                index = _angleIndex + 1,
                name = angle.name,
                frames = count,
                durationSec = duration,
                avgFps = avgFps,
                p50Ms = p50,
                p99Ms = p99,
                worstMs = worst,
                cpuMainMs = cpuAvg,
                gpuMs = gpuAvg,
                drawCalls = draws,
                batches = batches,
                setPassCalls = setPass,
                triangles = tris
            };
            _results.Add(result);

            string cpuStr = cpuAvg >= 0.0 ? cpuAvg.ToString("F2", CultureInfo.InvariantCulture) + "ms" : "n/a";
            string gpuStr = gpuAvg >= 0.0 ? gpuAvg.ToString("F2", CultureInfo.InvariantCulture) + "ms" : "n/a";
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[Bench] angle={0}/{1} name={2} fps={3:F1} p50={4:F2}ms p99={5:F2}ms worst={6:F2}ms cpu={7} gpu={8} draws={9} batches={10} setpass={11} tris={12} frames={13}",
                result.index, angles.Length, result.name, result.avgFps,
                result.p50Ms, result.p99Ms, result.worstMs,
                cpuStr, gpuStr,
                result.drawCalls, result.batches, result.setPassCalls, result.triangles, result.frames));

            if (_angleIndex + 1 < angles.Length)
            {
                BeginAngle(_angleIndex + 1);
            }
            else
            {
                CompleteBench();
            }
        }

        private void CompleteBench()
        {
            _state = State.Idle;

            if (psoWarmup != null)
            {
                psoWarmup.FinishRecordingIfActive();
            }

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[Bench] spikes total={0} recorded={1} threshold={2:F1}ms max={3:F2}ms shader={4} gc={5}",
                _totalSpikes, _spikes.Count, spikeThresholdMs, _maxSpikeMs, _shaderSpikeCount, _gcSpikeCount));

            var report = new BenchReport
            {
                timestampUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                platform = Application.platform.ToString(),
                deviceModel = SystemInfo.deviceModel,
                processorType = SystemInfo.processorType,
                graphicsDeviceName = SystemInfo.graphicsDeviceName,
                screenWidth = Screen.width,
                screenHeight = Screen.height,
                soldierCount = crowdSim != null ? crowdSim.SoldierCount : 0,
                firstAngleSettleSeconds = firstAngleSettleSeconds,
                settleSeconds = settleSeconds,
                measureSeconds = measureSeconds,
                spikeThresholdMs = spikeThresholdMs,
                totalSpikes = _totalSpikes,
                maxSpikeMs = _maxSpikeMs,
                angles = _results.ToArray(),
                spikes = _spikes.ToArray()
            };

            string outPath = Path.Combine(Application.persistentDataPath, "bench.json");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath) ?? Application.persistentDataPath);
                File.WriteAllText(outPath, JsonUtility.ToJson(report, true));
                Debug.Log($"[Bench] Wrote {outPath}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Bench] Failed to write {outPath}: {ex}");
            }

            if (_quitOnFinish)
            {
                Application.Quit(0);
            }
            else
            {
                QualitySettings.vSyncCount = _prevVSync;
                Application.targetFrameRate = _prevTargetFps;
                Application.runInBackground = _prevRunInBackground;
                if (freeCam != null)
                {
                    freeCam.enabled = _prevFreeCamEnabled;
                }
            }
        }

        private void StartRecorders()
        {
            if (_recordersStarted)
            {
                return;
            }
            _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            _setPassRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _gcAllocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _cpuMainRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Main Thread Frame Time");
            _cpuRenderRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Render Thread Frame Time");
            _shaderCreateRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shader.CreateGPUProgram");
            _shaderParseRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shader.ParseMainThread");
            _psoCreateRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CreateGraphicsPSOJobFunc");
            _recordersStarted = true;
        }

        private void DisposeRecorders()
        {
            if (!_recordersStarted)
            {
                return;
            }
            if (_drawCallsRecorder.Valid) _drawCallsRecorder.Dispose();
            if (_batchesRecorder.Valid) _batchesRecorder.Dispose();
            if (_setPassRecorder.Valid) _setPassRecorder.Dispose();
            if (_trianglesRecorder.Valid) _trianglesRecorder.Dispose();
            if (_gcAllocRecorder.Valid) _gcAllocRecorder.Dispose();
            if (_cpuMainRecorder.Valid) _cpuMainRecorder.Dispose();
            if (_cpuRenderRecorder.Valid) _cpuRenderRecorder.Dispose();
            if (_shaderCreateRecorder.Valid) _shaderCreateRecorder.Dispose();
            if (_shaderParseRecorder.Valid) _shaderParseRecorder.Dispose();
            if (_psoCreateRecorder.Valid) _psoCreateRecorder.Dispose();
            _recordersStarted = false;
        }
    }
}
