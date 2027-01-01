using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.LowLevel;
using UnityEngine.Profiling;
using TenTides.Core;
using TenTides.Map;
using Debug = UnityEngine.Debug;

namespace TenTides.Bench
{
    /// <summary>
    /// Đồ nghề chẩn đoán khung khựng: chỉ chạy trong bản Development mở với -profiler-enable -profiler-log-file.
    /// (1) Đánh dấu "TT.Load.*" vào capture theo bước nạp bản đồ. (2) Cắt capture thành nhiều tệp, vì Profiler của Editor chỉ giữ
    /// tối đa 2000 khung khi nạp một tệp — để một tệp thì mất các khung đầu trận.
    /// </summary>
    public sealed class HitchWatch : MonoBehaviour
    {
        public const int ChunkFrames = 1500;
        /// <summary>Trần cứng, dưới giới hạn 2000 khung của Editor.</summary>
        public const int ChunkFramesMax = 1900;

        private RoomMapLoader _maps;
        private string _base;
        private int _chunk;
        private int _frames;
        private float _build;
        private string _lastState = "";

        public static string ChunkPath(string firstPath, int chunk)
        {
            string stem = firstPath.EndsWith(".raw") ? firstPath.Substring(0, firstPath.Length - 4) : firstPath;
            return chunk <= 0 ? stem + ".raw" : $"{stem}.{chunk:000}.raw";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isEditor || !Debug.isDebugBuild || !Profiler.enabled || string.IsNullOrEmpty(Profiler.logFile)) return;
            // Ngăn xếp gọi cho GC.Alloc tốn thêm thời gian nên chỉ bật khi xin.
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-tt-gcstacks") >= 0) Profiler.enableAllocationCallstacks = true;
            var go = new GameObject("HitchWatch");
            DontDestroyOnLoad(go);
            go.AddComponent<HitchWatch>()._base = Profiler.logFile;
        }

        // LateUpdate: coroutine nạp bản đồ chạy sau Update, nên đọc ở đây mới đúng khung vừa làm việc.
        private void LateUpdate()
        {
            if (_maps == null && _frames % 30 == 0) _maps = FindFirstObjectByType<RoomMapLoader>();
            bool loading = _maps != null && _maps.IsLoading;
            if (_maps != null)
            {
                string state = loading ? $"{_maps.Phase}:{Mathf.RoundToInt(_maps.AttachProgress01 * 100f)}" : "Idle";
                if (_maps.BuildProgress01 > _build) Mark("TT.Load.MapBuilt");
                _build = _maps.BuildProgress01;
                if (loading) Mark("TT.Load." + state);
                if (state != _lastState)
                {
                    _lastState = state;
                    Debug.Log($"[Hitch] t={Time.realtimeSinceStartup:F3}s frame={Time.frameCount} load={state}");
                }
            }

            // Cắt tệp ở khung nhẹ: khung đang ghi lúc đổi tệp có thể mất.
            _frames++;
            if (_frames >= ChunkFramesMax || (_frames >= ChunkFrames && !loading && Time.unscaledDeltaTime < 0.03f)) NextChunk();
        }

        private static void Mark(string name)
        {
            using (new ProfilerMarker(name).Auto()) { }
        }

        private void NextChunk()
        {
            _frames = 0;
            Profiler.enabled = false;
            Profiler.logFile = ChunkPath(_base, ++_chunk);
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
        }
    }

    /// <summary>
    /// Bộ ghi khựng nhẹ cho bản phát hành chạy -tt-smoke (hoặc -tt-hitch): mỗi khung trên 50 ms một dòng [Hitch] gồm pha PlayerLoop
    /// ăn thời gian, tên việc (<see cref="HitchLog"/>), số lần GC và lượng cấp phát. Không có cờ thì không cài gì.
    /// </summary>
    public static class HitchRecorder
    {
        public const float ThresholdMs = 50f;
        private const int MaxLines = 300;

        private static string[] s_phases;
        private static long[] s_stamps;
        private static RoomMapLoader s_maps;
        private static PsoWarmup s_pso;
        private static bool s_loading;
        private static float s_loadedAt = -1f;
        private static int s_gc, s_lines, s_frame;
        private static long s_heap;
        // FrameTimingManager trả số trễ vài khung, nên dòng [Hitch] chờ rồi mới ghi.
        private const int TimingDelayFrames = 8;
        private static readonly List<(string line, double ms, int due)> s_pending = new List<(string, double, int)>();
        private static readonly FrameTiming[] s_timings = new FrameTiming[16];
        private static GraphicsStateCollection s_trace;
        private static bool s_tracePso;
        private static int s_states;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isEditor) return;
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-tt-smoke") < 0 && Array.IndexOf(args, "-tt-hitch") < 0) return;

            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            s_phases = new string[loop.subSystemList.Length];
            s_stamps = new long[s_phases.Length];
            for (int i = 0; i < s_phases.Length; i++)
            {
                int phase = i;
                PlayerLoopSystem sys = loop.subSystemList[i];
                s_phases[i] = sys.type.Name;
                var list = new List<PlayerLoopSystem>(sys.subSystemList ?? Array.Empty<PlayerLoopSystem>());
                list.Insert(0, new PlayerLoopSystem { type = typeof(HitchRecorder), updateDelegate = () => Stamp(phase) });
                sys.subSystemList = list.ToArray();
                loop.subSystemList[i] = sys;
            }
            PlayerLoop.SetPlayerLoop(loop);
            HitchLog.Enabled = true;
            s_tracePso = Array.IndexOf(args, "-tt-hitch-pso") >= 0;
            Application.quitting += Finish;
        }

        private static void Stamp(int phase)
        {
            if (phase == 0) EndFrame();
            if (s_stamps[phase] == 0L) s_stamps[phase] = Stopwatch.GetTimestamp(); // FixedUpdate chạy nhiều lần: giữ lần đầu
        }

        private static void EndFrame()
        {
            long now = Stopwatch.GetTimestamp();
            double toMs = 1000.0 / Stopwatch.Frequency;
            float t = Time.realtimeSinceStartup;

            if (s_frame++ % 30 == 0)
            {
                if (s_maps == null) s_maps = UnityEngine.Object.FindFirstObjectByType<RoomMapLoader>();
                if (s_pso == null) s_pso = UnityEngine.Object.FindFirstObjectByType<PsoWarmup>();
            }
            bool loading = (s_maps != null && s_maps.IsLoading) || (s_pso != null && !s_pso.IsReady);
            bool wasLoading = s_loading;
            s_loading = loading;
            if (loading != wasLoading)
            {
                if (!loading) s_loadedAt = t;
                Write($"[Hitch] t={t:F3}s màn tải {(loading ? "bật" : "tắt")}");
                if (!loading && s_tracePso && s_trace == null)
                {
                    s_trace = new GraphicsStateCollection();
                    Write($"[Hitch] theo dõi PSO: BeginTrace={s_trace.BeginTrace()}");
                }
            }

            FrameTimingManager.CaptureFrameTimings();
            while (s_pending.Count > 0 && s_frame >= s_pending[0].due) FlushOne();
            int states = s_trace != null ? s_trace.totalGraphicsStateCount : 0;
            int newStates = states - s_states;
            s_states = states;

            string work = HitchLog.Drain();
            int gc = GC.CollectionCount(0);
            long heap = GC.GetTotalMemory(false);
            double ms = s_stamps[0] == 0L ? 0.0 : (now - s_stamps[0]) * toMs;
            if (ms > ThresholdMs && s_lines < MaxLines)
            {
                s_lines++;
                var sb = new StringBuilder("[Hitch] t=");
                sb.Append(t.ToString("F3")).Append("s ms=").Append(ms.ToString("F0"));
                sb.Append(" tải=").Append(loading || wasLoading ? "có" : "không");
                if (s_loadedAt >= 0f) sb.Append(" sau_tải=").Append((t - s_loadedAt).ToString("F1")).Append('s');
                sb.Append(" pha=");
                long end = now;
                for (int i = s_stamps.Length - 1; i >= 0; i--)
                {
                    if (s_stamps[i] == 0L) continue;
                    double part = (end - s_stamps[i]) * toMs;
                    if (part >= 5.0) sb.Append(s_phases[i]).Append(':').Append(part.ToString("F0")).Append(' ');
                    end = s_stamps[i];
                }
                sb.Append("gc=").Append(gc - s_gc).Append(" heapΔMB=").Append(((heap - s_heap) / 1048576.0).ToString("F1"));
                sb.Append(" việc=").Append(work.Length > 0 ? work : "?");
                if (s_trace != null) sb.Append(" psoMới=").Append(newStates);
                s_pending.Add((sb.ToString(), ms, s_frame + TimingDelayFrames));
            }
            s_gc = gc;
            s_heap = heap;
            Array.Clear(s_stamps, 0, s_stamps.Length);
        }

        /// <summary>Ghép dòng chờ với FrameTiming có cpuFrameTime sát độ dài khung nhất; lệch quá thì nói là không khớp.</summary>
        private static void FlushOne()
        {
            (string line, double ms, int _) = s_pending[0];
            s_pending.RemoveAt(0);
            uint n = FrameTimingManager.GetLatestTimings((uint)s_timings.Length, s_timings);
            int best = -1;
            for (int i = 0; i < n; i++)
                if (best < 0 || Math.Abs(s_timings[i].cpuFrameTime - ms) < Math.Abs(s_timings[best].cpuFrameTime - ms)) best = i;
            if (best < 0 || Math.Abs(s_timings[best].cpuFrameTime - ms) > Math.Max(5.0, ms * 0.2))
            {
                Write(line + " ft=không-khớp");
                return;
            }
            FrameTiming f = s_timings[best];
            Write($"{line} ft={f.cpuFrameTime:F0} gpu={f.gpuFrameTime:F0} main={f.cpuMainThreadFrameTime:F0} chờPresent={f.cpuMainThreadPresentWaitTime:F0} render={f.cpuRenderThreadFrameTime:F0}");
        }

        private static void Finish()
        {
            while (s_pending.Count > 0) FlushOne();
            if (s_trace == null) return;
            s_trace.EndTrace();
            string path = System.IO.Path.Combine(Application.persistentDataPath, "TenTidesHitch.graphicsstate");
            Write($"[Hitch] theo dõi PSO: {s_trace.totalGraphicsStateCount} trạng thái, lưu={s_trace.SaveToFile(path)} tệp=TenTidesHitch.graphicsstate");
        }

        private static void Write(string line) => Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);
    }
}
