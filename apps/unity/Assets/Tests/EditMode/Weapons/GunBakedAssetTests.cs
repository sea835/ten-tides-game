using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>Sáu khẩu W26 và SCAR (W28): có "mag"/"action", có normal + mặt nạ, dưới ngân sách tam giác và tệp, hộp bao khớp manifest.</summary>
    public sealed class GunBakedAssetTests
    {
        [TestCase("m416")]
        [TestCase("akm")]
        [TestCase("ump45")]
        [TestCase("sks")]
        [TestCase("awm")]
        [TestCase("p92")]
        [TestCase("scar")]
        public void Gun_HasParts_Maps_Budget_AndManifestBounds(string id)
        {
            string path = $"Assets/Models/Guns/gun_{id}.glb";
            Assert.Less(new FileInfo(path).Length, 4 * 1024 * 1024, "tệp GLB quá 4 MB");
            GameObject gun = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            try
            {
                var names = new List<string>();
                foreach (Transform t in gun.GetComponentsInChildren<Transform>(true)) names.Add(t.name);
                CollectionAssert.Contains(names, "mag");
                CollectionAssert.Contains(names, "action");

                int tris = 0;
                var min = Vector3.positiveInfinity;
                var max = Vector3.negativeInfinity;
                foreach (MeshFilter mf in gun.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh mesh = mf.sharedMesh;
                    tris += mesh.triangles.Length / 3;
                    Assert.AreEqual(mesh.vertexCount, mesh.uv.Length, mf.name + ": thiếu UV");
                    foreach (Vector3 v in mesh.vertices)
                    {
                        Vector3 p = mf.transform.localToWorldMatrix.MultiplyPoint3x4(v);
                        min = Vector3.Min(min, p);
                        max = Vector3.Max(max, p);
                    }
                }
                Assert.Less(tris, 25000);

                // Manifest ở toạ độ glTF: đảo X sang Unity.
                JToken b = JObject.Parse(File.ReadAllText("Assets/Models/Guns/manifest.json"))["models"]["gun_" + id]["bounds"];
                var wantMin = new Vector3(-(float)b[1][0], (float)b[0][1], (float)b[0][2]);
                var wantMax = new Vector3(-(float)b[0][0], (float)b[1][1], (float)b[1][2]);
                for (int i = 0; i < 3; i++)
                {
                    Assert.AreEqual(wantMin[i], min[i], 0.002f, "min trục " + i);
                    Assert.AreEqual(wantMax[i], max[i], 0.002f, "max trục " + i);
                }

                GunSpecs.ApplyBakedMaterial(gun.transform, id);
                Material baked = Resources.Load<Material>("GunMats/gun_" + id);
                if (id == "akm" || id == "p92")
                {
                    Assert.IsNull(baked); // ảnh nằm trong GLB (vật liệu glTFast)
                    foreach (Renderer r in gun.GetComponentsInChildren<Renderer>(true))
                        Assert.IsNotNull(r.sharedMaterial.GetTexture("normalTexture"), r.name + ": thiếu normal");
                    return;
                }
                Assert.IsNotNull(baked);
                foreach (string slot in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
                    Assert.IsNotNull(baked.GetTexture(slot), slot);
                var normal = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(baked.GetTexture("_BumpMap")));
                Assert.AreEqual(TextureImporterType.NormalMap, normal.textureType);
                Assert.AreEqual(2048, baked.GetTexture("_BaseMap").width);
                foreach (Renderer r in gun.GetComponentsInChildren<Renderer>(true))
                    if (r.name != "dot") foreach (Material m in r.sharedMaterials) Assert.AreSame(baked, m, r.name);
            }
            finally { Object.DestroyImmediate(gun); }
        }
    }
}
