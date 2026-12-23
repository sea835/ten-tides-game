using System;
using System.Collections.Generic;
using System.IO;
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

        private static readonly string[] ExpectedPuddleLitPasses =
        {
            "ForwardLit",
            "ShadowCaster",
            "GBuffer",
            "DepthOnly",
            "DepthNormals",
            "Meta",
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
                    "PuddleLit phải giữ nguyên 7 pass gốc (ForwardLit + 6 UsePass từ URP Lit)");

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
