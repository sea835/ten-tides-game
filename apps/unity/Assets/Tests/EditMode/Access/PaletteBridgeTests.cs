using NUnit.Framework;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Tests.EditMode.Access
{
    /// <summary>Nối chế độ mù màu (u4-access) sang HudPalette (ui-game-hud) khi gộp wave K.</summary>
    public sealed class PaletteBridgeTests
    {
        [TearDown] public void TearDown() => HudPalette.Reset();

        [Test]
        public void OffMapsToDefaultPalette()
        {
            Assert.IsNull(HudView.ToHudPalette(ColorblindMode.Off));
            HudPalette.Apply(HudView.ToHudPalette(ColorblindMode.Off));
            Assert.IsTrue(HudPalette.IsDefault);
        }

        [TestCase(ColorblindMode.Deuteranopia)]
        [TestCase(ColorblindMode.Protanopia)]
        [TestCase(ColorblindMode.Tritanopia)]
        public void ModeColorsReachHudPalette(ColorblindMode mode)
        {
            PaletteColors c = ColorblindPalette.For(mode);
            HudPalette.Apply(HudView.ToHudPalette(mode));
            Assert.IsFalse(HudPalette.IsDefault);
            Assert.AreEqual(c.Friend, HudPalette.Friend);
            Assert.AreEqual(c.Enemy, HudPalette.Enemy);
            Assert.AreEqual(c.Kill, HudPalette.Kill);
            Assert.AreEqual(c.Accent, HudPalette.Accent);
        }
    }
}
