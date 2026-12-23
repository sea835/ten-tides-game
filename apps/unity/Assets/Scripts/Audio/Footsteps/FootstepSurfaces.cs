using System;

namespace TenTides.Audio.Footsteps
{
    /// <summary>
    /// Tra bề mặt bước chân từ dữ liệu bản đồ (thuần số, kiểm thử được không cần cảnh).
    /// Hộp công trình theo <c>BoxMat</c> của web; địa hình theo kênh vân của <c>TerrainBiomeSets</c> (Terrain/TerrainSplatRules.cs).
    /// </summary>
    public static class FootstepSurfaces
    {
        /// <summary>Số kênh vân của địa hình: [cát, cỏ, đá, đất] như TerrainBiomeSets.Channels.</summary>
        public const int TerrainChannels = 4;

        /// <summary>Nhóm mẫu của bề mặt (tên trong sample_index.json).</summary>
        public static string GroupOf(FootstepSurface surface)
        {
            switch (surface)
            {
                case FootstepSurface.Grass: return "step_grass";
                case FootstepSurface.Dirt: return "step_dirt";
                case FootstepSurface.Sand: return "step_sand";
                case FootstepSurface.Concrete: return "step_concrete";
                case FootstepSurface.Wood: return "step_wood";
                case FootstepSurface.Metal: return "step_metal";
                case FootstepSurface.Water: return "step_water";
                case FootstepSurface.Snow: return "step_snow";
                case FootstepSurface.Mud: return "step_mud";
                default: return "step_dirt";
            }
        }

        /// <summary>
        /// Bề mặt của một khối công trình theo <c>mat</c>. Khối boong tàu (<paramref name="deck"/>) luôn là kim loại
        /// (web: RemotePlayers.tsx dòng 398 "onDeck ? metal"). Chưa biết vật liệu thì coi là bê tông.
        /// TS: apps/client/src/game/battle/surface.ts dòng 8–23 (BY_MAT), bao bố cát là cát thay vì đất vì bước lên bao thì lún mềm.
        /// </summary>
        public static FootstepSurface FromBoxMat(string mat, bool deck = false)
        {
            if (deck) return FootstepSurface.Metal;
            switch ((mat ?? string.Empty).ToLowerInvariant())
            {
                case "metal":
                case "container":
                case "hull":
                case "rust":
                case "fence":
                case "sign":
                    return FootstepSurface.Metal;
                case "wood":
                    return FootstepSurface.Wood;
                case "sandbag":
                    return FootstepSurface.Sand;
                case "mud":
                    return FootstepSurface.Mud;
                default:
                    // concrete, plaster, brick, stone, road, roof, concrete_top, stone_top, và vật liệu lạ.
                    return FootstepSurface.Concrete;
            }
        }

        /// <summary>
        /// Bề mặt của kênh vân <paramref name="channel"/> (0 cát, 1 cỏ, 2 đá, 3 đất) trong cảnh quan <paramref name="biome"/>.
        /// Bộ vân: terrain_sand/grass/meadow/leaf_litter, rock/sandstone, snow, mud/forest_floor/path/gravel...
        /// Đá và đá sa thạch bước nghe như nền cứng (bê tông); vân tuyết là tuyết.
        /// </summary>
        public static FootstepSurface FromTerrainChannel(string biome, int channel)
        {
            switch ((biome ?? string.Empty).ToLowerInvariant())
            {
                case "snow":
                    // [terrain_snow, null, terrain_rock, terrain_gravel]
                    return channel == 0 ? FootstepSurface.Snow : channel == 2 ? FootstepSurface.Concrete : FootstepSurface.Dirt;
                case "desert":
                    // [terrain_sand, null, terrain_sandstone, terrain_dry_rocks]
                    return channel == 0 ? FootstepSurface.Sand : channel == 2 ? FootstepSurface.Concrete : FootstepSurface.Dirt;
                case "mud":
                    // [terrain_sand, terrain_burned, terrain_rock, terrain_mud]
                    return channel == 0 ? FootstepSurface.Sand : channel == 2 ? FootstepSurface.Concrete : channel == 3 ? FootstepSurface.Mud : FootstepSurface.Dirt;
                case "jungle":
                    // [terrain_sand, terrain_leaf_litter, terrain_rock, terrain_mud_rocks]
                    return channel == 0 ? FootstepSurface.Sand : channel == 1 ? FootstepSurface.Grass : channel == 2 ? FootstepSurface.Concrete : FootstepSurface.Mud;
                default:
                    // temperate và mặc định: [terrain_sand, terrain_meadow|grass, terrain_rock, terrain_forest_floor|path]
                    return channel == 0 ? FootstepSurface.Sand : channel == 1 ? FootstepSurface.Grass : channel == 2 ? FootstepSurface.Concrete : FootstepSurface.Dirt;
            }
        }

        /// <summary>Kênh nào của cảnh quan này có dùng (TerrainBiomeSets: desert và snow bỏ kênh cỏ).</summary>
        public static bool BiomeUsesChannel(string biome, int channel)
        {
            if (channel < 0 || channel >= TerrainChannels) return false;
            string b = (biome ?? string.Empty).ToLowerInvariant();
            return channel != 1 || (b != "desert" && b != "snow");
        }

        /// <summary>Số lớp vân thật của địa hình (các kênh không dùng bị bỏ khi nạp, TerrainTexturer.Apply).</summary>
        public static int LayerCount(string biome)
        {
            int n = 0;
            for (int c = 0; c < TerrainChannels; c++) if (BiomeUsesChannel(biome, c)) n++;
            return n;
        }

        /// <summary>Đổi chỉ số lớp trong TerrainData (đã bỏ kênh null) về kênh vân; -1 nếu ngoài khoảng.</summary>
        public static int ChannelOfLayer(string biome, int layerIndex)
        {
            int k = 0;
            for (int c = 0; c < TerrainChannels; c++)
            {
                if (!BiomeUsesChannel(biome, c)) continue;
                if (k == layerIndex) return c;
                k++;
            }
            return -1;
        }

        /// <summary>Bề mặt mặc định của cảnh quan khi không đọc được splatmap (địa hình đơn lớp, test).</summary>
        public static FootstepSurface DefaultForBiome(string biome)
        {
            switch ((biome ?? string.Empty).ToLowerInvariant())
            {
                case "snow": return FootstepSurface.Snow;
                case "desert": return FootstepSurface.Sand;
                case "mud": return FootstepSurface.Mud;
                default: return FootstepSurface.Grass;
            }
        }

        /// <summary>
        /// Bề mặt trội nhất của một mẫu splatmap. <paramref name="weights"/> theo thứ tự lớp trong TerrainData; mảng không khớp
        /// số lớp của cảnh quan thì trả bề mặt mặc định.
        /// </summary>
        public static FootstepSurface FromSplatWeights(string biome, float[] weights, int count)
        {
            if (weights == null || count != LayerCount(biome) || count <= 1) return DefaultForBiome(biome);
            int best = 0;
            for (int i = 1; i < count; i++) if (weights[i] > weights[best]) best = i;
            int ch = ChannelOfLayer(biome, best);
            return ch < 0 ? DefaultForBiome(biome) : FromTerrainChannel(biome, ch);
        }

        /// <summary>
        /// Đứng trong nước nông: chân thấp hơn mặt nước (cộng 5 cm như web: <c>y &lt; WATER_LEVEL + 0.05</c>). Đang bơi thì không có bước.
        /// TS: apps/client/src/game/battle/surface.ts dòng 26.
        /// </summary>
        /// <summary>Độ lầy khi đi (MoveInput.GroundDrag): bùn 1, cát 0,45, còn lại 0.</summary>
        public static float DragOf(FootstepSurface surface) =>
            surface == FootstepSurface.Mud ? 1f : surface == FootstepSurface.Sand ? 0.45f : 0f;

        public static bool IsWading(float feetY, float seaLevel) => feetY < seaLevel + 0.05f;

        /// <summary>Tên bề mặt để hiển thị/log.</summary>
        public static string NameOf(FootstepSurface surface) => Enum.GetName(typeof(FootstepSurface), surface) ?? surface.ToString();
    }
}
