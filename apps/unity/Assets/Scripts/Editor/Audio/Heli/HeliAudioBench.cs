// AUD-HELI: bàn đo tiếng trực thăng (headless: env HELIAUD_OUT=<thư mục> zsh unity_exec.sh <worktree> TenTides.Audio.Editor.HeliAudioBench.Run).
// Xuất WAV 10 s (48 kHz, float32 mono) cho 5 kịch bản × (trước = bản wave L chụp lại trong HeliRotorSynthLegacy, sau = bản hiện tại):
//   near30 (lơ lửng 30 m), flyby60 (bay ngang 60 m/s, qua ở 80 m, có Doppler), far300, far800, cockpit (ngồi trong).
// Mỗi tệp đi qua đúng chuỗi mức của trận thật (VehicleEngineModel.BasicLevel × HeliSynthGain × HeliDistanceGain, tối đa 1).
// Ghi metrics.md (RMS, đỉnh, > 6 kHz, 60–400 Hz, trọng tâm phổ, LUFS, độ sâu điều biến nhịp cánh) và perf.txt (ms / 10 s, byte cấp phát).
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace TenTides.Audio.Editor
{
    public static class HeliAudioBench
    {
        private const int Sr = 48000;
        private const int Seconds = 10;

        /// <summary>Lớp mỏng cho phép chạy cùng một kịch bản trên bản cũ và bản mới.</summary>
        private interface IHeliSource
        {
            void Set(float spin, float load, float distance, bool cockpit, float doppler);
            void Snap();
            float Next();
        }

        private sealed class NewSrc : IHeliSource
        {
            private readonly HeliRotorSynth _s = new HeliRotorSynth(Sr, 0x1234567u);
            public void Set(float spin, float load, float distance, bool cockpit, float doppler) => _s.Set(spin, load, distance, cockpit, doppler);
            public void Snap() => _s.Snap();
            public float Next() => _s.Next();
        }

        private sealed class OldSrc : IHeliSource
        {
            private readonly HeliRotorSynthLegacy _s = new HeliRotorSynthLegacy(Sr, 0x1234567u);
            public void Set(float spin, float load, float distance, bool cockpit, float doppler) => _s.Set(spin, load, distance, cockpit, doppler);
            public void Snap() => _s.Snap();
            public float Next() => _s.Next();
        }

        private sealed class Scenario
        {
            public string Name;
            public float Distance;
            public bool Cockpit, Flyby;
        }

        private static readonly Scenario[] Scenarios =
        {
            new Scenario { Name = "near30", Distance = 30f },
            new Scenario { Name = "flyby60", Flyby = true },
            new Scenario { Name = "far300", Distance = 300f },
            new Scenario { Name = "far800", Distance = 800f },
            new Scenario { Name = "cockpit", Cockpit = true },
        };

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("HELIAUD_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Application.dataPath, "../Temp/heliaud");
            Directory.CreateDirectory(Path.Combine(dir, "before"));
            Directory.CreateDirectory(Path.Combine(dir, "after"));
            var md = new StringBuilder();
            try
            {
                md.AppendLine("| kịch bản | bản | RMS dBFS | đỉnh dBFS | >6 kHz (dB) | 60–400 Hz (dB) | trọng tâm Hz | LUFS | điều biến nhịp | nhịp Hz |");
                md.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
                foreach (Scenario sc in Scenarios)
                {
                    Measure(md, dir, sc, false);
                    Measure(md, dir, sc, true);
                }

                md.AppendLine();
                md.AppendLine(Perf());
                md.AppendLine();
                md.AppendLine(FlybyDoppler());
            }
            catch (Exception e)
            {
                md.AppendLine("EXCEPTION " + e);
            }

            File.WriteAllText(Path.Combine(dir, "metrics.md"), md.ToString());
            UnityEngine.Debug.Log("[HeliAudioBench]\n" + md);
        }

        private static void Measure(StringBuilder md, string dir, Scenario sc, bool after)
        {
            IHeliSource src = after ? (IHeliSource)new NewSrc() : new OldSrc();
            float[] x = Render(src, sc, after ? VehicleEngineVoices.HeliSynthGain : 1.8f);
            WriteWav(Path.Combine(dir, after ? "after" : "before", sc.Name + ".wav"), x, Sr);
            HeliMetrics m = HeliAudioAnalysis.Analyze(x, Sr, HeliRotorSynth.BladeRate(1));
            double depth = m.ModDepth, hz = m.ModHz;
            if (sc.Flyby) depth = WindowedDepth(x, out hz);
            md.AppendLine($"| {sc.Name} | {(after ? "sau" : "trước")} | {m.RmsDb:0.0} | {m.PeakDb:0.0} | {m.HighRatioDb:0.0} | {m.BodyRatioDb:0.0} | {m.CentroidHz:0} | {m.Lufs:0.0} | {depth * 100:0}% | {hz:0.0} |");
        }

        /// <summary>Điều biến trung vị trên các cửa sổ 1 s (flyby có Doppler nên nhịp trượt; đo cả đoạn sẽ nhoè).</summary>
        private static double WindowedDepth(float[] x, out double medianHz)
        {
            var depths = new double[Seconds];
            var hzs = new double[Seconds];
            for (int w = 0; w < Seconds; w++)
            {
                var seg = new float[Sr];
                Array.Copy(x, w * Sr, seg, 0, Sr);
                double hz;
                depths[w] = HeliAudioAnalysis.ModulationDepth(seg, Sr, 11, 26, out hz);
                hzs[w] = hz;
            }

            Array.Sort(depths);
            Array.Sort(hzs);
            medianHz = hzs[Seconds / 2];
            return depths[Seconds / 2];
        }

        private static float[] Render(IHeliSource src, Scenario sc, float synthGain)
        {
            var model = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Heli));
            float load = sc.Flyby ? 0.7f : 0.3f;
            var frame = new EngineFrame { Spin = 1f, Load = load, Local = sc.Cockpit, Speed = sc.Flyby ? 60f : 0f };
            EngineMix mix = model.Step(0.1f, frame);
            var buf = new float[Sr * Seconds];
            if (!sc.Flyby)
            {
                float level = Mathf.Min(1f, mix.BasicLevel * synthGain * (sc.Cockpit ? 1f : VehicleEngineVoices.HeliDistanceGain(sc.Distance)));
                src.Set(1f, load, sc.Distance, sc.Cockpit, 1f);
                src.Snap();
                for (int i = 0; i < buf.Length; i++) buf[i] = src.Next() * level;
                return buf;
            }

            // Bay ngang: từ x = −300 m đến +300 m ở 60 m/s, cách người nghe 80 m (độ cao đã gộp vào 80 m), cập nhật mỗi 10 ms như khung hình.
            const float speed = 60f, closest = 80f;
            int blk = Sr / 100;
            float prev = 0f;
            for (int i = 0; i < buf.Length; i += blk)
            {
                float t = (float)i / Sr;
                var pos = new Vector3(-300f + speed * t, 0f, closest);
                float dist = pos.magnitude;
                float dop = DopplerMath.Factor(pos, new Vector3(speed, 0f, 0f), Vector3.zero, Vector3.zero, VehicleEngineVoices.HeliDopplerAmount);
                src.Set(1f, load, dist, false, dop);
                if (i == 0) src.Snap();
                float lv = Mathf.Min(1f, mix.BasicLevel * synthGain * VehicleEngineVoices.HeliDistanceGain(dist));
                for (int k = 0; k < blk && i + k < buf.Length; k++)
                {
                    float g = prev + (lv - prev) * (k + 1) / blk;
                    buf[i + k] = src.Next() * g;
                }

                prev = lv;
            }

            return buf;
        }

        /// <summary>Thời gian CPU và cấp phát của bản mới (luồng audio thật có hạn 10 ms / khối 512 mẫu).</summary>
        private static string Perf()
        {
            var s = new HeliRotorSynth(Sr, 9u);
            s.Set(1f, 0.5f, 30f, false, 1f);
            s.Snap();
            var buf = new float[Sr * Seconds];
            s.Render(buf, 0, 4800); // khởi động
            long before = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            s.Render(buf, 0, buf.Length);
            sw.Stop();
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            double ms = sw.Elapsed.TotalMilliseconds;
            return $"perf: 10 s âm thanh render trong {ms:0.0} ms (= {ms / (Seconds * 1000.0) * 100:0.00} % một lõi mỗi trực thăng, Mono Editor), cấp phát {alloc} byte";
        }

        /// <summary>Kiểm dấu Doppler: tiến lại gần thì nhịp cánh cao hơn lùi ra xa.</summary>
        private static string FlybyDoppler()
        {
            float appr = DopplerMath.Factor(new Vector3(-300f, 0f, 80f), new Vector3(60f, 0f, 0f), Vector3.zero, Vector3.zero, VehicleEngineVoices.HeliDopplerAmount);
            float rec = DopplerMath.Factor(new Vector3(300f, 0f, 80f), new Vector3(60f, 0f, 0f), Vector3.zero, Vector3.zero, VehicleEngineVoices.HeliDopplerAmount);
            return $"Doppler (60 m/s, hệ số 0,7): lại gần ×{appr:0.000} → nhịp {HeliRotorSynth.BladeRate(1, appr):0.0} Hz; rời xa ×{rec:0.000} → nhịp {HeliRotorSynth.BladeRate(1, rec):0.0} Hz";
        }

        /// <summary>WAV 32-bit float mono.</summary>
        public static void WriteWav(string path, float[] mono, int sr)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int bytes = mono.Length * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + bytes);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)3);
                w.Write((short)1);
                w.Write(sr);
                w.Write(sr * 4);
                w.Write((short)4);
                w.Write((short)32);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(bytes);
                for (int i = 0; i < mono.Length; i++) w.Write(mono[i]);
            }
        }
    }
}
