using NUnit.Framework;
using TenTides.AtmosphereView;
using UnityEngine;

namespace TenTides.Tests.Atmosphere
{
    /// <summary>Hạt mưa sát camera không được vẽ thành vệt trắng lớn (RAIN-NEAR, §E-4 docs/NEXT-PLAN.md).</summary>
    public sealed class RainNearTests
    {
        private GameObject _go;
        private AtmosphereWeather _fx;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("RainNearTest");
            _fx = _go.AddComponent<AtmosphereWeather>();
            _fx.EnsureBuilt();
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        [Test]
        public void FadeDistances_NearIsSmallerThanFar()
        {
            Assert.That(AtmosphereWeather.RainNearFadeDistance, Is.GreaterThan(0f));
            Assert.That(AtmosphereWeather.RainNearFadeDistance, Is.LessThan(AtmosphereWeather.RainFarFadeDistance));
        }

        [Test]
        public void NearParticles_FadeToZero_FarParticlesStayOpaque()
        {
            Vector3 cam = new Vector3(3f, 2f, -1f);
            float[] dist = { 0.3f, AtmosphereWeather.RainNearFadeDistance, 0.5f * (AtmosphereWeather.RainNearFadeDistance + AtmosphereWeather.RainFarFadeDistance), AtmosphereWeather.RainFarFadeDistance, 9f };
            _fx.Rain.Clear();
            foreach (float d in dist)
            {
                var ep = new ParticleSystem.EmitParams { position = cam + new Vector3(0f, 0f, d), velocity = Vector3.zero };
                _fx.Rain.Emit(ep, 1);
            }
            _fx.FadeRainNearCamera(cam);

            var buf = new ParticleSystem.Particle[16];
            int n = _fx.Rain.GetParticles(buf);
            Assert.That(n, Is.EqualTo(dist.Length));
            for (int i = 0; i < n; i++)
            {
                float d = (buf[i].position - cam).magnitude;
                byte a = ((Color32)buf[i].startColor).a;
                if (d <= AtmosphereWeather.RainNearFadeDistance + 1e-3f) Assert.That(a, Is.EqualTo((byte)0), $"d={d:F2} m phải mờ hẳn");
                else if (d >= AtmosphereWeather.RainFarFadeDistance - 1e-3f) Assert.That(a, Is.EqualTo((byte)255), $"d={d:F2} m phải đủ độ đục");
                else Assert.That(a, Is.InRange((byte)1, (byte)254), $"d={d:F2} m mờ dần");
            }
        }

        [Test]
        public void SetLevels_FadesParticlesAroundCamera()
        {
            var w = new WeatherLevels { Rain = 1f, Storm = 1f };
            Vector3 cam = Vector3.zero;
            _fx.SetLevels(in w, Vector2.zero, cam);
            _fx.Rain.Emit(new ParticleSystem.EmitParams { position = cam + Vector3.forward * 0.4f, velocity = Vector3.zero }, 1);
            _fx.SetLevels(in w, Vector2.zero, cam);
            var buf = new ParticleSystem.Particle[_fx.RainMax];
            int n = _fx.Rain.GetParticles(buf);
            Assert.That(n, Is.GreaterThan(0));
            for (int i = 0; i < n; i++)
            {
                if ((buf[i].position - cam).magnitude < AtmosphereWeather.RainNearFadeDistance)
                    Assert.That(((Color32)buf[i].startColor).a, Is.EqualTo((byte)0));
            }
        }

        [Test]
        public void RainMaterial_AlphaDoesNotGrowWithStorm()
        {
            Material mat = _fx.Rain.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            float before = mat.GetColor("_BaseColor").a;
            var w = new WeatherLevels { Rain = 1f, Storm = 1f };
            _fx.SetLevels(in w, Vector2.zero, Vector3.zero);
            Assert.That(mat.GetColor("_BaseColor").a, Is.EqualTo(before));
            Assert.That(before, Is.EqualTo(AtmosphereWeather.RainAlpha).Within(1e-4f));
            Assert.That(before, Is.LessThan(0.55f), "đã hạ so với mức cũ");
        }

        [Test]
        public void RainParticleCount_Unchanged()
        {
            Assert.That(_fx.Rain.main.maxParticles, Is.EqualTo(_fx.RainMax));
            Assert.That(_fx.RainMax, Is.EqualTo(900));
        }
    }
}
