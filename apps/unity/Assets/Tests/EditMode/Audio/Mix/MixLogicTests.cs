using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Mix;
using TenTides.CommsView;
using TenTides.Core;
using TenTides.Core.Audio;

namespace TenTides.Tests.EditMode.AudioMix
{
    /// <summary>AUD-MIX: phần thuần của lớp trộn (trộn snapshot, cửa sổ HDR, ưu tiên, phản xạ, ô K6 có ngân sách).</summary>
    public class MixLogicTests
    {
        private const double Inf = double.PositiveInfinity;

        private static float Sum(float[] w)
        {
            float s = 0f;
            foreach (float x in w) s += x;
            return s;
        }

        [Test]
        public void EnvironmentBlend_CrossfadesSmoothly_AndSumsToOne()
        {
            var b = new EnvironmentBlend();
            Assert.IsTrue(b.Step(MixEnv.Forest, false, false, false, 0.016f), "lần đầu luôn gửi");
            Assert.AreEqual(1f, b.EnvWeight(MixEnv.Forest), 1e-5f);

            // Đổi sang phố: không cắt (khung đầu chỉ đi một phần nhỏ), sau ~0,3 s thì phố chiếm gần hết.
            b.Step(MixEnv.Urban, false, false, false, 0.016f);
            float first = b.EnvWeight(MixEnv.Urban);
            Assert.Greater(first, 0f);
            Assert.Less(first, 0.3f, "phải trượt mượt, không cắt");
            Assert.AreEqual(1f, Sum(b.Weights), 1e-4f);
            for (int i = 0; i < 18; i++) b.Step(MixEnv.Urban, false, false, false, 0.016f);
            Assert.Greater(b.EnvWeight(MixEnv.Urban), 0.9f);
            Assert.AreEqual(MixEnv.Urban, b.Dominant);
            for (int i = 0; i < 200; i++) b.Step(MixEnv.Urban, false, false, false, 0.016f);
            Assert.AreEqual(1f, b.Weights[(int)MixEnv.Urban], 1e-4f);
            Assert.IsFalse(b.Step(MixEnv.Urban, false, false, false, 0.016f), "đã ổn định thì không gửi lại");
        }

        [Test]
        public void EnvironmentBlend_Overlays_Ads_Stun_Underwater()
        {
            var b = new EnvironmentBlend();
            b.Snap(MixEnv.Indoor, ads: true, stunned: false, underwater: false);
            Assert.AreEqual(1f, b.Weights[MixSnapshotNames.EnvCount + (int)MixEnv.Indoor], 1e-5f, "Indoor_ADS");

            b.Snap(MixEnv.Indoor, ads: false, stunned: true, underwater: false);
            Assert.AreEqual(1f, b.Weights[EnvironmentBlend.StunnedSlot], 1e-5f);

            b.Snap(MixEnv.Indoor, ads: false, stunned: true, underwater: true);
            Assert.AreEqual(1f, b.Weights[EnvironmentBlend.UnderwaterSlot], 1e-5f);
            Assert.AreEqual(0f, b.Weights[EnvironmentBlend.StunnedSlot], 1e-5f);

            // Hết choáng: nhả chậm (0,8 s) — sau 0,1 s vẫn còn phần lớn Stunned.
            b.Snap(MixEnv.Open, false, true, false);
            for (int i = 0; i < 6; i++) b.Step(MixEnv.Open, false, false, false, 0.016f);
            Assert.Greater(b.Weights[EnvironmentBlend.StunnedSlot], 0.5f);
            for (int i = 0; i < 120; i++) b.Step(MixEnv.Open, false, false, false, 0.016f);
            Assert.AreEqual(0f, b.Weights[EnvironmentBlend.StunnedSlot], 1e-3f);
            Assert.AreEqual(1f, Sum(b.Weights), 1e-4f);
        }

        [Test]
        public void MixEnvRules_Resolve_PrefersLegacyIndoorTunnel_ElseK6()
        {
            Assert.AreEqual(MixEnv.Tunnel, MixEnvRules.Resolve(AcousticEnvironment.Tunnel, Acoustic.Forest));
            Assert.AreEqual(MixEnv.Indoor, MixEnvRules.Resolve(AcousticEnvironment.Indoor, Acoustic.Open));
            Assert.AreEqual(MixEnv.Forest, MixEnvRules.Resolve(AcousticEnvironment.Outdoor, Acoustic.Forest));
            Assert.AreEqual(MixEnv.Hilltop, MixEnvRules.Resolve(AcousticEnvironment.Outdoor, Acoustic.Hilltop));
            Assert.AreEqual(MixEnv.Urban, MixEnvRules.Resolve(AcousticEnvironment.Outdoor, Acoustic.Urban));
            Assert.AreEqual(MixEnv.Urban, MixEnvRules.Resolve(AcousticEnvironment.Outdoor, Acoustic.Indoor), "ô nói trong nhà, chỗ đứng trời trống → phố");
            Assert.AreEqual(MixEnv.Open, MixEnvRules.Resolve(AcousticEnvironment.Outdoor, null));
            Assert.AreEqual(MixEnv.Open, MixSnapshotNames.Fallback(MixEnv.Urban));
            Assert.AreEqual(MixEnv.Indoor, MixSnapshotNames.Fallback(MixEnv.Indoor));
        }

        [Test]
        public void LoudnessWindow_DucksAndCulls_OnlyUnimportant_WithinWindow()
        {
            var w = new LoudnessWindow();
            double now = 10;
            w.Register(1f, now); // súng mình 0 dB
            // −16 dB: không giảm.
            Assert.AreEqual(1f, w.Evaluate(VoicePriority.Distant, 0.16f, now + 0.01, out bool cull), 1e-5f);
            Assert.IsFalse(cull);
            // −33 dB: giảm vài dB.
            float m = w.Evaluate(VoicePriority.Distant, 0.022f, now + 0.01, out cull);
            Assert.IsFalse(cull);
            Assert.Less(m, 1f);
            Assert.Greater(m, 0.5f);
            // −46 dB: bỏ Distant; AUD-FIX: Combat (súng địch < 150 m) chỉ giảm MaxDuckDb, không bỏ; Vital / Self giữ nguyên.
            w.Evaluate(VoicePriority.Distant, 0.005f, now + 0.01, out cull);
            Assert.IsTrue(cull);
            float mc = w.Evaluate(VoicePriority.Combat, 0.005f, now + 0.01, out cull);
            Assert.IsFalse(cull);
            Assert.AreEqual((float)Math.Pow(10.0, -w.MaxDuckDb / 20.0), mc, 1e-4f);
            Assert.AreEqual(1f, w.Evaluate(VoicePriority.Vital, 0.005f, now + 0.01, out cull));
            Assert.IsFalse(cull);
            Assert.AreEqual(1f, w.Evaluate(VoicePriority.Self, 0.005f, now + 0.01, out cull));
            // Hết 300 ms: không còn đỉnh.
            Assert.AreEqual(1f, w.Evaluate(VoicePriority.Distant, 0.005f, now + 0.35, out cull));
            Assert.IsFalse(cull);
            // Tiếng trễ (tốc độ âm thanh) chỉ tính từ lúc tới tai.
            w.Clear();
            w.Register(1f, now + 0.5);
            Assert.IsTrue(float.IsNegativeInfinity(w.TopDb(now + 0.1)));
            Assert.AreEqual(0f, w.TopDb(now + 0.6), 1e-4f);
        }

        [Test]
        public void MixPriority_PromotesNearSfx_KeepsAmbienceAndFar()
        {
            Assert.AreEqual(VoicePriority.Vital, MixPriority.Resolve(Bus.Sfx, VoicePriority.Combat, 4f));
            Assert.AreEqual(VoicePriority.Vital, MixPriority.Resolve(Bus.Weapons, VoicePriority.Combat, 8f));
            Assert.AreEqual(VoicePriority.Combat, MixPriority.Resolve(Bus.Sfx, VoicePriority.Combat, 40f));
            Assert.AreEqual(VoicePriority.Distant, MixPriority.Resolve(Bus.Ambience, VoicePriority.Distant, 2f));
            Assert.AreEqual(VoicePriority.Distant, MixPriority.Resolve(Bus.Weapons, VoicePriority.Distant, 2f));
            Assert.AreEqual(VoicePriority.Self, MixPriority.Resolve(Bus.Weapons, VoicePriority.Self, null));
        }

        [Test]
        public void ReflectionPlanner_UrbanSlaps_IndoorBooms_OpenNothing()
        {
            var layers = new List<ReflectionLayer>();
            double[] walls = { 10, Inf, 20, Inf, 30, Inf, 35, Inf };

            Assert.AreEqual(0, ReflectionPlanner.Plan(Acoustic.Open, walls, 0, true, 0f, false, layers));
            Assert.AreEqual(0, ReflectionPlanner.Plan(Acoustic.Hilltop, walls, 0, true, 0f, false, layers));

            int n = ReflectionPlanner.Plan(Acoustic.Urban, walls, 0, true, 0f, false, layers);
            Assert.AreEqual(3, n);
            Assert.AreEqual(2 * 10 / Acoustics.SpeedOfSound, layers[0].Delay, 1e-4);
            Assert.AreEqual(2 * 20 / Acoustics.SpeedOfSound, layers[1].Delay, 1e-4);
            Assert.IsFalse(layers[0].Boom);
            Assert.AreEqual(4200f, layers[0].CutoffHz, 1e-3f);
            // Khớp EchoTaps của Core (gain = slap·0,6 / (1 + d/12)).
            List<EchoTap> taps = Acoustics.EchoTaps(walls, 0, Acoustics.EnvShapeOf(Acoustic.Urban).Slap, 3);
            Assert.AreEqual((float)taps[0].Gain, layers[0].Gain, 1e-5f);
            Assert.AreEqual((float)taps[0].Pan, layers[0].Pan, 1e-5f);

            n = ReflectionPlanner.Plan(Acoustic.Indoor, walls, 0, true, 0f, false, layers);
            Assert.AreEqual(ReflectionPlanner.MaxLayersPerShot, n);
            Assert.IsTrue(layers[0].Boom);
            Assert.AreEqual(0.007f, layers[0].Delay, 1e-5f);
            Assert.AreEqual(1100f, layers[0].CutoffHz, 1e-3f);
            for (int i = 1; i < n; i++) Assert.GreaterOrEqual(layers[i].Delay, layers[i - 1].Delay);

            // Giảm thanh: phản xạ nhỏ hơn (TS: roomLevel × 0,4). Người khác ở gần: tiếng dội nhỏ hơn.
            ReflectionPlanner.Plan(Acoustic.Urban, walls, 0, true, 0f, true, layers);
            Assert.AreEqual((float)taps[0].Gain * 0.4f, layers[0].Gain, 1e-5f);
            ReflectionPlanner.Plan(Acoustic.Urban, walls, 0, false, 6f, false, layers);
            Assert.AreEqual((float)taps[0].Gain * 0.5f, layers[0].Gain, 1e-5f);
            // Không có ô vách: phố không có tiếng dội.
            Assert.AreEqual(0, ReflectionPlanner.Plan(Acoustic.Urban, null, 0, true, 0f, false, layers));
        }

        [Test]
        public void ReflectionPlanner_YawFromRight_MatchesEchoTapsPanSide()
        {
            // Người nghe nhìn +z (Unity), bên phải là +x. Vách ở hướng k = 0 (+x) phải nghe bên phải.
            double yaw = ReflectionPlanner.YawFromRight(1f, 0f);
            List<EchoTap> taps = Acoustics.EchoTaps(new[] { 10.0, Inf, Inf, Inf, Inf, Inf, Inf, Inf }, yaw, 1);
            Assert.Greater(taps[0].Pan, 0.5);
            // Quay 180° (phải là −x): cùng vách nghe bên trái.
            yaw = ReflectionPlanner.YawFromRight(-1f, 0f);
            taps = Acoustics.EchoTaps(new[] { 10.0, Inf, Inf, Inf, Inf, Inf, Inf, Inf }, yaw, 1);
            Assert.Less(taps[0].Pan, -0.5);
        }

        private static AcousticMap FlatMap(Func<V3, V3, double, double> ray, double[] tx = null, double[] tz = null) => new AcousticMap
        {
            HeightAt = (x, z) => 0,
            Raycast = ray,
            TreeX = tx ?? new double[0],
            TreeZ = tz ?? new double[0],
        };

        [Test]
        public void AcousticCellCache_RespectsRaycastBudget_AndMatchesCoreGrid()
        {
            int rays = 0;
            AcousticMap map = FlatMap((o, d, max) => { rays++; return 9.0; });
            var cache = new AcousticCellCache();
            cache.SetMap(map);

            int budget = AcousticCellCache.ProbeRaycasts - 1;
            Assert.IsNull(cache.TryGet(1, 1, 1, 100, ref budget), "không đủ tia thì không dò");
            Assert.AreEqual(0, rays);

            budget = 16;
            AcousticCell cell = cache.TryGet(1, 1, 1, 100, ref budget);
            Assert.IsNotNull(cell);
            Assert.AreEqual(16 - AcousticCellCache.ProbeRaycasts, budget);
            Assert.AreEqual(AcousticCellCache.ProbeRaycasts, rays);

            // Cùng ô: dùng lại, không tốn tia.
            budget = 0;
            Assert.AreSame(cell, cache.TryGet(4, 2, 5, 101, ref budget));
            Assert.AreEqual(AcousticCellCache.ProbeRaycasts, rays);
            Assert.AreSame(cell, cache.Peek(4, 2, 5, 101));
            Assert.IsNull(cache.Peek(4, 2, 5, 101 + AcousticGrid.Ttl + 1), "hết hạn 15 s");

            // Kết quả giống Core AcousticGrid.At (cùng bản đồ, cùng điểm).
            var grid = new AcousticGrid();
            grid.SetMap(() => map);
            AcousticCell g = grid.At(1, 1, 1, 100);
            Assert.AreEqual(g.Kind, cell.Kind);
            CollectionAssert.AreEqual(g.Walls, cell.Walls);
            Assert.AreEqual(Acoustic.Urban, cell.Kind, "vách 9 m quanh, mái 9 m (≥ 8 m nên không tính trong nhà) → phố");
        }

        [Test]
        public void AcousticCellCache_Classifies_Forest_FromTrees()
        {
            var tx = new double[10];
            var tz = new double[10];
            for (int i = 0; i < 10; i++)
            {
                tx[i] = Math.Cos(i) * 8;
                tz[i] = Math.Sin(i) * 8;
            }
            var cache = new AcousticCellCache();
            cache.SetMap(FlatMap((o, d, max) => Inf, tx, tz));
            int budget = 16;
            Assert.AreEqual(Acoustic.Forest, cache.TryGet(0, 0, 0, 1, ref budget).Kind);
        }

        [Test]
        public void RadioAudio_PingSound_MatchesWebMapping()
        {
            // TS: CommsHud.tsx dòng 29–30.
            Assert.AreEqual("spotted", RadioAudio.PingSound("spotted"));
            Assert.AreEqual("enemy", RadioAudio.PingSound("enemy"));
            Assert.AreEqual("enemy", RadioAudio.PingSound("seen"));
            Assert.AreEqual("danger", RadioAudio.PingSound("danger"));
            Assert.AreEqual("danger", RadioAudio.PingSound("careful"));
            Assert.AreEqual("spot", RadioAudio.PingSound("spot"));
            Assert.AreEqual("spot", RadioAudio.PingSound("loot"));
            foreach (string k in new[] { "attack", "defend", "coming", "armor", null })
            {
                Assert.AreEqual("order", RadioAudio.PingSound(k));
            }
            Assert.IsFalse(RadioAudio.PlayRadioLine(), "ngoài Play mode: không phát");
        }
    }
}
