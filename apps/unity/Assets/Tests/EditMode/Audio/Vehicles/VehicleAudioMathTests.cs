using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using UnityEngine;

namespace TenTides.Tests.EditMode.AudioVehicles
{
    /// <summary>Toán thuần của âm phương tiện (B-AUD-4/5): Doppler, va chạm, nhịp bíp, còi báo động, tiếng rít đạn tới.</summary>
    public class VehicleAudioMathTests
    {
        // ------------------------------------------------------------------ Doppler

        [Test]
        public void Doppler_ApproachingSource_RaisesPitch_ByPhysicalRatio()
        {
            // Nguồn lao tới người nghe 34,3 m/s (= c/10): f' = c/(c − v) = 1,111.
            float f = DopplerMath.Factor(new Vector3(100f, 0f, 0f), new Vector3(-34.3f, 0f, 0f), Vector3.zero, Vector3.zero);
            Assert.AreEqual(1f / 0.9f, f, 1e-3f);
        }

        [Test]
        public void Doppler_RecedingSource_LowersPitch()
        {
            float f = DopplerMath.Factor(new Vector3(100f, 0f, 0f), new Vector3(34.3f, 0f, 0f), Vector3.zero, Vector3.zero);
            Assert.AreEqual(1f / 1.1f, f, 1e-3f);
            Assert.Less(f, 1f);
        }

        [Test]
        public void Doppler_ListenerMovingToSource_RaisesPitch()
        {
            float f = DopplerMath.Factor(new Vector3(100f, 0f, 0f), Vector3.zero, Vector3.zero, new Vector3(34.3f, 0f, 0f));
            Assert.AreEqual(1.1f, f, 1e-3f);
        }

        [Test]
        public void Doppler_Perpendicular_IsUnity_And_AmountScalesAndClamps()
        {
            Assert.AreEqual(1f, DopplerMath.Factor(new Vector3(100f, 0f, 0f), new Vector3(0f, 0f, 60f), Vector3.zero, Vector3.zero), 1e-4f);
            Assert.AreEqual(1f, DopplerMath.Factor(new Vector3(100f, 0f, 0f), new Vector3(-60f, 0f, 0f), Vector3.zero, Vector3.zero, 0f), 1e-6f);
            float half = DopplerMath.Factor(new Vector3(100f, 0f, 0f), new Vector3(-34.3f, 0f, 0f), Vector3.zero, Vector3.zero, 0.5f);
            Assert.AreEqual(1.0555f, half, 1e-3f);
            // Máy bay siêu tốc: kẹp ở trần.
            float fast = DopplerMath.Factor(new Vector3(500f, 0f, 0f), new Vector3(-300f, 0f, 0f), Vector3.zero, Vector3.zero);
            Assert.AreEqual(DopplerMath.MaxFactor, fast, 1e-5f);
            // Trùng chỗ: không chia cho 0.
            Assert.AreEqual(1f, DopplerMath.Factor(Vector3.zero, new Vector3(10f, 0f, 0f), Vector3.zero, Vector3.zero), 1e-6f);
        }

        [Test]
        public void MotionTracker_ConvergesToVelocity_AndIgnoresTeleport()
        {
            var m = new MotionTracker();
            Vector3 p = Vector3.zero;
            for (int i = 0; i < 120; i++)
            {
                p += new Vector3(0.5f, 0f, 0f); // 30 m/s ở 60 Hz
                m.Step(p, 1f / 60f);
            }

            Assert.AreEqual(30f, m.Velocity.x, 0.5f);
            // Dịch chuyển tức thời 1 km không thành vận tốc.
            m.Step(p + new Vector3(1000f, 0f, 0f), 1f / 60f);
            Assert.Less(m.Velocity.magnitude, 40f);
        }

        // ------------------------------------------------------------------ tải ước từ gia tốc

        [Test]
        public void AccelLoad_RisesWhenAccelerating_FallsWhenCruising()
        {
            var a = new AccelLoad();
            float speed = 0f;
            float load = 0f;
            for (int i = 0; i < 60; i++)
            {
                speed += 3f / 60f; // 3 m/s²
                load = a.Step(speed, 1f / 60f, 3f);
            }

            Assert.Greater(load, 0.8f);
            for (int i = 0; i < 120; i++) load = a.Step(speed, 1f / 60f, 3f);
            Assert.Less(load, 0.05f);
        }

        // ------------------------------------------------------------------ va chạm

        [Test]
        public void ImpactDetector_SuddenStopFromSpeed_FiresOnce_WithIntensity()
        {
            var d = new ImpactDetector();
            for (int i = 0; i < 30; i++) Assert.IsFalse(d.Step(12f, 1f / 60f, out _));
            Assert.IsTrue(d.Step(2f, 1f / 60f, out float k));
            Assert.AreEqual(Mathf.Clamp01(10f / ImpactDetector.FullDrop), k, 1e-4f);
            // Vẫn đứng lại: không báo lần hai (hạ đỉnh về tốc độ mới + nghỉ).
            for (int i = 0; i < 10; i++) Assert.IsFalse(d.Step(0f, 1f / 60f, out _));
        }

        [Test]
        public void ImpactDetector_NormalBrakingAndSlowSpeeds_DoNotFire()
        {
            var d = new ImpactDetector();
            float v = 20f;
            for (int i = 0; i < 180; i++)
            {
                v = Mathf.Max(0f, v - 8f / 60f); // phanh 8 m/s²
                Assert.IsFalse(d.Step(v, 1f / 60f, out _), $"khung {i}, v={v}");
            }

            var slow = new ImpactDetector();
            for (int i = 0; i < 10; i++) slow.Step(3f, 1f / 60f, out _);
            Assert.IsFalse(slow.Step(0f, 1f / 60f, out _), "dưới MinPeak không phải va chạm");
        }

        [Test]
        public void ImpactDetector_ReverseIntoWall_UsesAbsoluteSpeed()
        {
            var d = new ImpactDetector();
            for (int i = 0; i < 20; i++) d.Step(-10f, 1f / 60f, out _);
            Assert.IsTrue(d.Step(-1f, 1f / 60f, out float k));
            Assert.Greater(k, 0.5f);
        }

        // ------------------------------------------------------------------ nhịp bíp

        [Test]
        public void BeepCadence_MatchesWebIntervalsAndGroups()
        {
            Assert.AreEqual(140.0, BeepCadence.LockIntervalMs(true));
            Assert.AreEqual(320.0, BeepCadence.LockIntervalMs(false));
            Assert.AreEqual(260.0, BeepCadence.WarnIntervalMs(3));
            Assert.AreEqual(330.0, BeepCadence.WarnIntervalMs(2));
            Assert.AreEqual(750.0, BeepCadence.WarnIntervalMs(1));
            Assert.AreEqual("lock_locked", BeepCadence.LockGroup(true));
            Assert.AreEqual("lock_seek", BeepCadence.LockGroup(false));
            Assert.IsNull(BeepCadence.WarnGroup(0));
            Assert.AreEqual("cockpit_warn_aimed", BeepCadence.WarnGroup(1));
            Assert.AreEqual("cockpit_warn_locked", BeepCadence.WarnGroup(2));
            Assert.AreEqual("cockpit_warn_missile", BeepCadence.WarnGroup(3));
        }

        [Test]
        public void BeepTimer_FiresAtInterval_ThenWaits()
        {
            var t = new BeepTimer();
            var fired = new List<double>();
            for (double now = 1000.0; now < 2000.0; now += 16.0)
            {
                if (t.Due(now, 320.0)) fired.Add(now);
            }

            Assert.AreEqual(4, fired.Count);
            for (int i = 1; i < fired.Count; i++) Assert.GreaterOrEqual(fired[i] - fired[i - 1], 320.0);
            t.Reset();
            Assert.IsTrue(t.Due(5.0, 320.0), "sau Reset bíp ngay");
        }

        // ------------------------------------------------------------------ còi báo động, tiếng rít

        [Test]
        public void SirenEnvelope_FadesInHoldsFadesOut_AndClampsDuration()
        {
            float dur = SirenEnvelope.Duration(20f);
            Assert.AreEqual(SirenEnvelope.MaxSeconds, dur);
            Assert.AreEqual(SirenEnvelope.MinSeconds, SirenEnvelope.Duration(0.1f));
            Assert.AreEqual(0f, SirenEnvelope.At(0f, dur));
            Assert.AreEqual(SirenEnvelope.Level * 0.5f, SirenEnvelope.At(0.3f, dur), 1e-4f);
            Assert.AreEqual(SirenEnvelope.Level, SirenEnvelope.At(3f, dur), 1e-5f);
            Assert.Less(SirenEnvelope.At(dur - 0.4f, dur), SirenEnvelope.Level);
            Assert.AreEqual(0f, SirenEnvelope.At(dur, dur));
        }

        [Test]
        public void WhistleMath_SampleEndsAtImpact()
        {
            // Mẫu 6 s, đạn rơi sau 1,4 s: bắt đầu ở giây 4,6.
            Assert.AreEqual(4.6f, WhistleMath.StartOffset(6f, 1.4f), 1e-5f);
            Assert.AreEqual(0f, WhistleMath.StartDelay(6f, 1.4f), 1e-6f);
            // Rơi lâu hơn mẫu: phát từ đầu sau phần dư.
            Assert.AreEqual(0f, WhistleMath.StartOffset(6f, 9f), 1e-6f);
            Assert.AreEqual(3f, WhistleMath.StartDelay(6f, 9f), 1e-5f);
            // Quá ngắn: kẹp ở MinSeconds.
            Assert.AreEqual(6f - WhistleMath.MinSeconds, WhistleMath.StartOffset(6f, 0.05f), 1e-5f);
        }
    }
}
