// Hình vector và ô nướng: đường dẫn SVG, phù hiệu, huy hiệu, nền thẻ tên, ô skin.
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.Core.Meta;
using UnityEngine;

namespace TenTides.Tests.Meta
{
    public sealed class VectorArtTests
    {
        [Test]
        public void DuongDanSvgTachDungLenhVaSoLap()
        {
            Assert.AreEqual(7, SvgPath.Parse("M32 19 V52 M22 27 H42 M14 38 Q16 52 32 52 Q48 52 50 38").Count);
            // Số thừa sau M thành L: "M0 0 10 10 20 0" = M + 2 L.
            Assert.AreEqual(3, SvgPath.Parse("M0 0 10 10 20 0").Count);
            Assert.AreEqual(4, SvgPath.Parse("M6 40 Q14 30 22 40 T38 40 T54 40").Count);
            Assert.AreEqual(4, SvgPath.Parse("M10 46 L8 18 L21 31 Z").Count);
            Assert.AreEqual(2, SvgPath.Parse("M-3.5 4.25 L1.5 -2").Count);
        }

        [Test]
        public void KhungDoiToaDoGiuTiLeVaCanGiua()
        {
            var f = new ArtFrame(new Rect(10, 20, 200, 100), 64f, 64f);
            Assert.AreEqual(100f / 64f, f.Scale, 1e-5f);
            Assert.AreEqual(new Vector2(10 + 50, 20), f.P(0, 0));
            Assert.AreEqual(new Vector2(10 + 50 + 100, 20 + 100), f.P(64, 64));
        }

        [Test]
        public void PhuHieuAnKhiKhongCoQuanHam()
        {
            var b = new RankBadgeElement(0, 20f);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, b.style.display.value);
            b.SetRank(30);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, b.style.display.value);
            Assert.AreEqual(20f * 20f / 28f, b.style.width.value.value, 1e-3f);
            StringAssert.Contains("General", b.tooltip);
            b.SetRank(31);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, b.style.display.value);
        }

        [Test]
        public void HuyHieuChiHienKhiIdHopLe()
        {
            var e = new EmblemElement("anchor", 40f);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, e.style.display.value);
            Assert.AreEqual("Mỏ neo", e.tooltip);
            e.SetEmblem("khong-co");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, e.style.display.value);
            e.SetEmblem("");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, e.style.display.value);
        }

        [Test]
        public void NenTheTenDuMuoiMotTheVaGradientDungHuong()
        {
            Assert.AreEqual(11, CallingCards.List.Length);
            foreach (CallingCardDef c in CallingCards.List)
            {
                Texture2D t = CardArt.Get(c);
                Assert.AreEqual(CardArt.Width, t.width, c.Id);
                Assert.AreEqual(CardArt.Height, t.height, c.Id);
                // Góc trái giữa gần màu From, góc phải giữa gần màu To (gradient 100°), bỏ qua hoa văn bằng cách lấy trung bình.
                Color left = Avg(t, 2, 12), right = Avg(t, CardArt.Width - 14, 12);
                Color from = MetaColor.Hex(c.From), to = MetaColor.Hex(c.To);
                Assert.Less(Dist(left, from), Dist(left, to), c.Id + " trái");
                Assert.Less(Dist(right, to), Dist(right, from), c.Id + " phải");
            }

            Assert.AreSame(CardArt.Get(CallingCards.List[0]), CardArt.Get(CardArt.Resolve("khong-co")));
            Assert.AreSame(CallingCards.List[0], CardArt.Resolve(""));
        }

        private static Color Avg(Texture2D t, int x, int w)
        {
            Color s = Color.black;
            int n = 0;
            for (int yy = 0; yy < t.height; yy += 3)
            for (int xx = x; xx < x + w; xx++)
            {
                s += t.GetPixel(xx, yy);
                n++;
            }

            return s / n;
        }

        private static float Dist(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        [Test]
        public void OSkinCoHinhSungVaMoiSkinMotMauRieng()
        {
            Assert.IsTrue(SkinArt.InsideGun(60f, 15f), "thân súng");
            Assert.IsTrue(SkinArt.InsideGun(50f, 6f), "ống ngắm trên");
            Assert.IsFalse(SkinArt.InsideGun(5f, 38f), "góc dưới trái ngoài hình");
            Assert.IsFalse(SkinArt.InsideGun(100f, 30f), "dưới nòng ngoài hình");

            var means = new System.Collections.Generic.HashSet<string>();
            foreach (SkinDef s in Skins.List)
            {
                Texture2D t = SkinArt.Get(s.Id);
                Assert.AreEqual(SkinArt.Width, t.width);
                Assert.AreEqual(SkinArt.Height, t.height);
                Assert.AreEqual(0f, t.GetPixel(2, 2).a, 1e-3f, s.Id + ": ngoài hình phải trong suốt");
                // Giữa thân súng (120×40 → 360×120, y của Texture2D tính từ dưới): điểm (60, 15) ứng với (180, 120-45).
                Assert.Greater(t.GetPixel(180, 75).a, 0.99f, s.Id + ": thân đặc");
                means.Add(AvgBody(t).ToString("F2"));
            }

            Assert.GreaterOrEqual(SkinArt.CachedCount, Skins.List.Length, "mỗi skin một ô trong bộ nhớ đệm");
            Assert.Greater(means.Count, 30, "các skin phải khác nhau về màu");
            Assert.AreSame(SkinArt.Get("khong-co"), SkinArt.Get(""));
        }

        private static Color AvgBody(Texture2D t)
        {
            Color s = Color.black;
            int n = 0;
            for (int y = 60; y < 90; y += 2)
            for (int x = 120; x < 240; x += 2)
            {
                Color c = t.GetPixel(x, y);
                if (c.a < 0.99f) continue;
                s += c;
                n++;
            }

            return n == 0 ? Color.black : s / n;
        }

        [Test]
        public void VaiKieuSkinDungNguoiThiet()
        {
            // Vàng sáng hơn thép xám, neon tối ở rìa, chrome có vệt sáng.
            float Lum(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
            Assert.Greater(Lum(AvgBody(SkinArt.Get("gold"))), Lum(AvgBody(SkinArt.Get("gunmetal"))));
            Assert.Greater(Lum(AvgBody(SkinArt.Get("arctic-white"))), Lum(AvgBody(SkinArt.Get("desert-sand"))));
            Color neon = AvgBody(SkinArt.Get("neon-tsunami"));
            Assert.Greater(neon.b, neon.r, "neon xanh lơ");
        }

        [Test]
        public void OLapDuocChoMoiKieuHoanThien()
        {
            foreach (SkinDef s in Skins.List)
            {
                Texture2D t = SkinArt.BakeTile(s.Finish, 32);
                Assert.AreEqual(TextureWrapMode.Repeat, t.wrapMode);
                Object.DestroyImmediate(t);
            }
        }
    }
}
