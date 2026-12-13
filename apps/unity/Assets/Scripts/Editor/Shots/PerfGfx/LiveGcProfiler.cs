using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine.Profiling;

namespace TenTides.EditorTools.Shots.PerfGfx
{
    /// <summary>
    /// Tìm nguồn GC trong trận thật (Play mode của Editor chính) bằng dữ liệu Profiler có cây gọi: <see cref="Begin"/> bật ghi
    /// Profiler (không cần mở cửa sổ), chơi vài giây, <see cref="Report"/> duyệt HierarchyFrameDataView của các khung đã ghi,
    /// cộng GC "self" (GC của mục trừ phần của mục con) theo đường dẫn "cha › mục" dưới PlayerLoop và in top N B/khung.
    /// Snippet live_gc.cs gọi hai hàm này qua reflection.
    /// </summary>
    public static class LiveGcProfiler
    {
        /// <summary>Xoá khung cũ và bật ghi Profiler (chỉ game, không ghi Editor). Bật thêm call-stack cấp phát nếu được yêu cầu.</summary>
        public static string Begin(bool callstacks)
        {
            ProfilerDriver.ClearAllFrames();
            ProfilerDriver.profileEditor = false;
            Profiler.enableAllocationCallstacks = callstacks;
            ProfilerDriver.enabled = true;
            return "profiler on (callstacks=" + callstacks + ")";
        }

        /// <summary>Tắt ghi, gom tối đa <paramref name="maxFrames"/> khung cuối, trả bảng top <paramref name="top"/> mục GC tự thân.</summary>
        public static string Report(int maxFrames, int top)
        {
            Dictionary<string, double> self = Collect(maxFrames, out int frames, out double frameGc, out string error);
            if (self == null) return error;
            if (frames == 0) return "không đọc được khung nào";
            var sb = new StringBuilder();
            CultureInfo ci = CultureInfo.InvariantCulture;
            sb.AppendFormat(ci, "frames={0} PlayerLoop GC={1:F0} B/frame\n", frames, frameGc / frames);
            int rank = 0;
            foreach (KeyValuePair<string, double> kv in self.OrderByDescending(k => k.Value).Take(top))
            {
                rank++;
                sb.AppendFormat(ci, "{0}. {1:F0} B/frame  {2}\n", rank, kv.Value / frames, kv.Key);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Tắt ghi và cộng GC tự thân (B, tổng trên mọi khung) theo "Cha › mục" dưới PlayerLoop của tối đa <paramref name="maxFrames"/> khung cuối.
        /// Trả null (kèm <paramref name="error"/>) nếu không đọc được khung nào. Dùng chung cho Report và LiveGcSources (wave M).
        /// </summary>
        public static Dictionary<string, double> Collect(int maxFrames, out int frames, out double frameGc, out string error)
        {
            error = null;
            frames = 0;
            frameGc = 0;
            ProfilerDriver.enabled = false;
            Profiler.enableAllocationCallstacks = false;
            int last = ProfilerDriver.lastFrameIndex;
            int first = System.Math.Max(ProfilerDriver.firstFrameIndex, last - maxFrames + 1);
            if (last < 0 || first < 0) { error = "không có khung Profiler (Begin chưa chạy hoặc chưa vào Play)"; return null; }
            var self = new Dictionary<string, double>();
            var total = new Dictionary<string, double>();
            var children = new List<int>();
            var stack = new Stack<(int id, string parent, bool inLoop)>();
            for (int f = first; f <= last; f++)
            {
                using (HierarchyFrameDataView v = ProfilerDriver.GetHierarchyFrameDataView(f, 0,
                           HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnGcMemory, false))
                {
                    if (v == null || !v.valid) continue;
                    frames++;
                    stack.Clear();
                    stack.Push((v.GetRootItemID(), "", false));
                    while (stack.Count > 0)
                    {
                        (int id, string parent, bool inLoop) = stack.Pop();
                        string name = v.GetItemName(id);
                        double gc = v.GetItemColumnDataAsDouble(id, HierarchyFrameDataView.columnGcMemory);
                        children.Clear();
                        v.GetItemChildren(id, children);
                        double childGc = 0;
                        foreach (int c in children) childGc += v.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnGcMemory);
                        bool loop = inLoop || name == "PlayerLoop";
                        if (name == "PlayerLoop") frameGc += gc;
                        string key = string.IsNullOrEmpty(parent) ? name : parent + " › " + name;
                        double own = gc - childGc;
                        if (loop && own > 0.5)
                        {
                            self.TryGetValue(key, out double s);
                            self[key] = s + own;
                            total.TryGetValue(key, out double t);
                            total[key] = t + gc;
                        }
                        foreach (int c in children) stack.Push((c, name, loop));
                    }
                }
            }
            if (frames == 0) { error = "không đọc được khung nào"; return null; }
            return self;
        }
    }
}
