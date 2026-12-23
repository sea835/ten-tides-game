using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.Surfaces
{
    /// <summary>Vật liệu vân, thiết lập nhập khẩu và submesh của bản đồ nạp thật.</summary>
    public class SurfaceMaterialTests
    {
        // Mọi BoxMat của packages/content/src/battle.ts, cộng mặt ngửa riêng của bê tông và đá.
        private static readonly string[] BoxMats =
        {
            "concrete", "plaster", "brick", "metal", "container", "wood", "stone", "sandbag",
            "road", "hull", "rust", "sign", "fence", "roof", "concrete_top", "stone_top",
        };

        private static readonly string[] Textured =
        {
            "concrete", "concrete_top", "plaster", "brick", "metal", "container", "wood", "stone",
            "stone_top", "sandbag", "road", "hull", "rust", "roof",
        };

        private static Material Load(string key) =>
            AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Surfaces/{key}.mat");

        [Test]
        public void Sandbag_LooksLikeBurlap_NotBlueLinen()
        {
            // Vân rough_linen là vải lanh xanh nhạt (TB ≈ 145,171,205): màu nền phải kéo về tông bao tải đất.
            Material mat = Load("sandbag");
            Texture tex = mat.GetTexture("_BaseMap");
            var img = new Texture2D(2, 2);
            Assert.IsTrue(img.LoadImage(System.IO.File.ReadAllBytes(AssetDatabase.GetAssetPath(tex))));
            Color32[] px = img.GetPixels32();
            double r = 0, g = 0, b = 0;
            int n = 0;
            for (int i = 0; i < px.Length; i += 97, n++) { r += px[i].r; g += px[i].g; b += px[i].b; }
            Object.DestroyImmediate(img);
            Color c = mat.GetColor("_BaseColor");
            var mean = new Vector3((float)(r / n / 255.0) * c.r, (float)(g / n / 255.0) * c.g, (float)(b / n / 255.0) * c.b);
            Assert.That(mean.x, Is.GreaterThan(mean.z * 1.3f), $"bao cát phải ngả nâu vàng, đang {mean}");
            Assert.That(mean.x, Is.InRange(0.35f, 0.7f), $"độ sáng bao tải hợp lý, đang {mean}");
        }

        [TestCaseSource(nameof(BoxMats))]
        public void EveryBoxMatHasUrpLitSurfaceMaterial(string key)
        {
            Material mat = Load(key);
            Assert.IsNotNull(mat, key);
            Assert.That(mat.shader.name,
                Is.EqualTo("Universal Render Pipeline/Lit").Or.EqualTo("TenTides/Surfaces/PuddleLit"),
                key);
            Assert.IsTrue(mat.enableInstancing, key);
        }

        [TestCaseSource(nameof(Textured))]
        public void TexturedMaterialHasFullMapSet(string key)
        {
            Material mat = Load(key);
            Assert.IsNotNull(mat.GetTexture("_BaseMap"), $"{key} BaseMap");
            Assert.IsNotNull(mat.GetTexture("_BumpMap"), $"{key} BumpMap");
            Assert.IsNotNull(mat.GetTexture("_MetallicGlossMap"), $"{key} MetallicGlossMap");
            Assert.IsNotNull(mat.GetTexture("_OcclusionMap"), $"{key} OcclusionMap");
            Assert.IsNotNull(mat.GetTexture("_DetailAlbedoMap"), $"{key} DetailAlbedoMap");
            Assert.IsTrue(mat.IsKeywordEnabled("_NORMALMAP"), key);
            Assert.IsTrue(mat.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), key);
            Assert.IsTrue(mat.IsKeywordEnabled("_OCCLUSIONMAP"), key);
            Assert.IsTrue(mat.IsKeywordEnabled("_DETAIL_MULX2"), key);
        }

        [TestCase("Assets/Textures/Surfaces/red_brick/red_brick_diff.jpg", true)]
        [TestCase("Assets/Textures/Surfaces/red_brick/red_brick_mask.png", false)]
        [TestCase("Assets/Textures/Surfaces/detail/detail_noise.png", false)]
        public void ImportSettings_DiffIsSrgb_MaskAndDetailAreLinear(string path, bool srgb)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.IsNotNull(imp, path);
            Assert.AreEqual(srgb, imp.sRGBTexture, path);
            Assert.AreEqual(2048, imp.maxTextureSize, path);
            Assert.AreEqual(8, imp.anisoLevel, path);
            Assert.IsTrue(imp.mipmapEnabled, path);
        }

        [Test]
        public void ImportSettings_NormalIsNormalMap()
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath("Assets/Textures/Surfaces/red_brick/red_brick_nor_gl.png");
            Assert.IsNotNull(imp);
            Assert.AreEqual(TextureImporterType.NormalMap, imp.textureType);
        }

        [Test]
        public void LoadedFrontier_CollidersUnchanged_AndEachRendererHasOneMaterialPerSubmesh()
        {
            using (LoadedMap loaded = MapLoader.Load("frontier"))
            {
                BoxPlacement[] boxes = loaded.Placements.boxes;
                for (int i = 0; i < boxes.Length; i++)
                {
                    BoxPlacement b = boxes[i];
                    BoxCollider bc = loaded.GetBoxCollider(i);
                    Assert.IsNotNull(bc, $"collider {i}");
                    Assert.That(Vector3.Distance(bc.size, new Vector3(b.w, b.h, b.d)), Is.LessThan(1e-4f), $"size {i}");
                    Assert.That(Vector3.Distance(bc.transform.localPosition, new Vector3(-b.x, b.y, b.z)), Is.LessThan(1e-3f), $"pos {i}");
                }

                int multi = 0;
                foreach (MeshRenderer mr in loaded.BoxesRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    Assert.AreEqual(mf.sharedMesh.subMeshCount, mr.sharedMaterials.Length, mr.name);
                    foreach (Material m in mr.sharedMaterials) Assert.IsNotNull(m, mr.name);
                    if (mr.sharedMaterials.Length > 1) multi++;
                }
                Assert.Greater(multi, 0, "frontier phải có chunk nhiều submesh (vân mặt ngửa / tint)");
            }
        }
    }
}
