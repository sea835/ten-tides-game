using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Tests.EditMode.Grass
{
    /// <summary>Asset mất liên kết script (m_Script fileID 0) thì cảnh nạp ra null và cây mất vân trong Play/bản build.</summary>
    public class VegetationArtTests
    {
        [Test]
        public void VegetationArtAsset_LoadsWithAllTextures()
        {
            var art = AssetDatabase.LoadAssetAtPath<VegetationArt>("Assets/Settings/VegetationArt.asset");
            Assert.IsNotNull(art, "VegetationArt.asset không nạp được kiểu VegetationArt");
            Assert.IsNotNull(art.vegetationShader);
            Assert.IsNotNull(art.barkAlbedo);
            Assert.IsNotNull(art.barkNormal);
            Assert.IsNotNull(art.barkArm);
            Assert.IsNotNull(art.leafAtlas);
            Assert.IsNotNull(art.leafNormal);
            Assert.IsNotNull(art.palmFrond);
            Assert.IsNotNull(art.tallGrassAtlas);
        }

        // Vật opaque (cây, cỏ) không có pass DepthOnly/DepthNormals thì không vào _CameraDepthTexture: sương tô bầu trời lên tán (fog-depth).
        [TestCase("TenTides/Vegetation/Instanced")]
        [TestCase("TenTides/Grass/Blades")]
        public void OpaqueVegetationShader_HasDepthOnlyAndDepthNormalsPasses(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader, $"Thiếu shader {shaderName}");
            var lightModes = new List<string>();
            for (int i = 0; i < shader.passCount; i++)
            {
                lightModes.Add(shader.FindPassTagValue(i, new ShaderTagId("LightMode")).name);
            }
            // Unity đổi tag LightMode thành chữ hoa ở một số pass (SHADOWCASTER), nên so không phân biệt hoa thường.
            Assert.IsTrue(lightModes.Exists(m => string.Equals(m, "DepthOnly", System.StringComparison.OrdinalIgnoreCase)),
                $"{shaderName} thiếu pass DepthOnly (có: {string.Join(", ", lightModes)})");
            Assert.IsTrue(lightModes.Exists(m => string.Equals(m, "DepthNormals", System.StringComparison.OrdinalIgnoreCase)),
                $"{shaderName} thiếu pass DepthNormals (có: {string.Join(", ", lightModes)})");
        }

        [Test]
        public void BroadCanopy_HasOutwardNormalsAndBoundedLodTriangles()
        {
            Mesh canopy = VegetationMeshes.BroadCanopy();
            Mesh lod = VegetationMeshes.BroadCanopyLod();
            Mesh core = VegetationMeshes.BroadCanopyCore();
            try
            {
                int canopyTris = canopy.triangles.Length / 3;
                int lodTris = lod.triangles.Length / 3;
                int coreTris = core.triangles.Length / 3;

                Assert.Greater(canopyTris, 280, "tán lá dày hơn bản cũ (280 tris)");
                Assert.LessOrEqual(canopyTris, 400, "không tăng quá nhiều tam giác trên mỗi cây");
                Assert.Less(lodTris, canopyTris / 2, "LOD tán xa phải giảm đáng kể tam giác");
                Assert.AreEqual(400, coreTris);

                Vector3[] norms = canopy.normals;
                Vector3[] verts = canopy.vertices;
                Assert.AreEqual(verts.Length, norms.Length);
                int outwardCount = 0;
                for (int i = 0; i < verts.Length; i++)
                {
                    if (Vector3.Dot(norms[i], verts[i].normalized) > 0.2f || norms[i].y > 0.2f)
                    {
                        outwardCount++;
                    }
                }
                Assert.Greater(outwardCount, verts.Length * 8 / 10, "phần lớn pháp tuyến thẻ lá hướng ra ngoài tán / lên trên");
            }
            finally
            {
                Object.DestroyImmediate(canopy);
                Object.DestroyImmediate(lod);
                Object.DestroyImmediate(core);
            }
        }

        [Test]
        public void BiomeLeafColours_StayReadableAndDistinct()
        {
            Color temperate = MapVegetation.LeafColour("temperate");
            Color desert = MapVegetation.LeafColour("desert");
            Color snow = MapVegetation.LeafColour("snow");
            Color mud = MapVegetation.LeafColour("mud");

            Assert.Greater(temperate.g, 0.45f, "lá vùng ôn đới không quá tối đen");
            Assert.Greater(snow.grayscale, temperate.grayscale, "lá vùng tuyết sáng hơn");
            Assert.Greater(desert.r, temperate.r * 0.9f);
            Assert.AreNotEqual(mud, temperate);
        }
    }
}
