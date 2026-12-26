using NUnit.Framework;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TenTides.Tests.EditMode.Perf
{
    public class PrewarmDrawsTests
    {
        [Test]
        public void DrawStage_CopiesHiddenPoolsOncePerMaterial()
        {
            var cam = new GameObject("cam");
            var pool = new GameObject("pool");
            var mat = new Material(ShaderLibrary.ResolveLit()) { enableInstancing = true };
            var decalMat = new Material(ShaderLibrary.Find(ShaderLibrary.DecalName));
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            MapPrewarm.DrawStage stage = null;
            try
            {
                MapPrewarm.DrawStage before = MapPrewarm.DrawStage.Build(cam.transform);
                int meshes = before.Meshes, instanced = before.Instanced, decals = before.Decals;
                Object.DestroyImmediate(before.Root);

                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("casing");
                    go.transform.SetParent(pool.transform);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    go.AddComponent<DecalProjector>().material = decalMat;
                    go.SetActive(false);
                }

                stage = MapPrewarm.DrawStage.Build(cam.transform);
                Assert.AreEqual(meshes + 1, stage.Meshes);
                Assert.AreEqual(instanced + 1, stage.Instanced);
                Assert.AreEqual(decals + 1, stage.Decals);
                Assert.AreSame(cam.transform, stage.Root.transform.parent);
            }
            finally
            {
                if (stage != null) Object.DestroyImmediate(stage.Root);
                Object.DestroyImmediate(cam);
                Object.DestroyImmediate(pool);
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(decalMat);
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
