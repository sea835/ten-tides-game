using TenTides.Map;
using UnityEngine;

namespace TenTides.Audio.Footsteps
{
    /// <summary>
    /// Đọc bề mặt dưới chân từ bản đồ đang nạp (Map/RoomMapLoader). Thứ tự: nước nông, rồi khối công trình ngay dưới chân
    /// (BoxColliderRef → <c>BoxPlacement.mat</c>), rồi vân trội nhất của địa hình (splatmap do TerrainTexturer ghi).
    /// Một tia xuống ngắn mỗi bước; chỉ tính collider của bản đồ nên thân lính, đạn, xe không đánh lừa được.
    /// </summary>
    public sealed class FootstepSurfaceProbe
    {
        /// <summary>Tia bắt đầu cao hơn chân chừng này (m), phòng chân hơi lún vào mặt.</summary>
        public const float RayUp = 0.5f;
        /// <summary>Tia dài tới chừng này (m) kể từ điểm bắt đầu.</summary>
        public const float RayLength = 1.6f;

        private static FootstepSurfaceProbe _shared;

        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private readonly float[] _weights = new float[8];
        private RoomMapLoader _loader;

        /// <summary>Lần <c>Sample</c> gần nhất trúng khối công trình (hộp/nhà/bao cát), không phải địa hình: khi đó không có độ lầy.</summary>
        public bool LastHitBox { get; private set; }

        /// <summary>Bộ dò dùng chung cho cả game (một tia mỗi bước, không cấp phát).</summary>
        public static FootstepSurfaceProbe Shared => _shared ??= new FootstepSurfaceProbe();

        /// <summary>Bề mặt tại chân <paramref name="feet"/> của bản đồ đang nạp trong cảnh; không có bản đồ thì cỏ.</summary>
        public FootstepSurface Sample(Vector3 feet)
        {
            if (_loader == null) _loader = Object.FindFirstObjectByType<RoomMapLoader>();
            return Sample(_loader != null ? _loader.CurrentMap : null, feet);
        }

        /// <summary>Bề mặt tại chân <paramref name="feet"/> của bản đồ <paramref name="map"/> (null: cỏ).</summary>
        public FootstepSurface Sample(LoadedMap map, Vector3 feet)
        {
            LastHitBox = false;
            if (map == null || map.Meta == null) return FootstepSurface.Grass;

            if (FootstepSurfaces.IsWading(feet.y, map.Meta.seaLevel)) return FootstepSurface.Water;

            int n = Physics.RaycastNonAlloc(
                feet + Vector3.up * RayUp, Vector3.down, _hits, RayLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            int boxIndex = -1;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = _hits[i];
                if (h.distance >= best || h.collider == null) continue;
                if (map.TryGetBoxIndex(h.collider, out int idx))
                {
                    best = h.distance;
                    boxIndex = idx;
                }
                else if (h.collider is TerrainCollider)
                {
                    best = h.distance;
                    boxIndex = -1;
                }
            }

            if (boxIndex >= 0)
            {
                BoxPlacement[] boxes = map.Placements != null ? map.Placements.boxes : null;
                if (boxes != null && boxIndex < boxes.Length && boxes[boxIndex] != null)
                {
                    LastHitBox = true;
                    return FootstepSurfaces.FromBoxMat(boxes[boxIndex].mat, boxes[boxIndex].deck);
                }
            }

            return SampleTerrain(map, feet);
        }

        /// <summary>Vân trội nhất của địa hình tại điểm (x, z) của <paramref name="feet"/>.</summary>
        public FootstepSurface SampleTerrain(LoadedMap map, Vector3 feet)
        {
            string biome = map.Meta.biome;
            TerrainData td = map.TerrainData;
            Terrain terrain = map.Terrain;
            if (td == null || terrain == null) return FootstepSurfaces.DefaultForBiome(biome);

            int layers = td.alphamapLayers;
            if (layers <= 1 || layers > _weights.Length) return FootstepSurfaces.DefaultForBiome(biome);

            Vector3 tp = terrain.transform.position;
            int res = td.alphamapResolution;
            float u = Mathf.Clamp01((feet.x - tp.x) / td.size.x);
            float v = Mathf.Clamp01((feet.z - tp.z) / td.size.z);
            int ix = Mathf.Clamp(Mathf.RoundToInt(u * (res - 1)), 0, res - 1);
            int iz = Mathf.Clamp(Mathf.RoundToInt(v * (res - 1)), 0, res - 1);
            float[,,] a = td.GetAlphamaps(ix, iz, 1, 1);
            for (int k = 0; k < layers; k++) _weights[k] = a[0, 0, k];
            return FootstepSurfaces.FromSplatWeights(biome, _weights, layers);
        }
    }
}
