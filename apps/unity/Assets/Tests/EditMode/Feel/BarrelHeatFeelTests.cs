using NUnit.Framework;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Feel
{
    /// <summary>Nòng nóng (B-GUN-4): mô phỏng khí nóng/khói/nòng đỏ, hình vẽ và shader.</summary>
    public sealed class BarrelHeatFeelTests
    {
        private const float Dt = 1f / 60f;

        private GameObject _go;
        private GameObject _camGo;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            if (_camGo != null) Object.DestroyImmediate(_camGo);
        }

        /// <summary>Bắn <paramref name="rounds"/> viên cách <paramref name="interval"/> giây rồi chạy tiếp <paramref name="after"/> giây.</summary>
        private static double Run(BarrelHeatSim sim, int rounds, double interval, double after, int cap = 18, bool visible = true, bool shimmerOn = true, float smokeScale = 1f)
        {
            double t = 5.0;
            double next = t;
            int fired = 0;
            double end = t + interval * rounds + after;
            while (t < end)
            {
                if (fired < rounds && t >= next)
                {
                    sim.Shot(t, 1, false);
                    fired++;
                    next += interval;
                }

                sim.Step(Dt, t, visible, true, new Vector3(0f, 1.5f, 0.6f), true, new Vector3(0.05f, 1.45f, 0.3f), Vector3.right, Vector3.zero, cap, smokeScale, shimmerOn, 1f);
                t += Dt;
            }

            return t;
        }

        [Test]
        public void Burst_OfFifteenM249Rounds_RaisesHeatShimmerAndSmoke()
        {
            var sim = new BarrelHeatSim(1);
            Run(sim, 15, 60.0 / 750.0, 0.1);
            Assert.AreEqual(15, sim.Heat.Streak);
            Assert.Greater(sim.ShimmerLevel, 0.2f, "sau 15 viên: khí nóng bốc");
            Assert.AreEqual(0f, sim.GlowLevel, "15 viên chưa đủ làm nòng đỏ");
            Assert.Greater(sim.LiveCount, 0, "có khói");
        }

        [Test]
        public void ShortBurst_OfTenRounds_StaysCool()
        {
            var sim = new BarrelHeatSim(1);
            Run(sim, 10, 60.0 / 750.0, 0.2);
            Assert.AreEqual(0f, sim.ShimmerLevel, "10 viên chưa vượt ngưỡng 10 của Core BarrelHeat");
        }

        [Test]
        public void Shimmer_FadesOutWithin_FourSecondsAfterTheBurst()
        {
            var sim = new BarrelHeatSim(1);
            Run(sim, 20, 0.08, 4.0);
            Assert.AreEqual(0f, sim.ShimmerLevel);
            Assert.AreEqual(0f, sim.GlowLevel);
        }

        [Test]
        public void LongBurst_GlowsRed_AndSmokeNeverExceedsTheCap()
        {
            var sim = new BarrelHeatSim(7);
            double t = 5.0;
            double next = t;
            int fired = 0;
            int maxLive = 0;
            while (fired < 60 || t < 5.0 + 60 * 0.08 + 0.2)
            {
                if (fired < 60 && t >= next)
                {
                    sim.Shot(t, 1, false);
                    fired++;
                    next += 0.08;
                }

                sim.Step(Dt, t, true, true, Vector3.up, false, Vector3.zero, Vector3.right, Vector3.zero, 18, 1.5f, true, 1f);
                maxLive = Mathf.Max(maxLive, sim.LiveCount);
                t += Dt;
            }

            Assert.Greater(sim.GlowLevel, 0.4f, "50+ viên: nòng đỏ");
            Assert.LessOrEqual(maxLive, 18, "không vượt số làn khói theo mức đồ hoạ");
        }

        [Test]
        public void Low_QualityKeepsASmallerSmokeBudget_AndNoShimmer()
        {
            Assert.AreEqual(8, BarrelHeatSim.SmokeCap(GraphicsQuality.Low));
            Assert.AreEqual(18, BarrelHeatSim.SmokeCap(GraphicsQuality.Medium));
            Assert.AreEqual(28, BarrelHeatSim.SmokeCap(GraphicsQuality.High));
            Assert.Less(BarrelHeatSim.SmokeRateScale(GraphicsQuality.Low), BarrelHeatSim.SmokeRateScale(GraphicsQuality.Medium));

            var sim = new BarrelHeatSim(1);
            Run(sim, 20, 0.08, 0.1, cap: 8, shimmerOn: false);
            Assert.AreEqual(0f, sim.ShimmerLevel);
            Assert.Greater(sim.LiveCount, 0);
            Assert.LessOrEqual(sim.LiveCount, 8);
        }

        [Test]
        public void HiddenGun_ShowsNothing_AndSmokeScaleZeroSpawnsNoSmoke()
        {
            var hidden = new BarrelHeatSim(1);
            Run(hidden, 20, 0.08, 0.5, visible: false);
            Assert.AreEqual(0f, hidden.ShimmerLevel);
            Assert.AreEqual(0, hidden.LiveCount);

            var none = new BarrelHeatSim(1);
            Run(none, 20, 0.08, 0.5, smokeScale: 0f);
            Assert.AreEqual(0, none.LiveCount);
        }

        [Test]
        public void Clear_CoolsTheBarrelAndRemovesSmoke()
        {
            var sim = new BarrelHeatSim(1);
            Run(sim, 20, 0.08, 0.3);
            Assert.Greater(sim.LiveCount, 0);
            sim.Clear();
            Assert.AreEqual(0, sim.LiveCount);
            Assert.AreEqual(0f, sim.ShimmerLevel);
            Assert.AreEqual(0, sim.Heat.Streak);
        }

        [Test]
        public void SmokeIsCarriedByThePlayersMotion_ThenSlowsDown()
        {
            var sim = new BarrelHeatSim(3);
            double t = 5.0;
            for (int i = 0; i < 20; i++)
            {
                sim.Shot(t, 1, false);
                t += 0.08;
            }

            // Người chơi đang tiến +Z 5 m/s: khói sinh ra mang theo 75% vận tốc đó.
            float maxVz = 0f;
            for (int i = 0; i < 40; i++)
            {
                sim.Step(Dt, t, true, true, Vector3.zero, false, Vector3.zero, Vector3.right, new Vector3(0f, 0f, 5f), 18, 1f, true, 1f);
                for (int k = 0; k < sim.Wisps.Length; k++)
                {
                    if (sim.Wisps[k].Alive) maxVz = Mathf.Max(maxVz, sim.Wisps[k].Vel.z);
                }

                t += Dt;
            }

            Assert.That(maxVz, Is.InRange(1.5f, 4.0f));
        }

        // ------------------------------------------------------------------ hình vẽ

        [Test]
        public void Shader_LoadsFromResources_AndCompilesWithoutErrors()
        {
            Shader shader = Resources.Load<Shader>(BarrelHeatFx.ShaderResource);
            Assert.IsNotNull(shader, "shader phải nằm trong thư mục Resources để có mặt trong bản build");
            Assert.AreEqual("TenTides/Weapons/BarrelHeat", shader.name);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "shader biên dịch lỗi");
            Assert.IsTrue(shader.isSupported);
        }

        private BarrelHeatFx MakeFx(out Camera viewCam)
        {
            _camGo = new GameObject("BarrelTestCam");
            viewCam = _camGo.AddComponent<Camera>();
            viewCam.cullingMask = 1 << WeaponViewModel.DefaultViewLayer;
            _go = new GameObject("BarrelTestFx");
            return _go.AddComponent<BarrelHeatFx>();
        }

        [Test]
        public void Fx_ShowsHazeAndSmokeOnTheViewLayer_AndHidesWhenSwitchedOff()
        {
            BarrelHeatFx fx = MakeFx(out Camera cam);
            GameSettingsData s = GameSettingsData.CreateDefault();
            var muzzle = new MuzzleInfo(true, new Vector3(0.1f, 1.5f, 0.7f), true, new Vector3(0.12f, 1.45f, 0.4f), Vector3.right);

            double t = 3.0;
            for (int i = 0; i < 20; i++)
            {
                fx.Shot(t, 1, false);
                for (int k = 0; k < 5; k++)
                {
                    fx.Tick(Dt, t, cam, in muzzle, true, in s, 0f);
                    t += Dt;
                }
            }

            Assert.IsTrue(fx.ShimmerVisible, "khí nóng hiện sau 20 viên liên tục");
            Assert.IsTrue(fx.SmokeVisible || fx.Sim.LiveCount == 0);
            Assert.AreEqual(WeaponViewModel.DefaultViewLayer, fx.ShimmerObject.layer, "chỉ Overlay Camera của súng vẽ");
            Assert.IsNotNull(fx.ShimmerMaterial);
            Assert.Greater(fx.ShimmerMaterial.GetFloat("_Level"), 0.1f);

            // Tắt công tắc: không còn Renderer nào bật, nòng nguội.
            GameSettingsData off = s;
            off.feelBarrelHeat = false;
            fx.Tick(Dt, t, cam, in muzzle, true, in off, 0f);
            Assert.IsFalse(fx.AnyRendererEnabled, "tắt hẳn thì không vẽ gì (không tốn GPU)");
            Assert.AreEqual(0, fx.Sim.LiveCount);

            // Cường độ 0 cũng như tắt.
            GameSettingsData zero = s;
            zero.feelBarrelHeatAmount = 0f;
            fx.Shot(t, 30, false);
            fx.Tick(Dt, t, cam, in muzzle, true, in zero, 0f);
            Assert.IsFalse(fx.AnyRendererEnabled);

            fx.ReleaseResources();
        }

        [Test]
        public void Fx_AtLowQuality_HasSmokeButNoHazeQuad()
        {
            BarrelHeatFx fx = MakeFx(out Camera cam);
            GameSettingsData s = GameSettingsData.CreateDefault();
            s.quality = GraphicsQuality.Low;
            var muzzle = new MuzzleInfo(true, new Vector3(0.1f, 1.5f, 0.7f), false, Vector3.zero, Vector3.right);
            double t = 3.0;
            for (int i = 0; i < 25; i++)
            {
                fx.Shot(t, 1, false);
                for (int k = 0; k < 5; k++)
                {
                    fx.Tick(Dt, t, cam, in muzzle, true, in s, 0f);
                    t += Dt;
                }
            }

            Assert.IsFalse(fx.ShimmerVisible, "đồ hoạ Thấp: không có khí nóng");
            Assert.IsTrue(fx.SmokeVisible);
            fx.ReleaseResources();
        }

        [Test]
        public void Fx_HazeIsFainterWhileAiming_SoItDoesNotCoverTheSights()
        {
            BarrelHeatFx fx = MakeFx(out Camera cam);
            GameSettingsData s = GameSettingsData.CreateDefault();
            var muzzle = new MuzzleInfo(true, new Vector3(0f, 1.5f, 0.7f), false, Vector3.zero, Vector3.right);
            double t = 3.0;
            for (int i = 0; i < 25; i++)
            {
                fx.Shot(t, 1, false);
                for (int k = 0; k < 5; k++)
                {
                    fx.Tick(Dt, t, cam, in muzzle, true, in s, 0f);
                    t += Dt;
                }
            }

            float hip = fx.Sim.ShimmerLevel;
            for (int k = 0; k < 60; k++)
            {
                fx.Tick(Dt, t, cam, in muzzle, true, in s, 1f);
                t += Dt * 0.1;
            }

            Assert.Less(fx.Sim.ShimmerLevel, hip);
            fx.ReleaseResources();
        }

        // ------------------------------------------------------------------ tư thế nhắm sạch

        [Test]
        public void AimBuffer_ReturnsThePoseCapturedBeforeTheKickAndShake()
        {
            var buf = new FeelAimBuffer();
            Assert.IsFalse(buf.TryGet(10, out _, out _), "chưa ghi: không có");

            Quaternion clean = Quaternion.Euler(-5f, 30f, 0f);
            buf.Capture(new Vector3(1f, 2f, 3f), clean, 100);

            // Camera bị đá/rung sau khi ghi: bản ghi vẫn là tư thế sạch.
            Quaternion shaken = clean * Quaternion.Euler(-1.2f, 0.4f, 0.3f);
            Assert.Greater(Quaternion.Angle(clean, shaken), 1f);

            Assert.IsTrue(buf.TryGet(101, out Vector3 pos, out Quaternion rot));
            Assert.AreEqual(new Vector3(1f, 2f, 3f), pos);
            Assert.Less(Quaternion.Angle(clean, rot), 1e-4f);
            Assert.AreEqual(1f, Vector3.Dot(clean * Vector3.forward, rot * Vector3.forward), 1e-5f);

            Assert.IsTrue(buf.TryGet(102, out _, out _));
            Assert.IsFalse(buf.TryGet(103, out _, out _), "bản ghi quá 2 khung thì bỏ");
            Assert.IsFalse(buf.TryGet(99, out _, out _), "khung cũ hơn bản ghi: không dùng");
        }
    }
}
