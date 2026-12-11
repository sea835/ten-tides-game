using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.WetTerrain
{
    /// <summary>
    /// Wave M vis-wet-terrain: albedo ≤ 1, đất ướt tối 20–35 %, đêm bão không còn xanh lam bóng, nước sông nông không xanh
    /// lá bão hoà, đêm không phát sáng, cỏ thành khóm dày (chiều cao/màu thay đổi, AO gốc, số instance mỗi mức).
    /// </summary>
    public sealed class WetTerrainTests
    {
        // ---------- Albedo ≤ 1 (mục tiêu B) ----------

        private static List<string> MaterialPaths()
        {
            var list = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                bool surfaces = p.StartsWith("Assets/Materials/Surfaces/");
                bool box = p.StartsWith("Assets/Materials/Box_") && p.IndexOf('/', "Assets/Materials/".Length) < 0;
                if (surfaces || box) list.Add(p);
            }
            return list;
        }

        [Test]
        public void SurfaceAndBoxMaterials_AreFound()
        {
            Assert.That(MaterialPaths().Count, Is.GreaterThanOrEqualTo(20), "Surfaces + Box_* phải quét được ≥ 20 vật liệu");
        }

        [Test]
        public void SurfaceAndBoxMaterials_BaseColorNotAboveOne()
        {
            foreach (string p in MaterialPaths())
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                Assert.That(m, Is.Not.Null, p);
                foreach (string prop in new[] { "_BaseColor", "_Color" })
                {
                    if (!m.HasProperty(prop)) continue;
                    Color c = m.GetColor(prop);
                    Assert.That(Mathf.Max(c.r, Mathf.Max(c.g, c.b)), Is.LessThanOrEqualTo(1.0001f), p + " " + prop);
                }
            }
        }

        [Test]
        public void WetMaterials_BaseColorNotAboveOne_AtAnyWetness()
        {
            // WetSurfaces tạo bản *_Wet bằng WetnessMath.WetColor: tối đi, không bao giờ sáng hơn bản khô (≤ 1).
            foreach (string p in MaterialPaths())
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null || !m.HasProperty("_BaseColor")) continue;
                Color dry = m.GetColor("_BaseColor");
                float smooth = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.3f;
                float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                for (float wet = 0f; wet <= 1.001f; wet += 0.25f)
                {
                    Color w = WetnessMath.WetColor(dry, wet, smooth, metal);
                    Assert.That(Mathf.Max(w.r, Mathf.Max(w.g, w.b)), Is.LessThanOrEqualTo(Mathf.Max(dry.r, Mathf.Max(dry.g, dry.b)) + 1e-5f), p);
                }
            }
        }

        // ---------- Đất ướt (mục tiêu A) ----------

        [Test]
        public void WetDarkening_IsTwentyToThirtyFivePercent_ForNonMetals()
        {
            for (float s = 0f; s <= 1.001f; s += 0.1f)
            {
                float lost = 1f - WetnessMath.Darkening(1f, s, 0f);
                Assert.That(lost, Is.InRange(0.20f, 0.35f), "độ bóng " + s);
            }
        }

        [Test]
        public void WetDarkening_IsZeroWhenDry_AndGrowsWithWetness()
        {
            Assert.That(WetnessMath.Darkening(0f, 0.2f, 0f), Is.EqualTo(1f));
            Assert.That(WetnessMath.Darkening(0.5f, 0.2f, 0f), Is.GreaterThan(WetnessMath.Darkening(1f, 0.2f, 0f)));
        }

        [Test]
        public void WetSmoothness_IsModerate_NotMirror()
        {
            Assert.That(WetnessMath.WetSmoothness, Is.LessThanOrEqualTo(0.6f));
            Assert.That(WetnessMath.Smoothness(1f, 0.1f), Is.GreaterThan(0.1f), "ướt thì bóng hơn");
            Assert.That(WetnessMath.Smoothness(1f, 0.1f), Is.LessThanOrEqualTo(WetnessMath.WetSmoothness + 1e-4f));
        }

        [Test]
        public void WetNormalScale_ReducesBump()
        {
            Assert.That(WetnessMath.NormalScale(0f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(WetnessMath.NormalScale(1f), Is.EqualTo(1f - WetnessMath.NormalFlatten).Within(1e-5f));
            Assert.That(WetnessMath.NormalScale(1f), Is.InRange(0.5f, 0.8f));
        }

        [Test]
        public void Puddles_StayRareOnFlatGround_FullThresholdIsHigh()
        {
            // Đo ngoài ảnh: ngưỡng 0,56 phủ 33–38 % đường phẳng khi bão; mục tiêu ≤ 20 % nên ngưỡng đầy ≥ 0,58 (0,59 ≈ 16 %).
            Assert.That(PuddleMath.ThresholdFull, Is.GreaterThanOrEqualTo(0.58f));
            Assert.That(PuddleMath.ThresholdFull, Is.LessThan(PuddleMath.ThresholdLow), "vũng vẫn còn: ngưỡng đầy thấp hơn ngưỡng đọng");
        }

        // ---------- Ánh sáng đêm không xanh lam ----------

        [Test]
        public void NightTone_IsOff_InDaylight_AndStrongInStorm()
        {
            Assert.That(NightTone.Amount(0f, 1f), Is.EqualTo(0f));
            Assert.That(NightTone.Amount(1f, 0f), Is.InRange(0.5f, 0.7f));
            Assert.That(NightTone.Amount(1f, 1f), Is.GreaterThanOrEqualTo(0.9f));
        }

        [Test]
        public void NightTone_Neutralize_KeepsLuminance()
        {
            var moon = new Color(0.56f, 0.70f, 1.0f, 1f);
            Color n = NightTone.Neutralize(moon, NightTone.Amount(1f, 1f));
            float Lum(Color c) { return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; }
            Assert.That(Lum(n), Is.EqualTo(Lum(moon)).Within(0.03f), "độ sáng giữ nguyên");
        }

        [Test]
        public void NightTone_Neutralize_RemovesMostOfBlueBias()
        {
            var moon = new Color(0.56f, 0.70f, 1.0f, 1f);
            Color n = NightTone.Neutralize(moon, NightTone.Amount(1f, 1f));
            Assert.That(n.b - n.r, Is.LessThan((moon.b - moon.r) * 0.3f));
            Assert.That(NightTone.Neutralize(moon, 0f), Is.EqualTo(moon), "k = 0 trả nguyên");
        }

        // ---------- Nước sông ----------

        private static void Hsv(Color linear, out float hDeg, out float s, out float v)
        {
            Color.RGBToHSV(linear.gamma, out float h, out s, out v);
            hDeg = h * 360f;
        }

        [Test]
        public void ShallowRiver_Day_IsNotSaturatedGreen()
        {
            var sand = new Color(0.35f, 0.28f, 0.18f, 1f);
            var sun = new Color(1f, 0.97f, 0.9f, 1f);
            foreach (float path in new[] { 0.1f, 0.3f, 0.6f })
            {
                Color c = RiverColorMath.Body(sand, path, path, sun);
                Hsv(c, out float h, out float s, out _);
                Assert.That(h < 80f || h > 150f || s < 0.35f, Is.True, $"đường {path} m: H {h:F0}° S {s:F2}");
            }
        }

        [Test]
        public void ShallowRiver_IsSandyBrownTinted_AndDeepIsDarkTeal()
        {
            var sand = new Color(0.35f, 0.28f, 0.18f, 1f);
            var sun = Color.white;
            Color shallow = RiverColorMath.Body(sand, 0.15f, 0.15f, sun);
            Color deep = RiverColorMath.Body(sand, 6f, 4f, sun);
            Assert.That(shallow.r, Is.GreaterThanOrEqualTo(shallow.b), "nông: ngả nâu cát");
            Assert.That(deep.r, Is.LessThan(deep.b), "sâu: lục-lam");
            float Max(Color c) { return Mathf.Max(c.r, Mathf.Max(c.g, c.b)); }
            Assert.That(Max(deep), Is.LessThan(Max(shallow) * 0.25f), "sâu tối hơn nông nhiều");
            Hsv(deep, out float h, out _, out _);
            Assert.That(h, Is.InRange(150f, 230f), "sâu: xanh ngọc đậm");
        }

        [Test]
        public void River_AtNight_HasNoGlow()
        {
            // Trong shader, màu đáy đưa vào đã là màu đã chiếu sáng (refr): ban đêm bằng đáy × ánh trăng.
            var moonLight = new Color(0.03f, 0.04f, 0.06f, 1f);
            var sand = new Color(0.35f * moonLight.r, 0.28f * moonLight.g, 0.18f * moonLight.b, 1f);
            foreach (float path in new[] { 0.2f, 1f, 6f })
            {
                Color c = RiverColorMath.Body(sand, path, Mathf.Min(path, 4f), moonLight);
                Assert.That(Mathf.Max(c.r, Mathf.Max(c.g, c.b)), Is.LessThan(0.06f), "đường " + path);
            }
        }

        [Test]
        public void RiverFresnel_LooksThroughWhenSteep_ReflectsWhenGrazing()
        {
            Assert.That(RiverColorMath.Fresnel(1f), Is.EqualTo(0.02f).Within(1e-4f));
            Assert.That(RiverColorMath.Fresnel(0.1f), Is.GreaterThan(0.5f));
            Assert.That(RiverColorMath.Fresnel(0.5f), Is.LessThan(RiverColorMath.Fresnel(0.2f)));
        }

        // ---------- Cỏ ----------

        [Test]
        public void GrassHeight_VariesAcrossField()
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 40; i++)
                for (int j = 0; j < 40; j++)
                {
                    float h = GrassLook.HeightFactor(i * 3.1f, j * 3.1f);
                    lo = Mathf.Min(lo, h);
                    hi = Mathf.Max(hi, h);
                }
            Assert.That(lo, Is.LessThan(0.85f));
            Assert.That(hi, Is.GreaterThan(1.15f));
            Assert.That(lo, Is.GreaterThanOrEqualTo(GrassLook.HeightMin - 1e-4f));
            Assert.That(hi, Is.LessThanOrEqualTo(GrassLook.HeightMax + 1e-4f));
        }

        [Test]
        public void GrassColour_DrynessVariesInPatches()
        {
            float lo = 1f, hi = 0f;
            for (int i = 0; i < 40; i++)
                for (int j = 0; j < 40; j++)
                {
                    float d = GrassLook.Dryness(0.3f, i * 7f, j * 7f);
                    lo = Mathf.Min(lo, d);
                    hi = Mathf.Max(hi, d);
                }
            Assert.That(hi - lo, Is.GreaterThan(0.3f), "mảng khô/tươi khác nhau rõ");
        }

        [Test]
        public void GrassRootAo_DarkAtRoot_BrightAtTip_Monotonic()
        {
            Assert.That(GrassLook.RootOcclusion(0f), Is.LessThanOrEqualTo(0.45f));
            Assert.That(GrassLook.RootOcclusion(1f), Is.EqualTo(1f).Within(1e-4f));
            float prev = -1f;
            for (float t = 0f; t <= 1.001f; t += 0.1f)
            {
                float ao = GrassLook.RootOcclusion(t);
                Assert.That(ao, Is.GreaterThanOrEqualTo(prev));
                prev = ao;
            }
        }

        [Test]
        public void GrassBlade_IsWideWithSoftRoundedEdge_NotNeedle()
        {
            Assert.That(GrassLook.WidthProfile(0f, false), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(GrassLook.WidthProfile(1f, false), Is.GreaterThanOrEqualTo(0.15f), "ngọn không nhọn như kim");
            Assert.That(GrassLook.WidthProfile(0.5f, true), Is.GreaterThan(GrassLook.WidthProfile(0.5f, false) - 0.3f));
            Assert.That(GrassLook.EdgeCoverage(0f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(GrassLook.EdgeCoverage(1.02f), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(GrassLook.EdgeCoverage(0.8f), Is.InRange(0.05f, 0.95f), "mép mềm: độ phủ nửa chừng");
        }

        [Test]
        public void GrassWind_BendsMoreInStorm()
        {
            float calm = GrassLook.BendAngle(0.22f, 0.3f, 1f);
            float storm = GrassLook.BendAngle(0.94f, 0.3f, 1f);
            Assert.That(storm, Is.GreaterThan(calm * 1.3f));
            Assert.That(storm, Is.LessThanOrEqualTo(GrassLook.BendMax));
        }

        [Test]
        public void GrassTiers_KeepBladeDensityOrder_AndInstanceCaps()
        {
            Assert.That(GrassLook.BladesPerSquareMeter(GrassLayout.High), Is.GreaterThan(GrassLook.BladesPerSquareMeter(GrassLayout.Medium)));
            Assert.That(GrassLook.BladesPerSquareMeter(GrassLayout.Medium), Is.GreaterThan(GrassLook.BladesPerSquareMeter(GrassLayout.Low)));
            Assert.That(GrassLook.BladesPerSquareMeter(GrassLayout.High), Is.GreaterThanOrEqualTo(55f), "Cao giữ ≈ 60 lá/m² như trước");
            foreach (GrassTierLayout t in new[] { GrassLayout.Low, GrassLayout.Medium, GrassLayout.High })
                Assert.That(t.TotalInstances, Is.LessThanOrEqualTo(GrassLayout.MaxInstances));
            Assert.That(GrassLayout.High.TotalInstances, Is.LessThan(104000), "Cao: ít instance hơn trước (103 834)");
            Assert.That(GrassLayout.High.Near.Count, Is.LessThan(38809), "khóm gần Cao ít hơn trước (38 809)");
        }

        [Test]
        public void GrassTiers_GpuVertexBudget_AtMostTenPercentOverBefore()
        {
            // Số đỉnh trước wave M (đo trong ảnh before): Thấp 1 125 800, Trung bình 1 312 432, Cao 1 971 816.
            Assert.That(GrassLayout.Low.TotalVertices, Is.LessThanOrEqualTo(1125800L * 1.10));
            Assert.That(GrassLayout.Medium.TotalVertices, Is.LessThanOrEqualTo(1312432L * 1.10));
            Assert.That(GrassLayout.High.TotalVertices, Is.LessThanOrEqualTo(1971816L * 1.10));
        }
    }
}
