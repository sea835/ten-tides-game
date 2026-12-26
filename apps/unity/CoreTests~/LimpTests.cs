using NUnit.Framework;
using TenTides.Core.Character;

namespace TenTides.Core.Tests
{
    public sealed class LimpTests
    {
        [Test]
        public void Idle_NoEffect()
        {
            var l = new Limp();
            Assert.AreEqual(0, l.Severity);
            Assert.AreEqual(1.0, l.LenScale(1), 1e-12);
            Assert.AreEqual(1.0, l.PhaseRate(1.0, 0.5), 1e-12);
            Assert.AreEqual(1.0, l.LiftScale(-1), 1e-12);
        }

        [Test]
        public void Hit_RecoversToZeroAfterDuration()
        {
            var l = new Limp();
            l.Hit(1, 1.0);
            double first = l.Severity;
            Assert.Greater(first, 0.7);
            for (int i = 0; i < 40; i++) l.Update(0.1); // 4 s: đã bắt đầu hồi
            Assert.Less(l.Severity, first);
            Assert.Greater(l.Severity, 0);
            for (int i = 0; i < 41; i++) l.Update(0.1);
            Assert.AreEqual(0, l.Severity);
            Assert.IsFalse(l.Active);
        }

        [Test]
        public void Hit_AgainRefreshes()
        {
            var l = new Limp();
            l.Hit(1, 1.0);
            for (int i = 0; i < 70; i++) l.Update(0.1);
            double low = l.Severity;
            l.Hit(-1, 1.0);
            Assert.Greater(l.Severity, low);
            Assert.AreEqual(-1, l.Side);
            Assert.AreEqual(Limp.Duration, l.Remaining, 1e-9);
        }

        [Test]
        public void InjuredLeg_ShortStepLowLiftHealthyLonger()
        {
            var l = new Limp();
            l.Hit(1, 1.5);
            Assert.Less(l.LenScale(1), 1.0);
            Assert.Greater(l.LenScale(-1), 1.0);
            Assert.Less(l.LiftScale(1), 1.0);
            Assert.AreEqual(1.0, l.LiftScale(-1), 1e-12);
        }

        [Test]
        public void LenScaleMatchesStanceRate_SoFeetDontSkate()
        {
            // Quanh giữa pha đứng của mỗi chân: độ dài × tốc độ pha = hằng (tốc độ lùi của chân bằng tốc độ thân).
            var l = new Limp();
            l.Hit(-1, 1.0);
            double duty = 0.55;
            double midL = System.Math.PI * duty, midR = midL + System.Math.PI;
            Assert.AreEqual(1.0, l.LenScale(1) * l.PhaseRate(midL, duty), 1e-9);
            Assert.AreEqual(1.0, l.LenScale(-1) * l.PhaseRate(midR, duty), 1e-9);
        }

        [Test]
        public void Hitch_LeansTowardInjuredSide()
        {
            var l = new Limp();
            l.Hit(1, 1.0);
            Assert.Less(l.Roll(1.0), 0);   // trái đau → nghiêng trái (âm)
            Assert.Greater(l.Drop(1.0), 0);
            Assert.AreEqual(0, l.Roll(0), 1e-12);
            l.Hit(-1, 1.0);
            Assert.Greater(l.Roll(1.0), 0);
        }
    }
}
