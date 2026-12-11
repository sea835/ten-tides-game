using UnityEngine;

namespace TenTides.TerrainView
{
    /// <summary>
    /// Vân địa hình nào đọng vũng nước khi mưa (B-VIS-4) và biến toàn cục cho shader TenTides/Terrain/SnowLit:
    /// _TT_TerrainRect (gốc xz của Terrain, 1/kích thước xz) để shader tra splat theo toạ độ thế giới, _TT_TerrainPuddle
    /// (mức nhận vũng của 4 kênh splat). Cỏ, lá mục, tuyết không đọng vũng; đường mòn, bùn, sỏi đọng nhiều; cát thấm nước
    /// và đá (thường dốc) đọng ít. Chưa đặt (z ≤ 0) thì shader coi mọi vân đều nhận vũng.
    /// </summary>
    public static class TerrainPuddleLayers
    {
        public static readonly int RectId = Shader.PropertyToID("_TT_TerrainRect");
        public static readonly int AcceptId = Shader.PropertyToID("_TT_TerrainPuddle");

        /// <summary>Mức nhận vũng 0–1 của một vân (mã tệp TerrainLayer, vd "terrain_path").</summary>
        public static float Acceptance(string layerId)
        {
            switch (layerId)
            {
                case "terrain_path":
                case "terrain_mud":
                case "terrain_mud_rocks":
                case "terrain_dirt":
                case "terrain_gravel":
                case "terrain_burned":
                case "terrain_forest_floor":
                case "terrain_forest_ground":
                    return 1f;
                case "terrain_mud_leaves":
                    return 0.7f;
                case "terrain_rock":
                case "terrain_dry_rocks":
                case "terrain_sandstone":
                    return 0.6f;
                case "terrain_sand":
                    return 0.35f;
                // Cỏ, đồng cỏ, lá rụng, tuyết: không đọng vũng.
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Vector mức nhận theo KÊNH splat thật: slots theo TerrainBiomeSets (có thể có null), channelOf[k] là kênh của
        /// slot k sau khi bỏ slot null (−1 = không dùng).
        /// </summary>
        public static Vector4 Vector(string[] slots, int[] channelOf)
        {
            var v = Vector4.zero;
            if (slots == null || channelOf == null) return v;
            for (int k = 0; k < slots.Length && k < channelOf.Length; k++)
            {
                int ch = channelOf[k];
                if (ch < 0 || ch > 3 || slots[k] == null) continue;
                v[ch] = Acceptance(slots[k]);
            }
            return v;
        }

        /// <summary>Đẩy hình chữ nhật Terrain và mức nhận của từng kênh.</summary>
        public static void Push(Terrain terrain, Vector4 accept)
        {
            if (terrain == null || terrain.terrainData == null)
            {
                Clear();
                return;
            }
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            Shader.SetGlobalVector(RectId, new Vector4(origin.x, origin.z, 1f / Mathf.Max(size.x, 1e-3f), 1f / Mathf.Max(size.z, 1e-3f)));
            Shader.SetGlobalVector(AcceptId, accept);
        }

        /// <summary>Bỏ thông tin splat: shader coi mọi điểm địa hình đều nhận vũng.</summary>
        public static void Clear()
        {
            Shader.SetGlobalVector(RectId, Vector4.zero);
            Shader.SetGlobalVector(AcceptId, Vector4.one);
        }
    }
}
