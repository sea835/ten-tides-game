using System;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.TerrainView;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>Bề mặt dưới bánh xe, quyết định loại bụi và vết xích.</summary>
    public enum VehicleSurface
    {
        Sand = 0,
        Dirt = 1,
        Grass = 2,
        Mud = 3,
        Snow = 4,
        Rock = 5,
        Water = 6,
    }

    /// <summary>Thông số bụi/bắn nước cho một bề mặt.</summary>
    public readonly struct DustProfile
    {
        public readonly Color Color;
        /// <summary>Cỡ hạt trung bình (m).</summary>
        public readonly float Size;
        /// <summary>Hệ số lượng hạt so với bụi đất (0 = không bụi).</summary>
        public readonly float Amount;
        /// <summary>Tốc độ bốc lên (m/s).</summary>
        public readonly float Rise;
        public readonly float LifeMin;
        public readonly float LifeMax;

        public DustProfile(Color color, float size, float amount, float rise, float lifeMin, float lifeMax)
        {
            Color = color;
            Size = size;
            Amount = amount;
            Rise = rise;
            LifeMin = lifeMin;
            LifeMax = lifeMax;
        }
    }

    /// <summary>
    /// Chọn bụi bánh theo bề mặt. Bề mặt lấy từ lớp trội trên splatmap của terrain (cùng luật TerrainSplatRules/TerrainBiomeSets
    /// đã trộn cát, cỏ, đá, đất theo cảnh quan); nước thì bắn nước thay cho bụi.
    /// </summary>
    public static class VehicleSurfaceLogic
    {
        /// <summary>Độ cao đất (m, hệ web) dưới mức này là ngập nước (bánh lội qua sông).</summary>
        public const float WaterBelow = 0.05f;

        /// <summary>Phân loại một mã lớp vân (vd. "terrain_sand") thành bề mặt.</summary>
        public static VehicleSurface SurfaceOfLayer(string layerId)
        {
            switch (layerId ?? "")
            {
                case "terrain_sand": return VehicleSurface.Sand;
                case "terrain_snow": return VehicleSurface.Snow;
                case "terrain_grass":
                case "terrain_meadow": return VehicleSurface.Grass;
                case "terrain_mud":
                case "terrain_mud_rocks":
                case "terrain_mud_leaves":
                case "terrain_burned": return VehicleSurface.Mud;
                case "terrain_rock":
                case "terrain_sandstone":
                case "terrain_gravel": return VehicleSurface.Rock;
                case "terrain_dirt":
                case "terrain_dry_rocks":
                case "terrain_forest_floor":
                case "terrain_forest_ground":
                case "terrain_forest_leaves":
                case "terrain_leaf_litter":
                case "terrain_path": return VehicleSurface.Dirt;
                default: return VehicleSurface.Dirt;
            }
        }

        /// <summary>Bề mặt của kênh <paramref name="channel"/> (0..3: cát, cỏ, đá, đất) trong bộ vân của cảnh quan.</summary>
        public static VehicleSurface SurfaceOfChannel(string biome, int channel)
        {
            string[] slots = TerrainBiomeSets.For(biome);
            if (channel < 0 || channel >= slots.Length || slots[channel] == null)
            {
                // Kênh không dùng: rơi về kênh cát (kênh 0) như web.
                return SurfaceOfLayer(slots[0]);
            }
            return SurfaceOfLayer(slots[channel]);
        }

        /// <summary>
        /// Bề mặt tại một điểm: nước nếu đất thấp hơn mặt nước, còn lại theo lớp trội của splatmap.
        /// </summary>
        public static VehicleSurface Classify(string biome, int dominantChannel, double groundHeight)
        {
            if (groundHeight < WaterBelow) return VehicleSurface.Water;
            return SurfaceOfChannel(biome, dominantChannel);
        }

        /// <summary>Chỉ số kênh có trọng số lớn nhất (hoà thì lấy kênh nhỏ hơn).</summary>
        public static int DominantChannel(float[] weights)
        {
            int best = 0;
            float bw = float.NegativeInfinity;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] > bw)
                {
                    bw = weights[i];
                    best = i;
                }
            }
            return best;
        }

        public static DustProfile ProfileOf(VehicleSurface s)
        {
            switch (s)
            {
                case VehicleSurface.Sand: return new DustProfile(new Color(0.80f, 0.69f, 0.50f, 0.55f), 1.15f, 1.00f, 1.3f, 0.9f, 1.8f);
                case VehicleSurface.Dirt: return new DustProfile(new Color(0.55f, 0.45f, 0.33f, 0.50f), 0.95f, 0.80f, 1.1f, 0.8f, 1.5f);
                case VehicleSurface.Grass: return new DustProfile(new Color(0.52f, 0.48f, 0.34f, 0.34f), 0.75f, 0.40f, 0.8f, 0.6f, 1.1f);
                case VehicleSurface.Mud: return new DustProfile(new Color(0.30f, 0.24f, 0.18f, 0.42f), 0.60f, 0.35f, 1.6f, 0.5f, 0.9f);
                case VehicleSurface.Snow: return new DustProfile(new Color(0.93f, 0.96f, 0.99f, 0.62f), 1.20f, 1.00f, 1.5f, 1.0f, 2.0f);
                case VehicleSurface.Rock: return new DustProfile(new Color(0.62f, 0.60f, 0.57f, 0.34f), 0.70f, 0.35f, 0.9f, 0.5f, 1.0f);
                default: return new DustProfile(new Color(0.88f, 0.94f, 0.98f, 0.60f), 0.85f, 1.00f, 2.2f, 0.45f, 0.9f);
            }
        }

        /// <summary>Bề mặt có để lại vết xích không (đất mềm; không phải đá hay nước).</summary>
        public static bool LeavesTracks(VehicleSurface s)
        {
            return s != VehicleSurface.Rock && s != VehicleSurface.Water;
        }

        /// <summary>
        /// Hạt mỗi giây cho một điểm phát: 0 khi chạy chậm, tăng theo tốc độ, bão hoà ở speedFull.
        /// </summary>
        public static float DustPerSec(VehicleSurface s, float absSpeed, float speedFull, float perPointMax)
        {
            const float StartSpeed = 0.8f;
            if (absSpeed <= StartSpeed) return 0f;
            float t = Mathf.Clamp01((absSpeed - StartSpeed) / Mathf.Max(0.1f, speedFull - StartSpeed));
            return ProfileOf(s).Amount * perPointMax * t;
        }
    }

    /// <summary>
    /// Bản đồ bề mặt dựng một lần từ splatmap của Terrain (lớp trội mỗi ô), để tra nhanh theo toạ độ thế giới Unity.
    /// </summary>
    public sealed class VehicleSurfaceMap
    {
        private readonly byte[] _layerOfCell;
        private readonly VehicleSurface[] _surfaceOfLayer;
        private readonly int _res;
        private readonly float _originX, _originZ, _sizeX, _sizeZ;
        private readonly VehicleSurface _fallback;

        public int Resolution => _res;
        public int LayerCount => _surfaceOfLayer.Length;

        private VehicleSurfaceMap(byte[] cells, VehicleSurface[] surfaces, int res, float ox, float oz, float sx, float sz, VehicleSurface fallback)
        {
            _layerOfCell = cells;
            _surfaceOfLayer = surfaces;
            _res = res;
            _originX = ox;
            _originZ = oz;
            _sizeX = sx;
            _sizeZ = sz;
            _fallback = fallback;
        }

        /// <summary>Bản đồ chỉ một bề mặt (không có splatmap): dùng khi chưa nạp terrain.</summary>
        public static VehicleSurfaceMap Uniform(VehicleSurface s)
        {
            return new VehicleSurfaceMap(Array.Empty<byte>(), new[] { s }, 0, 0f, 0f, 1f, 1f, s);
        }

        /// <summary>Dựng từ bản đồ đã nạp. Trả về bề mặt theo cảnh quan nếu chưa có splatmap nhiều lớp.</summary>
        public static VehicleSurfaceMap Build(LoadedMap map)
        {
            string biome = map?.Meta?.biome;
            if (map?.TerrainData == null || map.Terrain == null)
            {
                return Uniform(VehicleSurfaceLogic.SurfaceOfChannel(biome, 3));
            }
            return Build(map.TerrainData, map.Terrain.transform.position, biome);
        }

        /// <summary>
        /// Dựng từ TerrainData. Thứ tự lớp trong TerrainData theo TerrainTexturer: các ô khác null của
        /// TerrainBiomeSets.For(biome), giữ nguyên thứ tự; nếu số lớp không khớp thì coi là chưa phủ vân và dùng bề mặt đất của cảnh quan.
        /// </summary>
        public static VehicleSurfaceMap Build(TerrainData td, Vector3 origin, string biome)
        {
            string[] slots = TerrainBiomeSets.For(biome);
            var ids = new System.Collections.Generic.List<string>();
            for (int k = 0; k < slots.Length; k++)
            {
                if (slots[k] != null) ids.Add(slots[k]);
            }

            TerrainLayer[] layers = td != null ? td.terrainLayers : null;
            if (td == null || layers == null || layers.Length != ids.Count || ids.Count < 2 || td.alphamapLayers != ids.Count)
            {
                return Uniform(VehicleSurfaceLogic.SurfaceOfChannel(biome, 3));
            }

            int res = td.alphamapResolution;
            float[,,] a = td.GetAlphamaps(0, 0, res, res);
            var cells = new byte[res * res];
            for (int j = 0; j < res; j++)
            {
                for (int i = 0; i < res; i++)
                {
                    int best = 0;
                    float bw = -1f;
                    for (int l = 0; l < ids.Count; l++)
                    {
                        if (a[j, i, l] > bw)
                        {
                            bw = a[j, i, l];
                            best = l;
                        }
                    }
                    cells[j * res + i] = (byte)best;
                }
            }

            var surfaces = new VehicleSurface[ids.Count];
            for (int l = 0; l < ids.Count; l++) surfaces[l] = VehicleSurfaceLogic.SurfaceOfLayer(ids[l]);
            return new VehicleSurfaceMap(cells, surfaces, res, origin.x, origin.z, td.size.x, td.size.z, VehicleSurfaceLogic.SurfaceOfChannel(biome, 3));
        }

        /// <summary>Bề mặt đất (chưa xét nước) tại toạ độ thế giới Unity.</summary>
        public VehicleSurface GroundAt(float unityX, float unityZ)
        {
            if (_res <= 0) return _fallback;
            float u = (unityX - _originX) / _sizeX;
            float v = (unityZ - _originZ) / _sizeZ;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return _fallback;
            int i = Mathf.Clamp(Mathf.RoundToInt(u * (_res - 1)), 0, _res - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt(v * (_res - 1)), 0, _res - 1);
            return _surfaceOfLayer[_layerOfCell[j * _res + i]];
        }

        /// <summary>Bề mặt tại điểm kể cả nước: groundHeightWeb là độ cao đất (m) theo hệ web.</summary>
        public VehicleSurface SurfaceAt(float unityX, float unityZ, double groundHeightWeb)
        {
            if (groundHeightWeb < VehicleSurfaceLogic.WaterBelow) return VehicleSurface.Water;
            return GroundAt(unityX, unityZ);
        }
    }
}
