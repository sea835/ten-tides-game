// Bàn đo AUD-OVERHAUL (headless: unity_exec.sh <worktree> TenTides.Audio.Editor.AudioOverhaulBench.Run). Thư mục ra: env AUDOV_OUT
// (mặc định Temp/audov). Ghi:
//  - bench.txt: (1) cảnh 40 bot (CrowdScenario) + mình giữ cò 3 s (m416 / akm, 10 phát/s) + tiếng Vital: số voice đang phát
//    (tối đa / trung bình / theo nhóm), phát súng mình và Vital có tiếng bao nhiêu %, số voice có gain hiệu dụng < −50 dBFS giữ
//    quá 0,2 s, clip thân / đuôi khác nhau của súng mình; (2) bảng cân bằng (MixBalance) đo thật; (3) mọi khẩu một mẫu.
//  - heli_near30m.wav, heli_far300m.wav, heli_cockpit.wav: 10 s tiếng trực thăng tổng hợp (đã nhân mức + suy giảm khoảng cách).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TenTides.Audio.Mix;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Audio.Editor
{
    public static class AudioOverhaulBench
    {
        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("AUDOV_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Application.dataPath, "../Temp/audov");
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            try
            {
                sb.AppendLine(Crowd("m416", 40, 3.0, 11, true));
                sb.AppendLine(Crowd("akm", 40, 3.0, 12, true));
                sb.AppendLine(Crowd("m416", 40, 3.0, 11, false));
                sb.AppendLine(Balance());
                sb.AppendLine(OneSample());
                sb.AppendLine(ExportHeli(dir));
            }
            catch (Exception e)
            {
                sb.AppendLine("EXCEPTION " + e);
            }
            File.WriteAllText(Path.Combine(dir, "bench.txt"), sb.ToString());
            Debug.Log("[AudioOverhaulBench]\n" + sb);
        }

        private static AudioEngine MakeEngine(GameObject go, int seed, Func<double> clock)
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/TenTides.mixer");
            var engine = go.AddComponent<AudioEngine>();
            engine.Clock = clock;
            engine.InitializeForTesting(library, mixer, new System.Random(seed));
            AudioMixOptions o = engine.MixOptions;
            o.Snapshots = false;
            o.EnvironmentProbe = false;
            o.Reflections = true;
            o.LoudnessWindow = true;
            o.Limiter = false;
            engine.SetWorldProbe(null);
            engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
            engine.SetMixEnvironmentOverride(MixEnv.Open);
            return engine;
        }

        /// <summary>Cảnh đông: trả báo cáo nhiều dòng.</summary>
        public static string Crowd(string selfWeapon, int bots, double seconds, int seed, bool budget)
        {
            var go = new GameObject("AudioOverhaulBench");
            var sb = new StringBuilder();
            try
            {
                double now = 50.0;
                AudioEngine engine = MakeEngine(go, seed, () => now);
                engine.OverhaulBudgetEnabled = budget;
                var crowd = new CrowdScenario(bots, seed, now) { SelfFire = false };
                var rng = new System.Random(seed * 7 + 1);
                IReadOnlyList<AudioSource> sources = engine.GetPoolSources();
                var quietSince = new Dictionary<AudioSource, (long serial, double since)>();
                var cat = new int[VoiceBudget.CategoryCount];
                var catMax = new int[VoiceBudget.CategoryCount];
                var bodyClips = new HashSet<string>();
                var tailClips = new HashSet<string>();
                const float dt = 1f / 60f;
                double nextSelf = now + 0.5, selfEnd = now + 0.5 + seconds, nextVital = now + 0.3, end = now + seconds + 1.5;
                int nearReq = 0, nearOk = 0, selfReq = 0, selfOk = 0, vitalReq = 0, vitalOk = 0, vitalKind = 0, maxActive = 0, ticks = 0, quietOver = 0;
                double sumActive = 0, maxQuiet = 0;
                int stolen0 = engine.Voices.Stolen;
                engine.ResetVoiceStats();
                while (now < end)
                {
                    int gs = engine.LastGunShot.Serial;
                    crowd.Step(engine, Vector3.zero, now);
                    if (engine.LastGunShot.Serial != gs && engine.LastGunShot.Distance < 150f)
                    {
                        // Chỉ phát cuối mỗi khung được ghi vào LastGunShot: đủ để lấy mẫu tỉ lệ (như AudioFixBench).
                        nearReq++;
                        if (engine.LastGunShot.Body) nearOk++;
                    }
                    if (now >= nextSelf && now < selfEnd)
                    {
                        selfReq++;
                        int ser = engine.LastGunShot.Serial;
                        engine.PlayGunshotLayered(selfWeapon, null, true, false, null, double.NaN);
                        if (engine.LastGunShot.Serial != ser && engine.LastGunShot.Body)
                        {
                            selfOk++;
                            AudioSource b = engine.LastStartedSource(VoicePriority.Self);
                            if (b != null && b.clip != null) bodyClips.Add(b.clip.name);
                        }
                        if (engine.LastGunShot.Tail)
                        {
                            AudioSource t = engine.LastStartedSource(VoicePriority.Vital);
                            if (t != null && t.clip != null && t.clip.name.StartsWith("gun_tail", StringComparison.Ordinal)) tailClips.Add(t.clip.name);
                        }
                        nextSelf += 0.1;
                    }
                    if (now >= nextVital)
                    {
                        long before = engine.VoiceSerial;
                        float a = (float)(rng.NextDouble() * Math.PI * 2);
                        switch (vitalKind++ % 3)
                        {
                            case 0: engine.PlayBulletFlyby(new Vector3(Mathf.Sin(a) * 1.5f, 0f, Mathf.Cos(a) * 1.5f), 1.5f, 0f, 900f, true); break;
                            case 1: engine.PlayExplosion(new Vector3(Mathf.Sin(a) * 20f, 0f, Mathf.Cos(a) * 20f), "frag"); break;
                            default: engine.EmitFootstep(new Vector3(Mathf.Sin(a) * 4f, -1.5f, Mathf.Cos(a) * 4f), Footsteps.FootstepKind.Run, Footsteps.FootstepSurface.Concrete, Footsteps.FootstepRelation.Enemy); break;
                        }
                        vitalReq++;
                        if (engine.VoiceSerial != before) vitalOk++;
                        nextVital = now + 0.12;
                    }

                    now += dt;
                    engine.Tick(now, dt);
                    ticks++;
                    int active = engine.CountVoicesByCategory(cat);
                    sumActive += active;
                    if (active > maxActive) maxActive = active;
                    for (int i = 0; i < cat.Length; i++) if (cat[i] > catMax[i]) catMax[i] = cat[i];
                    for (int i = 0; i < sources.Count; i++)
                    {
                        AudioSource s = sources[i];
                        if (!engine.TryGetVoiceSerial(s, out long serial, out _, out bool fading) || fading)
                        {
                            quietSince.Remove(s);
                            continue;
                        }
                        float g = engine.EffectiveGainOf(s);
                        if (g >= VoiceBudget.InaudibleGain)
                        {
                            quietSince.Remove(s);
                            continue;
                        }
                        if (!quietSince.TryGetValue(s, out var q) || q.serial != serial)
                        {
                            quietSince[s] = (serial, now);
                            continue;
                        }
                        double held = now - q.since;
                        if (held > maxQuiet) maxQuiet = held;
                        if (held > 0.2 && held - dt <= 0.2) quietOver++;
                    }
                }
                sb.AppendLine($"== Cảnh đông: {bots} bot + mình {selfWeapon} 10 phát/s × {seconds:0.0} s, seed {seed}, ngân sách {(budget ? "BẬT" : "TẮT")}");
                sb.AppendLine($"Pool {engine.PoolSize} nguồn, trần limiter {engine.Voices.Cap}. Voice đang phát: tối đa {maxActive}, trung bình {sumActive / ticks:0.0}");
                var catLine = new StringBuilder("  tối đa theo nhóm: ");
                for (int i = 0; i < catMax.Length; i++) catLine.Append(VoiceBudget.Short((VoiceCategory)i)).Append('=').Append(catMax[i]).Append(' ');
                sb.AppendLine(catLine.ToString());
                sb.AppendLine($"Súng mình có voice thân: {selfOk}/{selfReq}. Vital (đạn sượt 1,5 m, nổ 20 m, bước chạy địch 4 m) có voice: {vitalOk}/{vitalReq}");
                sb.AppendLine($"Súng địch < 150 m có voice thân (mẫu theo khung): {nearOk}/{nearReq}");
                sb.AppendLine($"Voice gain hiệu dụng < −50 dBFS giữ > 0,2 s: {quietOver} (giữ lâu nhất {maxQuiet:0.00} s)");
                sb.AppendLine($"Cướp (limiter) {engine.Voices.Stolen - stolen0}, trong đó nạn nhân còn nghe được {engine.VoiceStats.StolenAudible}. Bộ đếm: {engine.VoiceStats}");
                sb.AppendLine($"Clip thân súng mình: {bodyClips.Count} ({string.Join(", ", bodyClips)}); clip đuôi: {tailClips.Count} ({string.Join(", ", tailClips)})");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return sb.ToString();
        }

        public static string Balance()
        {
            var go = new GameObject("AudioOverhaulBalance");
            var sb = new StringBuilder("== Bảng cân bằng (mức ở tai, dB ≈ dBFS trước mixer chủ)\n");
            try
            {
                double now = 10.0;
                AudioEngine engine = MakeEngine(go, 5, () => now);
                engine.MixOptions.Reflections = false;
                engine.MixOptions.LoudnessWindow = false;
                sb.AppendLine("tên | nhóm | mẫu | LUFS mẫu | bus | ưu tiên | d / tầm (m) | suy giảm | ngân sách | đo (dB) | đích | đạt");
                foreach (MixBalanceRow r in MixBalance.Rows)
                {
                    float db = MixBalanceProbe.Measure(engine, r, ref now, out string clip);
                    string ok = !r.Measured ? "—" : (!float.IsNaN(db) && db >= r.MinDb && db <= r.MaxDb ? "OK" : "LỆCH");
                    sb.AppendLine($"{r.Name} | {r.Group} | {clip ?? r.Sample} | {r.SampleLufs:0.0} | {r.Bus} | {r.Priority} | {r.Distance:0}/{r.Hearing:0} | {r.Rolloff} | {VoiceBudget.Short(r.Category)} | {(float.IsNaN(db) ? "—" : db.ToString("0.0"))} | {(r.Measured ? $"{r.MinDb:0}…{r.MaxDb:0}" : r.Note)} | {ok}");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return sb.ToString();
        }

        public static string OneSample()
        {
            var go = new GameObject("AudioOverhaulOne");
            var sb = new StringBuilder("== Mỗi khẩu một mẫu (30 phát liên tiếp, mình)\n");
            try
            {
                double now = 10.0;
                AudioEngine engine = MakeEngine(go, 9, () => now);
                foreach (GunSampleChoice c in GunSampleTable.All)
                {
                    var bodies = new HashSet<string>();
                    var tails = new HashSet<string>();
                    for (int i = 0; i < 30; i++)
                    {
                        engine.PlayGunshotLayered(c.WeaponId, null, true, false, null, double.NaN);
                        AudioSource b = engine.LastStartedSource(VoicePriority.Self);
                        if (engine.LastGunShot.Body && b != null && b.clip != null) bodies.Add(b.clip.name);
                        if (engine.LastGunShot.Tail) tails.Add(engine.LastGunShot.TailGroup);
                        now += 0.1;
                        engine.Tick(now, 0.1f);
                    }
                    float host = engine.GunNormGain(engine.Bank.PickNamed(c.BodyGroup, c.BodyClip), c.WeaponId, null, false, false);
                    sb.AppendLine($"{c.WeaponId,-8} thân {string.Join(",", bodies)} ({bodies.Count})  đuôi {string.Join(",", tails)} ({tails.Count})  chuẩn ×{host:0.00}");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return sb.ToString();
        }

        public static string ExportHeli(string dir)
        {
            var sb = new StringBuilder("== Trực thăng tổng hợp (10 s, 48 kHz)\n");
            var model = new VehicleEngineModel(VehicleEngineProfile.For(EngineKind.Heli));
            Write(dir, "heli_near30m.wav", 30f, false, model, sb);
            Write(dir, "heli_far300m.wav", 300f, false, model, sb);
            Write(dir, "heli_cockpit.wav", 0f, true, model, sb);
            return sb.ToString();
        }

        private static void Write(string dir, string name, float distance, bool cockpit, VehicleEngineModel model, StringBuilder sb)
        {
            const int sr = 48000;
            var synth = new HeliRotorSynth(sr, 0x1234567u);
            var frame = new EngineFrame { Spin = 1f, Load = 0.5f, Local = cockpit, Speed = 10f };
            EngineMix mix = model.Step(0.1f, frame);
            float level = Mathf.Min(1f, mix.BasicLevel * VehicleEngineVoices.HeliSynthGain * (cockpit ? 1f : VehicleEngineVoices.HeliDistanceGain(distance)));
            synth.Set(1f, 0.5f, distance, cockpit, 1f);
            synth.Snap();
            var buf = new float[sr * 10];
            synth.Render(buf, 0, buf.Length);
            double sum = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] *= level;
                sum += buf[i] * buf[i];
            }
            WriteWav(Path.Combine(dir, name), buf, sr);
            sb.AppendLine($"{name}: mức {level:0.000}, RMS {10 * Math.Log10(sum / buf.Length + 1e-12):0.0} dBFS");
        }

        /// <summary>WAV 32-bit float mono (không có nhiễu lượng tử ở mức rất nhỏ, đo phổ chính xác).</summary>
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
