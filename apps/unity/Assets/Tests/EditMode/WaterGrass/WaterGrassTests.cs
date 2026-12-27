using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.NavalView;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.WaterGrass
{
    /// <summary>
    /// Wave L vis-water-grass: vũng nước (độ phủ, mép mái che, phản chiếu ban đêm), nước sông/biển (hấp thụ, Fresnel,
    /// bọt, specular, dòng chảy) và cỏ (biến thiên màu/chiều cao, gió rạp, tối gốc, mức chất lượng), cùng vệ sinh shader.
    /// </summary>
    public sealed class WaterGrassTests
    {
        private const string WetHlsl = "Assets/Shaders/Weather/TenTidesWet.hlsl";
        private const string WaterHlsl = "Assets/Shaders/Water/TenTidesWaterCommon.hlsl";
        private const string GrassShader = "Assets/Shaders/Grass/TenTidesGrass.shader";

        private static float Define(string path, string name)
        {
            Match m = Regex.Match(File.ReadAllText(path), @"#define\s+" + name + @"\s+([-0-9.]+)");
            Assert.IsTrue(m.Success, $"{path} thiếu #define {name}");
            return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ vũng nước

        [Test]
        public void Puddle_FullCoverage_Between15And35PercentOfFlatGround()
        {
            int hit = 0, total = 0;
            for (float x = -400f; x < 400f; x += 1.3f)
            {
                for (float z = -400f; z < 400f; z += 1.7f)
                {
                    total++;
                    if (PuddleMath.Mask(x, z, 1f, 1f) > 0.5f) hit++;
                }
            }
            float cover = (float)hit / total;
            Assert.That(cover, Is.InRange(0.15f, 0.35f), $"vũng đầy phủ {cover:P1} mặt phẳng (mục tiêu ≤ 25–35 %, không ngập)");
        }

        [Test]
        public void Puddle_LocalPatches_DoNotFloodA20mStretch()
        {
            // Wave L: đoạn đường Normandy (64, −114) từng nằm trong một ô nhiễu 8 m cao, ngập ~46 %. Phân vị 90 các mảng 20 m
            // phải ≤ 40 % và không mảng nào ngập quá 75 %.
            var cover = new List<float>();
            for (int wx = -200; wx < 200; wx += 20)
            {
                for (int wz = -200; wz < 200; wz += 20)
                {
                    int hit = 0;
                    for (int i = 0; i < 20; i++)
                        for (int j = 0; j < 20; j++)
                            if (PuddleMath.Mask(wx + i + 0.5f, wz + j + 0.5f, 1f, 1f) > 0.5f) hit++;
                    cover.Add(hit / 400f);
                }
            }
            cover.Sort();
            Assert.That(cover[(int)(cover.Count * 0.9f)], Is.LessThanOrEqualTo(0.40f), "phân vị 90 mảng 20 m");
            Assert.That(cover[cover.Count - 1], Is.LessThanOrEqualTo(0.75f), "mảng tệ nhất");
        }

        [Test]
        public void Puddle_EdgeIsSoft_RoughnessGrowsTowardRim()
        {
            // Đi dọc một đường, đếm điểm mặt nạ "nửa vời" (mép mềm) so với số điểm trong vũng.
            int core = 0, soft = 0;
            for (float x = -300f; x < 300f; x += 0.05f)
            {
                float m = PuddleMath.Mask(x, 13.7f, 1f, 1f);
                if (m > 0.95f) core++;
                else if (m > 0.05f) soft++;
            }
            Assert.Greater(core, 0);
            Assert.That((float)soft / (core + soft), Is.GreaterThan(0.2f), "mép vũng phải chuyển dần, không cắt gắt");
            Assert.That(PuddleMath.Edge, Is.GreaterThanOrEqualTo(0.1f));
            Assert.That(PuddleMath.WetSmoothMax, Is.LessThan(PuddleMath.PuddleSmoothness), "ngoài vũng nhám hơn trong vũng");
        }

        [Test]
        public void WetSurface_OutsidePuddle_OnlyMildGloss()
        {
            Assert.That(WetnessMath.Smoothness(1f, 0.2f), Is.LessThanOrEqualTo(0.55f), "đường ướt không thành gương"); // wave M: trần 0,72 → 0,50
            Assert.That(WetnessMath.Smoothness(1f, 0.2f), Is.GreaterThan(0.4f), "nhưng vẫn bóng hơn lúc khô"); // wave M: WetSmoothness 0,72 → 0,50
            Assert.That(PuddleMath.WetSmoothMax, Is.InRange(0.45f, 0.65f));
            Assert.That(WetnessMath.Darkening(1f, 0.2f, 0f), Is.LessThan(0.75f), "ướt thì tối màu");
        }

        [Test]
        public void SkyBound_NightWithStaleDayProbe_ReflectionFollowsNightSky()
        {
            // SH đêm thật (AtmosphereProbe lúc 0,9) và probe còn ảnh trời ngày / skybox mặc định.
            var shNight = new Color(0.055f, 0.083f, 0.165f);
            var dayProbe = new Color(0.62f, 0.74f, 0.95f);
            float k = PuddleMath.SkyBoundScale(PuddleMath.Luma(dayProbe), PuddleMath.Luma(shNight));
            Color refl = dayProbe * k;
            Assert.That(PuddleMath.Luma(refl), Is.LessThanOrEqualTo(PuddleMath.SkyBound * PuddleMath.Luma(shNight) + 0.01f), "đêm: phản chiếu không sáng hơn trời đêm");
            Assert.That(PuddleMath.Luma(refl), Is.LessThan(0.15f), "đêm: mặt đường không thành gương sáng");
            // Ban ngày probe đúng giờ (≈ SH) giữ nguyên.
            var shDay = new Color(0.68f, 0.72f, 0.72f);
            Assert.That(PuddleMath.SkyBoundScale(PuddleMath.Luma(new Color(0.8f, 0.85f, 0.9f)), PuddleMath.Luma(shDay)), Is.EqualTo(1f));
            Assert.That(PuddleMath.SkyBoundScale(0.1f, PuddleMath.Luma(shNight)), Is.EqualTo(1f), "probe đêm đúng giờ: không đổi");
        }

        [Test]
        public void RainOcclusion_SoftEdge_NotAStraightGridLine()
        {
            // Lưới 1 m, một mái che phủ x > 0 (mọi z) cao 5 m: điểm mặt đất y = 0.
            const float half = 32f;
            const int res = 64;
            var h = new float[res * res];
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++) h[z * res + x] = x >= res / 2 ? 5f : RainOcclusion.Open;
            }
            Assert.That(RainOcclusion.ExposedSoft(h, half, res, -6f, 0f, 3f), Is.EqualTo(1f), "ngoài xa mái: hứng mưa");
            Assert.That(RainOcclusion.ExposedSoft(h, half, res, 6f, 0f, 3f), Is.EqualTo(0f), "trong nhà: không");
            var crossings = new List<float>();
            int softSamples = 0;
            for (float z = -20f; z < 20f; z += 0.37f)
            {
                float prev = 1f;
                for (float x = -3f; x < 3f; x += 0.02f)
                {
                    float e = RainOcclusion.ExposedSoft(h, half, res, x, 0f, z);
                    if (e > 0.05f && e < 0.95f) softSamples++;
                    if (prev >= 0.5f && e < 0.5f) { crossings.Add(x); break; }
                    prev = e;
                }
            }
            Assert.Greater(softSamples, 0, "mép mái chuyển mượt (có giá trị giữa 0 và 1)");
            float mean = 0f;
            foreach (float c in crossings) mean += c;
            mean /= crossings.Count;
            float var = 0f;
            foreach (float c in crossings) var += (c - mean) * (c - mean);
            float std = Mathf.Sqrt(var / crossings.Count);
            Assert.That(std, Is.GreaterThan(0.08f), $"mép không thẳng theo lưới 1 m (lệch chuẩn {std:F2} m)");
            Assert.That(std, Is.LessThan(0.8f), "nhưng không loang xa vào nhà");
        }

        [Test]
        public void WetHlsl_ConstantsMatchPuddleMath()
        {
            Assert.That(Define(WetHlsl, "TT_PUDDLE_THRESHOLD_LOW"), Is.EqualTo(PuddleMath.ThresholdLow));
            Assert.That(Define(WetHlsl, "TT_PUDDLE_THRESHOLD_FULL"), Is.EqualTo(PuddleMath.ThresholdFull));
            Assert.That(Define(WetHlsl, "TT_PUDDLE_EDGE"), Is.EqualTo(PuddleMath.Edge));
            Assert.That(Define(WetHlsl, "TT_PUDDLE_BASIN"), Is.EqualTo(PuddleMath.BasinMeters));
            Assert.That(Define(WetHlsl, "TT_PUDDLE_BASIN_WEIGHT"), Is.EqualTo(PuddleMath.BasinWeight));
            Assert.That(Define(WetHlsl, "TT_PUDDLE_MAIN_WEIGHT"), Is.EqualTo(PuddleMath.MainWeight));
            Assert.That(Define(WetHlsl, "TT_PUDDLE_RIM"), Is.EqualTo(PuddleMath.Rim));
            Assert.That(Define(WetHlsl, "TT_WET_SMOOTH_MAX"), Is.EqualTo(PuddleMath.WetSmoothMax));
            Assert.That(Define(WetHlsl, "TT_SKY_BOUND"), Is.EqualTo(PuddleMath.SkyBound));
            Assert.That(Define(WetHlsl, "TT_OCC_JITTER"), Is.EqualTo(PuddleMath.OcclusionJitter));
        }

        // ------------------------------------------------------------------ nước sông / biển

        [Test]
        public void River_AbsorptionByDepth_IsMonotonic_ShallowClearDeepDark()
        {
            Vector3 a = MapLoader.RiverLook.Absorption;
            Vector3 prev = Vector3.one;
            for (float d = 0.25f; d <= 12f; d += 0.25f)
            {
                Vector3 tr = WaterLook.Transmittance(a, d);
                Assert.That(tr.x, Is.LessThan(prev.x));
                Assert.That(tr.y, Is.LessThan(prev.y));
                Assert.That(tr.z, Is.LessThan(prev.z));
                prev = tr;
            }
            Vector3 shallow = WaterLook.Transmittance(a, 0.3f);
            Assert.That(Mathf.Min(shallow.x, Mathf.Min(shallow.y, shallow.z)), Is.GreaterThan(0.8f), "nông: thấy đáy trong");
            Vector3 deep = WaterLook.Transmittance(a, 6f);
            Assert.That(deep.x, Is.LessThan(0.05f), "sâu: mất đỏ");
            Assert.That(deep.y, Is.GreaterThan(deep.x), "sâu còn lục/lam (xanh rêu/lam đậm)");
            Assert.That(MapLoader.RiverLook.Deep.grayscale, Is.LessThan(MapLoader.RiverLook.Shallow.grayscale), "màu tán xạ sâu tối hơn nông");
        }

        [Test]
        public void Water_Fresnel_GrazingReflectsSky_TopDownSeesBed()
        {
            Assert.That(WaterLook.Fresnel(1f), Is.EqualTo(0.02f).Within(1e-4f), "nhìn thẳng: 2 % phản chiếu");
            Assert.That(WaterLook.Fresnel(0.05f), Is.GreaterThan(0.75f), "nhìn xiên: gần như gương trời");
            float prev = 1f;
            for (float c = 0f; c <= 1f; c += 0.05f)
            {
                float f = WaterLook.Fresnel(c);
                Assert.That(f, Is.LessThanOrEqualTo(prev + 1e-6f));
                prev = f;
            }
        }

        [Test]
        public void Water_ShoreFoam_FollowsDepth()
        {
            float w = MapLoader.RiverLook.FoamWidth;
            float MeanFoam(float depth)
            {
                float s = 0f;
                for (int i = 0; i <= 20; i++) s += WaterLook.ShoreFoam(depth, w, i / 20f);
                return s / 21f;
            }
            Assert.That(MeanFoam(0f), Is.GreaterThan(0.3f), "sát bờ có bọt");
            Assert.That(MeanFoam(0.25f * w), Is.LessThan(MeanFoam(0f)));
            Assert.That(MeanFoam(0.6f * w), Is.LessThan(MeanFoam(0.25f * w)));
            Assert.That(MeanFoam(w), Is.EqualTo(0f), "chỗ sâu hơn bề rộng bọt: không bọt");
            Assert.That(WaterLook.ShoreFoam(0f, w, 0f), Is.EqualTo(0f), "bọt đứt quãng (nhiễu thấp: không bọt)");
        }

        [Test]
        public void Water_SunSpecular_IsCapped_NoBurnout()
        {
            float max = 0f;
            Vector3 n = Vector3.up;
            for (float el = 2f; el < 89f; el += 3f)
            {
                Vector3 l = Quaternion.Euler(-el, 0f, 0f) * Vector3.forward;
                Vector3 v = new Vector3(0f, l.y, -l.z).normalized; // phản xạ gương đúng hướng nhìn
                foreach (float r in new[] { 0f, 0.06f, 0.1f, 0.2f })
                {
                    max = Mathf.Max(max, WaterLook.Specular(n, v, l, r));
                }
            }
            Assert.That(max, Is.LessThanOrEqualTo(WaterLook.SpecCap + 1e-4f), "không cháy trắng");
            Assert.That(max, Is.GreaterThan(1f), "vẫn có lấp lánh mặt trời");
            Assert.That(Define(WaterHlsl, "TT_WATER_SPEC_CAP"), Is.EqualTo(WaterLook.SpecCap));
            Assert.That(Define(WaterHlsl, "TT_WATER_ROUGH_MIN"), Is.EqualTo(WaterLook.RoughMin));
        }

        [Test]
        public void RiverFlow_Bake_FollowsChannelDirection()
        {
            // Kênh thẳng theo trục x, sâu 2 m ở |z| < 10 ô, bờ dốc; mực nước 0.
            const int res = 96;
            var h = new float[res * res];
            for (int z = 0; z < res; z++)
            {
                float dz = Mathf.Abs(z - res * 0.5f);
                float y = dz < 10f ? -2f + 2f * (dz / 10f) * (dz / 10f) : 1f + (dz - 10f) * 0.1f;
                for (int x = 0; x < res; x++) h[z * res + x] = y;
            }
            Color32[] f = MapLoader.BakeRiverFlow(h, res, 0f);
            int signs = 0, total = 0;
            for (int x = 20; x < 76; x += 4)
            {
                foreach (int z in new[] { res / 2 - 4, res / 2, res / 2 + 4 })
                {
                    float fx = f[z * res + x].r / 255f * 2f - 1f;
                    float fz = f[z * res + x].g / 255f * 2f - 1f;
                    Assert.That(Mathf.Abs(fx), Is.GreaterThan(0.5f), $"dòng giữa sông chảy dọc kênh tại ({x},{z})");
                    Assert.That(Mathf.Abs(fz), Is.LessThan(0.2f), "không chảy ngang sang bờ");
                    signs += fx > 0f ? 1 : -1;
                    total++;
                }
            }
            Assert.That(Mathf.Abs(signs), Is.EqualTo(total), "cùng một chiều dọc cả khúc sông");
            Color32 land = f[2 * res + 50];
            Assert.That(land.r, Is.InRange(126, 129));
            Assert.That(land.g, Is.InRange(126, 129), "trên bờ: đứng yên");
        }

        [Test]
        public void WaterShaders_CompileWithoutErrors_AndNoShaderFindInRuntime()
        {
            foreach (string path in new[]
                     {
                         "Assets/Shaders/Water/TenTidesRiverWater.shader", "Assets/Shaders/Naval/TenTidesNavalWater.shader",
                         "Assets/Shaders/Water/TenTidesUnderwater.shader", "Assets/Shaders/Water/TenTidesRippleSim.shader",
                         GrassShader, "Assets/Shaders/Weather/TenTidesPuddleLit.shader", "Assets/Shaders/Weather/TenTidesTerrainSnow.shader",
                     })
            {
                Shader s = AssetDatabase.LoadAssetAtPath<Shader>(path);
                Assert.IsNotNull(s, path);
                Assert.IsFalse(ShaderUtil.ShaderHasError(s), path + " có lỗi biên dịch");
            }
            Assert.IsNotNull(ShaderLibrary.Find(MapLoader.RiverWaterShader), "shader sông có trong ShaderLibrary");
            Assert.IsNotNull(ShaderLibrary.Find(ShaderLibrary.OceanWaterName), "shader biển có trong ShaderLibrary");
            foreach (string cs in new[]
                     {
                         "Assets/Scripts/Grass/GrassField.cs", "Assets/Scripts/Grass/GrassLook.cs", "Assets/Scripts/Grass/GrassLayout.cs",
                         "Assets/Scripts/Naval/NavalOcean.cs", "Assets/Scripts/Atmosphere/RainOcclusion.cs", "Assets/Scripts/Atmosphere/WetnessMath.cs",
                     })
            {
                StringAssert.DoesNotContain("Shader.Find(", File.ReadAllText(cs), cs);
            }
        }

        // ------------------------------------------------------------------ cỏ

        [Test]
        public void Grass_ColorAndHeight_VaryAcrossField()
        {
            var dry = new List<float>();
            var hf = new List<float>();
            for (float x = -200f; x < 200f; x += 3.1f)
            {
                for (float z = -200f; z < 200f; z += 2.9f)
                {
                    dry.Add(GrassLook.Dryness(0f, x, z));
                    hf.Add(GrassLook.HeightFactor(x, z));
                }
            }
            (float mean, float std, float min, float max) Stats(List<float> v)
            {
                float m = 0f, mn = float.MaxValue, mx = float.MinValue;
                foreach (float a in v) { m += a; mn = Mathf.Min(mn, a); mx = Mathf.Max(mx, a); }
                m /= v.Count;
                float s = 0f;
                foreach (float a in v) s += (a - m) * (a - m);
                return (m, Mathf.Sqrt(s / v.Count), mn, mx);
            }
            var d = Stats(dry);
            Assert.That(d.std, Is.GreaterThan(0.1f), "đồng có mảng xanh/vàng (không một màu)");
            Assert.That(d.min, Is.LessThan(0.05f), "có mảng xanh hẳn");
            Assert.That(d.max, Is.GreaterThan(0.45f), "có mảng vàng/khô");
            var h = Stats(hf);
            Assert.That(h.std, Is.GreaterThan(0.12f), "khóm cao thấp khác nhau");
            Assert.That(h.min, Is.GreaterThanOrEqualTo(GrassLook.HeightMin - 1e-4f));
            Assert.That(h.max, Is.LessThanOrEqualTo(GrassLook.HeightMax + 1e-4f));
        }

        [Test]
        public void Grass_StormBendsMoreThanBreeze_AndKeepsBladeLength()
        {
            float calm = GrassLook.BendAngle(0.22f, 0.5f, 1f);
            float storm = GrassLook.BendAngle(0.94f, 0.5f, 1f);
            Assert.That(storm, Is.GreaterThan(calm + 0.4f), "bão rạp mạnh hơn gió nhẹ");
            Assert.That(GrassLook.BendAngle(0.94f, 1.5f, 1.45f), Is.LessThanOrEqualTo(GrassLook.BendMax), "không lật ngược");
            Assert.That(GrassLook.BendAngle(0.94f, 1.2f, 1f), Is.GreaterThan(GrassLook.BendAngle(0.94f, 0.1f, 1f)), "cơn giật rạp thêm");
            foreach (float theta in new[] { 0f, 0.4f, 1.0f, GrassLook.BendMax })
            {
                float len = 0f;
                Vector2 prev = GrassLook.Arc(theta, 0f);
                for (int i = 1; i <= 200; i++)
                {
                    Vector2 p = GrassLook.Arc(theta, i / 200f);
                    len += (p - prev).magnitude;
                    prev = p;
                }
                Assert.That(len, Is.EqualTo(1f).Within(0.01f), $"lá cong {theta:F2} rad giữ chiều dài");
            }
            Assert.That(GrassLook.Arc(GrassLook.BendMax, 1f).y, Is.LessThan(0.75f), "bão: ngọn cỏ hạ thấp rõ");
        }

        [Test]
        public void Grass_RootOcclusion_DarkAtRootBrightAtTip()
        {
            Assert.That(GrassLook.RootOcclusion(0f), Is.EqualTo(GrassLook.RootAo).Within(1e-5f));
            Assert.That(GrassLook.RootOcclusion(0f), Is.LessThan(0.5f), "gốc tối rõ");
            Assert.That(GrassLook.RootOcclusion(1f), Is.EqualTo(1f).Within(1e-5f));
            float prev = 0f;
            for (float t = 0f; t <= 1f; t += 0.05f)
            {
                Assert.That(GrassLook.RootOcclusion(t), Is.GreaterThanOrEqualTo(prev));
                prev = GrassLook.RootOcclusion(t);
            }
        }

        [Test]
        public void Grass_LowQuality_KeepsOldInstanceAndVertexCount_HighIsDenser()
        {
            const int oldInstances = 54289 + 86436; // trước wave L: 233² + 294²
            GrassTierLayout low = GrassLayout.For(GraphicsQuality.Low);
            Assert.That(low.TotalInstances, Is.LessThanOrEqualTo(oldInstances), "Thấp không tăng instance");
            Assert.That(low.NearBlades, Is.EqualTo(1));
            Assert.That(low.FarBlades, Is.EqualTo(1));
            Assert.That(low.TotalVertices, Is.LessThanOrEqualTo((long)oldInstances * 8), "Thấp không tăng đỉnh");
            GrassTierLayout high = GrassLayout.For(GraphicsQuality.High);
            Assert.That(high.TotalInstances, Is.LessThanOrEqualTo(GrassLayout.MaxInstances));
            Assert.That(high.NearBladeDensity, Is.GreaterThan(low.NearBladeDensity * 1.8f), "Cao: dày gấp đôi ở gần");
            // Khóm 9 lá mảnh tăng số đỉnh Cao lên ~2,86 lần Thấp để bù bề rộng lá hẹp đi.
            Assert.That(high.TotalVertices, Is.LessThan((long)oldInstances * 8 * 3), "Cao: số đỉnh < 3 lần trước");
            GrassTierLayout mid = GrassLayout.For(GraphicsQuality.Medium);
            Assert.That(mid.TotalVertices, Is.InRange(low.TotalVertices, high.TotalVertices));
        }

        [Test]
        public void Grass_ShaderConstantsMatchGrassLook_AndClumpMeshHasBladeIndex()
        {
            Assert.That(Define(GrassShader, "TT_GRASS_PATCH"), Is.EqualTo(GrassLook.PatchMeters));
            Assert.That(Define(GrassShader, "TT_GRASS_CLUMP"), Is.EqualTo(GrassLook.ClumpMeters));
            Assert.That(Define(GrassShader, "TT_GRASS_DRY_VAR"), Is.EqualTo(GrassLook.DryVariation));
            Assert.That(Define(GrassShader, "TT_GRASS_DRY_BIAS"), Is.EqualTo(GrassLook.DryBias));
            Assert.That(Define(GrassShader, "TT_GRASS_HEIGHT_MIN"), Is.EqualTo(GrassLook.HeightMin));
            Assert.That(Define(GrassShader, "TT_GRASS_HEIGHT_MAX"), Is.EqualTo(GrassLook.HeightMax));
            Assert.That(Define(GrassShader, "TT_GRASS_ROOT_AO"), Is.EqualTo(GrassLook.RootAo));
            Assert.That(Define(GrassShader, "TT_GRASS_BEND_BASE"), Is.EqualTo(GrassLook.BendBase));
            Assert.That(Define(GrassShader, "TT_GRASS_BEND_WIND"), Is.EqualTo(GrassLook.BendWind));
            Assert.That(Define(GrassShader, "TT_GRASS_BEND_MAX"), Is.EqualTo(GrassLook.BendMax));
            Assert.That(Define(GrassShader, "TT_GRASS_GROUND_ROOT"), Is.EqualTo(GrassLook.GroundAtRoot));
            Assert.That(Define(GrassShader, "TT_GRASS_KEEP_GAIN"), Is.EqualTo(GrassLook.KeepGain));
            Mesh m = GrassField.CreateClumpMesh(3);
            try
            {
                Assert.AreEqual(24, m.vertexCount);
                Assert.AreEqual(54, m.GetIndexCount(0));
                var v = new List<Vector3>();
                m.GetVertices(v);
                Assert.That(v[0].z, Is.EqualTo(0f));
                Assert.That(v[23].z, Is.EqualTo(2f), "z của đỉnh = chỉ số lá trong khóm");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void GrassField_SetQuality_RebuildsArgsWithLayoutCounts_TramplerStillPacks()
        {
            var go = new GameObject("GrassQ");
            go.SetActive(false);
            var made = new List<UnityEngine.Object> { go };
            try
            {
                GrassField field = go.AddComponent<GrassField>();
                Material mat = new Material(AssetDatabase.LoadAssetAtPath<Shader>(GrassShader));
                made.Add(mat);
                typeof(GrassField).GetField("grassMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(field, mat);
                go.SetActive(true);
                var args = new GraphicsBuffer.IndirectDrawIndexedArgs[1];
                foreach (GraphicsQuality q in new[] { GraphicsQuality.High, GraphicsQuality.Low, GraphicsQuality.Medium })
                {
                    field.SetQuality(q);
                    GrassTierLayout lay = GrassLayout.For(q);
                    Assert.AreEqual(lay.Near.Count, field.NearInstances);
                    field.NearArgs.GetData(args);
                    Assert.AreEqual((uint)lay.Near.Count, args[0].instanceCount, q.ToString());
                    Assert.AreEqual((uint)(18 * lay.NearBlades), args[0].indexCountPerInstance, "chỉ số mỗi khóm = 18 × số lá");
                    field.FarArgs.GetData(args);
                    Assert.AreEqual((uint)lay.Far.Count, args[0].instanceCount);
                }
                // Giẫm cỏ vẫn gói điểm như trước (Edit mode không gọi OnEnable của GrassTrampler nên truyền danh sách trực tiếp).
                var tGo = new GameObject("Trampler");
                made.Add(tGo);
                GrassTrampler tr = tGo.AddComponent<GrassTrampler>();
                var dst = new Vector4[GrassTrampler.MaxPoints];
                Assert.That(GrassTrampler.Pack(new List<GrassTrampler> { tr }, dst), Is.EqualTo(1));
            }
            finally
            {
                foreach (UnityEngine.Object o in made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            }
        }

        [Test]
        public void Grass_KeepClump_ClustersIntoPatchesAndRespectsMaskDensity()
        {
            const int N = 120;
            const float Step = 0.3f;
            var grid6 = new bool[N, N];
            int kept0 = 0, kept6 = 0, kept9 = 0;

            for (int gz = 0; gz < N; gz++)
            {
                for (int gx = 0; gx < N; gx++)
                {
                    float x = gx * Step;
                    float z = gz * Step;
                    uint id = (uint)(gz * N + gx);
                    if (GrassLook.KeepClump(id, x, z, 0f)) kept0++;
                    bool k6 = GrassLook.KeepClump(id, x, z, 0.6f);
                    grid6[gz, gx] = k6;
                    if (k6) kept6++;
                    if (GrassLook.KeepClump(id, x, z, 0.9f)) kept9++;
                }
            }

            int total = N * N;
            float rate6 = (float)kept6 / total;
            float rate9 = (float)kept9 / total;

            int same = 0, pairs = 0;
            for (int gz = 0; gz < N; gz++)
            {
                for (int gx = 0; gx < N; gx++)
                {
                    if (gx + 1 < N) { pairs++; if (grid6[gz, gx] == grid6[gz, gx + 1]) same++; }
                    if (gz + 1 < N) { pairs++; if (grid6[gz, gx] == grid6[gz + 1, gx]) same++; }
                }
            }
            float sameProb = (float)same / pairs;

            Assert.AreEqual(0, kept0, "mask 0 phải bỏ toàn bộ khóm");
            Assert.That(rate9, Is.GreaterThanOrEqualTo(0.9f), "mask 0,9 phải giữ gần kín");
            Assert.That(rate6, Is.InRange(0.6f, 0.85f), $"mask 0,6 giữ {rate6:P1}");
            Assert.That(sameProb, Is.GreaterThanOrEqualTo(0.75f), $"khóm giữ/bỏ phải tụ mảng trên lưới 0,3 m (cùng trạng thái {sameProb:P1})");
        }

        [Test]
        public void Grass_ShaderContainsPatchKeepFarWidenAndRingInvertDither()
        {
            string src = File.ReadAllText(GrassShader);
            StringAssert.Contains("#define TT_GRASS_KEEP_GAIN", src);
            StringAssert.Contains("TT_GrassNoise(xz / 2.5 + float2(7.1, 3.3))", src);
            StringAssert.Contains("mask.r * TT_GRASS_KEEP_GAIN", src);
            StringAssert.Contains("halfW *= lerp(1.0, lerp(1.6, 1.0, wide), smoothstep(12.0, 50.0, dist))", src);
            StringAssert.Contains("_RingFade.x > 0.0 ? (1.0 - ign) : ign", src);
        }

        [Test]
        public void Grass_BladesAreNarrowAndClumpsDenser()
        {
            Assert.That(GrassLook.HalfWidth, Is.LessThanOrEqualTo(0.02f));
            Assert.That(GrassLook.WideHalfWidth, Is.LessThanOrEqualTo(0.03f));
            Assert.That(GrassLayout.High.NearBlades, Is.GreaterThanOrEqualTo(9));
            Assert.That(GrassLook.BladesPerSquareMeter(GrassLayout.High), Is.GreaterThanOrEqualTo(55f), "lá mảnh hơn nhưng số lá/m² giữ như trước (≈ 60)");
        }

        [Test]
        public void Grass_ShaderMirrorsLookConstants()
        {
            string src = File.ReadAllText(GrassShader);
            Assert.That(Define(GrassShader, "TT_GRASS_HALF_WIDTH"), Is.EqualTo(GrassLook.HalfWidth));
            Assert.That(Define(GrassShader, "TT_GRASS_WIDE_HALF_WIDTH"), Is.EqualTo(GrassLook.WideHalfWidth));
            Assert.That(Define(GrassShader, "TT_GRASS_WIDE_SHARE"), Is.EqualTo(GrassLook.WideShare));
            Assert.That(Define(GrassShader, "TT_GRASS_DEAD_SHARE"), Is.EqualTo(GrassLook.DeadShare));
            Assert.That(Define(GrassShader, "TT_GRASS_BEND_BASE"), Is.EqualTo(GrassLook.BendBase));
            StringAssert.Contains("#define TT_GRASS_HALF_WIDTH " + GrassLook.HalfWidth.ToString("0.000", CultureInfo.InvariantCulture), src);
            StringAssert.Contains("#define TT_GRASS_BEND_BASE " + GrassLook.BendBase.ToString("0.00", CultureInfo.InvariantCulture), src);
            StringAssert.Contains("step(0.88, Hash01(bid * 23u + 29u))", src);
            StringAssert.Contains("id * 16u + b", src);
        }
    }
}
