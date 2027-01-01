using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.AtmosphereView;
using TenTides.Settings;
using TenTides.TerrainView;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.Puddles
{
    /// <summary>
    /// Vũng nước + gợn mưa (B-VIS-4): đường cong đầy/khô, ngưỡng pháp tuyến, mặt nạ không lặp, mức chất lượng, gợn tắt
    /// khi không mưa/trong nhà, shader trong ShaderLibrary, vật liệu không nhận vũng giữ nguyên, 0 cấp phát mỗi khung.
    /// </summary>
    public class PuddleTests
    {
        private const string WetHlslPath = "Assets/Shaders/Weather/TenTidesWet.hlsl";
        private const string PuddleShaderPath = "Assets/Shaders/Weather/TenTidesPuddleLit.shader";

        private readonly List<Object> _created = new List<Object>();
        private float _puddle;
        private float _ripple;
        private float _wet;
        private Vector4 _rect;
        private Vector4 _accept;

        [SetUp]
        public void SetUp()
        {
            _puddle = Shader.GetGlobalFloat(PuddleState.PuddleId);
            _ripple = Shader.GetGlobalFloat(PuddleState.RippleId);
            _wet = Shader.GetGlobalFloat("_TT_Wetness");
            _rect = Shader.GetGlobalVector(TerrainPuddleLayers.RectId);
            _accept = Shader.GetGlobalVector(TerrainPuddleLayers.AcceptId);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            Shader.SetGlobalFloat(PuddleState.PuddleId, _puddle);
            Shader.SetGlobalFloat(PuddleState.RippleId, _ripple);
            Shader.SetGlobalFloat("_TT_Wetness", _wet);
            Shader.SetGlobalVector(TerrainPuddleLayers.RectId, _rect);
            Shader.SetGlobalVector(TerrainPuddleLayers.AcceptId, _accept);
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        private static float Run(float fill, float rain, float seconds, float dt = 0.1f)
        {
            int steps = Mathf.RoundToInt(seconds / dt);
            for (int i = 0; i < steps; i++) fill = PuddleMath.Step(fill, rain, dt);
            return fill;
        }

        // ------------------------------------------------------------------ đường cong đầy / khô

        [Test]
        public void Fill_HeavyRain_FullAfter60Seconds()
        {
            Assert.That(Run(0f, 1f, 30f), Is.EqualTo(0.5f).Within(0.01f), "30 s mưa to: nửa vũng");
            Assert.That(Run(0f, 1f, 55f), Is.LessThan(0.95f), "chưa đầy trước 60 s");
            Assert.That(Run(0f, 1f, 60f), Is.EqualTo(1f).Within(0.005f), "đầy sau 60 s");
            Assert.That(Run(0f, 1f, 300f), Is.EqualTo(1f), "không vượt 1");
            Assert.That(PuddleMath.Step(0.3f, 1f, -5f), Is.EqualTo(0.3f), "dt âm không đổi");
        }

        [Test]
        public void Dry_AfterRainStops_EmptyAfter120Seconds()
        {
            Assert.That(Run(1f, 0f, 60f), Is.EqualTo(0.5f).Within(0.01f), "tạnh 60 s: còn nửa");
            Assert.That(Run(1f, 0f, 110f), Is.GreaterThan(0.05f), "chưa khô trước 120 s");
            Assert.That(Run(1f, 0f, 120f), Is.EqualTo(0f).Within(0.005f), "khô sau 120 s");
            Assert.That(Run(1f, 0f, 500f), Is.EqualTo(0f), "không âm");
        }

        [Test]
        public void Fill_FollowsWeatherIntensity_AndSnowHasNoPuddles()
        {
            WeatherLevels rain = AtmosphereMath.LevelsFor("rain", "temperate");
            WeatherLevels storm = AtmosphereMath.LevelsFor("storm", "temperate");
            WeatherLevels sunny = AtmosphereMath.LevelsFor("sunny", "temperate");
            float capRain = PuddleMath.Cap(PuddleMath.RainFor(in rain));
            Assert.That(capRain, Is.InRange(0.6f, 0.95f), "mưa vừa: vũng không đầy hẳn");
            Assert.That(PuddleMath.Cap(PuddleMath.RainFor(in storm)), Is.EqualTo(1f), "bão: đầy");
            Assert.That(PuddleMath.Cap(PuddleMath.RainFor(in sunny)), Is.EqualTo(0f));
            Assert.That(PuddleMath.RainFor(new WeatherLevels { Rain = 1f, Snow = 1f }), Is.EqualTo(0f), "tuyết: không vũng");
            Assert.That(Run(0f, PuddleMath.RainFor(in rain), 600f), Is.EqualTo(capRain).Within(1e-4f), "mưa vừa dừng ở mức trần");
            Assert.That(Run(1f, PuddleMath.RainFor(in rain), 600f), Is.EqualTo(capRain).Within(1e-4f), "bão chuyển mưa vừa: rút về trần");
        }

        // ------------------------------------------------------------------ mặt nạ

        [Test]
        public void Mask_OnlyOnNearFlatSurfaces()
        {
            Assert.That(PuddleMath.NormalMinY, Is.EqualTo(0.92f));
            Assert.That(PuddleMath.Flatness(0.919f), Is.EqualTo(0f));
            Assert.That(PuddleMath.Flatness(0.92f), Is.EqualTo(0f));
            Assert.That(PuddleMath.Flatness(0.95f), Is.InRange(0.01f, 0.99f));
            Assert.That(PuddleMath.Flatness(1f), Is.EqualTo(1f));
            float steepMax = 0f, flatMax = 0f;
            for (int i = 0; i < 4000; i++)
            {
                float x = (i % 63) * 1.37f - 40f;
                float z = (i / 63) * 1.11f - 35f;
                steepMax = Mathf.Max(steepMax, PuddleMath.Mask(x, z, 0.91f, 1f));
                flatMax = Mathf.Max(flatMax, PuddleMath.Mask(x, z, 1f, 1f));
            }
            Assert.That(steepMax, Is.EqualTo(0f), "dốc hơn 23°: không vũng");
            Assert.That(flatMax, Is.EqualTo(1f), "mặt phẳng: có vũng đậm");
        }

        [Test]
        public void Mask_DoesNotRepeatWithin6Meters()
        {
            Assert.That(PuddleMath.CellMeters, Is.GreaterThanOrEqualTo(6f), "ô nhiễu chính ≥ 6 m");
            var rng = new System.Random(7);
            var a = new float[3000];
            Vector2[] shifts = { new Vector2(6f, 0f), new Vector2(0f, 6f), new Vector2(4.2f, 4.2f), new Vector2(-6f, 3f) };
            foreach (Vector2 s in shifts)
            {
                double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0, diff = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    float x = (float)(rng.NextDouble() * 900 - 450);
                    float z = (float)(rng.NextDouble() * 900 - 450);
                    double p = PuddleMath.Noise(x, z);
                    double q = PuddleMath.Noise(x + s.x, z + s.y);
                    sa += p; sb += q; saa += p * p; sbb += q * q; sab += p * q; diff += Math.Abs(p - q);
                }
                int n = a.Length;
                double cov = sab / n - (sa / n) * (sb / n);
                double corr = cov / Math.Sqrt((saa / n - Math.Pow(sa / n, 2)) * (sbb / n - Math.Pow(sb / n, 2)));
                Assert.That(corr, Is.LessThan(0.6), $"lệch {s} m: mặt nạ gần như lặp lại (tương quan {corr:F2})");
                Assert.That(diff / n, Is.GreaterThan(0.04), $"lệch {s} m: giá trị gần trùng");
            }
        }

        [Test]
        public void Mask_CoverageGrowsWithFill()
        {
            float Coverage(float fill)
            {
                int hit = 0, total = 0;
                for (float x = -300f; x < 300f; x += 1.7f)
                {
                    for (float z = -300f; z < 300f; z += 1.9f)
                    {
                        total++;
                        if (PuddleMath.Mask(x, z, 1f, fill) > 0.5f) hit++;
                    }
                }
                return (float)hit / total;
            }
            float c0 = Coverage(0f), c1 = Coverage(0.15f), c5 = Coverage(0.5f), cFull = Coverage(1f);
            Assert.That(c0, Is.EqualTo(0f), "khô: không vũng");
            Assert.That(c1, Is.LessThan(0.08f), "mới mưa: vài vũng nhỏ");
            Assert.That(c5, Is.GreaterThan(c1));
            Assert.That(cFull, Is.GreaterThan(c5));
            Assert.That(cFull, Is.InRange(0.12f, 0.40f), "đầy: khoảng một phần năm mặt phẳng (không ngập hết)");
        }

        [Test]
        public void ShaderConstants_MatchPuddleMath()
        {
            string src = File.ReadAllText(WetHlslPath);
            float Define(string name)
            {
                Match m = Regex.Match(src, @"#define\s+" + name + @"\s+([0-9.]+)");
                Assert.IsTrue(m.Success, "thiếu #define " + name);
                return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            Assert.That(Define("TT_PUDDLE_NORMAL_MIN"), Is.EqualTo(PuddleMath.NormalMinY));
            Assert.That(Define("TT_PUDDLE_NORMAL_FULL"), Is.EqualTo(PuddleMath.NormalFullY));
            Assert.That(Define("TT_PUDDLE_CELL"), Is.EqualTo(PuddleMath.CellMeters));
            Assert.That(Define("TT_PUDDLE_DETAIL"), Is.EqualTo(PuddleMath.DetailMeters));
            Assert.That(Define("TT_PUDDLE_THRESHOLD_LOW"), Is.EqualTo(PuddleMath.ThresholdLow));
            Assert.That(Define("TT_PUDDLE_THRESHOLD_FULL"), Is.EqualTo(PuddleMath.ThresholdFull));
            Assert.That(Define("TT_PUDDLE_EDGE"), Is.EqualTo(PuddleMath.Edge));
            Assert.That(Define("TT_PUDDLE_SMOOTHNESS"), Is.EqualTo(PuddleMath.PuddleSmoothness));
            Assert.That(PuddleMath.PuddleSmoothness, Is.EqualTo(0.95f).Within(0.02f));
            Assert.That(Define("TT_PUDDLE_DARKEN"), Is.EqualTo(PuddleMath.PuddleDarken));
        }

        // ------------------------------------------------------------------ chất lượng, gợn

        [Test]
        public void Quality_LowDisablesRipples_VeryLowDisablesBoth()
        {
            Assert.That(PuddleMath.TierFor(GraphicsQuality.High), Is.EqualTo(PuddleTier.Full));
            Assert.That(PuddleMath.TierFor(GraphicsQuality.Medium), Is.EqualTo(PuddleTier.Full));
            Assert.That(PuddleMath.TierFor(GraphicsQuality.Low), Is.EqualTo(PuddleTier.Static));
            Assert.That(PuddleMath.TierFor((GraphicsQuality)(-1)), Is.EqualTo(PuddleTier.Off), "mức dưới Thấp");

            Assert.That(PuddleMath.PuddleGlobal(0.7f, PuddleTier.Full), Is.EqualTo(0.7f));
            Assert.That(PuddleMath.PuddleGlobal(0.7f, PuddleTier.Static), Is.EqualTo(0.7f), "Thấp: vẫn có vũng tĩnh");
            Assert.That(PuddleMath.PuddleGlobal(0.7f, PuddleTier.Off), Is.EqualTo(0f));
            Assert.That(PuddleMath.RippleStrength(1f, 0f, PuddleTier.Full), Is.GreaterThan(0.9f));
            Assert.That(PuddleMath.RippleStrength(1f, 0f, PuddleTier.Static), Is.EqualTo(0f), "Thấp: không gợn");
            Assert.That(PuddleMath.RippleStrength(1f, 0f, PuddleTier.Off), Is.EqualTo(0f));

            var state = new PuddleState();
            state.Set(0.8f);
            state.Push(1f, 0f, GraphicsQuality.Low);
            Assert.That(Shader.GetGlobalFloat(PuddleState.PuddleId), Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(Shader.GetGlobalFloat(PuddleState.RippleId), Is.EqualTo(0f));
            state.Push(1f, 0f, (GraphicsQuality)(-1));
            Assert.That(Shader.GetGlobalFloat(PuddleState.PuddleId), Is.EqualTo(0f));
            state.Push(1f, 0f, GraphicsQuality.High);
            Assert.That(Shader.GetGlobalFloat(PuddleState.RippleId), Is.GreaterThan(0.9f));
        }

        [Test]
        public void Ripples_ZeroWithoutRainOrIndoors_ScaleWithRain()
        {
            Assert.That(PuddleMath.RippleStrength(0f, 0f, PuddleTier.Full), Is.EqualTo(0f), "không mưa");
            Assert.That(PuddleMath.RippleStrength(0.015f, 0f, PuddleTier.Full), Is.EqualTo(0f), "mưa bụi dưới ngưỡng");
            Assert.That(PuddleMath.RippleStrength(1f, 1f, PuddleTier.Full), Is.EqualTo(0f), "trong nhà");
            Assert.That(PuddleMath.RippleStrength(1f, 0.5f, PuddleTier.Full), Is.InRange(0.4f, 0.6f), "ra cửa: mờ dần");
            float light = PuddleMath.RippleStrength(0.2f, 0f, PuddleTier.Full);
            float mid = PuddleMath.RippleStrength(0.5f, 0f, PuddleTier.Full);
            Assert.That(light, Is.GreaterThan(0f));
            Assert.That(mid, Is.GreaterThan(light), "mưa to gợn dày hơn");

            var state = new PuddleState();
            state.Set(1f);
            state.Push(0f, 0f, GraphicsQuality.High);
            Assert.That(Shader.GetGlobalFloat(PuddleState.RippleId), Is.EqualTo(0f), "tạnh: gợn tắt ngay, vũng còn");
            Assert.That(Shader.GetGlobalFloat(PuddleState.PuddleId), Is.EqualTo(1f));
            state.Push(1f, 1f, GraphicsQuality.High);
            Assert.That(Shader.GetGlobalFloat(PuddleState.RippleId), Is.EqualTo(0f), "trong nhà: gợn 0");
        }

        [Test]
        public void StepAndPush_DoNotAllocate()
        {
            var state = new PuddleState();
            GraphicsQuality q = GameSettings.Current.quality;
            state.Step(1f, 0.016f);
            state.Push(1f, 0f, q);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++)
            {
                state.Step(i < 1000 ? 1f : 0f, 0.016f);
                state.Push(i < 1000 ? 1f : 0f, (i & 1) * 0.5f, GameSettings.Current.quality);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0), "cập nhật vũng mỗi khung không được cấp phát");
        }

        // ------------------------------------------------------------------ shader, vật liệu

        [Test]
        public void PuddleShader_InShaderLibrary_CompilesWithoutErrors()
        {
            CollectionAssert.Contains(ShaderLibrary.ExtraNames, PuddleSurfaces.ShaderName);
            ShaderLibrary lib = AssetDatabase.LoadAssetAtPath<ShaderLibrary>(ShaderLibrary.AssetPath);
            Assert.IsNotNull(lib);
            Assert.IsTrue(lib.Contains(PuddleSurfaces.ShaderName), "ShaderLibrary.asset thiếu shader vũng: chạy ShaderLibrarySetup.Install");
            Shader puddle = PuddleSurfaces.ResolveShader();
            Assert.IsNotNull(puddle);
            Assert.AreSame(AssetDatabase.LoadAssetAtPath<Shader>(PuddleShaderPath), puddle);
            foreach (string path in new[] { PuddleShaderPath, "Assets/Shaders/Weather/TenTidesTerrainSnow.shader", "Assets/Shaders/Water/TenTidesRiverWater.shader" })
            {
                Shader s = AssetDatabase.LoadAssetAtPath<Shader>(path);
                Assert.IsNotNull(s, path);
                Assert.IsFalse(ShaderUtil.ShaderHasError(s), path + " có lỗi biên dịch");
            }
            // Không Shader.Find trong mã vũng mới.
            foreach (string cs in new[] { "Assets/Scripts/Atmosphere/PuddleMath.cs", "Assets/Scripts/Atmosphere/PuddleState.cs", "Assets/Scripts/Atmosphere/PuddleSurfaces.cs", "Assets/Scripts/Terrain/TerrainPuddleLayers.cs" })
            {
                StringAssert.DoesNotContain("Shader.Find(", File.ReadAllText(cs), cs);
            }
        }

        private static readonly string[] WeatheringProperties =
        {
            "_TT_DirtStrength",
            "_TT_DirtHeight",
            "_TT_StreakStrength",
            "_TT_MossStrength",
            "_TT_MacroStrength",
            "_TT_EdgeWear",
            "_TT_RoofWeather",
            "_TT_PuddleAccept",
        };

        [Test]
        public void PuddleShader_KeepsLitPropertiesForSrpBatcher()
        {
            Shader lit = ShaderLibrary.ResolveLit();
            Shader puddle = PuddleSurfaces.ResolveShader();
            Assert.IsNotNull(lit);
            Assert.IsNotNull(puddle);
            Assert.That(puddle.GetPropertyCount(), Is.EqualTo(lit.GetPropertyCount() + WeatheringProperties.Length),
                "bộ thuộc tính URP Lit + 8 thuộc tính phong hoá _TT_*");
            for (int i = 0; i < lit.GetPropertyCount(); i++)
            {
                Assert.That(puddle.FindPropertyIndex(lit.GetPropertyName(i)), Is.GreaterThanOrEqualTo(0), lit.GetPropertyName(i));
            }
            foreach (string prop in WeatheringProperties)
            {
                Assert.That(puddle.FindPropertyIndex(prop), Is.GreaterThanOrEqualTo(0), prop);
            }
            StringAssert.Contains("Shaders/LitInput.hlsl", File.ReadAllText("Assets/Shaders/Weather/TenTidesPuddleInput.hlsl"), "CBUFFER UnityPerMaterial của URP Lit");
        }

        [Test]
        public void MaterialNames_OnlyRoadConcreteStoneFloorsAccept()
        {
            foreach (string yes in new[] { "road", "Box_road", "Box_road_#aabbcc", "road_Wet", "concrete", "concrete_top", "Box_concrete_top_#ffffff", "stone_top" })
            {
                Assert.IsTrue(PuddleSurfaces.Accepts(yes), yes);
            }
            foreach (string no in new[] { "roof", "Box_roof", "wood", "grass", "TestGrass", "brick", "stone", "metal", "sandbag", "roadside", "", null })
            {
                Assert.IsFalse(PuddleSurfaces.Accepts(no), no ?? "null");
            }
        }

        [Test]
        public void WetSurfaces_PuddleShaderOnlyOnAcceptedMaterials_RoofUnchanged()
        {
            Shader lit = ShaderLibrary.ResolveLit();
            Shader puddle = PuddleSurfaces.ResolveShader();
            Material road = Track(new Material(lit) { name = "road" });
            Material roof = Track(new Material(lit) { name = "roof" });
            road.SetFloat("_Smoothness", 0.3f);
            roof.SetFloat("_Smoothness", 0.2f);
            roof.SetColor("_BaseColor", new Color(0.5f, 0.3f, 0.2f, 1f));
            var root = Track(new GameObject("PuddleRoot"));
            var a = Track(GameObject.CreatePrimitive(PrimitiveType.Quad));
            var b = Track(GameObject.CreatePrimitive(PrimitiveType.Quad));
            a.transform.SetParent(root.transform);
            b.transform.SetParent(root.transform);
            a.GetComponent<Renderer>().sharedMaterial = road;
            b.GetComponent<Renderer>().sharedMaterial = roof;

            var wet = new WetSurfaces { PuddleShader = puddle };
            wet.BindRoot(root);
            Material roadWet = a.GetComponent<Renderer>().sharedMaterial;
            Material roofWet = b.GetComponent<Renderer>().sharedMaterial;
            Assert.That(roadWet.shader, Is.SameAs(puddle), "đường: shader vũng");
            Assert.That(roadWet.GetFloat("_Smoothness"), Is.EqualTo(0.3f).Within(1e-4f), "giữ thuộc tính Lit");
            Assert.That(roofWet.shader, Is.SameAs(lit), "mái: giữ URP Lit, không vũng");
            Assert.That(wet.PuddleMaterialCount, Is.EqualTo(1));
            wet.Apply(0f, true);
            Color dryRoof = roofWet.GetColor("_BaseColor"), roofBase = roof.GetColor("_BaseColor");
            Assert.That(dryRoof.r, Is.EqualTo(roofBase.r).Within(1e-4f), "khô: mái không đổi màu");
            Assert.That(dryRoof.g, Is.EqualTo(roofBase.g).Within(1e-4f));
            Assert.That(dryRoof.b, Is.EqualTo(roofBase.b).Within(1e-4f));
            Assert.That(road.shader, Is.SameAs(lit), "asset gốc không bị đổi shader");
            wet.Restore();
            Assert.That(a.GetComponent<Renderer>().sharedMaterial, Is.SameAs(road));
            Assert.That(b.GetComponent<Renderer>().sharedMaterial, Is.SameAs(roof));
        }

        [Test]
        public void WetSurfaces_AcceptsPuddleLitBuildingFloorsAndPreservesWeathering()
        {
            Shader puddle = PuddleSurfaces.ResolveShader();
            Assert.IsNotNull(puddle);
            Material concrete = Track(new Material(puddle) { name = "concrete" });
            Material brick = Track(new Material(puddle) { name = "brick" });
            concrete.SetFloat("_TT_DirtStrength", 0.75f);
            brick.SetFloat("_TT_DirtStrength", 0.82f);

            var root = Track(new GameObject("PuddleLitWetRoot"));
            var floorGo = Track(GameObject.CreatePrimitive(PrimitiveType.Quad));
            var wallGo = Track(GameObject.CreatePrimitive(PrimitiveType.Quad));
            floorGo.transform.SetParent(root.transform);
            wallGo.transform.SetParent(root.transform);
            floorGo.GetComponent<Renderer>().sharedMaterial = concrete;
            wallGo.GetComponent<Renderer>().sharedMaterial = brick;

            var wet = new WetSurfaces { PuddleShader = puddle };
            wet.BindRoot(root);

            Material concreteWet = floorGo.GetComponent<Renderer>().sharedMaterial;
            Material brickWet = wallGo.GetComponent<Renderer>().sharedMaterial;
            Assert.That(wet.PuddleMaterialCount, Is.EqualTo(1), "bê tông dùng PuddleLit vẫn được nhận vũng");
            Assert.That(concreteWet.shader.name, Is.EqualTo(PuddleSurfaces.ShaderName));
            Assert.That(concreteWet.GetFloat("_TT_DirtStrength"), Is.EqualTo(0.75f).Within(1e-4f));
            Assert.That(brickWet.shader.name, Is.EqualTo(PuddleSurfaces.ShaderName));
            Assert.That(brickWet.GetFloat("_TT_DirtStrength"), Is.EqualTo(0.82f).Within(1e-4f));

            wet.Restore();
            Assert.That(floorGo.GetComponent<Renderer>().sharedMaterial, Is.SameAs(concrete));
            Assert.That(wallGo.GetComponent<Renderer>().sharedMaterial, Is.SameAs(brick));
        }

        [Test]
        public void Terrain_IsMatte_InSunAndRain()
        {
            // Nắng: độ bóng từ mask map bị kẹp; các kênh khác giữ nguyên.
            Vector4 r = TerrainTexturer.MatteRemap(new Vector4(0.1f, 0.2f, 0.3f, 1f));
            Assert.That(r.w, Is.EqualTo(TerrainTexturer.GroundMaxSmoothness));
            Assert.That(new Vector3(r.x, r.y, r.z), Is.EqualTo(new Vector3(0.1f, 0.2f, 0.3f)));
            Assert.That(TerrainTexturer.MatteRemap(Vector4.zero).w, Is.EqualTo(0f));
            Assert.That(TerrainTexturer.GroundMaxSmoothness, Is.LessThanOrEqualTo(0.15f));
            // Mưa: shader địa hình chỉ tối màu, không tăng độ bóng và không vẽ vũng.
            string src = File.ReadAllText("Assets/Shaders/Weather/TenTidesTerrainSnow.shader");
            StringAssert.Contains("TT_WET_DARKEN_BASE", src);
            StringAssert.DoesNotContain("TT_WET_SMOOTHNESS", src);
            StringAssert.DoesNotContain("TT_ApplyPuddle(", src);
        }

        [Test]
        public void TerrainLayers_GrassRejects_PathAndMudAccept()
        {
            Assert.That(TerrainPuddleLayers.Acceptance("terrain_grass"), Is.EqualTo(0f));
            Assert.That(TerrainPuddleLayers.Acceptance("terrain_meadow"), Is.EqualTo(0f));
            Assert.That(TerrainPuddleLayers.Acceptance("terrain_leaf_litter"), Is.EqualTo(0f));
            Assert.That(TerrainPuddleLayers.Acceptance("terrain_snow"), Is.EqualTo(0f));
            Assert.That(TerrainPuddleLayers.Acceptance("terrain_path"), Is.EqualTo(1f));
            Assert.That(TerrainPuddleLayers.Acceptance("terrain_mud"), Is.EqualTo(1f));
            Assert.That(TerrainPuddleLayers.Acceptance("terrain_sand"), Is.InRange(0.1f, 0.6f));

            // Desert: kênh 1 trống nên các vân sau dồn kênh (như TerrainTexturer.channelOf).
            string[] desert = TerrainBiomeSets.For("desert");
            Vector4 v = TerrainPuddleLayers.Vector(desert, new[] { 0, -1, 1, 2 });
            Assert.That(v.x, Is.EqualTo(TerrainPuddleLayers.Acceptance("terrain_sand")));
            Assert.That(v.y, Is.EqualTo(TerrainPuddleLayers.Acceptance("terrain_sandstone")));
            Assert.That(v.z, Is.EqualTo(TerrainPuddleLayers.Acceptance("terrain_dry_rocks")));
            Assert.That(v.w, Is.EqualTo(0f));

            Vector4 temperate = TerrainPuddleLayers.Vector(TerrainBiomeSets.For("temperate"), new[] { 0, 1, 2, 3 });
            Assert.That(temperate.y, Is.EqualTo(0f), "kênh đồng cỏ không đọng vũng");
            Assert.That(temperate.w, Is.EqualTo(1f), "kênh nền rừng/đường mòn đọng vũng");

            TerrainPuddleLayers.Clear();
            Assert.That(Shader.GetGlobalVector(TerrainPuddleLayers.RectId).z, Is.EqualTo(0f), "xoá: shader coi mọi vân nhận vũng");
        }

        [Test]
        public void RainOcclusion_FloorsUnderRoofsGetNoPuddles_SmallPropsDoNotCover()
        {
            var boxes = new[]
            {
                // Mái bằng 6×6 m, mặt trên y = 3,2 (tâm web x = 0 → Unity x = 0).
                new TenTides.Map.BoxPlacement { x = 0f, y = 3f, z = 0f, w = 6f, h = 0.4f, d = 6f, mat = "concrete" },
                // Sàn trong nhà (mặt trên y = 0,1).
                new TenTides.Map.BoxPlacement { x = 0f, y = 0f, z = 0f, w = 6f, h = 0.2f, d = 6f, mat = "concrete" },
                // Đường ngoài trời, mặt trên y = 0,05.
                new TenTides.Map.BoxPlacement { x = -20f, y = 0f, z = 0f, w = 8f, h = 0.1f, d = 30f, mat = "road" },
                // Cột đèn, biển, hàng rào: không che.
                new TenTides.Map.BoxPlacement { x = -20f, y = 3f, z = 5f, w = 0.3f, h = 6f, d = 0.3f, mat = "metal" },
                new TenTides.Map.BoxPlacement { x = -20f, y = 2f, z = -5f, w = 3f, h = 1f, d = 0.5f, mat = "sign" },
            };
            const float half = 50f;
            const int res = 100;
            float[] h = RainOcclusion.Build(boxes, half, res);
            float indoor = RainOcclusion.Sample(h, half, res, 0.5f, 0.5f);
            Assert.That(indoor, Is.EqualTo(3.2f).Within(1e-3f), "ô trong nhà giữ mặt mái");
            Assert.IsFalse(RainOcclusion.Exposed(0.1f, indoor), "sàn trong nhà: không vũng");
            Assert.IsTrue(RainOcclusion.Exposed(3.2f, indoor), "mặt mái bằng: hứng mưa");
            // Đường ở Unity x = +20 (x web −20).
            float road = RainOcclusion.Sample(h, half, res, 20.3f, 0.5f);
            Assert.IsTrue(RainOcclusion.Exposed(0.05f, road), "mặt đường: hứng mưa");
            float pole = RainOcclusion.Sample(h, half, res, 20.0f, 5.0f);
            Assert.IsTrue(RainOcclusion.Exposed(0.05f, pole), "cột nhỏ không che đường");
            float sign = RainOcclusion.Sample(h, half, res, 20.3f, -5.1f);
            Assert.IsTrue(RainOcclusion.Exposed(0.05f, sign), "biển không che");
            Assert.That(RainOcclusion.Sample(h, half, res, -30f, -30f), Is.EqualTo(RainOcclusion.Open), "ô trống");
            Assert.That(RainOcclusion.Sample(h, half, res, 0f, 3.6f), Is.EqualTo(RainOcclusion.Open), "không loang ra ngoài mái quá 1 ô");

            StringAssert.Contains("top - 0.15", File.ReadAllText(WetHlslPath), "dung sai mái che khớp RainOcclusion.Exposed");
        }

        [Test]
        public void Controller_SnapPushesPuddleGlobals_SetSurfaceWaterOverrides()
        {
            var root = Track(new GameObject("PuddleAtmo"));
            root.SetActive(false);
            var sun = root.AddComponent<Light>();
            sun.type = LightType.Directional;
            var camGo = Track(new GameObject("PuddleCam"));
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            var c = root.AddComponent<AtmosphereController>();
            var so = new SerializedObject(c);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("viewCamera").objectReferenceValue = cam;
            so.FindProperty("skyShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky/TenTidesSky.shader");
            so.ApplyModifiedProperties();
            root.SetActive(true);

            PuddleTier tier = PuddleMath.TierFor(GameSettings.Current.quality);
            c.Snap(0.42, "sunny", "temperate");
            Assert.That(c.Puddles.Fill, Is.EqualTo(0f));
            Assert.That(Shader.GetGlobalFloat(PuddleState.PuddleId), Is.EqualTo(0f));
            Assert.That(Shader.GetGlobalFloat(PuddleState.RippleId), Is.EqualTo(0f), "trời nắng: không gợn");

            c.Snap(0.42, "storm", "temperate");
            Assert.That(c.Puddles.Fill, Is.EqualTo(1f), "bão đặt thủ công: vũng đầy");
            Assert.That(Shader.GetGlobalFloat(PuddleState.PuddleId), Is.EqualTo(PuddleMath.PuddleGlobal(1f, tier)));
            Assert.That(Shader.GetGlobalFloat(PuddleState.RippleId), Is.EqualTo(PuddleMath.RippleStrength(1f, TenTides.RainGlass.RainGlassInputs.Indoor, tier)).Within(1e-5f));

            c.SetSurfaceWater(0.4f, 0.25f);
            Assert.That(c.Wetness, Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(c.Puddles.Fill, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(Shader.GetGlobalFloat(PuddleState.PuddleId), Is.EqualTo(PuddleMath.PuddleGlobal(0.25f, tier)).Within(1e-5f));
        }
    }
}
