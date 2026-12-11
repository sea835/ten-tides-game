using System.Collections.Generic;
using System.Linq;
using TenTides.Map;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Shots.PerfGfx
{
    /// <summary>
    /// Điền <see cref="MapArtLibrary.prewarm"/> (Settings/MapArtLibrary.asset) bằng vật liệu xuất hiện sau khi vào trận để
    /// MapPrewarm làm nóng khi màn tải còn che. Chạy: <c>unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.PerfGfx.PrewarmLibrarySetup.Install</c>.
    /// Bỏ vật liệu decal chiếu (vẽ qua DecalRendererFeature, không phải lưới thường) và vật liệu bản đồ (camera đã thấy khi quét).
    /// </summary>
    public static class PrewarmLibrarySetup
    {
        public const string LibraryPath = "Assets/Settings/MapArtLibrary.asset";

        /// <summary>Thư mục lấy vật liệu (không đệ quy vào thư mục con khác trong danh sách).</summary>
        public static readonly string[] Folders =
        {
            "Assets/Materials/Soldier",
            "Assets/Materials/Guns",
            "Assets/Materials/Fx",
            "Assets/Materials/Fx/Resources",
            "Assets/Materials/Vegetation",
            "Assets/Materials",
        };

        /// <summary>Danh sách vật liệu theo quy tắc trên, sắp theo đường dẫn (ổn định giữa các lần chạy).</summary>
        public static List<Material> Collect()
        {
            var paths = new SortedSet<string>();
            foreach (string folder in Folders)
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    string dir = System.IO.Path.GetDirectoryName(p)?.Replace('\\', '/');
                    if (dir != folder) continue;
                    paths.Add(p);
                }
            }
            return paths.Select(AssetDatabase.LoadAssetAtPath<Material>)
                .Where(m => m != null && m.shader != null && m.shader.isSupported && !Excluded(m.shader.name))
                .ToList();
        }

        /// <summary>
        /// Shader không vẽ được trên quad thường: cỏ GPU (đọc buffer instancing gián tiếp) và địa hình (đã được camera quét thấy).
        /// </summary>
        public static bool Excluded(string shaderName)
        {
            return shaderName.StartsWith("TenTides/Grass", System.StringComparison.Ordinal)
                || shaderName.Contains("Terrain");
        }

        public static void Install()
        {
            var lib = AssetDatabase.LoadAssetAtPath<MapArtLibrary>(LibraryPath);
            if (lib == null)
            {
                Debug.LogError("[PrewarmLibrarySetup] thiếu " + LibraryPath);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            List<Material> mats = Collect();
            lib.prewarm = mats.ToArray();
            EditorUtility.SetDirty(lib);
            // Chỉ lưu asset thư viện: SaveAssets() ghi lại cả các vật liệu bị URP đánh dấu bẩn khi nạp (ngoài vùng).
            AssetDatabase.SaveAssetIfDirty(lib);
            Debug.Log("[PrewarmLibrarySetup] " + mats.Count + " vật liệu: " + string.Join(", ", mats.Select(m => m.name)));
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
