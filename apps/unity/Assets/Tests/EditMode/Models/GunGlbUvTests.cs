using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Models
{
    /// <summary>
    /// Ba GLB súng có texture (akm, p92, ống x4) từng có UV ngược chiều V nên vân gỗ phủ lên thân thép.
    /// Đã lật V (18/12). Kiểm bằng băng đạn AK: vùng gỗ/bakelite của nó nằm ở nửa trên atlas theo toạ độ Unity.
    /// </summary>
    public sealed class GunGlbUvTests
    {
        [Test]
        public void AkmMagazine_SamplesUpperHalfOfAtlas_UvNotFlipped()
        {
            Mesh mag = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Guns/gun_akm.glb"))
                if (o is Mesh m && m.name == "mag") mag = m;
            Assert.IsNotNull(mag, "gun_akm.glb không có mesh 'mag'");
            float min = float.MaxValue, max = float.MinValue;
            foreach (Vector2 uv in mag.uv) { min = Mathf.Min(min, uv.y); max = Mathf.Max(max, uv.y); }
            Assert.Greater(min, 0.5f, "UV băng đạn AK bị lật V (min v=" + min + ", max v=" + max + ")");
        }
    }
}
