using System.IO;
using NUnit.Framework;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Access
{
    /// <summary>Bảng màu mù màu: khoảng cách màu sau mô phỏng Machado 2009, tệp USS khớp, stylesheet gắn / gỡ đúng (U4-ACCESS).</summary>
    public class ColorblindPaletteTests
    {
        private const string UssDir = "Assets/UI/Access/Resources/Access/";
        private const float MinDeltaE = 25f;

        [TearDown]
        public void TearDown()
        {
            ColorblindPalette.SetMode(ColorblindMode.Off);
        }

        [TestCase(ColorblindMode.Deuteranopia)]
        [TestCase(ColorblindMode.Protanopia)]
        [TestCase(ColorblindMode.Tritanopia)]
        public void FriendVsEnemy_StaysFarApartAfterSimulation(ColorblindMode mode)
        {
            PaletteColors p = ColorblindPalette.For(mode);
            float de = ColorblindSim.DeltaE(p.Friend, p.Enemy, mode);
            Assert.GreaterOrEqual(de, MinDeltaE, mode + ": ΔE76 friend↔enemy sau mô phỏng = " + de);
        }

        [TestCase(ColorblindMode.Deuteranopia)]
        [TestCase(ColorblindMode.Protanopia)]
        [TestCase(ColorblindMode.Tritanopia)]
        public void OtherRolePairsThatMustBeToldApart_AreFarApartToo(ColorblindMode mode)
        {
            PaletteColors p = ColorblindPalette.For(mode);
            Assert.GreaterOrEqual(ColorblindSim.DeltaE(p.Hit, p.Kill, mode), MinDeltaE, mode + " hit↔kill");
            Assert.GreaterOrEqual(ColorblindSim.DeltaE(p.Hit, p.Warn, mode), MinDeltaE, mode + " hit↔warn");
            Assert.GreaterOrEqual(ColorblindSim.DeltaE(p.Friend, p.Neutral, mode), MinDeltaE, mode + " friend↔neutral");
            Assert.GreaterOrEqual(ColorblindSim.DeltaE(p.Enemy, p.Neutral, mode), MinDeltaE, mode + " enemy↔neutral");
            Assert.GreaterOrEqual(ColorblindSim.DeltaE(p.Squad, p.Enemy, mode), MinDeltaE, mode + " squad↔enemy");
        }

        [Test]
        public void Simulation_IsIdentityForOff_AndLosesTheConfusedAxisOtherwise()
        {
            Color red = new Color(0.85f, 0.15f, 0.12f), green = new Color(0.15f, 0.7f, 0.2f);
            Assert.AreEqual(red, ColorblindSim.Simulate(red, ColorblindMode.Off));
            float normal = ColorblindSim.DeltaE(red, green);
            Assert.Less(ColorblindSim.DeltaE(red, green, ColorblindMode.Deuteranopia), normal * 0.7f, "đỏ–lục xích lại gần với deuteranopia");
            Assert.Less(ColorblindSim.DeltaE(red, green, ColorblindMode.Protanopia), normal * 0.7f, "đỏ–lục xích lại gần với protanopia");
            Assert.AreEqual(0f, ColorblindSim.DeltaE(red, red), 1e-4f);
        }

        [Test]
        public void OffPalette_KeepsTheOldHardCodedColors()
        {
            PaletteColors p = ColorblindPalette.For(ColorblindMode.Off);
            Assert.AreEqual(new Color32(0x2F, 0x6B, 0xFF, 255), (Color32)p.Friend);
            Assert.AreEqual(new Color32(0xE0, 0x33, 0x2B, 255), (Color32)p.Enemy);
            Assert.AreEqual(new Color32(0x3D, 0x8B, 0xFF, 255), (Color32)p.Squad);
            Assert.AreEqual(new Color32(0xFF, 0x3B, 0x2F, 255), (Color32)p.Kill);
            Assert.AreEqual(new Color32(0xFF, 0xCC, 0x00, 255), (Color32)p.Warn);
            Assert.AreEqual(new Color32(0xFF, 0xD2, 0x3A, 255), (Color32)p.Accent);
            Assert.AreEqual(p.Friend, p.TeamColor(TeamSide.Blue));
            Assert.AreEqual(p.Enemy, p.TeamColor(TeamSide.Red));
            Assert.AreEqual(p.Neutral, p.TeamColor(TeamSide.None));
        }

        [Test]
        public void SetMode_BumpsVersionAndRaisesChangedOnlyWhenItChanges()
        {
            int changed = 0;
            void H() => changed++;
            ColorblindPalette.Changed += H;
            try
            {
                int v = ColorblindPalette.Version;
                Assert.IsTrue(ColorblindPalette.SetMode(ColorblindMode.Protanopia));
                Assert.AreEqual(v + 1, ColorblindPalette.Version);
                Assert.IsFalse(ColorblindPalette.SetMode(ColorblindMode.Protanopia));
                Assert.AreEqual(v + 1, ColorblindPalette.Version);
                Assert.AreEqual(ColorblindPalette.For(ColorblindMode.Protanopia).Kill, ColorblindPalette.Current.Kill);
                Assert.AreEqual(1, changed);
            }
            finally
            {
                ColorblindPalette.Changed -= H;
            }
        }

        [TestCase(ColorblindMode.Deuteranopia)]
        [TestCase(ColorblindMode.Protanopia)]
        [TestCase(ColorblindMode.Tritanopia)]
        public void UssFiles_MatchThePalette_AndLoadFromResources(ColorblindMode mode)
        {
            string path = Path.Combine(Application.dataPath, "..", UssDir, "Colorblind-" + mode + ".uss");
            Assert.IsTrue(File.Exists(path), "thiếu " + path);
            Assert.AreEqual(ColorblindPalette.ToUss(mode).Replace("\r\n", "\n"), File.ReadAllText(path).Replace("\r\n", "\n"), "USS lệch bảng màu C#");
            StyleSheet sheet = ColorblindStyles.SheetFor(mode);
            Assert.IsNotNull(sheet, "Resources.Load(" + ColorblindPalette.StyleSheetPath(mode) + ") phải ra StyleSheet");
        }

        [Test]
        public void Styles_AttachAndDetachExactlyOneSheet_WhenTheModeChanges()
        {
            var root = new VisualElement();
            StyleSheet deut = ColorblindStyles.SheetFor(ColorblindMode.Deuteranopia);
            StyleSheet prot = ColorblindStyles.SheetFor(ColorblindMode.Protanopia);
            StyleSheet trit = ColorblindStyles.SheetFor(ColorblindMode.Tritanopia);
            Assert.IsNull(ColorblindStyles.SheetFor(ColorblindMode.Off));

            ColorblindStyles.Apply(root, ColorblindMode.Deuteranopia);
            Assert.IsTrue(root.styleSheets.Contains(deut));
            Assert.IsFalse(root.styleSheets.Contains(prot));
            Assert.AreEqual(ColorblindMode.Deuteranopia, ColorblindStyles.Current(root));
            Assert.IsTrue(root.ClassListContains("tt-cb-deuteranopia"));
            int count = root.styleSheets.count;

            ColorblindStyles.Apply(root, ColorblindMode.Deuteranopia);
            Assert.AreEqual(count, root.styleSheets.count, "áp lặp không gắn đôi");

            ColorblindStyles.Apply(root, ColorblindMode.Tritanopia);
            Assert.IsFalse(root.styleSheets.Contains(deut), "gỡ stylesheet cũ");
            Assert.IsTrue(root.styleSheets.Contains(trit));
            Assert.IsFalse(root.ClassListContains("tt-cb-deuteranopia"));
            Assert.IsTrue(root.ClassListContains("tt-cb-tritanopia"));
            Assert.AreEqual(count, root.styleSheets.count);

            ColorblindStyles.Apply(root, ColorblindMode.Off);
            Assert.AreEqual(0, root.styleSheets.count);
            Assert.AreEqual(ColorblindMode.Off, ColorblindStyles.Current(root));
        }
    }
}
