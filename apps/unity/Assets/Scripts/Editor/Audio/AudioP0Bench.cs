// Bàn đo AUD-P0-FIX (headless: unity_exec.sh <worktree> TenTides.Audio.Editor.AudioP0Bench.Run). Chạy AudioEngine THẬT trong Edit mode
// (kênh riêng súng mình, GunClipTrim, GunLayerFx), ghi lại mọi voice súng mình nó phát (mẫu, âm lượng, cao độ, lệch trái phải, cấu hình
// GunLayerFx, lúc bắt đầu, lúc bị cắt mềm), rồi RENDER OFFLINE từng voice qua đúng GunLayerFx.Process (cùng mã chạy trên luồng âm thanh) và
// cộng thành tín hiệu Master để đo đỉnh dBFS trong 30 ms sau mỗi phát:
//   - đơn: 10 phát cách 0,5 s; sấy: 30 phát 10/s (akm).
//   - chuỗi Master: (a) không xử lý, (b) compressor CŨ (−6 dB / 10 ms / 120 ms), (c) compressor MỚI (−2 dB / 15 ms / 60 ms), đều rồi tới
//     PeakLimiter thật (−1 dBFS) của MasterLimiterFilter.
// GIỚI HẠN (ghi rõ): batchmode không có luồng DSP của Unity nên KHÔNG đo được compressor thật của Unity (Unity không công bố tỉ số nén);
// (b)/(c) là MÔ HÌNH nén feed-forward, đỉnh dò theo attack/release, tỉ số giả định 2:1, 4:1, 8:1. Số đo thật là live_gun_*.cs trong trận.
// Kết quả ghi vào AUDP0_OUT (mặc định ~/tt-work/orch/wave-m/aud-p0-fix/), kèm WAV 16-bit để nghe lại.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TenTides.Audio.Mix;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Audio.Editor
{
    public static class AudioP0Bench
    {
        private const int Sr = 48000;

        private sealed class Rec
        {
            public SelfLaneKind Kind;
            public AudioClip Clip;
            public float Volume, Pitch, Pan;
            public GunLayerSpec Spec;
            public double StartSec;
            public double CutSec = -1;
            public double EndSec;
        }

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("AUDP0_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? ".", "tt-work/orch/wave-m/aud-p0-fix");
            Directory.CreateDirectory(dir);
            string text;
            try
            {
                var sb = new StringBuilder();
                sb.Append(OnsetTable());
                sb.Append(Scenario("single", 10, 0.5, dir));
                sb.Append(Scenario("auto", 30, 0.1, dir));
                text = sb.ToString();
            }
            catch (Exception e)
            {
                text = "EXCEPTION " + e;
            }
            File.WriteAllText(Path.Combine(dir, "bench_offline.txt"), text);
            Debug.Log("[AudioP0Bench]\n" + text);
        }

        // ------------------------------------------------------------------ onset

        public static string OnsetTable()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            var bank = new SampleBank(new System.Random(1));
            bank.LoadFromLibrary(library);
            var sb = new StringBuilder();
            sb.Append("== Onset (mẫu đầu tiên có |x| ≥ 1e-4) trước / sau khi cắt sẵn đoạn im, mỗi clip bảng GunSampleTable ==\n");
            var seen = new HashSet<string>();
            int maxAfter = 0;
            foreach (GunSampleChoice c in GunSampleTable.All)
            {
                string[][] pairs = { new[] { c.BodyGroup, c.BodyClip }, new[] { GunSampleTable.FarGroup, c.FarClip }, new[] { GunSampleTable.SuppressedGroup, c.SuppressedClip } };
                foreach (string[] p in pairs)
                {
                    if (!seen.Add(p[1])) continue;
                    AudioClip orig = bank.PickNamed(p[0], p[1]);
                    if (orig == null) { sb.Append("  THIẾU ").Append(p[1]).Append('\n'); continue; }
                    AudioClip t = GunClipTrim.Shared.Trimmed(orig);
                    int before = GunClipTrim.OnsetFrames(orig), after = GunClipTrim.OnsetFrames(t);
                    maxAfter = Mathf.Max(maxAfter, after);
                    sb.Append("  ").Append(p[1].PadRight(26)).Append(" trước ").Append(before).Append(" khung (").Append((1000.0 * before / orig.frequency).ToString("F1"))
                      .Append(" ms)  sau ").Append(after).Append(" khung (").Append((1000.0 * after / t.frequency).ToString("F2")).Append(" ms)  dài ").Append(orig.samples).Append("→").Append(t.samples).Append('\n');
                }
            }
            sb.Append("  onset lớn nhất sau khi cắt: ").Append(maxAfter).Append(" khung (≤ 48 = 1 ms ở 48 kHz)\n\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ kịch bản

        private static string Scenario(string name, int shots, double interval, string dir)
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/TenTides.mixer");
            var go = new GameObject("AudioP0Bench");
            var sb = new StringBuilder();
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double now = 100.0;
                engine.Clock = () => now;
                engine.InitializeForTesting(library, mixer, new System.Random(5));
                engine.SetWorldProbe(null);
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
                engine.GunEnvironmentOverride = Acoustic.Open;
                engine.MixOptions.LoudnessWindow = true;
                engine.SetMixEnvironmentOverride(MixEnv.Open);
                double t0 = now;
                var recs = new List<Rec>();
                var bySerial = new Dictionary<long, Rec>();
                var shotStart = new double[shots];
                const float dt = 1f / 60f;
                double next = now;
                int fired = 0;
                double end = now + shots * interval + 2.0;
                while (now < end)
                {
                    if (fired < shots && now >= next - 1e-9)
                    {
                        long before = engine.VoiceSerial;
                        shotStart[fired] = now - t0;
                        engine.PlayGunshotLayered("akm", null, true, false, "ar", double.NaN);
                        foreach (SelfGunLane l in engine.SelfGun.Lanes)
                        {
                            if (!l.Busy || l.Serial <= before) continue;
                            var r = new Rec
                            {
                                Kind = l.Kind,
                                Clip = l.Source.clip,
                                Volume = l.Source.volume,
                                Pitch = l.Source.pitch,
                                Pan = l.Source.panStereo,
                                Spec = new GunLayerSpec(),
                                StartSec = l.Start - t0,
                                EndSec = l.End - t0,
                            };
                            r.Spec.CopyFrom(l.Fx.Staged);
                            recs.Add(r);
                            bySerial[l.Serial] = r;
                        }
                        fired++;
                        next += interval;
                    }
                    now += dt;
                    engine.Tick(now, dt);
                    foreach (SelfGunLane l in engine.SelfGun.Lanes)
                    {
                        if (l.Busy && l.Cutting && bySerial.TryGetValue(l.Serial, out Rec r) && r.CutSec < 0) r.CutSec = l.CutAt - t0;
                    }
                }

                SelfGunChannel g = engine.SelfGun;
                sb.Append("== ").Append(name).Append(": ").Append(shots).Append(" phát akm, cách ").Append(interval).Append(" s ==\n");
                sb.Append("  kênh riêng: ").Append(g.StatsLine()).Append('\n');
                sb.Append("  voice thân ").Append(CountKind(recs, SelfLaneKind.Body)).Append(", đuôi ").Append(CountKind(recs, SelfLaneKind.Tail)).Append(", dội ").Append(CountKind(recs, SelfLaneKind.Reflection)).Append('\n');
                var bodies = new HashSet<string>();
                foreach (Rec r in recs) if (r.Kind == SelfLaneKind.Body) bodies.Add(r.Clip.name);
                sb.Append("  clip thân dùng: ").Append(string.Join(",", bodies)).Append('\n');

                // Render offline.
                int total = Mathf.CeilToInt((float)((shots * interval + 3.0) * Sr));
                var dry = new float[total * 2];
                float bus = AudioDefaults.GetBaseMultiplier(Bus.Weapons);
                foreach (Rec r in recs) RenderInto(dry, r, bus);

                string[] labels = new string[5];
                float[][] outs = new float[5][];
                labels[0] = "Master trần (không nén, không limiter)";
                outs[0] = dry;
                labels[1] = "chỉ PeakLimiter −1 dBFS";
                outs[1] = Limit((float[])dry.Clone());
                float[] ratios = { 2f, 4f, 8f };
                var table = new StringBuilder();
                foreach (float ratio in ratios)
                {
                    float[] oldC = Limit(Compress(dry, -6f, 10f, 120f, ratio));
                    float[] newC = Limit(Compress(dry, -2f, 15f, 60f, ratio));
                    table.Append("  ratio ").Append(ratio).Append(":1  CŨ(−6/10/120): ").Append(Stats(oldC, shotStart)).Append('\n');
                    table.Append("  ratio ").Append(ratio).Append(":1  MỚI(−2/15/60): ").Append(Stats(newC, shotStart)).Append('\n');
                    if (Mathf.Approximately(ratio, 4f))
                    {
                        WriteWav(Path.Combine(dir, "bench_" + name + "_old_comp.wav"), oldC);
                        WriteWav(Path.Combine(dir, "bench_" + name + "_new_comp.wav"), newC);
                    }
                }
                sb.Append("  ").Append(labels[0]).Append(": ").Append(Stats(outs[0], shotStart)).Append('\n');
                sb.Append("  ").Append(labels[1]).Append(": ").Append(Stats(outs[1], shotStart)).Append('\n');
                sb.Append(table);
                WriteWav(Path.Combine(dir, "bench_" + name + "_dry_limited.wav"), outs[1]);
                sb.Append('\n');
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return sb.ToString();
        }

        private static int CountKind(List<Rec> recs, SelfLaneKind k)
        {
            int n = 0;
            foreach (Rec r in recs) if (r.Kind == k) n++;
            return n;
        }

        private static void RenderInto(float[] mix, Rec r, float bus)
        {
            AudioClip c = r.Clip;
            int ch = c.channels;
            var raw = new float[c.samples * ch];
            if (!c.GetData(raw, 0)) return;
            var mono = new float[c.samples];
            for (int i = 0; i < c.samples; i++)
            {
                float s = 0f;
                for (int k = 0; k < ch; k++) s += raw[i * ch + k];
                mono[i] = s / ch;
            }
            double step = (double)c.frequency / Sr * Math.Abs(r.Pitch);
            double endSec = r.EndSec;
            if (r.CutSec >= 0) endSec = Math.Min(endSec, r.CutSec + SelfGunChannel.CutFadeSeconds);
            int startSample = (int)Math.Round(r.StartSec * Sr);
            int len = Math.Max(0, (int)Math.Ceiling((endSec - r.StartSec) * Sr));
            len = Math.Min(len, (mix.Length / 2) - startSample);
            if (len <= 0) return;

            var go = new GameObject("BenchFx", typeof(AudioSource));
            try
            {
                GunLayerFx fx = go.AddComponent<GunLayerFx>();
                fx.SetSampleRateForTesting(Sr);
                fx.Configure(r.Spec);
                const int block = 512;
                var buf = new float[block * 2];
                float gl = r.Pan <= 0f ? 1f : 1f - r.Pan, gr = r.Pan >= 0f ? 1f : 1f + r.Pan;
                int cutSample = r.CutSec >= 0 ? (int)Math.Round((r.CutSec - r.StartSec) * Sr) : -1;
                int fade = (int)Math.Round(SelfGunChannel.CutFadeSeconds * Sr);
                for (int f0 = 0; f0 < len; f0 += block)
                {
                    int n = Math.Min(block, len - f0);
                    Array.Clear(buf, 0, buf.Length);
                    for (int i = 0; i < n; i++)
                    {
                        double pos = (f0 + i) * step;
                        int i0 = (int)pos;
                        float v = 0f;
                        if (i0 + 1 < mono.Length) v = (mono[i0] + (mono[i0 + 1] - mono[i0]) * (float)(pos - i0)) * r.Volume;
                        buf[2 * i] = v * gl;
                        buf[2 * i + 1] = v * gr;
                    }
                    // Khối đủ 512 khung (GunLayerFx xử lý theo độ dài mảng): khung thừa là 0, không ảnh hưởng.
                    fx.Process(buf, 2);
                    for (int i = 0; i < n; i++)
                    {
                        int f = f0 + i;
                        float m = bus;
                        if (cutSample >= 0 && f >= cutSample) m *= f >= cutSample + fade ? 0f : 1f - (float)(f - cutSample) / fade;
                        int o = (startSample + f) * 2;
                        mix[o] += buf[2 * i] * m;
                        mix[o + 1] += buf[2 * i + 1] * m;
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ------------------------------------------------------------------ chuỗi Master (mô hình)

        private static float[] Compress(float[] stereo, float thrDb, float attMs, float relMs, float ratio)
        {
            var o = new float[stereo.Length];
            double ac = Math.Exp(-1.0 / (attMs * 0.001 * Sr)), rc = Math.Exp(-1.0 / (relMs * 0.001 * Sr));
            double gr = 0;
            for (int f = 0; f < stereo.Length / 2; f++)
            {
                float peak = Math.Max(Math.Abs(stereo[2 * f]), Math.Abs(stereo[2 * f + 1]));
                double lvl = 20.0 * Math.Log10(Math.Max(peak, 1e-6f));
                double target = lvl > thrDb ? (lvl - thrDb) * (1.0 - 1.0 / ratio) : 0.0;
                gr = target > gr ? ac * gr + (1 - ac) * target : rc * gr + (1 - rc) * target;
                float g = (float)Math.Pow(10.0, -gr / 20.0);
                o[2 * f] = stereo[2 * f] * g;
                o[2 * f + 1] = stereo[2 * f + 1] * g;
            }
            return o;
        }

        private static float[] Limit(float[] stereo)
        {
            var lim = new PeakLimiter(Sr, 2);
            var blk = new float[1024];
            for (int i = 0; i < stereo.Length; i += blk.Length)
            {
                int n = Math.Min(blk.Length, stereo.Length - i);
                Array.Clear(blk, 0, blk.Length);
                Array.Copy(stereo, i, blk, 0, n);
                lim.Process(blk, 2);
                Array.Copy(blk, 0, stereo, i, n);
            }
            return stereo;
        }

        /// <summary>Đỉnh dBFS trong 30 ms sau mỗi phát; tóm tắt: min / max / phát 1 / phát cuối / độ lệch phát 1 − cuối / số phát ≥ −18 dBFS.</summary>
        private static string Stats(float[] stereo, double[] shotStart)
        {
            int n = shotStart.Length;
            var pk = new float[n];
            int loud = 0;
            float mn = 999f, mx = -999f;
            for (int s = 0; s < n; s++)
            {
                int a = (int)Math.Round(shotStart[s] * Sr), b = Math.Min(stereo.Length / 2, a + (int)(0.03 * Sr));
                float p = 0f;
                for (int f = a; f < b; f++) p = Math.Max(p, Math.Max(Math.Abs(stereo[2 * f]), Math.Abs(stereo[2 * f + 1])));
                pk[s] = 20f * Mathf.Log10(Mathf.Max(p, 1e-6f));
                mn = Mathf.Min(mn, pk[s]);
                mx = Mathf.Max(mx, pk[s]);
                if (pk[s] >= -18f) loud++;
            }
            return $"đỉnh 30 ms/phát: min {mn:F1} max {mx:F1} dBFS, phát1 {pk[0]:F1}, phát{n} {pk[n - 1]:F1}, lệch(1−{n}) {pk[0] - pk[n - 1]:F1} dB, ≥−18 dBFS: {loud}/{n}";
        }

        private static void WriteWav(string path, float[] stereo)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int frames = stereo.Length / 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + frames * 4);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)2);
                w.Write(Sr);
                w.Write(Sr * 4);
                w.Write((short)4);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(frames * 4);
                for (int i = 0; i < stereo.Length; i++) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(stereo[i] * 32767f), -32768, 32767));
            }
        }
    }
}
