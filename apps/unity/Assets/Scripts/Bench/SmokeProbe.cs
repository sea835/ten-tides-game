using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace TenTides.Bench
{
    /// <summary>
    /// Một mẫu đo của một khung (U6 perf). Giá trị âm = không đọc được trong bản build này.
    /// </summary>
    public struct SmokeSample
    {
        /// <summary>FrameTimingManager: CPU luồng chính, CPU luồng render, GPU (ms). Trễ vài khung so với khung hiện tại.</summary>
        public float CpuMain, CpuRender, Gpu;
        /// <summary>Byte cấp phát managed trong khung (recorder "GC Allocated In Frame", hoặc chênh GC.GetTotalMemory khi recorder không có).</summary>
        public long GcBytes;
        public long Draw, Batches, SetPass, Tris;
        /// <summary>Các recorder nhóm Audio, cùng thứ tự <see cref="SmokeRecorders.AudioNames"/>.</summary>
        public double[] Audio;
    }

    /// <summary>
    /// Bộ đo cho bản build: FrameTimingManager (CPU main/render/GPU), ProfilerRecorder (draw call, GC alloc, mọi chỉ số nhóm Audio).
    /// Dùng trong -tt-smoke; không chạy ở bản chơi bình thường.
    /// </summary>
    public sealed class SmokeRecorders : IDisposable
    {
        private readonly FrameTiming[] _timings = new FrameTiming[1];
        private ProfilerRecorder _gc;
        private ProfilerRecorder _draw;
        private ProfilerRecorder _batches;
        private ProfilerRecorder _setPass;
        private ProfilerRecorder _tris;
        private readonly List<ProfilerRecorder> _audio = new List<ProfilerRecorder>();
        private readonly List<string> _audioNames = new List<string>();
        private double[] _audioValues;
        private long _lastTotal;
        private bool _disposed;
        private bool _markedStart;

        public IReadOnlyList<string> AudioNames => _audioNames;

        public SmokeRecorders()
        {
            _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var handles = new List<ProfilerRecorderHandle>(512);
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (ProfilerRecorderHandle h in handles)
            {
                ProfilerRecorderDescription d = ProfilerRecorderHandle.GetDescription(h);
                if (d.Category != ProfilerCategory.Audio) continue;
                _audio.Add(new ProfilerRecorder(h));
                _audioNames.Add(d.Name);
            }
            _audioValues = new double[_audio.Count];
            _lastTotal = GC.GetTotalMemory(false);
        }

        /// <summary>Mô tả những gì đọc được (ghi một lần ở đầu log).</summary>
        public string Describe()
        {
            return $"recorders: gc={_gc.Valid} draw={_draw.Valid} batches={_batches.Valid} setPass={_setPass.Valid} tris={_tris.Valid} audio={_audio.Count} [{string.Join(", ", _audioNames)}]";
        }

        public SmokeSample Sample()
        {
            var s = new SmokeSample { CpuMain = -1f, CpuRender = -1f, Gpu = -1f, Draw = -1, Batches = -1, SetPass = -1, Tris = -1, Audio = _audioValues };
            if (!_markedStart)
            {
                // Mẫu đầu = lúc smoke bắt đầu tính giờ: HitchReport lấy làm t = 0.
                _markedStart = true;
                using (new ProfilerMarker("TT.SmokeT0").Auto()) { }
            }
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timings) > 0)
            {
                if (_timings[0].cpuMainThreadFrameTime > 0.0) s.CpuMain = (float)_timings[0].cpuMainThreadFrameTime;
                if (_timings[0].cpuRenderThreadFrameTime > 0.0) s.CpuRender = (float)_timings[0].cpuRenderThreadFrameTime;
                if (_timings[0].gpuFrameTime > 0.0) s.Gpu = (float)_timings[0].gpuFrameTime;
            }

            long total = GC.GetTotalMemory(false);
            if (_gc.Valid && _gc.Count > 0) s.GcBytes = _gc.LastValue;
            else s.GcBytes = Math.Max(0L, total - _lastTotal);
            _lastTotal = total;
            if (_draw.Valid && _draw.Count > 0) s.Draw = _draw.LastValue;
            if (_batches.Valid && _batches.Count > 0) s.Batches = _batches.LastValue;
            if (_setPass.Valid && _setPass.Count > 0) s.SetPass = _setPass.LastValue;
            if (_tris.Valid && _tris.Count > 0) s.Tris = _tris.LastValue;
            for (int i = 0; i < _audio.Count; i++)
            {
                _audioValues[i] = _audio[i].Valid && _audio[i].Count > 0 ? (double)_audio[i].LastValue : 0.0;
            }
            return s;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _gc.Dispose();
            _draw.Dispose();
            _batches.Dispose();
            _setPass.Dispose();
            _tris.Dispose();
            for (int i = 0; i < _audio.Count; i++) _audio[i].Dispose();
            _audio.Clear();
        }
    }

    /// <summary>Thống kê của một cửa sổ thời gian: fps, phân vị khung, CPU main/render, GPU, GC alloc, draw call, Audio.</summary>
    public sealed class SmokeWindow
    {
        private readonly List<float> _ms = new List<float>(2048);
        private readonly IReadOnlyList<string> _audioNames;
        private readonly double[] _audioSum;
        private readonly double[] _audioMax;
        private double _sum;
        private double _cpuMain, _cpuRender, _gpu;
        private int _nMain, _nRender, _nGpu;
        private long _gcSum, _gcMax;
        private double _draw, _batches, _setPass, _tris;
        private int _nDraw;
        private int _over33, _over100;

        public SmokeWindow(IReadOnlyList<string> audioNames)
        {
            _audioNames = audioNames ?? Array.Empty<string>();
            _audioSum = new double[_audioNames.Count];
            _audioMax = new double[_audioNames.Count];
        }

        public int Frames => _ms.Count;

        public void Add(float dtSeconds, in SmokeSample s)
        {
            float ms = dtSeconds * 1000f;
            _ms.Add(ms);
            _sum += dtSeconds;
            if (ms > 33.4f) _over33++;
            if (ms > 100f) _over100++;
            if (s.CpuMain >= 0f) { _cpuMain += s.CpuMain; _nMain++; }
            if (s.CpuRender >= 0f) { _cpuRender += s.CpuRender; _nRender++; }
            if (s.Gpu >= 0f) { _gpu += s.Gpu; _nGpu++; }
            _gcSum += s.GcBytes;
            if (s.GcBytes > _gcMax) _gcMax = s.GcBytes;
            if (s.Draw >= 0) { _draw += s.Draw; _batches += Math.Max(0, s.Batches); _setPass += Math.Max(0, s.SetPass); _tris += Math.Max(0, s.Tris); _nDraw++; }
            if (s.Audio != null)
            {
                for (int i = 0; i < _audioSum.Length && i < s.Audio.Length; i++)
                {
                    _audioSum[i] += s.Audio[i];
                    if (s.Audio[i] > _audioMax[i]) _audioMax[i] = s.Audio[i];
                }
            }
        }

        public float Percentile(float p)
        {
            if (_ms.Count == 0) return 0f;
            var copy = new List<float>(_ms);
            copy.Sort();
            int idx = Mathf.Clamp(Mathf.CeilToInt(p * copy.Count) - 1, 0, copy.Count - 1);
            return copy[idx];
        }

        public double AvgFps => _sum > 0.0 ? _ms.Count / _sum : 0.0;

        public override string ToString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(256);
            float worst = 0f;
            for (int i = 0; i < _ms.Count; i++) if (_ms[i] > worst) worst = _ms[i];
            sb.Append("frames=").Append(_ms.Count).Append(" avgFps=").Append(AvgFps.ToString("F1", c));
            sb.Append(" frameMs(p50/p95/p99/worst)=").Append(Percentile(0.5f).ToString("F1", c)).Append('/').Append(Percentile(0.95f).ToString("F1", c))
              .Append('/').Append(Percentile(0.99f).ToString("F1", c)).Append('/').Append(worst.ToString("F0", c));
            sb.Append(" framesOver33ms=").Append(_over33).Append(" framesOver100ms=").Append(_over100);
            sb.Append(" worstFrame=").Append(worst.ToString("F0", c)).Append("ms");
            sb.Append(" cpuMain=").Append(_nMain > 0 ? (_cpuMain / _nMain).ToString("F2", c) : "n/a");
            sb.Append(" cpuRender=").Append(_nRender > 0 ? (_cpuRender / _nRender).ToString("F2", c) : "n/a");
            sb.Append(" gpu=").Append(_nGpu > 0 ? (_gpu / _nGpu).ToString("F2", c) : "n/a");
            int n = Math.Max(1, _ms.Count);
            sb.Append(" gcKBperFrame=").Append((_gcSum / 1024.0 / n).ToString("F2", c)).Append(" gcPeakKB=").Append((_gcMax / 1024.0).ToString("F1", c));
            if (_nDraw > 0)
            {
                sb.Append(" draw=").Append((_draw / _nDraw).ToString("F0", c)).Append(" batches=").Append((_batches / _nDraw).ToString("F0", c))
                  .Append(" setPass=").Append((_setPass / _nDraw).ToString("F0", c)).Append(" tris=").Append((_tris / _nDraw).ToString("F0", c));
            }
            for (int i = 0; i < _audioNames.Count; i++)
            {
                if (_audioMax[i] <= 0.0) continue;
                sb.Append(" [").Append(_audioNames[i]).Append(" avg=").Append((_audioSum[i] / n).ToString("G4", c)).Append(" max=").Append(_audioMax[i].ToString("G4", c)).Append(']');
            }
            return sb.ToString();
        }
    }
}
