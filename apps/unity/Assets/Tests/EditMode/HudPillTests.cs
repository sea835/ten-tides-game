using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class HudPillTests
    {
        [Test]
        public void NoHudTextElementDrawsAFrameOverItsOwnText()
        {
            string uxml = File.ReadAllText(Path.Combine(Application.dataPath, "UI/Hud/BattleHud.uxml"));
            Assert.IsFalse(Regex.IsMatch(uxml, "<ui:(Label|Button)[^>]*tt-frame"));
        }

        [Test]
        public void VehiclePromptStaysAboveVitalsBox()
        {
            foreach (float h in new[] { 80f, 150f, 175f, 200f })
                Assert.GreaterOrEqual(HudView.VehiclePromptBottom(h), 20f + h);
        }
    }
}
