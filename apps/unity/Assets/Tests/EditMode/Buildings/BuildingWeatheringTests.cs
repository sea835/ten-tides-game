using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Map;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Buildings
{
    /// <summary>
    /// Kiểm tra shader phong hoá khối nhà (TenTides/Surfaces/PuddleLit), vật liệu bề mặt (gạch/bê tông/gỗ/đá/vữa/mái),
    /// bản đồ độ cao đất và tính tương thích pass/keyword với URP Lit (Hygiene/FxBlack).
    /// </summary>
    public sealed class BuildingWeatheringTests
    {
        private const string PuddleLitShaderName = "TenTides/Surfaces/PuddleLit";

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

        private static readonly string[] BuildingMaterialKeys =
        {
            "brick",
            "concrete",
            "concrete_top",
            "plaster",
            "wood",
            "stone",
            "stone_top",
            "roof",
        };

        [Test]
        public void PuddleLitShader_ExposesAllWeatheringPropertiesWithReasonableDefaults()
        {
            Shader puddleLit = ShaderLibrary.Find(PuddleLitShaderName);
            Assert.IsNotNull(puddleLit, $"Shader '{PuddleLitShaderName}' phải có trong ShaderLibrary");
            Assert.IsTrue(puddleLit.isSupported, "Shader PuddleLit phải biên dịch thành công trên nền tảng hiện tại");

            foreach (string prop in WeatheringProperties)
            {
                int idx = puddleLit.FindPropertyIndex(prop);
                Assert.GreaterOrEqual(idx, 0, $"Thiếu thuộc tính '{prop}' trong {PuddleLitShaderName}");
                float def = puddleLit.GetPropertyDefaultFloatValue(idx);
                Assert.GreaterOrEqual(def, 0f, $"Giá trị mặc định của {prop} không được âm");
            }

            Assert.Greater(puddleLit.GetPropertyDefaultFloatValue(puddleLit.FindPropertyIndex("_TT_DirtStrength")), 0f);
            Assert.Greater(puddleLit.GetPropertyDefaultFloatValue(puddleLit.FindPropertyIndex("_TT_DirtHeight")), 0.25f);
            Assert.Greater(puddleLit.GetPropertyDefaultFloatValue(puddleLit.FindPropertyIndex("_TT_MacroStrength")), 0f);
            Assert.AreEqual(1f, puddleLit.GetPropertyDefaultFloatValue(puddleLit.FindPropertyIndex("_TT_PuddleAccept")), 1e-4f);
        }

        // UsePass trỏ vào pass bị cắt khỏi bản build (URP Lit: GBuffer, Meta; pass chỉ Editor dùng) làm bản build loại cả
        // SubShader và âm thầm rơi xuống FallBack. Editor không thấy lỗi này.
        [Test]
        public void Shaders_DoNotUsePassStrippedFromPlayer()
        {
            var stripped = new Regex("^\\s*UsePass\\s+\"[^\"]*(/GBuffer|/Meta|/SceneSelectionPass|/PICKING)\"", RegexOptions.Multiline);
            foreach (string path in Directory.GetFiles("Assets/Shaders", "*.shader", SearchOption.AllDirectories))
                Assert.IsFalse(stripped.IsMatch(File.ReadAllText(path)), path);
        }

        // Cây/cỏ cao dùng vật liệu tạo lúc chạy: thiếu vật liệu bật instancing trong project thì bản build cắt INSTANCING_ON
        // và RenderMeshInstanced không vẽ gì.
        [Test]
        public void VegetationInstancingVariants_AreKeptByAShippedMaterial()
        {
            var art = AssetDatabase.LoadAssetAtPath<VegetationArt>("Assets/Settings/VegetationArt.asset");
            Assert.IsNotNull(art);
            Assert.IsNotNull(art.instancingKeeper, "VegetationArt.instancingKeeper");
            Assert.AreSame(art.vegetationShader, art.instancingKeeper.shader);
            Assert.IsTrue(art.instancingKeeper.enableInstancing);
        }

        private static readonly string[] ExpectedPuddleLitPasses =
        {
            "ForwardLit",
            "ShadowCaster",
            "DepthOnly",
            "DepthNormals",
            "MotionVectors",
        };

        [Test]
        public void PuddleLitShader_KeepsExactUrpLitPassesAndKeywords()
        {
            Shader puddleLit = ShaderLibrary.Find(PuddleLitShaderName);
            Shader urpLit = ShaderLibrary.ResolveLit();
            Assert.IsNotNull(puddleLit);
            Assert.IsNotNull(urpLit);

            var puddleMat = new Material(puddleLit);
            var urpMat = new Material(urpLit);
            try
            {
                Assert.AreEqual(ExpectedPuddleLitPasses.Length, puddleMat.passCount,
                    "PuddleLit: ForwardLit + 4 pass chép từ URP Lit (chỉ pass còn trong bản build)");

                var urpPassNames = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < urpMat.passCount; i++)
                {
                    urpPassNames.Add(urpMat.GetPassName(i));
                }

                for (int i = 0; i < ExpectedPuddleLitPasses.Length; i++)
                {
                    string passName = puddleMat.GetPassName(i);
                    Assert.AreEqual(ExpectedPuddleLitPasses[i], passName, $"Pass thứ {i} của PuddleLit");
                    Assert.IsTrue(urpPassNames.Contains(passName), $"Pass '{passName}' phải tồn tại trong URP Lit");
                }
            }
            finally
            {
                Object.DestroyImmediate(puddleMat);
                Object.DestroyImmediate(urpMat);
            }

            var urpKeywords = new HashSet<string>(StringComparer.Ordinal);
            foreach (LocalKeyword kw in urpLit.keywordSpace.keywords) urpKeywords.Add(kw.name);

            foreach (LocalKeyword kw in puddleLit.keywordSpace.keywords)
            {
                Assert.IsTrue(urpKeywords.Contains(kw.name),
                    $"Không được thêm shader keyword '{kw.name}' ngoài bộ keyword chuẩn của URP Lit");
            }
        }

        [Test]
        public void PuddleLitShader_AllPassesShareInputSoSrpBatcherWorks()
        {
            string src = System.IO.File.ReadAllText("Assets/Shaders/Weather/TenTidesPuddleLit.shader");
            StringAssert.DoesNotContain("UsePass \"", src, "UsePass mang CBUFFER khác bố cục");
            Assert.AreEqual(ExpectedPuddleLitPasses.Length, Regex.Matches(src, "#include \"TenTidesPuddleInput.hlsl\"").Count);
            Assert.IsFalse(Regex.IsMatch(src, @"^\s*(half|float)\s+_TT_\w+;", RegexOptions.Multiline), "_TT_* phải ở trong UnityPerMaterial");
        }

        [Test]
        public void SurfaceMaterials_UsePuddleLitAndHaveDistinctWeatheringByMaterialType()
        {
            var dirtLevels = new Dictionary<string, float>(StringComparer.Ordinal);

            foreach (string key in BuildingMaterialKeys)
            {
                string path = $"Assets/Materials/Surfaces/{key}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(mat, $"Thiếu vật liệu '{path}'");
                Assert.IsNotNull(mat.shader);
                Assert.AreEqual(PuddleLitShaderName, mat.shader.name, $"{key}.mat phải dùng shader {PuddleLitShaderName}");
                Assert.IsNotNull(mat.GetTexture("_BaseMap"), $"{key}.mat không được mất texture _BaseMap");

                foreach (string prop in WeatheringProperties)
                {
                    Assert.IsTrue(mat.HasProperty(prop), $"{key}.mat thiếu thuộc tính {prop}");
                }

                dirtLevels[key] = mat.GetFloat("_TT_DirtStrength");
            }

            // Gạch, bê tông, gỗ, đá phải có mức bẩn khác nhau (không gộp chung một mức).
            var coreWallDirt = new HashSet<float>
            {
                dirtLevels["brick"],
                dirtLevels["concrete"],
                dirtLevels["wood"],
                dirtLevels["stone"],
            };
            Assert.AreEqual(4, coreWallDirt.Count, "Gạch, bê tông, gỗ, đá phải có _TT_DirtStrength khác nhau");

            // Bê tông/mặt sàn nhận vũng mưa; tường gạch/gỗ/đá/vữa/mái không đọng vũng road-style.
            Assert.AreEqual(1f, AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/concrete.mat").GetFloat("_TT_PuddleAccept"), 1e-4f);
            Assert.AreEqual(1f, AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/concrete_top.mat").GetFloat("_TT_PuddleAccept"), 1e-4f);
            Assert.AreEqual(1f, AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/stone_top.mat").GetFloat("_TT_PuddleAccept"), 1e-4f);
            Assert.AreEqual(0f, AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/brick.mat").GetFloat("_TT_PuddleAccept"), 1e-4f);
            Assert.AreEqual(0f, AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/wood.mat").GetFloat("_TT_PuddleAccept"), 1e-4f);
            Assert.AreEqual(0f, AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/roof.mat").GetFloat("_TT_PuddleAccept"), 1e-4f);

            // Mái có tham số phong hoá mái nổi bật hơn tường.
            float roofWeather = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/roof.mat").GetFloat("_TT_RoofWeather");
            float brickRoofWeather = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/brick.mat").GetFloat("_TT_RoofWeather");
            Assert.Greater(roofWeather, brickRoofWeather);
        }

        private static bool MatchesMaterialKey(string matName, string key)
        {
            if (string.IsNullOrEmpty(matName)) return false;
            string stripped = matName.StartsWith("Box_", StringComparison.OrdinalIgnoreCase)
                ? matName.Substring(4)
                : matName;
            if (string.Equals(stripped, key, StringComparison.OrdinalIgnoreCase)) return true;
            if (!stripped.StartsWith(key, StringComparison.OrdinalIgnoreCase)) return false;
            char next = stripped[key.Length];
            return next == ' ' || (next == '_' && stripped.Length > key.Length + 1 && stripped[key.Length + 1] == '#');
        }

        [Test]
        public void LoadedMaps_BindGroundHeightAndWeatheringMaterialsWithoutBloatingDrawCalls()
        {
            using (LoadedMap normandy = MapLoader.Load("normandy"))
            {
                Vector4 groundRect = Shader.GetGlobalVector("_TT_GroundRect");
                Texture groundTex = Shader.GetGlobalTexture("_TT_GroundHeight");
                Assert.Greater(groundRect.z, 0f, "MapLoader phải đẩy _TT_GroundRect hợp lệ cho bẩn chân tường");
                Assert.IsNotNull(groundTex, "MapLoader phải nướng _TT_GroundHeight từ địa hình");

                MeshRenderer[] renderers = normandy.BoxesRoot.GetComponentsInChildren<MeshRenderer>(true);
                Assert.Greater(renderers.Length, 0);

                var seenMats = new HashSet<Material>();
                bool sawStone = false;
                bool sawStoneTop = false;
                bool sawRoof = false;
                foreach (MeshRenderer mr in renderers)
                {
                    foreach (Material m in mr.sharedMaterials)
                    {
                        if (m == null || !seenMats.Add(m)) continue;
                        if (MatchesMaterialKey(m.name, "stone"))
                        {
                            sawStone = true;
                            Assert.AreEqual(PuddleLitShaderName, m.shader.name);
                            Assert.Greater(m.GetFloat("_TT_DirtStrength"), 0.5f);
                        }
                        else if (MatchesMaterialKey(m.name, "stone_top"))
                        {
                            sawStoneTop = true;
                            Assert.AreEqual(PuddleLitShaderName, m.shader.name);
                            Assert.AreEqual(1f, m.GetFloat("_TT_PuddleAccept"), 1e-4f);
                        }
                        else if (MatchesMaterialKey(m.name, "roof"))
                        {
                            sawRoof = true;
                            Assert.AreEqual(PuddleLitShaderName, m.shader.name);
                            Assert.Greater(m.GetFloat("_TT_RoofWeather"), 0.5f);
                        }
                    }
                }

                Assert.IsTrue(sawStone, "Bản đồ Normandy phải dùng vật liệu đá phong hoá");
                Assert.IsTrue(sawStoneTop, "Bản đồ Normandy phải dùng vật liệu stone_top cho mặt trên đá");
                Assert.IsTrue(sawRoof, "Bản đồ Normandy phải dùng vật liệu mái phong hoá");
            }
        }

        [Test]
        public void LoadedMaps_WithUrpLitBoxMaterials_UpgradeToPuddleLitWithWeatheringProfiles()
        {
            Shader urpLit = ShaderLibrary.ResolveLit();
            Assert.IsNotNull(urpLit);

            var boxMats = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (string key in BuildingMaterialKeys)
            {
                boxMats[key] = new Material(urpLit) { name = key };
            }

            try
            {
                var options = new MapVisualOptions { BoxMaterials = boxMats };
                using (LoadedMap normandy = MapLoader.Load("normandy", 1u, options))
                {
                    bool sawStone = false;
                    bool sawRoof = false;
                    foreach (MeshRenderer mr in normandy.BoxesRoot.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        foreach (Material m in mr.sharedMaterials)
                        {
                            if (m == null) continue;
                            if (MatchesMaterialKey(m.name, "stone"))
                            {
                                sawStone = true;
                                Assert.AreEqual(PuddleLitShaderName, m.shader.name);
                                Assert.Greater(m.GetFloat("_TT_DirtStrength"), 0.5f);
                            }
                            else if (MatchesMaterialKey(m.name, "roof"))
                            {
                                sawRoof = true;
                                Assert.AreEqual(PuddleLitShaderName, m.shader.name);
                                Assert.Greater(m.GetFloat("_TT_RoofWeather"), 0.5f);
                            }
                        }
                    }

                    Assert.IsTrue(sawStone);
                    Assert.IsTrue(sawRoof);
                }

                foreach (Material orig in boxMats.Values)
                {
                    Assert.AreEqual(urpLit.name, orig.shader.name, "Không được sửa trực tiếp asset/material nguồn trong BoxMaterials");
                }
            }
            finally
            {
                foreach (Material m in boxMats.Values) Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void LoadedMaps_WithExplicitBoxShader_PreservesCustomShaderPath()
        {
            Shader urpLit = ShaderLibrary.ResolveLit();
            Assert.IsNotNull(urpLit);

            var options = new MapVisualOptions { BoxShader = urpLit };
            using (LoadedMap normandy = MapLoader.Load("normandy", 1u, options))
            {
                MeshRenderer[] renderers = normandy.BoxesRoot.GetComponentsInChildren<MeshRenderer>(true);
                Assert.Greater(renderers.Length, 0);
                foreach (MeshRenderer mr in renderers)
                {
                    foreach (Material m in mr.sharedMaterials)
                    {
                        if (m == null) continue;
                        Assert.AreEqual(urpLit.name, m.shader.name);
                    }
                }
            }
        }

        [Test]
        public void BoxChunkMesh_CarriesFaceMetresAndWeatherKindForEdgeWear()
        {
            var boxes = new[] { new BoxPlacement { y = 1f, w = 4f, h = 2f, d = 1f, mat = "metal", solid = true } };
            var subs = new List<(string mat, string tint)>();
            Mesh mesh = MapLoader.BuildBoxChunkMesh("test", Vector3.zero, boxes, new List<int> { 0 }, null, subs);
            try
            {
                var edges = new List<Vector4>();
                var kinds = new List<Vector2>();
                mesh.GetUVs(3, edges);
                mesh.GetUVs(4, kinds);
                Assert.AreEqual(24, edges.Count);
                // Mặt +Z (đỉnh 8..11): rộng 4 m, cao 2 m, toạ độ chạy từ 0 tới đúng cỡ mặt.
                float maxU = 0f, maxV = 0f;
                for (int i = 8; i < 12; i++)
                {
                    Assert.AreEqual(4f, edges[i].z, 1e-4f);
                    Assert.AreEqual(2f, edges[i].w, 1e-4f);
                    maxU = Mathf.Max(maxU, edges[i].x);
                    maxV = Mathf.Max(maxV, edges[i].y);
                }
                Assert.AreEqual(4f, maxU, 1e-4f);
                Assert.AreEqual(2f, maxV, 1e-4f);
                Assert.AreEqual(MapLoader.WeatherKind("metal"), kinds[8].x, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }

            string hlsl = File.ReadAllText(Path.Combine(Application.dataPath, "Shaders/Weather/TenTidesWet.hlsl"));
            StringAssert.Contains($"#define TT_KIND_METAL {MapLoader.WeatherKind("metal")}.0", hlsl);
            StringAssert.Contains($"#define TT_KIND_PLASTER {MapLoader.WeatherKind("plaster")}.0", hlsl);
        }

        // Tường đen ở sân bay: tôn dùng URP Lit với metallic ~0,9 từ mặt nạ và albedo vân ~0,07.
        [TestCase("metal")]
        [TestCase("container")]
        [TestCase("hull")]
        [TestCase("fence")]
        public void PaintedMetalBoxMaterials_AreNotBareMetal(string key)
        {
            Material mat = MapLoader.GetSharedBoxMaterial(key, ShaderLibrary.ResolveLit(), null, null);
            try
            {
                Assert.AreEqual(PuddleLitShaderName, mat.shader.name, "phải đi qua shader chặn metallic");
                Assert.AreEqual(7, MapLoader.WeatherKind(key));
                string hlsl = File.ReadAllText(Path.Combine(Application.dataPath, "Shaders/Weather/TenTidesWet.hlsl"));
                Match max = Regex.Match(hlsl, @"#define TT_PAINTED_METALLIC_MAX ([0-9.]+)");
                Assert.LessOrEqual(float.Parse(max.Groups[1].Value, CultureInfo.InvariantCulture), 0.2f);

                var tex = mat.GetTexture("_BaseMap") as Texture2D;
                if (key != "metal" && key != "container") return;
                var img = new Texture2D(2, 2);
                img.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(tex)));
                double sum = 0;
                Color32[] px = img.GetPixels32();
                foreach (Color32 p in px) sum += ((Color)p).linear.g;
                Object.DestroyImmediate(img);
                float albedo = (float)(sum / px.Length) * mat.GetColor("_BaseColor").linear.g;
                Assert.That(albedo, Is.InRange(0.15f, 0.5f), "albedo tôn sơn phải đủ sáng dưới nắng");
            }
            finally
            {
                if (mat != null && !AssetDatabase.Contains(mat)) Object.DestroyImmediate(mat);
            }
        }

        [Test]
        public void PuddleLitShader_CompilesWithBoxPass()
        {
            Assert.IsFalse(ShaderUtil.ShaderHasError(ShaderLibrary.Find(PuddleLitShaderName)));
        }

        [Test]
        public void WetHlsl_PreservesPuddleConstantsAndDefinesWeatheringFunction()
        {
            string wetPath = Path.Combine(Application.dataPath, "Shaders/Weather/TenTidesWet.hlsl");
            Assert.IsTrue(File.Exists(wetPath));
            string src = File.ReadAllText(wetPath);

            StringAssert.Contains("TT_ApplyBuildingWeathering", src);
            StringAssert.Contains("TT_PUDDLE_NORMAL_MIN", src);
            StringAssert.Contains("TT_WET_SMOOTH_MAX", src);
        }
    }
}
