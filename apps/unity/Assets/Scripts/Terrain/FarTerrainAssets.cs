using System.Collections.Generic;
using UnityEngine;

namespace TenTides.TerrainView
{
    /// <summary>Huỷ lưới, vật liệu và ảnh trộn của vành xa cùng lúc với bản đồ.</summary>
    [ExecuteAlways]
    public sealed class FarTerrainAssets : MonoBehaviour
    {
        public readonly List<Object> Items = new List<Object>();
        internal TenTides.Core.MapGen.ITerrain Ground;

        private void OnDestroy()
        {
            foreach (Object o in Items)
            {
                if (Application.isPlaying) Destroy(o);
                else DestroyImmediate(o);
            }
            Items.Clear();
            FarTerrain.Forget(Ground);
        }
    }
}
