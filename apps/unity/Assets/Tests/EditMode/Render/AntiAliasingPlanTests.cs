using NUnit.Framework;
using TenTides.Settings;
using UnityEngine.Rendering.Universal;

namespace TenTides.Tests.EditMode.Render
{
    /// <summary>B-VIS-1: chọn khử răng cưa theo mức chất lượng, STP và lựa chọn TAA.</summary>
    public class AntiAliasingPlanTests
    {
        [TestCase(GraphicsQuality.High)]
        [TestCase(GraphicsQuality.Medium)]
        public void StpOff_HighAndMedium_UseSmaaHigh(GraphicsQuality q)
        {
            AntiAliasingPlan p = AntiAliasingPlan.Choose(q, stpActive: false, taaChoice: false);
            Assert.AreEqual(AntialiasingMode.SubpixelMorphologicalAntiAliasing, p.Mode);
            Assert.AreEqual(AntialiasingQuality.High, p.Quality);
        }

        [Test]
        public void StpOff_Low_UsesFxaa()
        {
            AntiAliasingPlan p = AntiAliasingPlan.Choose(GraphicsQuality.Low, false, false);
            Assert.AreEqual(AntialiasingMode.FastApproximateAntialiasing, p.Mode);
        }

        [TestCase(GraphicsQuality.Low)]
        [TestCase(GraphicsQuality.Medium)]
        [TestCase(GraphicsQuality.High)]
        public void StpActive_AlwaysTaa(GraphicsQuality q)
        {
            Assert.AreEqual(AntialiasingMode.TemporalAntiAliasing, AntiAliasingPlan.Choose(q, true, false).Mode);
        }

        [TestCase(GraphicsQuality.Low)]
        [TestCase(GraphicsQuality.Medium)]
        [TestCase(GraphicsQuality.High)]
        public void TaaChoice_OverridesSmaaAndFxaa(GraphicsQuality q)
        {
            Assert.AreEqual(AntialiasingMode.TemporalAntiAliasing, AntiAliasingPlan.Choose(q, false, true).Mode);
        }

        [Test]
        public void TaaSetting_DefaultOff_RoundTripsThroughSaveAndLoad()
        {
            const string key = "tentides.settings.editmode_taa_test";
            GameSettingsData before = GameSettings.Current;
            try
            {
                Assert.IsFalse(GameSettingsData.CreateDefault().taaEnabled);
                GameSettingsData d = GameSettingsData.CreateDefault();
                d.taaEnabled = true;
                GameSettings.SaveToPrefs(key, d, true, false);
                Assert.IsTrue(GameSettings.LoadFromPrefs(key, false, false).taaEnabled);
                Assert.IsFalse(d.Equals(GameSettingsData.CreateDefault()), "taaEnabled participates in equality");
            }
            finally
            {
                UnityEngine.PlayerPrefs.DeleteKey(key);
                GameSettings.Set(before, false, false);
            }
        }
    }
}
