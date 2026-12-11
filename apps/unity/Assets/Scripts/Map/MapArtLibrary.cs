using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Giữ tham chiếu tới vật liệu bề mặt và prefab đồ vật để chúng có mặt trong bản build
    /// (AssetDatabase chỉ chạy trong Editor). Khoá = tên asset (vd "concrete", "crate_military").
    /// </summary>
    [CreateAssetMenu(menuName = "Ten Tides/Map Art Library")]
    public class MapArtLibrary : ScriptableObject
    {
        public Material[] surfaces = Array.Empty<Material>();
        public GameObject[] props = Array.Empty<GameObject>();
        /// <summary>
        /// Vật liệu xuất hiện sau khi vào trận (lính, súng, hiệu ứng…) để MapPrewarm vẽ trên bàn mẫu khi màn tải còn che,
        /// tạo trước shader/PSO (wave-l perf-gfx). Điền bằng TenTides.EditorTools.Shots.PerfGfx.PrewarmLibrarySetup.Install.
        /// </summary>
        public Material[] prewarm = Array.Empty<Material>();

        public Dictionary<string, Material> SurfaceMap() => ByName(surfaces);
        public Dictionary<string, GameObject> PropMap() => ByName(props);

        private static Dictionary<string, T> ByName<T>(T[] items) where T : UnityEngine.Object
        {
            var map = new Dictionary<string, T>(StringComparer.Ordinal);
            if (items == null) return map;
            foreach (T item in items)
                if (item != null) map[item.name] = item;
            return map;
        }
    }
}
