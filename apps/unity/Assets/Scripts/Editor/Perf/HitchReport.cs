using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace TenTides.EditorTools.Perf
{
    /// <summary>
    /// Đọc capture .raw của bản Development và liệt kê khung chậm. Chạy: -batchmode -quit -executeMethod
    /// TenTides.EditorTools.Perf.HitchReport.Run, với TT_HITCH_RAW (tệp .raw đầu; các tệp .NNN.raw cạnh nó được đọc theo),
    /// TT_HITCH_OUT (thư mục ra, mặc định cạnh tệp raw), TT_HITCH_MS (ngưỡng, mặc định 50).
    /// </summary>
    public static class HitchReport
    {
        private const int MaxHistory = 2000;
        private const string T0Marker = "TT.SmokeT0";

        private sealed class Hit
        {
            public string File;
            public int Frame;
            public double StartMs;
            public float Ms;
            public string Marks;
            public HitchThread Main, Render;
            public string Stack;
        }

        /// <summary>Số khung Profiler giữ khi nạp tệp. ProfilerUserSettings là lớp nội bộ của Editor nên phải gọi qua reflection.</summary>
        private static int History
        {
            get => (int)HistoryProperty.GetValue(null);
            set => HistoryProperty.SetValue(null, value);
        }

        private static System.Reflection.PropertyInfo HistoryProperty =>
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.Profiling.ProfilerUserSettings")).FirstOrDefault(t => t != null)
                ?.GetProperty("frameCount", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            ?? throw new MissingMemberException("UnityEditor.Profiling.ProfilerUserSettings.frameCount");

        public static void Run()
        {
            try
            {
                Generate();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
        }

        private static void Generate()
        {
            string raw = Environment.GetEnvironmentVariable("TT_HITCH_RAW");
            if (string.IsNullOrEmpty(raw) || !File.Exists(raw)) throw new FileNotFoundException("TT_HITCH_RAW không trỏ tới tệp .raw: " + raw);
            raw = Path.GetFullPath(raw);
            string dir = Path.GetDirectoryName(raw);
            string stem = Path.GetFileNameWithoutExtension(raw);
            string outDir = Environment.GetEnvironmentVariable("TT_HITCH_OUT");
            if (string.IsNullOrEmpty(outDir)) outDir = dir;
            Directory.CreateDirectory(outDir);
            if (!float.TryParse(Environment.GetEnvironmentVariable("TT_HITCH_MS"), NumberStyles.Float, CultureInfo.InvariantCulture, out float limit)) limit = 50f;

            var files = new List<string> { raw };
            files.AddRange(Directory.GetFiles(dir, stem + ".*.raw").OrderBy(f => f, StringComparer.Ordinal));

            var hits = new List<Hit>();
            var notes = new StringBuilder();
            double first = double.MaxValue, t0 = -1;
            int total = 0;
            int oldHistory = History;
            try
            {
                History = MaxHistory;
                foreach (string file in files)
                {
                    string name = Path.GetFileName(file);
                    if (!ProfilerDriver.LoadProfile(file, false)) { notes.AppendLine("Không nạp được " + name); continue; }
                    int a = ProfilerDriver.firstFrameIndex, b = ProfilerDriver.lastFrameIndex;
                    if (a < 0) { notes.AppendLine("Tệp rỗng " + name); continue; }
                    if (b - a + 1 >= MaxHistory) notes.AppendLine($"CẢNH BÁO {name}: chạm trần {MaxHistory} khung, các khung đầu tệp đã mất");
                    var markNames = new Dictionary<int, string>();
                    for (int f = a; f <= b; f++)
                    {
                        using (RawFrameDataView v = ProfilerDriver.GetRawFrameDataView(f, 0))
                        {
                            if (v == null || !v.valid) continue;
                            total++;
                            first = Math.Min(first, v.frameStartTimeMs);
                            var marks = new List<string>();
                            for (int i = 0; i < v.sampleCount; i++)
                            {
                                int id = v.GetSampleMarkerId(i);
                                if (!markNames.TryGetValue(id, out string mark))
                                {
                                    string n = v.GetSampleName(i);
                                    markNames[id] = mark = n.StartsWith("TT.", StringComparison.Ordinal) ? n : null;
                                }
                                if (mark == null) continue;
                                marks.Add(mark);
                                if (mark == T0Marker && t0 < 0) t0 = v.frameStartTimeMs;
                            }

                            if (v.frameTimeMs <= limit) continue;
                            List<HitchSample> samples = Read(v);
                            HitchThread main = HitchTable.Summarize(samples);
                            var hit = new Hit
                            {
                                File = name, Frame = f, StartMs = v.frameStartTimeMs, Ms = v.frameTimeMs,
                                Marks = string.Join(" ", marks.Distinct()), Main = main, Stack = Stack(v, main.GcMaxSample),
                            };
                            // Luồng chính chờ lâu thì nút cổ chai ở render thread/GPU.
                            if (main.GfxWaitMs > 0.4f * v.frameTimeMs) hit.Render = RenderThread(f);
                            hits.Add(hit);
                        }
                    }
                }
            }
            finally
            {
                History = oldHistory;
            }

            if (total == 0) throw new InvalidDataException("Không đọc được khung nào từ " + raw);
            if (t0 < 0) notes.AppendLine("Không thấy mốc " + T0Marker + ": t tính từ khung đầu capture");
            double origin = t0 >= 0 ? t0 : first;

            var csv = new StringBuilder(HitchTable.CsvHeader + "\n");
            var txt = new StringBuilder();
            txt.AppendFormat(CultureInfo.InvariantCulture, "{0} khung trong {1} tệp; {2} khung > {3} ms. t = giây từ {4} (lúc khung BẮT ĐẦU).\n",
                total, files.Count, hits.Count, limit, t0 >= 0 ? "lúc gửi thiết lập trận (smoke)" : "đầu capture");
            txt.Append(notes);
            foreach (Hit h in hits.OrderBy(x => x.StartMs))
            {
                double t = (h.StartMs - origin) / 1000.0;
                HitchTable.AppendCsv(csv, h.File, h.Frame, t, h.Ms, "Main", h.Main);
                txt.AppendFormat(CultureInfo.InvariantCulture, "\n== t={0:F3}s {1:F1} ms ({2} #{3}) {4}\n", t, h.Ms, h.File, h.Frame, h.Marks);
                HitchTable.AppendText(txt, "Main", h.Main);
                if (h.Stack.Length > 0) txt.Append("    ngăn xếp của GC.Alloc lớn nhất: ").Append(h.Stack).Append('\n');
                if (h.Render != null)
                {
                    HitchTable.AppendCsv(csv, h.File, h.Frame, t, h.Ms, "Render Thread", h.Render);
                    HitchTable.AppendText(txt, "Render Thread", h.Render);
                }
            }

            File.WriteAllText(Path.Combine(outDir, stem + ".hitches.csv"), csv.ToString());
            File.WriteAllText(Path.Combine(outDir, stem + ".hitches.txt"), txt.ToString());
            Debug.Log("[HitchReport] " + txt);
        }

        private static List<HitchSample> Read(RawFrameDataView v)
        {
            var list = new List<HitchSample>(v.sampleCount);
            for (int i = 0; i < v.sampleCount; i++)
            {
                var s = new HitchSample { Name = v.GetSampleName(i), Ms = v.GetSampleTimeMs(i), Children = v.GetSampleChildrenCount(i) };
                if (s.Name == HitchTable.GcAlloc && v.GetSampleMetadataCount(i) > 0) s.GcBytes = v.GetSampleMetadataAsLong(i, 0);
                list.Add(s);
            }
            return list;
        }

        private static HitchThread RenderThread(int frame)
        {
            for (int t = 1; ; t++)
            {
                using (RawFrameDataView v = ProfilerDriver.GetRawFrameDataView(frame, t))
                {
                    if (v == null || !v.valid) return null;
                    if (v.threadName == "Render Thread") return HitchTable.Summarize(Read(v));
                }
            }
        }

        /// <summary>Tên hàm trên ngăn xếp (chỉ có khi chạy với -tt-gcstacks và capture giải được ký hiệu).</summary>
        private static string Stack(RawFrameDataView v, int sample)
        {
            if (sample < 0) return "";
            var addresses = new List<ulong>();
            v.GetSampleCallstack(sample, addresses);
            return string.Join(" < ", addresses.Select(a => v.ResolveMethodInfo(a).methodName).Where(n => !string.IsNullOrEmpty(n)).Take(8));
        }
    }
}
