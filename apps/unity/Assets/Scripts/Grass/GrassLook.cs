using UnityEngine;

namespace TenTides.GrassView
{
    /// <summary>
    /// Bản C# của phần dáng/màu/gió trong Shaders/Grass/TenTidesGrass.shader (wave L vis-water-grass): cùng hằng số
    /// (#define TT_GRASS_*), cùng hàm băm và nhiễu, để test EditMode đo được phân bố màu/chiều cao, độ rạp theo gió và
    /// tối gốc. Web (Grass.tsx) chỉ có một màu và sóng sin, đây là thiết kế mới.
    /// </summary>
    public static class GrassLook
    {
        /// <summary>Ô nhiễu mảng màu lớn (m): đồng chuyển xanh ↔ vàng theo vệt rộng.</summary>
        public const float PatchMeters = 23f;
        /// <summary>Ô nhiễu mảng nhỏ (m): khóm cao/thấp, đốm khô.</summary>
        public const float ClumpMeters = 6.5f;
        /// <summary>Biên độ lệch độ khô theo mảng (±).</summary>
        public const float DryVariation = 0.55f;
        /// <summary>Độ khô cộng thêm cho mọi lá (đồng ôn đới có tông vàng rơm lẫn, không xanh đều).</summary>
        public const float DryBias = 0.12f;
        /// <summary>Hệ số chiều cao thấp nhất/cao nhất theo mảng nhỏ.</summary>
        public const float HeightMin = 0.55f;
        public const float HeightMax = 1.45f;
        /// <summary>Độ sáng còn lại ở gốc lá (tối gốc: lá che nhau, đất ẩm).</summary>
        public const float RootAo = 0.38f;
        /// <summary>Góc cong sẵn (rad) của lá khi lặng gió, nhân chiều cao tương đối (lá cao rủ mạnh hơn).</summary>
        public const float BendBase = 0.50f;
        /// <summary>Góc cong (rad) trên mỗi đơn vị biên độ gió (_GrassWind.z) và nhịp giật.</summary>
        public const float BendWind = 1.05f;
        /// <summary>Góc cong tối đa (rad ≈ 77°): bão rạp gần sát đất nhưng không lật ngược.</summary>
        public const float BendMax = 1.35f;
        /// <summary>Phần màu đất trộn vào gốc lá (ngọn theo bảng màu cảnh quan).</summary>
        public const float GroundAtRoot = 0.45f;

        /// <summary>
        /// Phần bề rộng lá mất đi ở ngọn (wave M): trước 92 % (lá thành gai nhọn); nay 78 % nên ngọn còn 22 % bề rộng, đầu tròn.
        /// </summary>
        public const float TipTaper = 0.78f;
        /// <summary>Nửa bề rộng lá mảnh cơ bản (m): lá thật hẹp 0,5–3 cm thay vì dải rộng dễ thành hình nón.</summary>
        public const float HalfWidth = 0.016f;
        /// <summary>Nửa bề rộng lá bản rộng (m) để xen ít lá to tự nhiên mà không phồng thành nón.</summary>
        public const float WideHalfWidth = 0.026f;
        /// <summary>Tỉ lệ lá bản rộng (~15 %) trong khóm.</summary>
        public const float WideShare = 0.15f;
        /// <summary>Tỉ lệ lá khô vàng (~12 %) xen trong mỗi khóm.</summary>
        public const float DeadShare = 0.12f;
        /// <summary>Bước chỉ số băm mỗi khóm (id × 16 + b) để khóm 9 lá không đè chỉ số băm.</summary>
        public const uint ClumpBladeStride = 16u;
        /// <summary>Hệ số ánh trời lấp lên lá (nhân SH); trước 1 (hoàng hôn dưới bóng cây gần đen).</summary>
        public const float SkyFill = 1.2f;
        /// <summary>Độ rộng còn lại của mép mềm: độ phủ dither = 1 ở giữa lá, về 0 ở mép (từ |x| 0,55 đến 1,02).</summary>
        public const float EdgeSoftFrom = 0.55f;
        public const float EdgeSoftTo = 1.02f;
        /// <summary>Hệ số nhân ngưỡng giữ khóm theo mảng (khớp shader TT_GRASS_KEEP_GAIN).</summary>
        public const float KeepGain = 1.10f;

        /// <summary>W23: ngưỡng mảng trơ đất (nhiễu 11 m): dưới Lo hết cỏ, trên Hi đủ cỏ (khớp TT_GRASS_BARE_*).</summary>
        public const float BareLo = 0.18f;
        public const float BareHi = 0.34f;
        /// <summary>W23: hệ số mật độ phập phồng theo nhiễu 4,7 m, nhân vào mask (khớp TT_GRASS_DENS_*); trên 1 thì mảng rậm bão hoà.</summary>
        public const float DensLo = 0.62f;
        public const float DensHi = 1.35f;

        /// <summary>W24: ô nhiễu vùng rộng (m) và biên độ (±) đẩy cả cánh đồng về xanh/khô (khớp TT_GRASS_ZONE*).</summary>
        public const float ZoneMeters = 67f;
        public const float ZoneDry = 0.28f;
        /// <summary>W24: gần camera (NearFillLo→Hi m) độ phủ được nâng lên tối thiểu NearCoverMin (khớp TT_GRASS_NEAR_*).</summary>
        public const float NearFillLo = 3f;
        public const float NearFillHi = 12f;
        public const float NearCoverMin = 0.9f;
        /// <summary>Hệ số nhân ngưỡng giữ khóm sát camera (khớp TT_GRASS_NEAR_THR).</summary>
        public const float NearThrScale = 0.45f;

        /// <summary>
        /// W23: hệ số phủ cỏ 0–1+ tại (x, z) nhân vào mask: mảng trơ đất lộ đất, mảng rậm gấp mật độ.
        /// Khớp `cover` trong vertex shader cỏ.
        /// </summary>
        public static float Cover(float x, float z)
        {
            float bare = Smooth(BareLo, BareHi, ValueNoise(x / 11f + 31.7f, z / 11f + 9.2f));
            float dens = Mathf.Lerp(DensLo, DensHi, ValueNoise(x / 4.7f - 12.4f, z / 4.7f + 21.9f));
            return bare * dens;
        }

        /// <summary>Nhiễu vùng rộng 0–1 (khớp `zone` trong shader).</summary>
        public static float Zone(float x, float z) => ValueNoise(x / ZoneMeters - 8.3f, z / ZoneMeters + 14.6f);

        /// <summary>Độ phủ sau khi lấp mảng trơ đất gần camera (dist = khoảng cách ngang tới camera).</summary>
        public static float NearCover(float cover, float dist) => Mathf.Lerp(cover, Mathf.Max(cover, NearCoverMin), 1f - Smooth(NearFillLo, NearFillHi, dist));

        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(b - a, 1e-4f));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Hệ số bề rộng lá theo vị trí dọc lá t (0 gốc, 1 ngọn); wide = lá rộng (ngọn nhọn hơn một chút).</summary>
        public static float WidthProfile(float t, bool wide)
        {
            t = Mathf.Clamp01(t);
            return 1f - TipTaper * Mathf.Pow(t, wide ? 1.8f : 2.4f);
        }

        /// <summary>Độ phủ (0–1) của lá tại toạ độ ngang e ∈ [−1, 1] (dither IGN trong shader cắt theo giá trị này).</summary>
        public static float EdgeCoverage(float e)
        {
            float a = Mathf.Abs(e);
            float x = Mathf.Clamp01((a - EdgeSoftTo) / (EdgeSoftFrom - EdgeSoftTo));
            return x * x * (3f - 2f * x);
        }

        /// <summary>Số lá/m² vùng gần của một mức (khóm/m² × lá mỗi khóm).</summary>
        public static float BladesPerSquareMeter(GrassTierLayout tier) => tier.Near.Density * tier.NearBlades;

        private static float Frac(float x) => x - Mathf.Floor(x);

        /// <summary>Băm nguyên 32-bit → [0, 1) khớp HashU/Hash01 trong shader.</summary>
        public static float Hash01(uint x)
        {
            unchecked
            {
                x ^= x >> 16;
                x *= 0x7feb352du;
                x ^= x >> 15;
                x *= 0x846ca68bu;
                x ^= x >> 16;
                return x * (1f / 4294967296f);
            }
        }

        /// <summary>
        /// Luật giữ khóm theo mảng (khớp shader): ngưỡng là nhiễu mượt cỡ khóm (2,5 m) cộng chút băm ở rìa
        /// để mask thấp tạo mảng cỏ dày tách khỏi đất trống thay vì rải đều kiểu muối tiêu.
        /// </summary>
        public static bool KeepClump(uint id, float x, float z, float maskDensity, float fade = 1f, bool inside = true)
        {
            if (!inside || fade <= 0.001f) return false;
            float thr = 0.85f * ValueNoise(x / 2.5f + 7.1f, z / 2.5f + 3.3f) + 0.15f * Hash01(unchecked(id * 3u + 7u));
            return thr < maskDensity * KeepGain;
        }

        /// <summary>Băm 2D → 0–1 (TT_GrassHash21 trong shader).</summary>
        public static float Hash21(float x, float y)
        {
            float px = Frac(x * 0.1031f);
            float py = Frac(y * 0.1031f);
            float pz = px;
            float d = px * (py + 33.33f) + py * (pz + 33.33f) + pz * (px + 33.33f);
            px += d;
            py += d;
            pz += d;
            return Frac((px + py) * pz);
        }

        /// <summary>Nhiễu giá trị trơn (TT_GrassNoise).</summary>
        public static float ValueNoise(float x, float y)
        {
            float ix = Mathf.Floor(x), iy = Mathf.Floor(y);
            float fx = x - ix, fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);
            float a = Hash21(ix, iy), b = Hash21(ix + 1f, iy), c = Hash21(ix, iy + 1f), d = Hash21(ix + 1f, iy + 1f);
            float ab = a + (b - a) * ux;
            float cd = c + (d - c) * ux;
            return ab + (cd - ab) * uy;
        }

        /// <summary>Mảng lớn 0–1 tại (x, z): quyết định vệt xanh/vàng.</summary>
        public static float Patch(float x, float z)
        {
            return ValueNoise(x / PatchMeters, z / PatchMeters) * 0.65f + ValueNoise(x / ClumpMeters + 3.7f, z / ClumpMeters + 3.7f) * 0.35f;
        }

        /// <summary>Mảng nhỏ 0–1 tại (x, z): khóm cao/thấp.</summary>
        public static float Clump(float x, float z)
        {
            return ValueNoise(x / ClumpMeters + 11.3f, z / ClumpMeters - 5.1f);
        }

        /// <summary>Độ khô 0–1 của lá: độ khô nướng (mask G) lệch theo mảng lớn.</summary>
        public static float Dryness(float bakedDry, float x, float z)
        {
            return Mathf.Clamp01(bakedDry + DryBias + (Patch(x, z) - 0.5f) * 2f * DryVariation + (Zone(x, z) - 0.5f) * 2f * ZoneDry);
        }

        /// <summary>Hệ số chiều cao theo mảng nhỏ (khóm cao giữa đồng, thấp ở rìa).</summary>
        public static float HeightFactor(float x, float z)
        {
            float c = Clump(x, z);
            return Mathf.Lerp(HeightMin, HeightMax, c * c * (3f - 2f * c));
        }

        /// <summary>Độ sáng gián tiếp theo vị trí dọc lá t (0 gốc, 1 ngọn).</summary>
        public static float RootOcclusion(float t)
        {
            t = Mathf.Clamp01(t);
            return RootAo + (1f - RootAo) * Mathf.Pow(t, 0.6f);
        }

        /// <summary>
        /// Góc cong của lá (rad) theo biên độ gió (_GrassWind.z: 0,22 trời quang … ~0,94 bão), nhịp giật ≥ 0 tại chỗ và
        /// chiều cao tương đối (hệ số HeightFactor). Shader cộng véc-tơ (nghiêng sẵn theo hướng lá × (0,3 + 0,9·băm) + gió
        /// theo hướng gió + giẫm); hàm này là trường hợp lá cùng hướng gió, mặc định băm = 1 (lá cao nhất), không giẫm.
        /// </summary>
        public static float BendAngle(float windAmp, float gust, float relHeight, float bladeHash = 1f)
        {
            float a = BendBase * relHeight * (0.3f + 0.9f * Mathf.Clamp01(bladeHash))
                    + Mathf.Max(0f, windAmp) * BendWind * (0.35f + Mathf.Max(0f, gust));
            return Mathf.Clamp(a, 0f, BendMax);
        }

        /// <summary>
        /// Điểm trên lá cong theo cung tròn (giữ chiều dài lá): trả (ngang, đứng) theo đơn vị chiều cao lá tại t với góc
        /// cong theta. theta = 0: (0, t).
        /// </summary>
        public static Vector2 Arc(float theta, float t)
        {
            if (theta < 1e-3f) return new Vector2(0f, t);
            float a = theta * t;
            return new Vector2((1f - Mathf.Cos(a)) / theta, Mathf.Sin(a) / theta);
        }
    }
}
