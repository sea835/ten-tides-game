using System;
using NUnit.Framework;
using TenTides.Core.Water;

namespace TenTides.Core.Tests
{
    public class WaterSurfaceTests
    {
        [Test]
        public void Grid_CoversWholeMap_DenseNearCamera()
        {
            float[] a = WaterMath.GridAxis(0.5f, 32f, 1200f);
            Assert.That(a[0], Is.LessThanOrEqualTo(-1200f));
            Assert.That(a[a.Length - 1], Is.GreaterThanOrEqualTo(1200f));
            for (int i = 1; i < a.Length; i++)
            {
                Assert.That(a[i], Is.GreaterThan(a[i - 1]));
                if (Math.Abs(a[i]) <= 32f && Math.Abs(a[i - 1]) <= 32f) Assert.That(a[i] - a[i - 1], Is.EqualTo(0.5f).Within(1e-4f));
            }
            Assert.That(a.Length * a.Length, Is.LessThan(65000));
        }

        [Test]
        public void Waves_StayWithinWeatherCaps_AndVanishAtShore()
        {
            foreach (float wind in new[] { 0f, 0.5f, 1f })
            {
                Assert.That(WaterMath.Amplitude(wind, 0f), Is.InRange(0.02f, 0.08f));
                Assert.That(WaterMath.Amplitude(wind, 1f), Is.InRange(0.05f, 0.20f));
            }
            float amp = WaterMath.Amplitude(1f, 1f);
            for (int i = 0; i < 500; i++)
                Assert.That(Math.Abs(WaterMath.WaveHeight(i * 0.37f, i * 0.91f, i * 0.05f, amp, 1f, 0f)), Is.LessThanOrEqualTo(amp + 1e-5f));
            Assert.That(amp * WaterMath.ShoreFade(0f), Is.EqualTo(0f));
        }

        [Test]
        public void Ripple_DoesNotBlowUp_AndDies()
        {
            const int n = 32;
            var h = new float[n * n];
            var p = new float[n * n];
            var next = new float[n * n];
            h[n * 16 + 16] = -0.25f;
            float peak = 0f;
            for (int step = 0; step < 600; step++)
            {
                for (int z = 1; z < n - 1; z++)
                    for (int x = 1; x < n - 1; x++)
                    {
                        int i = z * n + x;
                        next[i] = WaterMath.RippleNext(h[i], p[i], h[i - 1] + h[i + 1] + h[i - n] + h[i + n]);
                        peak = Math.Max(peak, Math.Abs(next[i]));
                    }
                float[] t = p; p = h; h = next; next = t;
            }
            float left = 0f;
            foreach (float v in h) left = Math.Max(left, Math.Abs(v));
            Assert.That(peak, Is.LessThan(0.3f));
            Assert.That(left, Is.LessThan(0.002f));
        }

        [Test]
        public void Camera_AboveUnderStraddle_AndSnell()
        {
            Assert.That(WaterMath.Classify(1f, 0f, 0.1f), Is.EqualTo(CameraWater.Above));
            Assert.That(WaterMath.Classify(-1f, 0f, 0.1f), Is.EqualTo(CameraWater.Under));
            Assert.That(WaterMath.Classify(0.05f, 0f, 0.1f), Is.EqualTo(CameraWater.Straddle));
            Assert.That(WaterMath.SnellCriticalDegrees, Is.EqualTo(48.6f).Within(0.1f));
        }

        [Test]
        public void Night_IsDarker_AndSiltIsMurkierThanSea()
        {
            Assert.That(WaterMath.LightIn(0.02f, 0.05f, 0.5f), Is.LessThan(0.2f * WaterMath.LightIn(0.4f, 1.2f, 0.8f)));
            Assert.That(WaterMath.Visibility(0f), Is.InRange(4f, 8f));
            Assert.That(WaterMath.Visibility(1f), Is.InRange(12f, 20f));
        }

        [Test]
        public void DryMap_HasNoWater_AndOpennessSeparatesRiverFromSea()
        {
            const int res = 64;
            var depth = new float[res * res];
            Assert.That(WaterMath.HasWater(depth), Is.False);
            for (int x = 0; x < res; x++) for (int z = 30; z < 34; z++) depth[z * res + x] = 2f;
            Assert.That(WaterMath.HasWater(depth), Is.True);
            Assert.That(WaterMath.Openness(depth, res, 10)[32 * res + 32], Is.LessThan(0.1f));
            for (int i = 0; i < depth.Length; i++) depth[i] = 3f;
            Assert.That(WaterMath.Openness(depth, res, 10)[32 * res + 32], Is.EqualTo(1f));
        }
    }
}
