using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Detail;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio.Detail
{
    /// <summary>
    /// NEXT-PLAN B-AUD-8 (chi tiết chiến trường), U9 (vang tiếng xác nhận hạ, tiếng chuỗi hạ): bảng sự kiện, logic thuần,
    /// tiếng tổng hợp, và mỗi sự kiện một ca phát qua AudioEngine thật.
    /// </summary>
    public class DetailSfxTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";

        /// <summary>Engine thử: người nghe ở gốc nhìn +Z, đồng hồ giả đứng yên (giọng nào được nhận thì ở lại để đếm).</summary>
        private sealed class Harness : IDisposable
        {
            public readonly GameObject Go;
            public readonly AudioEngine Engine;

            public Harness()
            {
                SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
                AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
                Assert.IsNotNull(library, "thiếu SampleLibrary");
                Go = new GameObject("DetailTestEngine");
                Engine = Go.AddComponent<AudioEngine>();
                Engine.Clock = () => 10.0;
                Engine.InitializeForTesting(library, mixer, new System.Random(5));
                Engine.SetWorldProbe(null);
                Engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Go);
            }
        }

        public static readonly DetailEvent[] AllEvents = (DetailEvent[])Enum.GetValues(typeof(DetailEvent));

        // ---------------------------------------------------------------- bảng sự kiện

        [Test]
        public void Table_EveryEvent_HasASaneSpec()
        {
            Assert.AreEqual(AllEvents.Length, DetailSfxTable.Count, "mỗi sự kiện đúng một dòng");
            foreach (DetailEvent ev in AllEvents)
            {
                DetailSfxSpec s = DetailSfxTable.Get(ev);
                Assert.Greater(s.Volume, 0f, ev + " volume");
                Assert.Greater(s.Hearing, 0f, ev + " hearing");
                Assert.LessOrEqual(s.Volume, 1.5f, ev + " volume quá to");
            }
        }

        [Test]
        public void Table_SampleGroupsAndIds_ExistInTheBank()
        {
            using (var h = new Harness())
            {
                foreach (string g in DetailSfxTable.RequiredGroups())
                {
                    Assert.IsTrue(h.Engine.Bank.HasGroup(g), "thiếu nhóm mẫu " + g);
                }

                foreach (DetailEvent ev in AllEvents)
                {
                    DetailSfxSpec s = DetailSfxTable.Get(ev);
                    if (s.Ids == null) continue;
                    IReadOnlyList<SampleVariant> entries = h.Engine.Bank.GetGroupEntries(s.Group);
                    foreach (int id in s.Ids)
                    {
                        bool found = false;
                        for (int i = 0; i < entries.Count; i++) found |= entries[i].Id == id;
                        Assert.IsTrue(found, ev + ": id " + id + " không có trong " + s.Group);
                    }
                }
            }
        }

        [Test]
        public void Table_OwnSoundsAre2D_OthersArePositional_UiOnUiBus()
        {
            foreach (DetailEvent ev in new[] { DetailEvent.PinPull, DetailEvent.Throw, DetailEvent.Inject, DetailEvent.KnifeSwing })
            {
                Assert.IsFalse(DetailSfxTable.Get(ev).Positional, ev + " là tiếng của mình");
                Assert.AreEqual(VoicePriority.Self, DetailSfxTable.Get(ev).Priority, ev.ToString());
            }

            foreach (DetailEvent ev in new[] { DetailEvent.GrenadeBounce, DetailEvent.Wrench, DetailEvent.ShellBrass, DetailEvent.CrumbleBig, DetailEvent.MineBeep })
            {
                Assert.IsTrue(DetailSfxTable.Get(ev).Positional, ev + " có vị trí");
            }

            foreach (DetailEvent ev in new[] { DetailEvent.ZoneTick, DetailEvent.CountdownTick, DetailEvent.CountdownGo, DetailEvent.Buy, DetailEvent.StreakStinger })
            {
                Assert.AreEqual(Bus.Ui, DetailSfxTable.Get(ev).Bus, ev.ToString());
            }

            Assert.AreEqual(1.1f, DetailSfxTable.Get(DetailEvent.CrumbleBig).Volume, 1e-4f, "web: voice 1.1 x buffer 1.0");
            Assert.Greater(DetailSfxTable.Get(DetailEvent.CrumbleBig).Hearing, DetailSfxTable.Get(DetailEvent.CrumbleSmall).Hearing);
            Assert.AreEqual(12f, DetailSfxTable.Get(DetailEvent.ShellBrass).Hearing, "web: spatial(at, 12, 2)");
        }

        // ---------------------------------------------------------------- mỗi sự kiện một ca

        [TestCaseSource(nameof(AllEvents))]
        public void EachEvent_PlaysThroughTheEngine(DetailEvent ev)
        {
            using (var h = new Harness())
            {
                AudioEngine e = h.Engine;
                Vector3 near = new Vector3(0f, 0f, 4f);
                int before = e.Voices.Count;
                switch (ev)
                {
                    case DetailEvent.WreckCreak:
                        Assert.IsTrue(e.PlayWreckCreak(near, 1));
                        Assert.AreEqual(before + 1, e.Voices.Count, "tiếng cọt kẹt cần một giọng");
                        break;
                    case DetailEvent.WreckBurn:
                    {
                        SampleLoop loop = e.CreateWreckBurnLoop();
                        Assert.IsNotNull(loop, "thiếu nhóm amb_fire");
                        loop.Set(0.5f, null, near, DetailSfxTable.WreckBurnRange);
                        Assert.AreEqual(1, e.ActiveLoopCount);
                        loop.Stop();
                        break;
                    }
                    case DetailEvent.StreakStinger:
                        Assert.IsTrue(e.PlayStreakStinger(3));
                        break;
                    case DetailEvent.GrenadeBounce:
                        Assert.IsTrue(e.PlayGrenadeBounce(near, DetailSurface.Concrete, 1f));
                        Assert.GreaterOrEqual(e.Voices.Count - before, 2, "tiếng nảy + lớp va chạm bề mặt");
                        break;
                    case DetailEvent.ShellBrass:
                    case DetailEvent.ShellShotgun:
                        Assert.IsTrue(e.PlayShellDrop(new Vector3(0f, 0f, 3f), ev == DetailEvent.ShellShotgun, DetailSurface.Concrete));
                        Assert.AreEqual(before + 1, e.Voices.Count);
                        break;
                    case DetailEvent.ShellSoft:
                        Assert.IsTrue(e.PlayShellDrop(new Vector3(0f, 0f, 3f), false, DetailSurface.Dirt));
                        Assert.AreEqual(before + 1, e.Voices.Count);
                        break;
                    case DetailEvent.CrumbleSmall:
                        Assert.IsTrue(e.PlayCrumble(new Vector3(0f, 0f, 30f), DetailSurface.Concrete, false));
                        Assert.AreEqual(before + 1, e.Voices.Count);
                        break;
                    case DetailEvent.CrumbleBig:
                        Assert.IsTrue(e.PlayCrumble(new Vector3(0f, 0f, 60f), DetailSurface.Concrete, true));
                        Assert.GreaterOrEqual(e.Voices.Count - before, 3, "mẫu + rền trầm + vang dội");
                        break;
                    default:
                    {
                        DetailSfxSpec s = DetailSfxTable.Get(ev);
                        Vector3? pos = s.Positional ? near : (Vector3?)null;
                        Assert.IsTrue(e.PlayDetail(ev, pos), ev + " phải phát được (nhóm " + s.Group + ")");
                        if (s.Bus != Bus.Ui)
                        {
                            Assert.AreEqual(before + 1, e.Voices.Count, ev + " cần đúng một giọng");
                        }

                        break;
                    }
                }
            }
        }

        [Test]
        public void Positional_BeyondHearing_IsDroppedQuietly()
        {
            using (var h = new Harness())
            {
                // Vỏ đạn chỉ nghe trong 12 m; nhà sập nhỏ trong 120 m; nhà sập lớn trong 400 m.
                Assert.IsTrue(h.Engine.PlayShellDrop(new Vector3(0f, 0f, 20f), false, DetailSurface.Concrete));
                Assert.IsTrue(h.Engine.PlayCrumble(new Vector3(0f, 0f, 200f), DetailSurface.Concrete, false));
                Assert.IsTrue(h.Engine.PlayCrumble(new Vector3(0f, 0f, 500f), DetailSurface.Concrete, true));
                Assert.AreEqual(0, h.Engine.Voices.Count);
                Assert.IsTrue(h.Engine.PlayCrumble(new Vector3(0f, 0f, 300f), DetailSurface.Concrete, true));
                Assert.Greater(h.Engine.Voices.Count, 0, "nhà sập nghe được tới 400 m");
            }
        }

        [Test]
        public void GrenadeBounce_ZeroStrength_IsSilent_AndSurfaceAddsALayer()
        {
            using (var h = new Harness())
            {
                Assert.IsTrue(h.Engine.PlayGrenadeBounce(new Vector3(0f, 0f, 5f), DetailSurface.Metal, 0f));
                Assert.AreEqual(0, h.Engine.Voices.Count);
                foreach (DetailSurface s in Enum.GetValues(typeof(DetailSurface)))
                {
                    int before = h.Engine.Voices.Count;
                    Assert.IsTrue(h.Engine.PlayGrenadeBounce(new Vector3(0f, 0f, 5f), s, 1f), s.ToString());
                    Assert.GreaterOrEqual(h.Engine.Voices.Count - before, 2, s + ": bounce + layer " + DetailSurfaces.ImpactGroup(s));
                }
            }
        }

        private static bool AnyPoolClipNamed(AudioEngine e, params string[] fragments)
        {
            foreach (AudioSource s in e.GetPoolSources())
            {
                if (s.clip == null) continue;
                foreach (string f in fragments)
                {
                    if (s.clip.name.Contains(f)) return true;
                }
            }

            return false;
        }

        [Test]
        public void ShellDrop_PicksSampleBySurfaceAndKind()
        {
            using (var h = new Harness())
            {
                Assert.IsTrue(h.Engine.PlayShellDrop(new Vector3(0f, 0f, 3f), false, DetailSurface.Dirt));
                Assert.IsTrue(AnyPoolClipNamed(h.Engine, "shell_soft"), "nền mềm: tiếng bịch");
            }

            using (var h = new Harness())
            {
                Assert.IsTrue(h.Engine.PlayShellDrop(new Vector3(0f, 0f, 3f), true, DetailSurface.Concrete));
                Assert.IsTrue(AnyPoolClipNamed(h.Engine, "773860", "620929"), "vỏ shotgun dùng mẫu 773860 / 620929 như web");
            }

            using (var h = new Harness())
            {
                Assert.IsTrue(h.Engine.PlayShellDrop(new Vector3(0f, 0f, 3f), false, DetailSurface.Concrete));
                Assert.IsTrue(AnyPoolClipNamed(h.Engine, "778028"), "vỏ đồng dùng mẫu 778028 như web");
            }

            using (var h = new Harness())
            {
                Assert.IsTrue(h.Engine.PlayShellDrop(new Vector3(0f, 0f, 3f), false, DetailSurface.Water));
                Assert.IsTrue(AnyPoolClipNamed(h.Engine, "impact_water"), "xuống nước: tõm nhỏ");
            }
        }

        // ---------------------------------------------------------------- bề mặt

        [Test]
        public void Surfaces_FromName_ImpactGroup_Softness()
        {
            Assert.AreEqual(DetailSurface.Metal, DetailSurfaces.FromName("Metal_Plate"));
            Assert.AreEqual(DetailSurface.Wood, DetailSurfaces.FromName("wooden_floor"));
            Assert.AreEqual(DetailSurface.Dirt, DetailSurfaces.FromName("Terrain"));
            Assert.AreEqual(DetailSurface.Dirt, DetailSurfaces.FromName("sandbag"));
            Assert.AreEqual(DetailSurface.Water, DetailSurfaces.FromName("Water"));
            Assert.AreEqual(DetailSurface.Concrete, DetailSurfaces.FromName("brick_wall"));
            Assert.AreEqual(DetailSurface.Concrete, DetailSurfaces.FromName(null));
            Assert.AreEqual(DetailSurface.Concrete, DetailSurfaces.FromName(""));

            Assert.AreEqual("impact_metal", DetailSurfaces.ImpactGroup(DetailSurface.Metal));
            Assert.AreEqual("impact_dirt", DetailSurfaces.ImpactGroup(DetailSurface.Dirt));
            Assert.AreEqual("impact_concrete", DetailSurfaces.ImpactGroup(DetailSurface.Concrete));

            Assert.IsTrue(DetailSurfaces.IsSoft(DetailSurface.Dirt));
            Assert.IsFalse(DetailSurfaces.IsSoft(DetailSurface.Concrete));
            Assert.IsFalse(DetailSurfaces.IsSoft(DetailSurface.Metal));
            Assert.Greater(DetailSurfaces.BouncePitch(DetailSurface.Metal), DetailSurfaces.BouncePitch(DetailSurface.Dirt));
        }

        [Test]
        public void BounceStrength_IgnoresRollingAndGrowsWithImpact()
        {
            Assert.AreEqual(0f, DetailSurfaces.BounceStrength(0.2f), "trượt, lăn: im");
            Assert.AreEqual(0f, DetailSurfaces.BounceStrength(0.89f));
            float a = DetailSurfaces.BounceStrength(1.5f);
            float b = DetailSurfaces.BounceStrength(4f);
            float c = DetailSurfaces.BounceStrength(20f);
            Assert.Greater(a, 0f);
            Assert.Greater(b, a);
            Assert.AreEqual(1f, c, 1e-5f);
        }

        // ---------------------------------------------------------------- theo dõi nảy / cổng đếm ngược / tíc vùng bo

        [Test]
        public void GrenadeBounceTracker_FallThenRise_IsOneBounce_WithSpeed()
        {
            var t = new GrenadeBounceTracker();
            float speed;
            t.BeginPass();
            Assert.IsFalse(t.Observe("g1", 2.0f, 0.00, out speed), "lần đầu chỉ ghi vị trí");
            t.EndPass();
            t.BeginPass();
            Assert.IsFalse(t.Observe("g1", 1.0f, 0.05, out speed), "đang rơi");
            t.EndPass();
            t.BeginPass();
            Assert.IsTrue(t.Observe("g1", 1.4f, 0.10, out speed), "bật lên sau khi rơi");
            Assert.AreEqual(20f, speed, 1.5f, "tốc độ rơi trước đó 20 m/s lớn hơn tốc độ bật 8 m/s");
            t.EndPass();
            t.BeginPass();
            Assert.IsFalse(t.Observe("g1", 1.8f, 0.15, out speed), "tiếp tục bay lên không tính nảy nữa");
            t.EndPass();
        }

        [Test]
        public void GrenadeBounceTracker_JitterOnTheGround_IsBelowBounceStrength()
        {
            var t = new GrenadeBounceTracker();
            float speed = 0f;
            int bounces = 0;
            double now = 0.0;
            float y = 1f;
            // Rơi rồi lăn: độ cao dao động 1–2 cm mỗi lượt (độ dốc địa hình).
            float[] ys = { 1f, 0.5f, 0.1f, 0.12f, 0.1f, 0.115f, 0.1f, 0.113f };
            foreach (float yy in ys)
            {
                y = yy;
                t.BeginPass();
                if (t.Observe("g", y, now, out speed) && DetailSurfaces.BounceStrength(speed) > 0f) bounces++;
                t.EndPass();
                now += 0.05;
            }

            Assert.AreEqual(1, bounces, "chỉ cú chạm đất đầu (8 m/s); lăn trên đất không thành chuỗi tiếng nảy");
        }

        [Test]
        public void GrenadeBounceTracker_DropsTracksOfGoneProjectiles()
        {
            var t = new GrenadeBounceTracker();
            t.BeginPass();
            t.Observe("a", 1f, 0.0, out _);
            t.Observe("b", 1f, 0.0, out _);
            t.EndPass();
            Assert.AreEqual(2, t.TrackedCount);
            t.BeginPass();
            t.Observe("a", 1f, 0.05, out _);
            t.EndPass();
            Assert.AreEqual(1, t.TrackedCount);
        }

        [Test]
        public void CountdownGate_TicksEachSecondOfLastFive_ThenGo_OncePerValue()
        {
            var g = new CountdownGate();
            Assert.IsNull(g.Next("prep", 9));
            Assert.IsNull(g.Next("prep", 6));
            Assert.AreEqual(DetailEvent.CountdownTick, g.Next("prep", 5));
            Assert.IsNull(g.Next("prep", 5), "cùng giá trị không kêu lại");
            for (int s = 4; s >= 1; s--) Assert.AreEqual(DetailEvent.CountdownTick, g.Next("prep", s), "giây " + s);
            Assert.AreEqual(DetailEvent.CountdownGo, g.Next("prep", 0));
            Assert.IsNull(g.Next("battle", 3), "ngoài pha chuẩn bị im");
            Assert.AreEqual(DetailEvent.CountdownTick, g.Next("prep", 3), "vào pha chuẩn bị mới đếm lại được");
        }

        [Test]
        public void ZoneTickGate_OncePerSecondWhileOutsideAndDamaging()
        {
            var z = new ZoneTickGate();
            Assert.IsFalse(z.Tick(true, false, true, 2.0, false, 0.0), "trong vòng: im");
            Assert.IsTrue(z.Tick(true, false, true, 2.0, true, 1.0), "ra ngoài: kêu ngay");
            Assert.IsFalse(z.Tick(true, false, true, 2.0, true, 1.5));
            Assert.IsTrue(z.Tick(true, false, true, 2.0, true, 2.0));
            Assert.IsFalse(z.Tick(true, false, true, 0.0, true, 5.0), "vùng chưa gây sát thương");
            Assert.IsFalse(z.Tick(true, true, true, 2.0, true, 6.0), "chiến trường không có vùng bo");
            Assert.IsFalse(z.Tick(true, false, false, 2.0, true, 7.0), "đã gục");
            Assert.IsFalse(z.Tick(false, false, true, 2.0, true, 8.0), "chưa vào pha đánh");
            Assert.IsTrue(z.Tick(true, false, true, 2.0, true, 9.0), "vào lại thì kêu ngay");
        }

        // ---------------------------------------------------------------- xác xe, sập nhà

        [Test]
        public void WreckPlanner_CreaksOnlyWithAWreckInRange_AndSpacesThem()
        {
            var p = new WreckAudioPlanner(new System.Random(3));
            var wrecks = new List<Vector3> { new Vector3(10f, 0f, 0f), new Vector3(500f, 0f, 0f) };
            Vector3 pos;
            int variant;
            Assert.IsFalse(p.TryCreak(0.0, Vector3.zero, new List<Vector3>(), 45f, out pos, out variant), "không có xác");
            Assert.IsFalse(p.TryCreak(0.0, Vector3.zero, wrecks, 45f, out pos, out variant), "mới thấy xác: chờ một nhịp");
            Assert.IsTrue(p.TryCreak(3.0, Vector3.zero, wrecks, 45f, out pos, out variant));
            Assert.AreEqual(wrecks[0], pos, "chỉ chọn xác trong tầm nghe");
            Assert.That(variant, Is.InRange(0, DetailSynth.WreckCreakVariants - 1));
            Assert.IsFalse(p.TryCreak(3.2, Vector3.zero, wrecks, 45f, out pos, out variant), "cách nhau ít nhất " + WreckAudioPlanner.MinGap + " s");
            Assert.IsTrue(p.TryCreak(3.0 + WreckAudioPlanner.MaxGap + 0.1, Vector3.zero, wrecks, 45f, out pos, out variant));
            Assert.IsFalse(p.TryCreak(100.0, new Vector3(1000f, 0f, 0f), wrecks, 45f, out pos, out variant), "đi xa hết tầm");
        }

        [Test]
        public void WreckPlanner_Nearest_PicksClosestWithinRange()
        {
            var wrecks = new List<Vector3> { new Vector3(30f, 0f, 0f), new Vector3(0f, 0f, 12f), new Vector3(100f, 0f, 0f) };
            Assert.AreEqual(1, WreckAudioPlanner.Nearest(Vector3.zero, wrecks, 40f, out float d));
            Assert.AreEqual(12f, d, 1e-4f);
            Assert.AreEqual(-1, WreckAudioPlanner.Nearest(new Vector3(500f, 0f, 500f), wrecks, 40f, out _));
            Assert.AreEqual(-1, WreckAudioPlanner.Nearest(Vector3.zero, null, 40f, out _));
        }

        [Test]
        public void CrumbleThrottle_AllowsTwoPerFrame()
        {
            var t = new CrumbleThrottle();
            Assert.IsTrue(t.Allow(10));
            Assert.IsTrue(t.Allow(10));
            Assert.IsFalse(t.Allow(10));
            Assert.IsTrue(t.Allow(11));
        }

        [Test]
        public void Rules_WallBreakCollapseMaterialsGadgetsShells()
        {
            Assert.IsTrue(DetailRules.IsSingleWallBreak("wall"));
            Assert.IsTrue(DetailRules.IsSingleWallBreak(null));
            Assert.IsFalse(DetailRules.IsSingleWallBreak("floor"), "cả nhà sập có tiếng riêng");
            Assert.IsFalse(DetailRules.IsSingleWallBreak("roof"));
            Assert.AreEqual(DetailSurface.Wood, DetailRules.SurfaceOfBoxMat("wood"));
            Assert.AreEqual(DetailSurface.Dirt, DetailRules.SurfaceOfBoxMat("sandbag"));
            Assert.AreEqual(DetailSurface.Concrete, DetailRules.SurfaceOfBoxMat("brick"));
            Assert.AreEqual(DetailEvent.PlaceBox, DetailRules.PlaceEventOf("ammobox"));
            Assert.AreEqual(DetailEvent.PlaceSandbag, DetailRules.PlaceEventOf("sandbag"));
            Assert.AreEqual(DetailEvent.PlaceMine, DetailRules.PlaceEventOf("atmine"));
            Assert.IsNull(DetailRules.PlaceEventOf("syringe"));
            Assert.IsTrue(DetailRules.IsShotgunShell(1.25f));
            Assert.IsFalse(DetailRules.IsShotgunShell(1f));
            Assert.IsFalse(DetailRules.IsGrenadeProjectile("tow"));
            Assert.IsTrue(DetailRules.IsGrenadeProjectile("frag"));
        }

        // ---------------------------------------------------------------- tiếng tổng hợp

        private static float Peak(float[] a)
        {
            float p = 0f;
            for (int i = 0; i < a.Length; i++) p = Mathf.Max(p, Mathf.Abs(a[i]));
            return p;
        }

        private static double Rms(float[] a, int from, int to)
        {
            to = Math.Min(to, a.Length);
            if (to <= from) return 0.0;
            double s = 0.0;
            for (int i = from; i < to; i++) s += a[i] * a[i];
            return Math.Sqrt(s / (to - from));
        }

        [Test]
        public void WreckCreak_IsAudibleBoundedDeterministic_AndVariantsDiffer()
        {
            var seen = new List<float[]>();
            for (int v = 0; v < DetailSynth.WreckCreakVariants; v++)
            {
                float[] a = DetailSynth.RenderWreckCreak(v);
                float[] b = DetailSynth.RenderWreckCreak(v);
                Assert.Greater(a.Length, HitSynth.SampleRate / 2, "cọt kẹt kéo dài hơn nửa giây");
                Assert.AreEqual(a.Length, b.Length);
                for (int i = 0; i < a.Length; i += 97)
                {
                    Assert.IsFalse(float.IsNaN(a[i]) || float.IsInfinity(a[i]));
                    Assert.AreEqual(a[i], b[i], 0f, "không cố định theo biến thể");
                }

                Assert.That(Peak(a), Is.InRange(0.5f, 0.99f));
                Assert.Less(Math.Abs(a[0]), 1e-3f, "không tạch khi bắt đầu");
                Assert.Less(Math.Abs(a[a.Length - 1]), 1e-3f, "không tạch khi kết thúc");
                foreach (float[] o in seen)
                {
                    int n = Math.Min(Math.Min(a.Length, o.Length), 20000);
                    double diff = 0.0;
                    for (int i = 0; i < n; i++) diff += Math.Abs(a[i] - o[i]);
                    Assert.Greater(diff / n, 1e-3, "hai biến thể giống nhau");
                }

                seen.Add(a);
            }

            Assert.AreEqual(DetailSynth.RenderWreckCreak(1).Length, DetailSynth.RenderWreckCreak(1 + DetailSynth.WreckCreakVariants).Length, "chỉ số quay vòng");
        }

        [Test]
        public void CrumbleRumble_IsLongAndLowFrequency()
        {
            float[] r = DetailSynth.RenderCrumbleRumble();
            Assert.Greater(r.Length, HitSynth.SampleRate * 2, "rền kéo dài hơn 2 s");
            Assert.That(Peak(r), Is.InRange(0.5f, 0.99f));
            int crossings = 0;
            for (int i = 1; i < r.Length; i++) if ((r[i - 1] < 0f) != (r[i] < 0f)) crossings++;
            double hz = crossings / 2.0 / (r.Length / (double)HitSynth.SampleRate);
            Assert.Less(hz, 400.0, "nhiễu nâu lọc thấp + sin 48 Hz: tần số trội thấp (đo " + hz + " Hz)");
        }

        [Test]
        public void Reverb_AddsADecayingTail_AndLeavesDryUntouchedWhenWetIsZero()
        {
            int sr = HitSynth.SampleRate;
            var buf = new float[sr * 4];
            buf[0] = 1f;
            int n = HitSynth.AddReverb(buf, 1, 0.5f);
            Assert.Greater(n, sr / 2, "đuôi vang kéo dài");
            Assert.LessOrEqual(n, buf.Length);
            double early = Rms(buf, sr / 20, sr / 5);
            double late = Rms(buf, sr * 8 / 10, sr);
            Assert.Greater(early, 0.0, "có hồi âm");
            Assert.Greater(early, late, "tắt dần");

            var dry = new float[sr];
            dry[10] = 0.7f;
            Assert.AreEqual(11, HitSynth.AddReverb(dry, 11, 0f));
            Assert.AreEqual(0.7f, dry[10], 0f);
            Assert.AreEqual(0f, dry[500], 0f);
        }

        [Test]
        public void KillConfirm_HasReverbTail_HeadMoreThanBody()
        {
            int sr = HitSynth.SampleRate;
            float[] body = HitSynth.Render(HitSoundKind.Kill);
            float[] head = HitSynth.Render(HitSoundKind.KillHead);
            float[] marker = HitSynth.Render(HitSoundKind.Body);
            // Phần khô của "hạ thân" tắt trước 0,3 s; đuôi vang kéo dài tới ~1 s.
            Assert.Greater(body.Length, sr * 8 / 10, "hạ thân có đuôi vang (web: reverb 0.06)");
            Assert.Greater(Rms(body, sr * 4 / 10, sr * 7 / 10), 0.0);
            // Phần khô của "hạ đầu" kết thúc ~1,3 s; đuôi vang kéo dài thêm.
            Assert.Greater(head.Length, sr * 19 / 10, "hạ đầu có đuôi vang (web: reverb 0.18)");
            Assert.Greater(Rms(head, sr * 14 / 10, sr * 18 / 10), 0.0);
            Assert.Less(marker.Length, sr / 5, "dấu trúng thường không có hồi âm");
            Assert.Less(Peak(head), 0.99f);
        }

        [Test]
        public void Streak_TiersAreLongerAndHigher_WithTheWebDelay_AndClamp()
        {
            int sr = HitSynth.SampleRate;
            int lead = (int)(HitSynth.StreakDelay * sr);
            int prev = 0;
            for (int tier = 1; tier <= HitSynth.StreakTierCount; tier++)
            {
                float[] a = HitSynth.RenderStreak(tier);
                float[] b = HitSynth.RenderStreak(tier);
                Assert.AreEqual(a.Length, b.Length, "tier " + tier);
                for (int i = 0; i < a.Length; i += 53) Assert.AreEqual(a[i], b[i], 0f, "tier " + tier + " không cố định");
                Assert.That(Peak(a), Is.InRange(0.05f, 0.981f), "tier " + tier);
                Assert.AreEqual(0.0, Rms(a, 0, lead - 40), 1e-9, "tier " + tier + ": im lặng 0,16 s đầu (trễ như web)");
                Assert.Greater(Rms(a, lead, lead + sr / 10), 0.001, "tier " + tier + " có tiếng sau độ trễ");
                Assert.GreaterOrEqual(a.Length, prev, "bậc cao hơn không ngắn hơn");
                prev = a.Length;
            }

            Assert.Greater(HitSynth.RenderStreak(5).Length, HitSynth.RenderStreak(1).Length, "bậc 4–5 có hợp âm ngân dài");
            Assert.AreEqual(HitSynth.RenderStreak(1).Length, HitSynth.RenderStreak(-3).Length, "kẹp vào bậc 1");
            Assert.AreEqual(HitSynth.RenderStreak(5).Length, HitSynth.RenderStreak(99).Length, "kẹp vào bậc 5");
            Assert.AreNotEqual(HitSynth.RenderStreak(2).Length, HitSynth.RenderStreak(3).Length, "ba nốt khác bốn nốt");
        }

        [Test]
        public void HitSoundBank_StreakClips_AreCachedPerTier()
        {
            var bank = new HitSoundBank();
            try
            {
                AudioClip t2 = bank.GetStreak(2);
                Assert.IsNotNull(t2);
                Assert.AreSame(t2, bank.GetStreak(2));
                Assert.AreNotSame(t2, bank.GetStreak(3));
                Assert.AreSame(bank.GetStreak(5), bank.GetStreak(40), "kẹp vào bậc 5");
                Assert.AreEqual(HitSynth.SampleRate, t2.frequency);
            }
            finally
            {
                for (int t = 1; t <= HitSynth.StreakTierCount; t++) UnityEngine.Object.DestroyImmediate(bank.GetStreak(t));
            }
        }

        [Test]
        public void DetailClipBank_BuildsOncePerVariant_AndClears()
        {
            var bank = new DetailClipBank();
            try
            {
                AudioClip c = bank.GetCreak(2);
                Assert.IsNotNull(c);
                Assert.AreSame(c, bank.GetCreak(2));
                Assert.AreSame(c, bank.GetCreak(2 + DetailSynth.WreckCreakVariants));
                Assert.AreSame(bank.GetRumble(), bank.GetRumble());
            }
            finally
            {
                bank.Clear();
            }
        }

        // ---------------------------------------------------------------- điểm gọi từ hệ khác

        [Test]
        public void Hooks_AreNoOpsOutsidePlayMode()
        {
            Assert.IsFalse(Application.isPlaying);
            Assert.DoesNotThrow(() =>
            {
                DetailSfxHooks.PinPull();
                DetailSfxHooks.GrenadeThrown(Vector3.zero);
                DetailSfxHooks.Inject();
                DetailSfxHooks.Wrench(Vector3.zero);
                DetailSfxHooks.Placed("ammobox");
                DetailSfxHooks.KnifeSwing();
                DetailSfxHooks.KnifeHit(Vector3.zero, true);
                DetailSfxHooks.MineClick(Vector3.zero);
                DetailSfxHooks.CasingDrop(Vector3.zero, false);
                DetailSfxHooks.BoxBroken(Vector3.zero, "wood", "wall");
                DetailSfxHooks.BuildingCollapsed(Vector3.zero);
                DetailSfxHooks.StreakStinger(3);
                DetailSfxHooks.Buy();
            });
        }

        [Test]
        public void SurfaceProbe_TerrainIsDirt_NothingBelowIsDirt_NamedMaterialsWin()
        {
            Assert.AreEqual(DetailSurface.Dirt, DetailSurfaceProbe.Classify(new Vector3(5000f, 5000f, 5000f)), "không có gì dưới chân: đất");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                floor.name = "Metal_Floor";
                floor.transform.position = new Vector3(8000f, 0f, 8000f);
                floor.transform.localScale = new Vector3(4f, 0.2f, 4f);
                Physics.SyncTransforms();
                Assert.AreEqual(DetailSurface.Metal, DetailSurfaceProbe.Classify(new Vector3(8000f, 0.3f, 8000f)));
                floor.name = "Block";
                Assert.AreEqual(DetailSurface.Concrete, DetailSurfaceProbe.Classify(new Vector3(8000f, 0.3f, 8000f)), "tên lạ: bê tông (cứng)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(floor);
            }
        }

        [Test]
        public void Driver_BindsAndUnbindsWithoutANet()
        {
            var go = new GameObject("DetailDriverTest");
            try
            {
                var d = go.AddComponent<DetailSfxDriver>();
                Assert.DoesNotThrow(() => d.Bind(null, null));
                d.enabled = false;
                d.enabled = true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
