using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TenTides.EditorTools.Shots.PerfGfx;

namespace TenTides.EditorTools.Shots.PerfGc2
{
    /// <summary>
    /// GC theo nguồn trong trận thật (wave M perf-gc2), dùng bởi snippet live_gc.cs qua reflection. Số theo nguồn lấy từ cây Profiler
    /// (<see cref="LiveGcProfiler.Collect"/>: GC tự thân của từng "Cha › mục" dưới PlayerLoop); tổng/khung và phân phối từng khung lấy từ
    /// <c>TenTides.Bench.LivePerfProbe</c> (ProfilerRecorder "GC Allocated In Frame") cài song song. Mỗi nguồn trọng điểm in kèm ngưỡng PASS/FAIL.
    /// </summary>
    public static class LiveGcSources
    {
        /// <summary>Nguồn trọng điểm: (chuỗi khớp tên mục, ngưỡng B/khung, ghi chú). Ngưỡng cho trạng thái ổn định, Editor + Profiler, ~30 lính, 6 xe.</summary>
        public static readonly (string Match, double MaxBytes, string Note)[] Focus =
        {
            ("NetClient.Update", 300, "gửi move 15 Hz + bộ giả lập mạng (trước 2,3 KB)"),
            ("SoldierAnimator.LateUpdate", 100, "Mathf.Max params (trước 1,4 KB)"),
            ("WeaponController.Update", 300, "Fitting.WithAttachments + closure nạp đạn (trước 2,3 KB)"),
            ("WeaponController.LateUpdate", 300, "Fitting.WithAttachments"),
            ("LocalizationRuntime.LateUpdate", 64, "không duyệt cây mỗi khung"),
            ("CommsController.Update", 64, "Radio.Prune closure"),
            ("KillcamController.Update", 64, "KillcamBuffer.Record foreach IList"),
            ("VehicleWorld.Update", 2500, "còn HeightAt/FlattenSites của Core (đề xuất WarTerrain.cs); sau sửa Core: ≤ 64"),
            ("ExecuteTasks", 5000, "SDK Colyseus: giải mã patch + MsgPack + async void ParseMessage; phần của ta trong đó đã giảm"),
        };

        /// <summary>Tổng PlayerLoop mục tiêu (B/khung).</summary>
        public const double TotalTarget = 2048;

        /// <summary>Tắt ghi Profiler, in tổng và từng nguồn trọng điểm (+ top 12 nguồn bất kỳ) cho tối đa <paramref name="maxFrames"/> khung cuối.</summary>
        public static string Report(int maxFrames)
        {
            Dictionary<string, double> self = LiveGcProfiler.Collect(maxFrames, out int frames, out double frameGc, out string error);
            if (self == null) return error;
            CultureInfo c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            double total = frameGc / frames;
            sb.AppendFormat(c, "frames={0} PlayerLoop GC={1:F0} B/khung (mục tiêu < {2:F0}) {3}\n", frames, total, TotalTarget, total < TotalTarget ? "PASS" : "FAIL");
            foreach ((string match, double max, string note) in Focus)
            {
                double sum = self.Where(kv => kv.Key.Contains(match)).Sum(kv => kv.Value) / frames;
                sb.AppendFormat(c, "{0,-34} {1,8:F0} B/khung  ngưỡng {2,5:F0}  {3}  — {4}\n", match, sum, max, sum <= max ? "PASS" : "FAIL", note);
            }
            sb.AppendLine("-- top 12 nguồn GC tự thân --");
            int rank = 0;
            foreach (KeyValuePair<string, double> kv in self.OrderByDescending(k => k.Value).Take(12))
            {
                rank++;
                sb.AppendFormat(c, "{0}. {1:F0} B/khung  {2}\n", rank, kv.Value / frames, kv.Key);
            }
            return sb.ToString();
        }
    }
}
