using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.EditorTools.Localization;
using TenTides.Localization;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Localization
{
    /// <summary>Kiểm định hướng la bàn tiếng Anh (N/E/S/W), hình bóng riêng cho M416/AKM/RPG-7 và chuỗi UI mới qua Loc.</summary>
    public sealed class LocUiAuditTests
    {
        private string _lang;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            Loc.UseTable(LocalizationTable.Create(LocalizationTableBuilder.ReadAll(out _)));
            Loc.SetLanguage(Loc.En, persist: false);
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage(_lang, persist: false);
            Loc.UseTable(null);
        }

        [Test]
        public void Compass_EnglishUsesNESW_AndVietnameseUsesBDNT()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            Assert.AreEqual("N", HudView.CompassDirectionLabel(0));
            Assert.AreEqual("E", HudView.CompassDirectionLabel(6));
            Assert.AreEqual("S", HudView.CompassDirectionLabel(12));
            Assert.AreEqual("W", HudView.CompassDirectionLabel(18));

            Loc.SetLanguage(Loc.Vi, persist: false);
            Assert.AreEqual("B", HudView.CompassDirectionLabel(0));
            Assert.AreEqual("Đ", HudView.CompassDirectionLabel(6));
            Assert.AreEqual("N", HudView.CompassDirectionLabel(12));
            Assert.AreEqual("T", HudView.CompassDirectionLabel(18));
        }

        [Test]
        public void WeaponSilhouettes_AkmRpg7AndM416AreDistinct()
        {
            // Điểm đặc trưng hình học: ống ngắm trên (M416), băng đạn cong (AKM), đầu đạn nhọn + ống dài (RPG-7).
            Assert.IsTrue(SkinArt.InsideGun("m416", 50f, 6f), "M416 có ống ngắm trên");
            Assert.IsFalse(SkinArt.InsideGun("akm", 50f, 6f), "AKM không mượn ống ngắm M416");
            Assert.IsFalse(SkinArt.InsideGun("rpg7", 50f, 6f), "RPG-7 không mượn ống ngắm M416");

            Assert.IsTrue(SkinArt.InsideGun("akm", 68f, 35f), "AKM có băng đạn cong vươn ra trước");
            Assert.IsFalse(SkinArt.InsideGun("m416", 68f, 35f), "M416 băng đạn thẳng");
            Assert.IsFalse(SkinArt.InsideGun("rpg7", 68f, 35f), "RPG-7 không có băng đạn dưới thân");

            Assert.IsTrue(SkinArt.InsideGun("rpg7", 112f, 18f), "RPG-7 có đầu đạn nhọn nhô ra trước");
            Assert.IsTrue(SkinArt.InsideGun("rpg7", 106f, 13f), "RPG-7 có đầu đạn phình hình nón");
            Assert.IsFalse(SkinArt.InsideGun("m416", 112f, 18f));
            Assert.IsFalse(SkinArt.InsideGun("akm", 112f, 18f));

            Texture2D m416 = SkinArt.Get("", "m416");
            Texture2D akm = SkinArt.Get("", "akm");
            Texture2D rpg7 = SkinArt.Get("", "rpg7");
            Assert.AreNotSame(m416, akm);
            Assert.AreNotSame(m416, rpg7);
            Assert.AreNotSame(akm, rpg7);
            Assert.Greater(AlphaDiffCount(m416, akm), 200);
            Assert.Greater(AlphaDiffCount(m416, rpg7), 200);
            Assert.Greater(AlphaDiffCount(akm, rpg7), 200);
        }

        [Test]
        public void ScopeAndHudStrings_TranslateInEnglish()
        {
            var scope = new ScopeElement();
            scope.Apply(
                new ScopeState { Active = true, Zoom = 8f, AdsT = 1f, SightName = "Ống 8x", ZeroMeters = 200f },
                enabled: true,
                parallaxPx: Vector2.zero,
                viewportW: 1920f,
                viewportH: 1080f);

            Assert.AreEqual("8x scope · zero 200 m  [PgUp]/[PgDn]", scope.Q<Label>().text);
            Assert.AreEqual("Shop", Loc.Tr("Cửa hàng"));
            Assert.AreEqual("worn", Loc.Tr("đang mặc"));
            Assert.AreEqual("worn", Loc.Tr("đang đội"));
            Assert.AreEqual("Healing…", Loc.Tr("Đang hồi máu…"));
            Assert.AreEqual("Your team", Loc.Tr("Đội của bạn"));
        }

        private static int AlphaDiffCount(Texture2D a, Texture2D b)
        {
            Color32[] pa = a.GetPixels32();
            Color32[] pb = b.GetPixels32();
            int diff = 0;
            for (int i = 0; i < pa.Length; i++)
            {
                bool onA = pa[i].a > 128;
                bool onB = pb[i].a > 128;
                if (onA != onB) diff++;
            }

            return diff;
        }
    }
}
