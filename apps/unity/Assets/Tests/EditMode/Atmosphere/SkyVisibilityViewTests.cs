using NUnit.Framework;
using TenTides.AtmosphereView;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Tests.Atmosphere
{
    public class SkyVisibilityViewTests
    {
        [Test]
        public void Material_IsInResources_WithShader()
        {
            var m = Resources.Load<Material>("TenTidesSkyVis");
            Assert.IsNotNull(m);
            Assert.AreEqual("Hidden/TenTides/SkyVis", m.shader.name);
            Assert.AreEqual(2, m.passCount);
        }

        [Test]
        public void CommandLine_Mode()
        {
            Assert.AreEqual(SkyVisMode.On, SkyVisibilityHook.ParseMode(new[] { "game" }));
            Assert.AreEqual(SkyVisMode.Off, SkyVisibilityHook.ParseMode(new[] { "-tt-skyvis", "off" }));
            Assert.AreEqual(SkyVisMode.Debug, SkyVisibilityHook.ParseMode(new[] { "-tt-skyvis", "debug" }));
        }

        [Test]
        public void GroundBounce_WarmsWalls_WithoutBrighteningGroundMuch()
        {
            AtmosphereSnapshot day = AtmosphereMath.Compute(0.45, "sunny", "temperate");
            var dirs = new[] { Vector3.up, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            var lit = new Color[dirs.Length];
            var plain = new Color[dirs.Length];
            AtmosphereProbe.BuildAmbientProbe(in day, AtmosphereMath.AmbientGain).Evaluate(dirs, lit);
            AtmosphereProbe.BuildAmbientProbe(in day, AtmosphereMath.AmbientGain, 0f).Evaluate(dirs, plain);
            Assert.That(lit[0].grayscale, Is.EqualTo(plain[0].grayscale).Within(plain[0].grayscale * 0.05f), "mặt ngửa ±5%");
            for (int i = 1; i < dirs.Length; i++)
            {
                Assert.That(lit[i].r, Is.GreaterThan(plain[i].r), "mặt đứng được hắt thêm");
            }
        }
    }
}
