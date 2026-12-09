// Vật liệu skin dùng chung: thông số theo kiểu hoàn thiện, mặt nạ neon (khớp bản web), vật liệu đủ mọi skin, phủ và trả vật liệu gốc.
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.Core.Meta;
using UnityEngine;

namespace TenTides.Tests.SkinsInGame
{
    public sealed class SkinMaterialTests
    {
        private SkinMaterialSet _set;

        [SetUp]
        public void SetUp() => _set = new SkinMaterialSet();

        [TearDown]
        public void TearDown()
        {
            _set.Dispose();
            SkinTextures.Clear();
        }

        [Test]
        public void BoSinhSoCoSeedKhopBanWeb()
        {
            // Giá trị lấy từ seeded("neon:neon-tsunami") trong skinMaterials.ts chạy bằng node.
            var rng = new SkinNeonMask.Rng(SkinNeonMask.SeedKey("neon-tsunami"));
            double[] want = { 0.500189296, 0.309927407, 0.075181083, 0.179073084 };
            foreach (double w in want) Assert.AreEqual(w, rng.Next(), 1e-9);
        }

        [Test]
        public void MatNaNeonCoDuongMachVaLapDuoc()
        {
            Color32[] one = SkinNeonMask.Bake("neon-tsunami", false);
            Assert.AreEqual(SkinNeonMask.Size * SkinNeonMask.Size, one.Length);
            int lit = 0;
            foreach (Color32 c in one)
            {
                Assert.AreEqual(c.r, c.g);
                Assert.AreEqual(c.r, c.b);
                if (c.r > 128) lit++;
            }

            Assert.Greater(lit, 1500, "có đường mạch");
            Assert.Less(lit, one.Length / 3, "phần lớn là nền đen");
            CollectionAssert.AreEqual(one, SkinNeonMask.Bake("neon-tsunami", false), "cùng skin cùng mặt nạ");
            CollectionAssert.AreNotEqual(one, SkinNeonMask.Bake("neon-cyberpunk", false));

            Color32[] two = SkinNeonMask.Bake("neon-cyberpunk", true);
            int red = 0, green = 0;
            foreach (Color32 c in two)
            {
                if (c.r > 128) red++;
                if (c.g > 128) green++;
            }

            Assert.Greater(red, 500, "đường màu chính (kênh đỏ)");
            Assert.Greater(green, 500, "đường màu phụ (kênh xanh lá)");
        }

        [Test]
        public void ThongSoTheoKieuHoanThien()
        {
            SkinLook gold = SkinLook.Of(Skins.ById["gold"]);
            Assert.AreEqual(1f, gold.Metallic);
            Assert.IsFalse(gold.Neon);
            SkinLook chrome = SkinLook.Of(Skins.ById["chrome"]);
            Assert.Greater(chrome.Smoothness, 0.9f);
            SkinLook fade = SkinLook.Of(Skins.ById["sunset-fade"]);
            Assert.IsTrue(fade.Gradient);
            Assert.IsFalse(fade.Pattern);
            SkinLook tiger = SkinLook.Of(Skins.ById["tiger-stripe"]);
            Assert.IsTrue(tiger.Pattern);
            SkinLook dam = SkinLook.Of(Skins.ById["damascus"]);
            Assert.Greater(dam.RoughVar, 0f);
            SkinLook solid = SkinLook.Of(Skins.ById["gunmetal"]);
            Assert.AreEqual(0.75f, solid.Metallic, 1e-5f);
            Assert.AreEqual(0.65f, solid.Smoothness, 1e-5f);
        }

        [Test]
        public void NeonCoThanToiVaHaiMauKhiCoAccent()
        {
            SkinLook one = SkinLook.Of(Skins.ById["neon-tsunami"]);
            Assert.IsTrue(one.Neon);
            Assert.IsFalse(one.TwoTone);
            Assert.Less(one.Base.g, 0.2f, "thân tối, không phải một màu phát sáng phẳng");
            Assert.AreEqual(1.6f, one.Glow, 1e-5f);
            SkinLook two = SkinLook.Of(Skins.ById["neon-cyberpunk"]);
            Assert.IsTrue(two.TwoTone);
            Assert.AreNotEqual(two.NeonColor, two.NeonAccent);
        }

        [Test]
        public void ShaderSkinCoMatVaMoiSkinDungDuocVatLieu()
        {
            Assert.IsNotNull(SkinMaterialSet.SurfaceShader, "thiếu Resources/" + SkinMaterialSet.ShaderResource);
            Assert.IsTrue(SkinMaterialSet.SurfaceShader.isSupported);
            foreach (SkinDef s in Skins.List)
            {
                Material m = _set.Get(s);
                Assert.IsNotNull(m, s.Id);
                Assert.AreSame(SkinMaterialSet.SurfaceShader, m.shader, s.Id);
                Assert.AreSame(m, _set.Get(s), "dùng lại vật liệu đã dựng: " + s.Id);
            }

            Assert.AreEqual(Skins.List.Length, _set.MaterialCount);
            Material neon = _set.Get(Skins.ById["neon-cyberpunk"]);
            Assert.AreEqual(1f, neon.GetFloat("_NeonOn"));
            Assert.AreEqual(1f, neon.GetFloat("_NeonTwoTone"));
            Assert.IsNotNull(neon.GetTexture("_NeonMask"));
            Material tiger = _set.Get(Skins.ById["tiger-stripe"]);
            Assert.AreEqual(1f, tiger.GetFloat("_PatternOn"));
            Assert.IsNotNull(tiger.GetTexture("_PatternTex"));
            Assert.AreEqual(0f, tiger.GetFloat("_NeonOn"));
            Assert.AreNotSame(_set.Get(Skins.ById["gold"], 1f), _set.Get(Skins.ById["gold"], 0.86f), "mỗi độ sáng bộ phận một vật liệu");
        }

        [Test]
        public void KinhVaCaoSuGiuNguyenKimLoaiNhuaGoThiPhu()
        {
            Assert.IsFalse(SkinMaterialSet.IsSkinnable(Named("gear:glass")));
            Assert.IsFalse(SkinMaterialSet.IsSkinnable(Named("gear:reflex (Instance)")));
            Assert.IsFalse(SkinMaterialSet.IsSkinnable(Named("gear:rubber")));
            Assert.IsFalse(SkinMaterialSet.IsSkinnable(null));
            foreach (string k in new[] { "gear:metal", "gear:steel", "gear:poly", "gear:wood", "gear:tan", "gear:olive", "Material" })
                Assert.IsTrue(SkinMaterialSet.IsSkinnable(Named(k)), k);
            Assert.AreEqual(0.86f, SkinMaterialSet.ToneOf("gear:poly"), 1e-5f);
            Assert.AreEqual(1.12f, SkinMaterialSet.ToneOf("gear:steel (Instance)"), 1e-5f);
            Assert.AreEqual(1f, SkinMaterialSet.ToneOf("gear:metal"), 1e-5f);
        }

        [Test]
        public void PhuSkinChiThayBoPhanNhanSkinVaTraDuocVatLieuGoc()
        {
            var root = new GameObject("gun");
            try
            {
                Material metal = Named("gear:metal"), glass = Named("gear:glass"), poly = Named("gear:poly");
                Renderer body = Part(root, "body", metal, glass);
                Renderer mag = Part(root, "mag", poly);
                Renderer lens = Part(root, "lens", glass);

                SkinBinding none = _set.Bind(root.transform, "");
                Assert.AreEqual(0, none.Count);
                Assert.AreEqual(0, _set.Bind(root.transform, "skin-khong-co").Count);
                Assert.AreSame(metal, body.sharedMaterials[0]);

                SkinBinding b = _set.Bind(root.transform, "gold");
                Assert.AreEqual(2, b.Count, "thân và băng đạn; kính thì không");
                Assert.AreEqual("gold", b.SkinId);
                Assert.AreEqual("skin_gold", body.sharedMaterials[0].name);
                Assert.AreSame(glass, body.sharedMaterials[1], "kính trên cùng renderer giữ nguyên");
                Assert.AreSame(glass, lens.sharedMaterials[0]);
                Assert.AreEqual(0.86f, mag.sharedMaterials[0].GetFloat("_Tone"), 1e-5f, "nhựa tối hơn kim loại");
                Assert.AreEqual(1f, body.sharedMaterials[0].GetFloat("_Tone"), 1e-5f);

                b.Revert();
                Assert.AreEqual("", b.SkinId);
                Assert.AreSame(metal, body.sharedMaterials[0]);
                Assert.AreSame(poly, mag.sharedMaterials[0]);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static Material Named(string name)
        {
            return new Material(SkinMaterialSet.SurfaceShader) { name = name, hideFlags = HideFlags.HideAndDontSave };
        }

        private static Renderer Part(GameObject root, string name, params Material[] mats)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            return r;
        }
    }
}
