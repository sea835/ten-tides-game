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
    /// Runs a 3-angle fixed-camera benchmark (2s settle + 10s measure per angle),
    /// logs one "[Bench]" summary line per angle, and writes bench.json to persistentDataPath.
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
            public float settleSeconds;
            public float measureSeconds;
            public AngleResult[] angles;
        }

        private enum State
        {
            Idle,
            Settling,
            Measuring
        }

        [Header("Scene References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private FreeCam freeCam;
        [SerializeField] private CrowdSim crowdSim;
        [SerializeField] private Terrain terrain;

        [Header("Timing")]
        [SerializeField] private float settleSeconds = 2f;
        [SerializeField] private float measureSeconds = 10f;

        [Header("Camera Angles")]
        [SerializeField] private CameraAngle[] angles;

        private readonly List<float> _frameTimesMs = new List<float>(16384);
        private readonly FrameTiming[] _frameTimings = new FrameTiming[1];
        private readonly List<AngleResult> _results = new List<AngleResult>(3);

        private ProfilerRecorder _drawCallsRecorder;
        private ProfilerRecorder _batchesRecorder;
        private ProfilerRecorder _setPassRecorder;
        private ProfilerRecorder _trianglesRecorder;

        private State _state = State.Idle;
        private int _angleIndex;
        private float _phaseElapsed;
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

        public bool IsRunning => _state != State.Idle;

        private void Reset()
        {
            EnsureDefaultAngles();
        }

        private void Awake()
        {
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
            BeginAngle(0);
            Debug.Log($"[Bench] Started ({angles.Length} angles, settle={settleSeconds:F1}s, measure={measureSeconds:F1}s, quitOnFinish={_quitOnFinish})");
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

            FrameTimingManager.CaptureFrameTimings();
            float dt = Time.unscaledDeltaTime;
            _phaseElapsed += dt;

            if (_state == State.Settling)
            {
                if (_phaseElapsed >= settleSeconds)
                {
                    BeginMeasuring();
                }
                return;
            }

            if (_state == State.Measuring)
            {
                _frameTimesMs.Add(dt * 1000f);

                uint timingCount = FrameTimingManager.GetLatestTimings(1, _frameTimings);
                if (timingCount > 0)
                {
                    double cpuMs = _frameTimings[0].cpuMainThreadFrameTime;
                    if (cpuMs > 0.0)
                    {
                        _cpuSumMs += cpuMs;
                        _cpuSamples++;
                    }
                    double gpuMs = _frameTimings[0].gpuFrameTime;
                    if (gpuMs > 0.0)
                    {
                        _gpuSumMs += gpuMs;
                        _gpuSamples++;
                    }
                }

                if (_drawCallsRecorder.Valid) _drawSum += _drawCallsRecorder.LastValue;
                if (_batchesRecorder.Valid) _batchSum += _batchesRecorder.LastValue;
                if (_setPassRecorder.Valid) _setPassSum += _setPassRecorder.LastValue;
                if (_trianglesRecorder.Valid) _triSum += _trianglesRecorder.LastValue;
                _renderSamples++;

                if (_phaseElapsed >= measureSeconds)
                {
                    FinishCurrentAngle();
                }
            }
        }

        private void BeginAngle(int index)
        {
            _angleIndex = index;
            CameraAngle angle = angles[_angleIndex];
            targetCamera.transform.position = angle.position;
            targetCamera.transform.LookAt(angle.lookAt, Vector3.up);

            _phaseElapsed = 0f;
            _state = State.Settling;
        }

        private void BeginMeasuring()
        {
            _phaseElapsed = 0f;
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
                settleSeconds = settleSeconds,
                measureSeconds = measureSeconds,
                angles = _results.ToArray()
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
            _recordersStarted = false;
        }
    }
}
