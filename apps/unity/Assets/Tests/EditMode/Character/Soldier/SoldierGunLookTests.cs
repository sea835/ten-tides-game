using NUnit.Framework;
using TenTides.Character;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>Súng trên lính: không còn vật liệu giữ chỗ "gear:*" (xám 0,8 → trắng bệch) và mọi mesh có UV.</summary>
    public sealed class SoldierGunLookTests
    {
        [TestCase("m416")]
        [TestCase("scar")]
        [TestCase("sks")]
        public void Apply_ReplacesPlaceholderMaterials_AndAddsUv(string id)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Guns/gun_{id}.glb");
            Assert.IsNotNull(prefab, id);
            GameObject gun = Object.Instantiate(prefab);
            try
            {
                SoldierGunLook.Apply(gun);
                foreach (Renderer r in gun.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (Material m in r.sharedMaterials)
                        Assert.IsFalse(m != null && m.name.StartsWith("gear:"), $"{id}/{r.name}: còn {m?.name}");
                    if (r.TryGetComponent(out MeshFilter mf))
                        Assert.AreEqual(mf.sharedMesh.vertexCount, mf.sharedMesh.uv.Length, $"{id}/{r.name}: thiếu UV");
                }
            }
            finally { Object.DestroyImmediate(gun); }
        }
    }
}
