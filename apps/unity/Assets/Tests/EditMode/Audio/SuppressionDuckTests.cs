using System;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Core.Audio;
using UnityEngine;

namespace TenTides.Tests.EditMode.Audio
{
    /// <summary>B-GUN-7: giảm âm thế giới một thoáng khi đạn sượt sát tai, khớp bản web (hàm thuần và nối với AudioEngine).</summary>
    public class SuppressionDuckTests
    {
        private const float Tol = 1e-4f;
        private const double DepthTol = 1e-9;

        [Test]
        public void NoSnap_GainIsExactlyOneAndDepthZero()
        {
            var duck = new SuppressionDuck();
            for (int i = 0; i < 50; i++) duck.Step(i * 0.02, 0.02);
            Assert.AreEqual(1f, duck.Gain, 0f);
            Assert.AreEqual(0.0, duck.Depth, 0.0);
            Assert.AreEqual(0, duck.UsedSlots);
        }

        [Test]
        public void MissAt1Point5m_DoesNotDuck()
        {
            var duck = new SuppressionDuck();
            Assert.IsFalse(duck.Push(0.0, 1.5f, 0.0));
            duck.Step(0.17, 0.01);
            Assert.AreEqual(0.0, duck.Depth, 0.0);
            Assert.AreEqual(1f, duck.Gain, 0f);
        }

        [Test]
        public void MissAt0Point5m_Ducks()
        {
            var duck = new SuppressionDuck();
            Assert.IsTrue(duck.Push(0.0, 0.5f, 0.0));
            duck.Step(0.07, 0.01);
            Assert.Greater(duck.Depth, 0.3);
            Assert.Less(duck.Gain, 1f);
        }

        [Test]
        public void SnapWithoutCrackDelay_DepthMatchesDuckAtCurve()
        {
            var duck = new SuppressionDuck();
            duck.Push(0.0, 0.5f, 0.0);
            var reference = new Duck { Start = 0.04, Seconds = 0.7, Depth = 0.36, Attack = 0.03 };

            // t = 0,04 + 0,03 + 0,1 s sau lúc sượt: đang giữ đỉnh.
            double t = 0.04 + 0.03 + 0.1;
            duck.Step(t, 0.0);
            Assert.AreEqual(Acoustics.DuckAt(reference, t), duck.Depth, DepthTol);
            Assert.AreEqual(0.36, duck.Depth, 1e-9);
        }

        [Test]
        public void SnapWithoutCrackDelay_EndsAfterDelayPlusSeconds()
        {
            var duck = new SuppressionDuck();
            duck.Push(0.0, 0.5f, 0.0);
            duck.Step(0.75, 0.0);
            Assert.AreEqual(0.0, duck.Depth, 0.0);
            duck.Step(0.8, 0.0);
            Assert.AreEqual(0.0, duck.Depth, 0.0);
        }

        [Test]
        public void CrackDelay_ShiftsStartAfterCrack()
        {
            var duck = new SuppressionDuck();
            duck.Push(0.0, 0.5f, 0.2);
            duck.Step(0.23, 0.0);
            Assert.AreEqual(0.0, duck.Depth, 0.0);
            duck.Step(0.28, 0.0);
            Assert.AreEqual(0.36, duck.Depth, 1e-9);
        }

        [Test]
        public void CrackDelayUnder30Ms_CountsAsImmediate()
        {
            var duck = new SuppressionDuck();
            duck.Push(0.0, 0.5f, 0.02);
            duck.Step(0.1, 0.0);
            Assert.AreEqual(0.36, duck.Depth, 1e-9);
        }

        [Test]
        public void TwoOverlappingSnaps_TakeMaxDepthNotSum()
        {
            var duck = new SuppressionDuck();
            duck.Push(0.0, 0.5f, 0.0);
            duck.Push(0.05, 0.5f, 0.0);
            duck.Step(0.17, 0.0);
            Assert.AreEqual(0.36, duck.Depth, 1e-9);
            Assert.LessOrEqual(duck.Depth, 0.36 + DepthTol);
        }

        [Test]
        public void GainTarget_IsOneMinusDepthTimes0985_AndConvergesFast()
        {
            var duck = new SuppressionDuck();
            duck.Push(0.0, 0.5f, 0.0);
            float target = (float)(1.0 - 0.36 * 0.985);

            // Một bước dài (dt ≫ 0,03 s) làm gain gần như đạt đích.
            float g = duck.Step(0.17, 1.0);
            Assert.AreEqual(target, g, 1e-4f);

            // Bước ngắn: gain đi về đích từ 1, không vượt qua đích.
            var slow = new SuppressionDuck();
            slow.Push(0.0, 0.5f, 0.0);
            float prev = 1f;
            for (int i = 1; i <= 10; i++)
            {
                float cur = slow.Step(0.04 + 0.01 * i, 0.01);
                Assert.LessOrEqual(cur, prev + 1e-7f);
                Assert.GreaterOrEqual(cur, target - 1e-6f);
                prev = cur;
            }
        }

        [Test]
        public void ReleaseUsesLongerTimeConstant()
        {
            var duck = new SuppressionDuck();
            duck.Push(0.0, 0.5f, 0.0);
            float target = (float)(1.0 - 0.36 * 0.985);
            duck.Step(0.17, 1.0);

            // Hết duck (t ≥ 0,74 s): hằng thời gian 0,2 s, một bước 0,2 s đi được 1 − e⁻¹ khoảng cách.
            float g = duck.Step(0.9, 0.2);
            double expected = target + (1.0 - target) * (1.0 - Math.Exp(-1.0));
            Assert.AreEqual(expected, g, 1e-3);
        }

        [Test]
        public void EightSlots_ReplaceOldest_NoGrowth()
        {
            var duck = new SuppressionDuck();
            for (int i = 0; i < 12; i++) duck.Push(i * 0.01, 0.5f, 0.0);
            Assert.AreEqual(SuppressionDuck.Slots, duck.UsedSlots);
            duck.Step(0.2, 0.0);
            Assert.AreEqual(0.36, duck.Depth, 1e-9);
        }

        [Test]
        public void BusFilter_CoversWorldSoundsIncludingOwn_NotUiMusicVoice()
        {
            Assert.IsTrue(SuppressionDuck.IsDuckedBus(Bus.Sfx));
            Assert.IsTrue(SuppressionDuck.IsDuckedBus(Bus.Weapons));
            Assert.IsTrue(SuppressionDuck.IsDuckedBus(Bus.Ambience));
            Assert.IsFalse(SuppressionDuck.IsDuckedBus(Bus.Ui));
            Assert.IsFalse(SuppressionDuck.IsDuckedBus(Bus.Music));
            Assert.IsFalse(SuppressionDuck.IsDuckedBus(Bus.Voice));
        }

        [Test]
        public void AudioEngine_NotifySuppressed_DoesNotThrow_AndGainReturnsToOne()
        {
            var go = new GameObject("TestSuppressionEngine");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                engine.InitializeForTesting(null);
                double fake = 10.0;
                engine.Clock = () => fake;
                Assert.AreEqual(1f, engine.SuppressionGain, 0f);

                Assert.DoesNotThrow(() => engine.NotifySuppressed(0.5f, 0f));
                engine.Tick(fake + 0.1, 0.1f);
                Assert.Less(engine.SuppressionGain, 1f);

                // Sau khoảng 6 s (gấp hơn 25 lần hằng thời gian 0,2 s) gain về đúng 1.
                for (int i = 1; i <= 60; i++) engine.Tick(fake + 0.1 + i * 0.1, 0.1f);
                Assert.AreEqual(1f, engine.SuppressionGain, 0f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
