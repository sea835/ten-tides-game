using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.TerrainView
{
    /// <summary>Kiểu luật trộn vân, theo cảnh quan (web Island.tsx: desert/snow, mud, còn lại là chung).</summary>
    public enum TerrainRuleKind
    {
        Generic,
        Sandy,
        Mud,
    }

    /// <summary>Điểm cần đường đi quanh nó (cứ điểm, cờ, căn cứ, kho): tâm (m từ góc lưới), bán kính, trọng số tối đa.</summary>
    public readonly struct TerrainHub
    {
        public readonly float X;
        public readonly float Z;
        public readonly float Radius;
        public readonly float Weight;

        public TerrainHub(float x, float z, float radius, float weight)
        {
            X = x;
            Z = z;
            Radius = radius;
            Weight = weight;
        }
    }

    /// <summary>
    /// Bộ vân theo cảnh quan: 4 kênh [cát, cỏ, đá, đất] như web (Island.tsx TERRAIN_SETS). Ô null là kênh không dùng.
    /// URP Terrain Lit chỉ trộn theo độ cao khi có tối đa 4 lớp, nên mỗi terrain dùng đúng 4 kênh.
    /// </summary>
    public static class TerrainBiomeSets
    {
        public const int Channels = 4;

        public static string[] For(string biome)
        {
            switch ((biome ?? "").ToLowerInvariant())
            {
                case "temperate": return new[] { "terrain_sand", "terrain_meadow", "terrain_rock", "terrain_forest_floor" };
                case "jungle": return new[] { "terrain_sand", "terrain_leaf_litter", "terrain_rock", "terrain_mud_rocks" };
                case "desert": return new[] { "terrain_sand", null, "terrain_sandstone", "terrain_dry_rocks" };
                case "snow": return new[] { "terrain_snow", null, "terrain_rock", "terrain_gravel" };
                case "mud": return new[] { "terrain_sand", "terrain_burned", "terrain_rock", "terrain_mud" };
                default: return new[] { "terrain_sand", "terrain_grass", "terrain_rock", "terrain_path" };
            }
        }

        /// <summary>
        /// Màu đích theo bảng web cho từng kênh của cảnh quan (Island.tsx faceColor). Ảnh Poly Haven có màu riêng nên
        /// TintFor đổi chúng về đúng tông này: cỏ xanh chứ không vàng khô. null = kênh không dùng (Color.white).
        /// </summary>
        public static Color[] TargetsFor(string biome)
        {
            switch ((biome ?? "").ToLowerInvariant())
            {
                case "temperate": return new[] { Hex("c7b289"), Hex("5a7238"), Hex("878079"), Hex("5d4a36") };
                case "jungle": return new[] { Hex("c4ae86"), Hex("3c5425"), Hex("878079"), Hex("483726") };
                case "desert": return new[] { Hex("cca96f"), Color.white, Hex("a58c68"), Hex("aa8653") };
                case "snow": return new[] { Hex("d5dce3"), Color.white, Hex("5f5953"), Hex("857a6e") };
                case "mud": return new[] { Hex("9c8662"), Hex("5a524c"), Hex("5f5953"), Hex("423222") };
                default: return new[] { Hex("c7b289"), Hex("4c6632"), Hex("878079"), Hex("66533e") };
            }
        }

        /// <summary>Kích thước lặp (m) riêng cho từng loại mặt đất: cát mịn nhỏ hơn đá/cỏ, bùn vừa phải thấy rõ vết.</summary>
        public static Vector2 TileSizeFor(string id)
        {
            switch (id)
            {
                case "terrain_sand": return new Vector2(4.5f, 4.5f);
                case "terrain_mud":
                case "terrain_mud_rocks":
                case "terrain_mud_leaves": return new Vector2(5.5f, 5.5f);
                case "terrain_snow": return new Vector2(6f, 6f);
                case "terrain_rock":
                case "terrain_sandstone":
                case "terrain_dry_rocks": return new Vector2(11f, 11f);
                default: return new Vector2(8f, 8f);
            }
        }

        /// <summary>Độ nổi pháp tuyến (không dùng độ bóng): cát gợn gió và bùn nhão nổi khối rõ dưới nắng xiên.</summary>
        public static float NormalScaleFor(string id)
        {
            switch (id)
            {
                case "terrain_mud":
                case "terrain_mud_rocks": return 1.65f;
                case "terrain_sand": return 1.45f;
                case "terrain_rock":
                case "terrain_sandstone":
                case "terrain_dry_rocks": return 1.4f;
                case "terrain_mud_leaves":
                case "terrain_burned": return 1.35f;
                default: return 1.15f;
            }
        }

        /// <summary>Hệ số nhân (diffuseRemapMax) đưa màu trung bình của ảnh <paramref name="id"/> về màu đích.</summary>
        public static Color TintFor(string id, Color target)
        {
            if (!MeanColors.TryGetValue(id ?? "", out Color mean)) return Color.white;
            return new Color(
                Mathf.Clamp(target.r / Mathf.Max(mean.r, 1e-3f), 0.25f, 1.6f),
                Mathf.Clamp(target.g / Mathf.Max(mean.g, 1e-3f), 0.25f, 1.6f),
                Mathf.Clamp(target.b / Mathf.Max(mean.b, 1e-3f), 0.25f, 1.6f),
                1f);
        }

        /// <summary>Màu trung bình đo từ ảnh diffuse 2k (lấy mẫu 64×64, sRGB), theo mã vân.</summary>
        private static readonly Dictionary<string, Color> MeanColors = new Dictionary<string, Color>
        {
            { "terrain_sand", new Color(0.423f, 0.377f, 0.309f) },
            { "terrain_grass", new Color(0.311f, 0.241f, 0.083f) },
            { "terrain_rock", new Color(0.513f, 0.412f, 0.315f) },
            { "terrain_dirt", new Color(0.388f, 0.322f, 0.244f) },
            { "terrain_sandstone", new Color(0.820f, 0.631f, 0.453f) },
            { "terrain_snow", new Color(0.648f, 0.647f, 0.655f) },
            { "terrain_mud", new Color(0.325f, 0.288f, 0.232f) },
            { "terrain_mud_leaves", new Color(0.395f, 0.329f, 0.201f) },
            { "terrain_forest_ground", new Color(0.416f, 0.352f, 0.265f) },
            { "terrain_forest_leaves", new Color(0.556f, 0.440f, 0.229f) },
            { "terrain_mud_rocks", new Color(0.319f, 0.276f, 0.210f) },
            { "terrain_burned", new Color(0.385f, 0.335f, 0.286f) },
            { "terrain_dry_rocks", new Color(0.583f, 0.452f, 0.307f) },
            { "terrain_forest_floor", new Color(0.631f, 0.501f, 0.343f) },
            { "terrain_leaf_litter", new Color(0.448f, 0.303f, 0.204f) },
            { "terrain_path", new Color(0.554f, 0.505f, 0.388f) },
            { "terrain_meadow", new Color(0.446f, 0.381f, 0.143f) },
            { "terrain_gravel", new Color(0.314f, 0.244f, 0.172f) },
        };

        private static Color Hex(string rgb)
        {
            ColorUtility.TryParseHtmlString("#" + rgb, out Color c);
            return c;
        }

        public static TerrainRuleKind RuleKindFor(string biome)
        {
            switch ((biome ?? "").ToLowerInvariant())
            {
                case "desert":
                case "snow":
                    return TerrainRuleKind.Sandy;
                case "mud":
                    return TerrainRuleKind.Mud;
                default:
                    return TerrainRuleKind.Generic;
            }
        }
    }

    /// <summary>
    /// Tính trọng số vân cho từng mẫu lưới (thuần số, không đụng Terrain nên kiểm thử được). Luật port từ web
    /// (Island.tsx splatAt): nước và bờ thì cát, dốc thì đá, cao thì cỏ lẫn đá, xa bờ thì cỏ, gần cứ điểm thì đất nện.
    /// Nhiễu hai tầng (sóng sin như web và nội suy giá trị) làm ranh giới không đều.
    /// </summary>
    public static class TerrainSplatRules
    {
        private const int ChSand = 0, ChGrass = 1, ChRock = 2, ChDirt = 3;

        /// <summary>
        /// heightAboveSea[j, i]: độ cao (m) so với mặt nước, hàng j theo z, cột i theo x.
        /// cell: khoảng cách (m) giữa hai mẫu. hubs: toạ độ (m) tính từ mẫu [0, 0].
        /// Trả về [j, i, kênh] với tổng các kênh bằng 1 ở mọi ô.
        /// </summary>
        public static float[,,] Compute(float[,] heightAboveSea, float cell, IReadOnlyList<TerrainHub> hubs, TerrainRuleKind kind)
        {
            int rows = heightAboveSea.GetLength(0);
            int cols = heightAboveSea.GetLength(1);
            float[,] slope = Slopes(heightAboveSea, cell);
            bool[,] water = WaterCells(heightAboveSea);
            float[,] inland = Chamfer(OpenWater(water, cell), cell);
            float[,] bank = Chamfer(water, cell);
            float[,] hubMap = HubWeights(hubs, rows, cols, cell);
            var weights = new float[rows, cols, TerrainBiomeSets.Channels];

            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < cols; i++)
                {
                    float x = i * cell;
                    float z = j * cell;
                    float hh = heightAboveSea[j, i];
                    float s = slope[j, i];
                    float n = Patch(x, z);
                    float f = Fbm(x, z);
                    // Độ lõm cục bộ (chỗ trũng thật so với 4 ô quanh): nền phẳng giả lập vẫn cho 0 nên không làm sai test hình phẳng.
                    float avgNb = 0.25f * (
                        heightAboveSea[j, i > 0 ? i - 1 : 0] +
                        heightAboveSea[j, i + 1 < cols ? i + 1 : cols - 1] +
                        heightAboveSea[j > 0 ? j - 1 : 0, i] +
                        heightAboveSea[j + 1 < rows ? j + 1 : rows - 1, i]);
                    float hollow = Mathf.Max(0f, avgNb - hh);
                    float hub = Mathf.Clamp01(hubMap[j, i] * (0.75f + 0.5f * f));
                    Splat sp;
                    if (hh < 0.35f)
                    {
                        sp = Splat.Sand;
                    }
                    else if (kind == TerrainRuleKind.Sandy)
                    {
                        sp = s > 0.55f && hh > 2f ? Splat.Lerp(Splat.Sand, Splat.Rock, 0.7f) : Splat.Sand;
                    }
                    else if (kind == TerrainRuleKind.Mud)
                    {
                        // Vùng sình lầy: chỗ trũng, nền thấp và ven nước đọng bùn đậm; gò cao hơn mới lẫn đất cháy; dốc lộ đá.
                        if (s > 0.55f)
                        {
                            sp = Splat.Lerp(Splat.Rock, Splat.Dirt, hh > 2f ? 0.28f : 0.45f);
                        }
                        else if (hollow > 0.04f || hh < 3.5f || bank[j, i] < 6f + n * 2f || hub > 0.1f)
                        {
                            float wetMud = Mathf.Clamp01(0.84f + 0.12f * f + (bank[j, i] < 4f ? 0.06f : 0f));
                            sp = new Splat(1f - wetMud, 0f, 0f, wetMud);
                        }
                        else if (n > 0.22f && hh > 4f)
                        {
                            sp = new Splat(0f, 0.62f, 0f, 0.38f);
                        }
                        else
                        {
                            float mudW = Mathf.Clamp01(0.75f + 0.2f * f);
                            sp = new Splat(0f, 1f - mudW, 0.06f, mudW);
                        }
                    }
                    else
                    {
                        // Cứ điểm: đất nện (kênh đất) lấn dần vào cỏ, mép mờ theo nhiễu; chỗ trũng địa hình đọng bùn/đất ẩm.
                        Splat basic = Generic(hh, s, n, inland[j, i] + 2f * (f - 0.5f), bank[j, i] + f - 0.5f);
                        if (hollow > 0.10f && s < 0.22f && hh < 6f && inland[j, i] >= 12f)
                        {
                            float basin = Mathf.Clamp01((hollow - 0.10f) / 0.35f) * (bank[j, i] < 10f ? 0.85f : 0.68f);
                            basic = Splat.Lerp(basic, Splat.Dirt, basin);
                        }
                        sp = hub > 0f ? Splat.Lerp(basic, new Splat(0f, 0f, 0.3f, 0.7f), hub) : basic;
                    }
                    sp.WriteTo(weights, j, i);
                }
            }
            return weights;
        }

        /// <summary>inland: tới biển/hồ rộng (bãi cát 12 m như web). bank: tới mọi mặt nước, kể cả sông (bờ hẹp cát lẫn bùn).</summary>
        private static Splat Generic(float hh, float s, float n, float inland, float bank)
        {
            if (s > 0.55f && hh > 2f) return Splat.Rock;
            if (hh > 8f) return Splat.Lerp(Splat.Grass, Splat.Rock, Mathf.Clamp01((hh - 8f) / 3f));
            if (inland < 12f + n * 3f) return Splat.Sand;
            if (inland < 16f) return Splat.Lerp(Splat.Sand, Splat.Grass, Mathf.Clamp01((inland - 12f) / 4f));
            Splat riverBank = Splat.Lerp(Splat.Sand, Splat.Dirt, 0.45f);
            if (bank < 2.5f + n) return riverBank;
            if (bank < 5f) return Splat.Lerp(riverBank, Splat.Grass, Mathf.Clamp01((bank - 2.5f - n) / (2.5f - n)));
            if (inland > 40f && n > 0.2f) return Splat.Lerp(Splat.Grass, Splat.Dirt, 0.35f);
            return Splat.Grass;
        }

        /// <summary>Độ dốc như web: 0 là phẳng, càng gần 1 càng dựng đứng (sai phân trung tâm trên khoảng 2 ô).</summary>
        private static float[,] Slopes(float[,] h, float cell)
        {
            int rows = h.GetLength(0);
            int cols = h.GetLength(1);
            var s = new float[rows, cols];
            float span = 2f * cell;
            for (int j = 0; j < rows; j++)
            {
                int jd = Math.Max(j - 1, 0), ju = Math.Min(j + 1, rows - 1);
                for (int i = 0; i < cols; i++)
                {
                    int il = Math.Max(i - 1, 0), ir = Math.Min(i + 1, cols - 1);
                    float nx = h[j, il] - h[j, ir];
                    float nz = h[jd, i] - h[ju, i];
                    float len = Mathf.Sqrt(nx * nx + span * span + nz * nz);
                    s[j, i] = 1f - span / len;
                }
            }
            return s;
        }

        /// <summary>Mặt nước rộng hơn ~2× mức này (m) coi là biển/hồ, hẹp hơn là sông/kênh.</summary>
        private const float OpenWaterMinHalfWidth = 25f;

        private static bool[,] WaterCells(float[,] h)
        {
            int rows = h.GetLength(0), cols = h.GetLength(1);
            var w = new bool[rows, cols];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                    w[j, i] = h[j, i] <= 0f;
            return w;
        }

        /// <summary>
        /// Phép mở hình thái: ô nước thuộc biển/hồ nếu cách một ô "sâu" (xa bờ ≥ OpenWaterMinHalfWidth) không quá mức đó.
        /// Kênh hẹp vẫn là sông kể cả khi đổ ra biển (khác với gom theo vùng liền).
        /// </summary>
        private static bool[,] OpenWater(bool[,] water, float cell)
        {
            int rows = water.GetLength(0), cols = water.GetLength(1);
            var land = new bool[rows, cols];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                    land[j, i] = !water[j, i];
            float[,] toLand = Chamfer(land, cell);

            var deep = new bool[rows, cols];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                    deep[j, i] = toLand[j, i] >= OpenWaterMinHalfWidth;
            float[,] toDeep = Chamfer(deep, cell);

            var open = new bool[rows, cols];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                    open[j, i] = water[j, i] && toDeep[j, i] <= OpenWaterMinHalfWidth + cell;
            return open;
        }

        /// <summary>Khoảng cách (m) tới ô seed gần nhất, hai lượt quét chamfer. Không có seed thì rất lớn.</summary>
        private static float[,] Chamfer(bool[,] seed, float cell)
        {
            int rows = seed.GetLength(0);
            int cols = seed.GetLength(1);
            const float Far = 1e6f;
            float diag = cell * Mathf.Sqrt(2f);
            var d = new float[rows, cols];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                    d[j, i] = seed[j, i] ? 0f : Far;

            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < cols; i++)
                {
                    float v = d[j, i];
                    if (i > 0) v = Mathf.Min(v, d[j, i - 1] + cell);
                    if (j > 0) v = Mathf.Min(v, d[j - 1, i] + cell);
                    if (i > 0 && j > 0) v = Mathf.Min(v, d[j - 1, i - 1] + diag);
                    if (j > 0 && i < cols - 1) v = Mathf.Min(v, d[j - 1, i + 1] + diag);
                    d[j, i] = v;
                }
            }
            for (int j = rows - 1; j >= 0; j--)
            {
                for (int i = cols - 1; i >= 0; i--)
                {
                    float v = d[j, i];
                    if (i < cols - 1) v = Mathf.Min(v, d[j, i + 1] + cell);
                    if (j < rows - 1) v = Mathf.Min(v, d[j + 1, i] + cell);
                    if (i < cols - 1 && j < rows - 1) v = Mathf.Min(v, d[j + 1, i + 1] + diag);
                    if (j < rows - 1 && i > 0) v = Mathf.Min(v, d[j + 1, i - 1] + diag);
                    d[j, i] = v;
                }
            }
            return d;
        }

        /// <summary>Mức ảnh hưởng của cứ điểm tại mỗi ô: 1 ở tâm, giảm tuyến tính tới 0 ở bán kính.</summary>
        private static float[,] HubWeights(IReadOnlyList<TerrainHub> hubs, int rows, int cols, float cell)
        {
            var m = new float[rows, cols];
            for (int k = 0; k < hubs.Count; k++)
            {
                TerrainHub hub = hubs[k];
                if (hub.Radius <= 0f || hub.Weight <= 0f) continue;
                int i0 = Math.Max(0, Mathf.FloorToInt((hub.X - hub.Radius) / cell));
                int i1 = Math.Min(cols - 1, Mathf.CeilToInt((hub.X + hub.Radius) / cell));
                int j0 = Math.Max(0, Mathf.FloorToInt((hub.Z - hub.Radius) / cell));
                int j1 = Math.Min(rows - 1, Mathf.CeilToInt((hub.Z + hub.Radius) / cell));
                for (int j = j0; j <= j1; j++)
                {
                    float dz = j * cell - hub.Z;
                    for (int i = i0; i <= i1; i++)
                    {
                        float dx = i * cell - hub.X;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d >= hub.Radius) continue;
                        m[j, i] = Mathf.Max(m[j, i], hub.Weight * (1f - d / hub.Radius));
                    }
                }
            }
            return m;
        }

        /// <summary>Nhiễu đám đậm nhạt như web (patch): tổng vài sóng sin, khoảng −1..1.</summary>
        public static float Patch(float x, float z)
        {
            return 0.5f * Mathf.Sin(x * 0.045f + Mathf.Cos(z * 0.031f) * 2.1f)
                 + 0.3f * Mathf.Sin(z * 0.07f - Mathf.Sin(x * 0.052f) * 1.7f)
                 + 0.2f * Mathf.Sin((x + z) * 0.13f);
        }

        /// <summary>Nhiễu hai tầng (bước 10 m và 3.3 m), khoảng 0..1, làm ranh giới vân không đều.</summary>
        public static float Fbm(float x, float z)
        {
            return 0.65f * ValueNoise(x / 10f, z / 10f) + 0.35f * ValueNoise(x / 3.3f, z / 3.3f);
        }

        private static float ValueNoise(float x, float z)
        {
            int xi = Mathf.FloorToInt(x);
            int zi = Mathf.FloorToInt(z);
            float fx = x - xi;
            float fz = z - zi;
            fx = fx * fx * (3f - 2f * fx);
            fz = fz * fz * (3f - 2f * fz);
            float a = Hash(xi, zi);
            float b = Hash(xi + 1, zi);
            float c = Hash(xi, zi + 1);
            float d = Hash(xi + 1, zi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return h / 4294967295f;
            }
        }

        private readonly struct Splat
        {
            public static readonly Splat Sand = new Splat(1f, 0f, 0f, 0f);
            public static readonly Splat Grass = new Splat(0f, 1f, 0f, 0f);
            public static readonly Splat Rock = new Splat(0f, 0f, 1f, 0f);
            public static readonly Splat Dirt = new Splat(0f, 0f, 0f, 1f);

            private readonly float _s, _g, _r, _d;

            public Splat(float s, float g, float r, float d)
            {
                _s = s;
                _g = g;
                _r = r;
                _d = d;
            }

            public static Splat Lerp(Splat a, Splat b, float t) =>
                new Splat(a._s + (b._s - a._s) * t, a._g + (b._g - a._g) * t, a._r + (b._r - a._r) * t, a._d + (b._d - a._d) * t);

            public void WriteTo(float[,,] w, int j, int i)
            {
                float sum = _s + _g + _r + _d;
                if (sum <= 0f)
                {
                    w[j, i, ChSand] = 1f;
                    return;
                }
                float k = 1f / sum;
                w[j, i, ChSand] = _s * k;
                w[j, i, ChGrass] = _g * k;
                w[j, i, ChRock] = _r * k;
                w[j, i, ChDirt] = _d * k;
            }
        }
    }
}
