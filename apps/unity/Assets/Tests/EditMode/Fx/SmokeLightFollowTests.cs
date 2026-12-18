using NUnit.Framework;
using TenTides.AtmosphereView;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Tests.EditMode.Fx
{
    /// <summary>
    /// Gốc rễ "khói sáng ban đêm": ambient SH ban đêm nhân albedo trắng cho khói sáng hơn trời đen. Test dựng ambient thật từ khí
    /// quyển (ngày 0,42; đêm 0,90): albedo đêm tối, ngày giữ nguyên; màu phát hạt đổi RGB, alpha giữ nguyên.
    /// </summary>
    public class SmokeLightFollowTests
    {
        private static SphericalHarmonicsL2 Probe(double clock) =>
            AtmosphereProbe.BuildAmbientProbe(AtmosphereMath.Compute(clock, "clear", "temperate"), AtmosphereMath.AmbientGain);

        [Test]
        public void NightAmbient_DarkensSmoke_DayAmbient_KeepsWhite()
        {
            float night = SmokeLightFollow.Albedo(SmokeLightFollow.AmbientL0(Probe(0.90)));
            float day = SmokeLightFollow.Albedo(SmokeLightFollow.AmbientL0(Probe(0.42)));
            Assert.Less(night, 0.7f, "khói ban đêm phải tối hơn nhiều so với trắng");
            Assert.GreaterOrEqual(night, SmokeLightFollow.NightAlbedo - 1e-4f);
            Assert.GreaterOrEqual(day, 0.99f, "ban ngày khói giữ gần trắng");
        }

        [Test]
        public void Scale_ChangesRgbOnly_AndKeepsAlpha()
        {
            var saved = RenderSettings.ambientProbe;
            try
            {
                RenderSettings.ambientProbe = Probe(0.90);
                float a = SmokeLightFollow.Albedo(SmokeLightFollow.AmbientL0(RenderSettings.ambientProbe));
                Color c = SmokeLightFollow.Scale(new Color(0.9f, 0.8f, 0.7f, 0.88f));
                Assert.AreEqual(0.9f * a, c.r, 1e-4f);
                Assert.AreEqual(0.7f * a, c.b, 1e-4f);
                Assert.AreEqual(0.88f, c.a, 1e-6f, "alpha (độ che khuất) không đổi");
            }
            finally
            {
                RenderSettings.ambientProbe = saved;
            }
        }
    }
}
