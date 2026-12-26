using System;
using TenTides.Core.Character;
using NUnit.Framework;

namespace TenTides.Core.Tests
{
    public class GaitCycleTests
    {
        private static GaitClip Clip(GaitDir dir, float speed, bool crouch = false) =>
            new GaitClip { Dir = dir, Speed = speed, Crouch = crouch, Duty = 0.5f };

        private static readonly GaitClip[] Clips =
        {
            Clip(GaitDir.Forward, 1f), Clip(GaitDir.Forward, 3f), Clip(GaitDir.Back, 1f),
            Clip(GaitDir.Right, 0.8f), Clip(GaitDir.Left, 0.8f), Clip(GaitDir.Forward, 0.6f, true),
        };

        [Test]
        public void Weights_SumToOne_AndContinuous()
        {
            var a = new double[Clips.Length];
            var b = new double[Clips.Length];
            for (double ang = -Math.PI; ang <= Math.PI; ang += 0.05)
                for (double v = 0; v < 8; v += 0.5)
                {
                    GaitCycle.Weights(Clips, ang, v, 0.3, a);
                    GaitCycle.Weights(Clips, ang + 0.001, v + 0.001, 0.3, b);
                    double sum = 0;
                    for (int i = 0; i < a.Length; i++)
                    {
                        sum += a[i];
                        Assert.That(Math.Abs(a[i] - b[i]), Is.LessThan(0.01));
                    }
                    Assert.That(sum, Is.EqualTo(1.0).Within(1e-6));
                }
        }

        [Test]
        public void Warp_IsContinuous_AndMapsContact()
        {
            Assert.That(GaitCycle.Warp(0.2, 0.2, 0.6), Is.EqualTo(0.6).Within(1e-9));
            double prev = 0;
            for (double u = 0.001; u < 1; u += 0.001)
            {
                double w = GaitCycle.Warp(u, 0.2, 0.6);
                Assert.That(w - prev, Is.InRange(0.0, 0.004));
                prev = w;
            }
        }

        [Test]
        public void CycleLength_FiniteAtZeroSpeed()
        {
            double len = GaitCycle.CycleLength(0, 0, 0);
            Assert.That(len, Is.InRange(0.5, 2.0));
        }

        [Test]
        public void FootLock_HoldsWhileInContact_ThenFades()
        {
            var fl = new FootLock();
            double x = 0, z = 0;
            fl.Update(0.016, true, ref x, ref z);
            for (int i = 1; i <= 10; i++)
            {
                x = 0;
                z = -0.02 * i;
                fl.Update(0.016, true, ref x, ref z);
                Assert.That(fl.Planted, Is.True);
                Assert.That(z, Is.EqualTo(0.0).Within(1e-9));
            }
            z = -0.22;
            fl.Update(0.016, false, ref x, ref z);
            Assert.That(fl.Planted, Is.False);
            Assert.That(z, Is.InRange(-0.22, 0.0)); // không giật về đích tự do
            for (int i = 0; i < 60; i++) { z = -0.22; fl.Update(0.016, false, ref x, ref z); }
            Assert.That(z, Is.EqualTo(-0.22).Within(1e-3));
        }

        [Test]
        public void FootLock_BreaksWhenTooFar()
        {
            var fl = new FootLock();
            double x = 0, z = 0;
            fl.Update(0.016, true, ref x, ref z);
            x = 1;
            fl.Update(0.016, true, ref x, ref z);
            Assert.That(fl.Planted, Is.False);
        }
    }
}
