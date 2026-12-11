using System;
using System.Globalization;
using System.Text;
using TenTides.Map;
using Unity.Profiling;
using UnityEngine;

namespace TenTides.Bench
{
    /// <summary>
    /// Máy đo tạm dùng trong trận thật (wave-l perf-gfx): ghi từng khung thời gian khung (ms), "GC Allocated In Frame" (B) và
    /// "Main Thread" (ms) vào bộ đệm tĩnh, để snippet chạy qua execute_code cài một lần rồi đọc kết quả ở lần gọi sau.
    /// Chế độ <c>steady</c>: ghi ngay N khung. Chế độ <c>start</c>: chờ màn tải tắt (RoomMapLoader về Idle + PsoWarmup xong,
    /// sau khi đã thấy đang tải) rồi ghi 6 s đầu trận. Không đụng logic game, tự huỷ khi đủ khung.
    /// </summary>
    public sealed class LivePerfProbe : MonoBehaviour
    {
        /// <summary>Độ dài cửa sổ "đầu trận" (s) của chế độ start.</summary>
        public const float StartWindowSeconds = 6f;
        /// <summary>Ngưỡng khung bị coi là khựng (ms).</summary>
        public const float HitchMs = 50f;
        private const int MaxFrames = 20000;

        private static readonly float[] FrameMs = new float[MaxFrames];
        private static readonly long[] GcBytes = new long[MaxFrames];
        private static readonly float[] MainMs = new float[MaxFrames];
        private static readonly float[] AtSec = new float[MaxFrames];
        private static int _count;
        private static int _target;
        private static string _mode = "";
        private static string _status = "chưa cài";
        private static bool _done;

        private ProfilerRecorder _gc;
        private ProfilerRecorder _main;
        private bool _sawLoading;
        private bool _recording;
        private float _t0;
        private RoomMapLoader _loader;
        private PsoWarmup _pso;

        /// <summary>Cài máy đo. mode = "steady" (ghi ngay <paramref name="frames"/> khung) hoặc "start" (6 s đầu trận).</summary>
        public static string Install(string mode, int frames)
        {
            LivePerfProbe old = FindFirstObjectByType<LivePerfProbe>();
            if (old != null) Destroy(old.gameObject);
            _mode = mode == "start" ? "start" : "steady";
            _target = Mathf.Clamp(frames, 10, MaxFrames);
            _count = 0;
            _done = false;
            _status = _mode == "start" ? "chờ màn tải" : "đang ghi";
            var go = new GameObject("LivePerfProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<LivePerfProbe>();
            return "LivePerfProbe " + _mode + " " + _target;
        }

        private void OnEnable()
        {
            _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            _recording = _mode != "start";
            _t0 = Time.realtimeSinceStartup;
        }

        private void OnDisable()
        {
            _gc.Dispose();
            _main.Dispose();
        }

        private void Update()
        {
            if (_done) return;
            if (!_recording)
            {
                if (_loader == null) _loader = FindFirstObjectByType<RoomMapLoader>();
                if (_pso == null) _pso = FindFirstObjectByType<PsoWarmup>();
                bool loading = (_loader != null && _loader.IsLoading) || (_pso != null && !_pso.IsReady);
                if (loading) { _sawLoading = true; _status = "đang tải"; return; }
                if (!_sawLoading) return;
                _recording = true;
                _t0 = Time.realtimeSinceStartup;
                _status = "đang ghi 6 s đầu trận";
                return;
            }

            if (_count >= MaxFrames) { Finish(); return; }
            float now = Time.realtimeSinceStartup - _t0;
            FrameMs[_count] = Time.unscaledDeltaTime * 1000f;
            GcBytes[_count] = _gc.Valid ? _gc.LastValue : -1;
            MainMs[_count] = _main.Valid ? _main.LastValue * 1e-6f : -1f;
            AtSec[_count] = now;
            _count++;
            bool full = _mode == "start" ? now >= StartWindowSeconds : _count >= _target;
            if (full) Finish();
        }

        private void Finish()
        {
            _done = true;
            _status = "xong";
            Destroy(gameObject);
        }

        /// <summary>Tóm tắt: KB/khung, p50/p95/p99, khung tệ nhất, số khung &gt; 50 ms; đọc được cả khi chưa xong.</summary>
        public static string Report()
        {
            var sb = new StringBuilder();
            sb.Append("mode=").Append(_mode).Append(" status=").Append(_status).Append(" frames=").Append(_count);
            if (_count == 0) return sb.ToString();
            sb.Append(' ').Append(Summarize(FrameMs, GcBytes, MainMs, AtSec, _count));
            return sb.ToString();
        }

        /// <summary>Ngưỡng nghiệm thu của chế độ start (wave M perf-gc2): ≤ 1 khung &gt; 50 ms và không khung &gt; 100 ms trong 6 s đầu.</summary>
        public const int StartMaxOver50 = 1;
        public const float StartMaxFrameMs = 100f;

        /// <summary>Kết luận PASS/FAIL theo ngưỡng + danh sách khung &gt; 50 ms (số thứ tự, giây từ lúc tắt màn tải, ms, KB GC của khung đó).</summary>
        public static string Verdict()
        {
            if (_count == 0) return "status=" + _status + " frames=0 (chưa có dữ liệu)";
            return VerdictOf(FrameMs, GcBytes, AtSec, _count, _mode == "start");
        }

        /// <summary>Phần thuần của <see cref="Verdict"/> (test được).</summary>
        public static string VerdictOf(float[] frameMs, long[] gc, float[] at, int n, bool startMode)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            int over50 = 0;
            float worst = 0f;
            for (int i = 0; i < n; i++)
            {
                if (frameMs[i] > HitchMs)
                {
                    over50++;
                    sb.Append(string.Format(c, " #{0}@{1:F2}s={2:F0}ms/{3:F1}KB", i, at[i], frameMs[i], gc[i] >= 0 ? gc[i] / 1024.0 : -1.0));
                }
                if (frameMs[i] > worst) worst = frameMs[i];
            }
            string verdict;
            if (startMode)
            {
                bool ok = over50 <= StartMaxOver50 && worst <= StartMaxFrameMs;
                verdict = (ok ? "PASS" : "FAIL") + string.Format(c, " (ngưỡng: ≤ {0} khung > {1:F0} ms, không khung > {2:F0} ms)", StartMaxOver50, HitchMs, StartMaxFrameMs);
            }
            else
            {
                verdict = "(steady: không có ngưỡng khựng)";
            }
            return string.Format(c, "{0} frames={1} over{2}ms={3} worst={4:F1}ms hitches:{5}", verdict, n, (int)HitchMs, over50, worst, sb.Length > 0 ? sb.ToString() : " không");
        }

        /// <summary>Phần số học của Report (thuần, test được).</summary>
        public static string Summarize(float[] frameMs, long[] gc, float[] mainMs, float[] at, int n)
        {
            var sorted = new float[n];
            Array.Copy(frameMs, sorted, n);
            Array.Sort(sorted);
            double gcSum = 0;
            int gcN = 0, over = 0, worst = 0;
            double mainSum = 0;
            int mainN = 0;
            for (int i = 0; i < n; i++)
            {
                if (gc[i] >= 0) { gcSum += gc[i]; gcN++; }
                if (mainMs[i] >= 0f) { mainSum += mainMs[i]; mainN++; }
                if (frameMs[i] > HitchMs) over++;
                if (frameMs[i] > frameMs[worst]) worst = i;
            }
            CultureInfo c = CultureInfo.InvariantCulture;
            return string.Format(c,
                "gcKB/frame={0:F2} mainMs={1:F2} p50={2:F2} p95={3:F2} p99={4:F2} worstMs={5:F1}@{6:F2}s over{7}ms={8}",
                gcN > 0 ? gcSum / gcN / 1024.0 : -1.0,
                mainN > 0 ? mainSum / mainN : -1.0,
                Percentile(sorted, 0.50f), Percentile(sorted, 0.95f), Percentile(sorted, 0.99f),
                frameMs[worst], at[worst], (int)HitchMs, over);
        }

        /// <summary>Phân vị trên mảng đã sắp xếp tăng dần (chỉ số làm tròn xuống, như SmokeProbe).</summary>
        public static float Percentile(float[] sorted, float q)
        {
            if (sorted == null || sorted.Length == 0) return 0f;
            int i = Mathf.Clamp((int)(q * (sorted.Length - 1)), 0, sorted.Length - 1);
            return sorted[i];
        }
    }
}
