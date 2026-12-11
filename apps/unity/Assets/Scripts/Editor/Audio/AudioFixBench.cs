// Bàn đo AUD-FIX (headless: unity_exec.sh <worktree> TenTides.Audio.Editor.AudioFixBench.Run). Dựng AudioEngine như trong trận
// (lớp trộn bật đủ), 40 bot bắn quanh người nghe (CrowdScenario), mình bắn liên thanh m416 10 phát/s trong 3 s, kèm tiếng Vital
// (đạn rít sát tai, nổ gần, bước chân 4 m). Theo dõi từng voice qua phản chiếu (không cần hook): bao nhiêu tiếng được phát, bị bỏ,
// bị cắt giữa chừng; độ to / cao độ từng phát súng mình. Ghi báo cáo ra AUDFIX_OUT (mặc định Temp/audfix-bench.txt).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TenTides.Audio.Mix;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Audio.Editor
{
    public static class AudioFixBench
    {
        private sealed class Tracked
        {
            public object Voice;
            public double Start;
            public double End;
            public string Cat;
            public bool Cut;
            public bool Faded;
        }

        private sealed class Stat
        {
            public int Requested, Started, Cut, Faded;
        }

        private static FieldInfo _poolField, _activeField, _startField, _sourceField, _gunLastField, _fadingField;
        private static PropertyInfo _endProp, _prioProp;

        public static void Run()
        {
            string text;
            try
            {
                text = Measure(40, 3.0, seed: 11);
            }
            catch (Exception e)
            {
                text = "EXCEPTION " + e;
            }
            string outPath = Environment.GetEnvironmentVariable("AUDFIX_OUT");
            if (string.IsNullOrEmpty(outPath)) outPath = Path.Combine(Application.dataPath, "../Temp/audfix-bench.txt");
            File.WriteAllText(outPath, text);
            Debug.Log("[AudioFixBench]\n" + text);
        }

        public static string Measure(int bots, double seconds, int seed)
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/TenTides.mixer");
            var go = new GameObject("AudioFixBench");
            var sb = new StringBuilder();
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double now = 50.0;
                engine.Clock = () => now;
                engine.InitializeForTesting(library, mixer, new System.Random(seed));
                AudioMixOptions o = engine.MixOptions;
                o.Snapshots = false; // không có mixer chạy trong Edit mode
                o.EnvironmentProbe = false;
                o.Reflections = true;
                o.LoudnessWindow = true;
                o.Limiter = false;
                engine.SetWorldProbe(null);
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
                engine.SetMixEnvironmentOverride(MixEnv.Open);

                Bind();
                var pool = (IList)_poolField.GetValue(engine);
                var crowd = new CrowdScenario(bots, seed, now) { SelfFire = false };
                var stats = new Dictionary<string, Stat>();
                var tracked = new List<Tracked>();
                var selfDb = new List<float>();
                var selfPitch = new List<float>();
                var selfClips = new List<string>();
                int maxActive = 0;
                int ticks = 0;
                var prioHist = new double[4];
                engine.ResetVoiceStats();
                int enemyNearRequested = 0, enemyNearBody = 0;
                var rng = new System.Random(seed * 7 + 1);
                const float dt = 1f / 60f;
                double nextSelf = now + 0.5, selfEnd = now + 0.5 + seconds;
                double nextVital = now + 0.3;
                int vitalKind = 0;
                double end = now + seconds + 1.5;
                int stolenBefore = engine.Voices.Stolen;
                int culledBefore = engine.Loudness.Culled;
                int duckedBefore = engine.Loudness.Ducked;
                int droppedBefore = engine.Voices.Dropped;

                while (now < end)
                {
                    // 40 bot: đếm riêng tiếng địch < 150 m qua LastGunShot (đường nhiều lớp).
                    int serial = engine.LastGunShot.Serial;
                    var before = Snapshot(pool);
                    crowd.Step(engine, Vector3.zero, now);
                    if (engine.LastGunShot.Serial != serial && engine.LastGunShot.Distance < 150f)
                    {
                        // Chỉ phát cuối cùng trong khung được LastGunShot ghi lại; đủ để lấy mẫu tỉ lệ.
                        enemyNearRequested++;
                        object eb = FindNewBody(pool, before);
                        if (engine.LastGunShot.Body && eb != null)
                        {
                            enemyNearBody++;
                            Stat es = Get(stats, "enemy_body<150m");
                            es.Requested++;
                            es.Started++;
                            tracked.Add(new Tracked { Voice = eb, Start = (double)_startField.GetValue(eb), End = (double)_endProp.GetValue(eb), Cat = "enemy_body<150m" });
                        }
                    }
                    Collect(pool, before, tracked, "crowd", null, now);

                    if (now >= nextSelf && now < selfEnd)
                    {
                        before = Snapshot(pool);
                        engine.PlayGunshot("m416", null, isLocal: true);
                        object body = FindNew(pool, before, "gun_556", VoicePriority.Self);
                        Stat s = Get(stats, "self_body");
                        s.Requested++;
                        if (body != null && IsActive(body))
                        {
                            s.Started++;
                            AudioSource src = (AudioSource)_sourceField.GetValue(body);
                            tracked.Add(new Tracked { Voice = body, Start = (double)_startField.GetValue(body), End = (double)_endProp.GetValue(body), Cat = "self_body" });
                            float host = src.TryGetComponent(out GunLayerFx fx) && fx.enabled ? fx.Staged.HostGain : 1f;
                            selfDb.Add(20f * Mathf.Log10(Mathf.Max(1e-6f, src.volume * host)) + SampleLoudness.Shared.AttackDb(src.clip));
                            selfPitch.Add(src.pitch);
                            selfClips.Add(src.clip != null ? src.clip.name : "null");
                        }
                        nextSelf += 0.1;
                    }

                    if (now >= nextVital)
                    {
                        string cat;
                        before = Snapshot(pool);
                        float a = (float)(rng.NextDouble() * Math.PI * 2);
                        switch (vitalKind++ % 3)
                        {
                            case 0:
                                cat = "vital_whiz";
                                engine.PlayBulletFlyby(new Vector3(Mathf.Sin(a) * 1.5f, 0f, Mathf.Cos(a) * 1.5f), 1.5f, 0f, 900f, true);
                                break;
                            case 1:
                                cat = "vital_explosion20m";
                                engine.PlayExplosion(new Vector3(Mathf.Sin(a) * 20f, 0f, Mathf.Cos(a) * 20f), "frag");
                                break;
                            default:
                                cat = "vital_step4m";
                                engine.PlaySample("step_concrete", new Vector3(Mathf.Sin(a) * 4f, -1.5f, Mathf.Cos(a) * 4f), 0.8f, Bus.Sfx, null, null, null, 70f);
                                break;
                        }
                        Stat s = Get(stats, cat);
                        s.Requested++;
                        if (Collect(pool, before, tracked, cat, null, now) > 0) s.Started++;
                        nextVital = now + 0.12;
                    }

                    now += dt;
                    engine.Tick(now, dt);
                    int active = 0;
                    for (int i = 0; i < pool.Count; i++)
                    {
                        if (!(bool)_activeField.GetValue(pool[i])) continue;
                        active++;
                        prioHist[(int)(VoicePriority)_prioProp.GetValue(pool[i])]++;
                    }
                    ticks++;
                    if (active > maxActive) maxActive = active;
                    for (int i = 0; i < tracked.Count; i++)
                    {
                        Tracked t = tracked[i];
                        if (t.Cut || now >= t.End - 0.02) continue;
                        bool alive = (bool)_activeField.GetValue(t.Voice) && Math.Abs((double)_startField.GetValue(t.Voice) - t.Start) < 1e-9;
                        if (alive && (bool)_fadingField.GetValue(t.Voice)) t.Faded = true;
                        if (!alive && !t.Faded) t.Cut = true;
                    }
                }

                foreach (Tracked t in tracked)
                {
                    if (t.Cut) Get(stats, t.Cat).Cut++;
                    if (t.Faded) Get(stats, t.Cat).Faded++;
                }

                sb.AppendLine($"Bàn đo AUD-FIX: {bots} bot, mình bắn m416 10 phát/s trong {seconds:0.0} s, seed {seed}");
                sb.AppendLine($"Voice pool: {engine.PoolSize}, cap limiter {engine.Voices.Cap}, đồng thời tối đa {maxActive}");
                sb.AppendLine($"Cướp (steal): {engine.Voices.Stolen - stolenBefore}, bỏ bởi limiter: {engine.Voices.Dropped - droppedBefore}, cửa sổ độ to: cull {engine.Loudness.Culled - culledBefore}, duck {engine.Loudness.Ducked - duckedBefore}");
                sb.AppendLine($"Voice đang chạy trung bình theo ưu tiên S/V/C/D: {prioHist[0] / ticks:0.0}/{prioHist[1] / ticks:0.0}/{prioHist[2] / ticks:0.0}/{prioHist[3] / ticks:0.0}");
                sb.AppendLine("Bộ đếm engine: " + engine.VoiceStats);
                sb.AppendLine($"Súng địch < 150 m (mẫu theo khung): {enemyNearBody}/{enemyNearRequested} phát có voice thân súng được phát");
                foreach (KeyValuePair<string, Stat> kv in stats)
                {
                    Stat s = kv.Value;
                    sb.AppendLine($"  {kv.Key,-20} yêu cầu {s.Requested,4}  phát {s.Started,4}  bị cắt giữa chừng {s.Cut,4}  mờ dần do phát sau cùng nguồn {s.Faded,4}");
                }
                if (selfDb.Count > 1)
                {
                    float mn = float.MaxValue, mx = float.MinValue, pmn = float.MaxValue, pmx = float.MinValue;
                    int repeats = 0;
                    for (int i = 0; i < selfDb.Count; i++)
                    {
                        mn = Mathf.Min(mn, selfDb[i]);
                        mx = Mathf.Max(mx, selfDb[i]);
                        pmn = Mathf.Min(pmn, selfPitch[i]);
                        pmx = Mathf.Max(pmx, selfPitch[i]);
                        if (i > 0 && selfClips[i] == selfClips[i - 1]) repeats++;
                    }
                    sb.AppendLine($"Súng mình: độ to hiệu dụng (âm lượng · HostGain + RMS 150 ms đầu của mẫu) {mn:0.0}…{mx:0.0} dB (dao động {mx - mn:0.0} dB); cao độ {pmn:0.000}…{pmx:0.000}; trùng mẫu liền {repeats}");
                    var hist = new Dictionary<string, int>();
                    foreach (string c in selfClips) hist[c] = hist.TryGetValue(c, out int n) ? n + 1 : 1;
                    foreach (KeyValuePair<string, int> kv in hist) sb.AppendLine($"    {kv.Key}: {kv.Value} phát, RMS đầu {SampleLoudness.Shared.AttackDb(FindClip(library, kv.Key)):0.0} dB");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return sb.ToString();
        }

        private static AudioClip FindClip(SampleLibrary lib, string name)
        {
            foreach (SampleClipEntry e in lib.clips) if (e.clip != null && e.clip.name == name) return e.clip;
            return null;
        }

        private static Stat Get(Dictionary<string, Stat> d, string k)
        {
            if (!d.TryGetValue(k, out Stat s)) d[k] = s = new Stat();
            return s;
        }

        private static void Bind()
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            _poolField = typeof(AudioEngine).GetField("_pool", F);
            _gunLastField = typeof(AudioEngine).GetField("_gunLastVoice", F);
            Type pv = _poolField.FieldType.GetGenericArguments()[0];
            _activeField = pv.GetField("Active", F);
            _startField = pv.GetField("Start", F);
            _sourceField = pv.GetField("Source", F);
            _endProp = pv.GetProperty("End", F);
            _prioProp = pv.GetProperty("Prio", F);
            _fadingField = pv.GetField("Fading", F);
        }

        /// <summary>Voice mới khởi động sau lần gọi có tên mẫu bắt đầu bằng `prefix` (null nếu không có).</summary>
        private static object FindNew(IList pool, double[] before, string prefix, VoicePriority prio)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                object v = pool[i];
                if (!(bool)_activeField.GetValue(v)) continue;
                double st = (double)_startField.GetValue(v);
                if (!double.IsNaN(before[i]) && Math.Abs(before[i] - st) < 1e-9) continue;
                AudioSource src = (AudioSource)_sourceField.GetValue(v);
                if ((VoicePriority)_prioProp.GetValue(v) != prio) continue;
                if (src != null && src.clip != null && src.clip.name.StartsWith(prefix, StringComparison.Ordinal)) return v;
            }
            return null;
        }

        private static object FindNewBody(IList pool, double[] before)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                object v = pool[i];
                if (!(bool)_activeField.GetValue(v)) continue;
                double st = (double)_startField.GetValue(v);
                if (!double.IsNaN(before[i]) && Math.Abs(before[i] - st) < 1e-9) continue;
                if ((int)(VoicePriority)_prioProp.GetValue(v) > (int)VoicePriority.Combat) continue;
                AudioSource src = (AudioSource)_sourceField.GetValue(v);
                string n = src != null && src.clip != null ? src.clip.name : "";
                if (n.StartsWith("gun_", StringComparison.Ordinal) && !n.StartsWith("gun_tail", StringComparison.Ordinal) && !n.StartsWith("gun_distant", StringComparison.Ordinal)) return v;
            }
            return null;
        }

        private static bool IsActive(object voice) => voice != null && (bool)_activeField.GetValue(voice);

        private static double[] Snapshot(IList pool)
        {
            var s = new double[pool.Count];
            for (int i = 0; i < pool.Count; i++) s[i] = (bool)_activeField.GetValue(pool[i]) ? (double)_startField.GetValue(pool[i]) : double.NaN;
            return s;
        }

        /// <summary>Voice mới khởi động sau lần gọi (Start đổi và đang Active): thêm vào danh sách theo dõi; trả số voice mới.</summary>
        private static int Collect(IList pool, double[] before, List<Tracked> tracked, string cat, object only, double now)
        {
            int n = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                object v = pool[i];
                if (!(bool)_activeField.GetValue(v)) continue;
                double st = (double)_startField.GetValue(v);
                if (!double.IsNaN(before[i]) && Math.Abs(before[i] - st) < 1e-9) continue;
                if (cat != "crowd" && (int)(VoicePriority)_prioProp.GetValue(v) > (int)VoicePriority.Vital) continue;
                n++;
                if (cat != "crowd") tracked.Add(new Tracked { Voice = v, Start = st, End = (double)_endProp.GetValue(v), Cat = cat });
            }
            return n;
        }
    }
}
