using System.Collections.Generic;
using TenTides.Map;
using UnityEngine;

namespace TenTides.GrassView
{
    /// <summary>Bốn đỉnh (x, z) của một khối nhìn từ trên xuống, theo thứ tự vòng (lồi).</summary>
    public readonly struct Footprint
    {
        public readonly Vector2 A, B, C, D;

        public Footprint(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            A = a;
            B = b;
            C = c;
            D = d;
        }
    }

    /// <summary>Đầu vào nướng: lưới Res×Res điểm, mỗi mảng chỉ số [z·Res + x]. Grass = null khi không có kênh cỏ.</summary>
    public sealed class GrassBakeInput
    {
        public int Res;
        /// <summary>Góc (x, z) nhỏ nhất và kích thước vùng (m), theo toạ độ Unity.</summary>
        public Vector2 Origin;
        public Vector2 Size;
        public float[] Height;
        public float[] Grass;
        public float[] Path;
        public IList<Footprint> Boxes;
        public List<PavedAreas.Rect> Paved;
        public float SeaLevel;
        public float DefaultDensity;
        public float Dryness;
        public string Biome;
        public Color[] LayerColors;
        public float[][] LayerWeights;
    }

    /// <summary>Kết quả nướng: độ cao (m, Unity y), mặt nạ R = mật độ cỏ, G = độ khô, và màu đất nền sRGB bên dưới.</summary>
    public sealed class GrassMapData
    {
        public int Res;
        public Vector2 Origin;
        public Vector2 Size;
        public float[] Height;
        public Color32[] Mask;
        public Color32[] GroundColor;
    }

    /// <summary>
    /// Nướng một lần mỗi bản đồ: chỗ nào được mọc cỏ. Cỏ không mọc trong khối (nhà, hộp, công sự), dưới mực nước,
    /// trên dốc đứng (&gt; ~40°), trên đường (kênh path) và nơi kênh cỏ của vân đất thưa. Thuần C#, không gọi Unity API nặng.
    /// </summary>
    public static class GrassBake
    {
        public const float SlopeFullBelow = 0.55f;
        public const float SlopeZeroAbove = 0.9f;
        public const float WaterFadeFrom = 0.2f;
        public const float WaterFadeTo = 0.8f;

        public static GrassMapData Compute(GrassBakeInput input)
        {
            int res = input.Res;
            int n = res * res;
            var outData = new GrassMapData
            {
                Res = res,
                Origin = input.Origin,
                Size = input.Size,
                Height = new float[n],
                Mask = new Color32[n],
                GroundColor = new Color32[n],
            };
            GrassLayout.PaletteFor(input.Biome, out Color fallbackLush, out Color fallbackDry);
            Color fallbackGround = Color.Lerp(fallbackLush, fallbackDry, input.Dryness);
            float cellX = input.Size.x / res;
            float cellZ = input.Size.y / res;

            var blocked = new bool[n];
            if (input.Boxes != null)
            {
                foreach (Footprint f in input.Boxes) Block(f, input.Origin, cellX, cellZ, res, blocked);
            }

            for (int iz = 0; iz < res; iz++)
            {
                for (int ix = 0; ix < res; ix++)
                {
                    int i = iz * res + ix;
                    float h = input.Height[i];
                    outData.Height[i] = h;

                    int xl = ix > 0 ? ix - 1 : ix, xr = ix < res - 1 ? ix + 1 : ix;
                    int zl = iz > 0 ? iz - 1 : iz, zr = iz < res - 1 ? iz + 1 : iz;
                    float dhdx = (input.Height[iz * res + xr] - input.Height[iz * res + xl]) / Mathf.Max(1e-4f, (xr - xl) * cellX);
                    float dhdz = (input.Height[zr * res + ix] - input.Height[zl * res + ix]) / Mathf.Max(1e-4f, (zr - zl) * cellZ);
                    float slope = Mathf.Sqrt(dhdx * dhdx + dhdz * dhdz);

                    float slopeOk = 1f - GrassLayout.Smooth(SlopeFullBelow, SlopeZeroAbove, slope);
                    float waterOk = GrassLayout.Smooth(input.SeaLevel + WaterFadeFrom, input.SeaLevel + WaterFadeTo, h);
                    float grass = input.Grass == null ? input.DefaultDensity : Mathf.Clamp01(input.Grass[i]);
                    float pathOk = input.Path == null ? 1f : 1f - GrassLayout.Smooth(0.35f, 0.7f, input.Path[i]);
                    float boxOk = blocked[i] ? 0f : 1f;

                    float density = grass * slopeOk * waterOk * pathOk * boxOk;
                    if (input.Paved != null) density *= PavedAreas.Keep(input.Paved, input.Origin.x + (ix + 0.5f) * cellX, input.Origin.y + (iz + 0.5f) * cellZ);
                    float dry = input.Grass == null
                        ? input.Dryness
                        : Mathf.Clamp01(input.Dryness + 0.3f * (1f - grass));
                    outData.Mask[i] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(density * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(dry * 255f), 0, 255),
                        0,
                        255);
                    outData.GroundColor[i] = SampleGroundColor(input.LayerColors, input.LayerWeights, i, fallbackGround);
                }
            }
            return outData;
        }

        private static Color32 SampleGroundColor(Color[] layerColors, float[][] layerWeights, int index, Color fallback)
        {
            if (layerColors == null || layerWeights == null || layerColors.Length == 0)
            {
                return fallback;
            }
            float r = 0f, g = 0f, b = 0f, wSum = 0f;
            int count = Mathf.Min(layerColors.Length, layerWeights.Length);
            for (int l = 0; l < count; l++)
            {
                float[] ch = layerWeights[l];
                if (ch == null || index >= ch.Length) continue;
                float w = ch[index];
                if (w <= 0f) continue;
                r += layerColors[l].r * w;
                g += layerColors[l].g * w;
                b += layerColors[l].b * w;
                wSum += w;
            }
            if (wSum <= 1e-4f) return fallback;
            float inv = 1f / wSum;
            return new Color(Mathf.Clamp01(r * inv), Mathf.Clamp01(g * inv), Mathf.Clamp01(b * inv), 1f);
        }

        /// <summary>Đánh dấu các ô tâm nằm trong khối (vòng lồi, tính theo AABB rồi thử từng ô).</summary>
        private static void Block(Footprint f, Vector2 origin, float cellX, float cellZ, int res, bool[] blocked)
        {
            float minX = Mathf.Min(Mathf.Min(f.A.x, f.B.x), Mathf.Min(f.C.x, f.D.x));
            float maxX = Mathf.Max(Mathf.Max(f.A.x, f.B.x), Mathf.Max(f.C.x, f.D.x));
            float minZ = Mathf.Min(Mathf.Min(f.A.y, f.B.y), Mathf.Min(f.C.y, f.D.y));
            float maxZ = Mathf.Max(Mathf.Max(f.A.y, f.B.y), Mathf.Max(f.C.y, f.D.y));
            int x0 = Mathf.Clamp(Mathf.FloorToInt((minX - origin.x) / cellX - 0.5f), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((maxX - origin.x) / cellX - 0.5f), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((minZ - origin.y) / cellZ - 0.5f), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((maxZ - origin.y) / cellZ - 0.5f), 0, res - 1);
            for (int iz = z0; iz <= z1; iz++)
            {
                for (int ix = x0; ix <= x1; ix++)
                {
                    var p = new Vector2(origin.x + (ix + 0.5f) * cellX, origin.y + (iz + 0.5f) * cellZ);
                    if (InsideConvex(p, f)) blocked[iz * res + ix] = true;
                }
            }
        }

        /// <summary>
        /// Đổi danh sách khối của bản đồ sang các đa giác mặt bằng (x, z) trong hệ toạ độ Unity để loại cỏ.
        /// Nở thêm `padding` (m) quanh khối để lọc song tuyến của ảnh mặt nạ không làm rò cỏ vào mép sàn bê tông.
        /// </summary>
        public static List<Footprint> BuildFootprints(IList<BoxPlacement> boxes, float padding = 0f)
        {
            var list = new List<Footprint>(boxes != null ? boxes.Count : 0);
            if (boxes == null) return list;

            float pad = Mathf.Max(0f, padding);
            for (int i = 0; i < boxes.Count; i++)
            {
                BoxPlacement b = boxes[i];
                if (b == null) continue;
                Vector3 c = new Vector3(-b.x, b.y, b.z);
                Quaternion q = MapLoader.BoxRotation(b);
                float hx = b.w * 0.5f + pad;
                float hz = b.d * 0.5f + pad;
                list.Add(new Footprint(
                    CornerXZ(c, q, -hx, -hz),
                    CornerXZ(c, q, hx, -hz),
                    CornerXZ(c, q, hx, hz),
                    CornerXZ(c, q, -hx, hz)));
            }
            return list;
        }

        private static Vector2 CornerXZ(Vector3 centre, Quaternion q, float lx, float lz)
        {
            Vector3 p = centre + q * new Vector3(lx, 0f, lz);
            return new Vector2(p.x, p.z);
        }

        /// <summary>Điểm nằm trong tứ giác lồi (mọi cạnh cùng chiều với tâm).</summary>
        public static bool InsideConvex(Vector2 p, Footprint f)
        {
            Vector2[] v = { f.A, f.B, f.C, f.D };
            float sign = 0f;
            for (int k = 0; k < 4; k++)
            {
                Vector2 a = v[k];
                Vector2 b = v[(k + 1) & 3];
                float cross = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (cross == 0f) continue;
                if (sign == 0f) sign = Mathf.Sign(cross);
                else if (Mathf.Sign(cross) != sign) return false;
            }
            return true;
        }
    }
}
