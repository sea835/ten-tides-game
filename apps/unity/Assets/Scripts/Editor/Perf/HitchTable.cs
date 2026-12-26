using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TenTides.EditorTools.Perf
{
    /// <summary>Một mẫu của một luồng trong một khung, theo thứ tự duyệt sâu (cha trước con), như RawFrameDataView.</summary>
    public struct HitchSample
    {
        public string Name;
        public float Ms;
        /// <summary>Số con trực tiếp.</summary>
        public int Children;
        /// <summary>Chỉ dùng cho mẫu "GC.Alloc".</summary>
        public long GcBytes;
    }

    public sealed class HitchRow
    {
        public string Path;
        public float SelfMs;
        public int Calls;
        public long GcBytes;
    }

    public sealed class HitchThread
    {
        public List<HitchRow> TopSelf = new List<HitchRow>();
        public long GcTotal;
        /// <summary>Nơi (đường dẫn cha) cấp phát nhiều byte nhất trong khung.</summary>
        public HitchRow GcTop;
        public long GcMaxBytes;
        public string GcMaxPath = "";
        /// <summary>Chỉ số mẫu GC.Alloc lớn nhất (để tra ngăn xếp gọi); -1 nếu không có.</summary>
        public int GcMaxSample = -1;
        /// <summary>Tổng thời gian luồng chính đứng chờ render/GPU (Gfx.WaitFor*).</summary>
        public float GfxWaitMs;
    }

    /// <summary>Phần thuần của HitchReport (không đụng Profiler) để test bằng dữ liệu giả.</summary>
    public static class HitchTable
    {
        public const string GcAlloc = "GC.Alloc";

        public static HitchThread Summarize(IReadOnlyList<HitchSample> samples, int top = 12)
        {
            var result = new HitchThread();
            var rows = new Dictionary<string, HitchRow>(StringComparer.Ordinal);
            int i = 0;
            while (i < samples.Count) Visit(samples, ref i, "", false, rows, result);
            result.TopSelf = rows.Values.OrderByDescending(r => r.SelfMs).Take(top).ToList();
            result.GcTop = rows.Values.Where(r => r.GcBytes > 0).OrderByDescending(r => r.GcBytes).FirstOrDefault();
            return result;
        }

        private static float Visit(IReadOnlyList<HitchSample> samples, ref int i, string parent, bool waiting,
            Dictionary<string, HitchRow> rows, HitchThread result)
        {
            int index = i++;
            HitchSample s = samples[index];
            bool gc = s.Name == GcAlloc;
            string path = parent.Length == 0 ? s.Name : parent + " > " + s.Name;
            if (gc)
            {
                result.GcTotal += s.GcBytes;
                if (parent.Length > 0) Row(rows, parent).GcBytes += s.GcBytes;
                if (s.GcBytes > result.GcMaxBytes)
                {
                    result.GcMaxBytes = s.GcBytes;
                    result.GcMaxPath = parent;
                    result.GcMaxSample = index;
                }
            }

            bool wait = s.Name.StartsWith("Gfx.WaitFor", StringComparison.Ordinal);
            if (wait && !waiting) result.GfxWaitMs += s.Ms;
            float children = 0f;
            for (int c = 0; c < s.Children && i < samples.Count; c++) children += Visit(samples, ref i, path, waiting || wait, rows, result);
            HitchRow row = Row(rows, path);
            row.SelfMs += Math.Max(0f, s.Ms - children);
            row.Calls++;
            return s.Ms;
        }

        private static HitchRow Row(Dictionary<string, HitchRow> rows, string path)
        {
            if (!rows.TryGetValue(path, out HitchRow r)) rows[path] = r = new HitchRow { Path = path };
            return r;
        }

        public const string CsvHeader = "file,frame,t_s,frame_ms,thread,kind,rank,self_ms,calls,gc_bytes,path";

        /// <summary>Thêm các dòng CSV của một luồng: kind = self (top self-time), gc_top (nơi cấp phát nhiều nhất), gc_max (một lần lớn nhất).</summary>
        public static void AppendCsv(StringBuilder sb, string file, int frame, double t, float frameMs, string thread, HitchThread h)
        {
            string head = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:F3},{3:F1},{4}", Quote(file), frame, t, frameMs, Quote(thread));
            for (int k = 0; k < h.TopSelf.Count; k++)
            {
                HitchRow r = h.TopSelf[k];
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0},self,{1},{2:F2},{3},{4},{5}\n", head, k + 1, r.SelfMs, r.Calls, r.GcBytes, Quote(r.Path));
            }
            if (h.GcTop != null) sb.AppendFormat(CultureInfo.InvariantCulture, "{0},gc_top,1,,,{1},{2}\n", head, h.GcTop.GcBytes, Quote(h.GcTop.Path));
            if (h.GcMaxBytes > 0) sb.AppendFormat(CultureInfo.InvariantCulture, "{0},gc_max,1,,,{1},{2}\n", head, h.GcMaxBytes, Quote(h.GcMaxPath));
        }

        public static void AppendText(StringBuilder sb, string thread, HitchThread h)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture, "  [{0}] GC {1:F2} MB; chờ Gfx {2:F1} ms\n", thread, h.GcTotal / 1048576.0, h.GfxWaitMs);
            foreach (HitchRow r in h.TopSelf)
                sb.AppendFormat(CultureInfo.InvariantCulture, "    {0,8:F2} ms x{1,-5} {2}\n", r.SelfMs, r.Calls, r.Path);
            if (h.GcTop != null) sb.AppendFormat(CultureInfo.InvariantCulture, "    GC nhiều nhất: {0:F2} MB ở {1}\n", h.GcTop.GcBytes / 1048576.0, h.GcTop.Path);
            if (h.GcMaxBytes > 0) sb.AppendFormat(CultureInfo.InvariantCulture, "    GC.Alloc lớn nhất: {0:F2} MB ở {1}\n", h.GcMaxBytes / 1048576.0, h.GcMaxPath);
        }

        private static string Quote(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
    }
}
