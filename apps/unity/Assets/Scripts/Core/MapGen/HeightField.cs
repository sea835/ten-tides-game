// Độ cao bản đồ chiến trường từ height.r16 (scripts/unity/export.ts). Nội suy đúng như lưới địa hình web (fieldHeight
// trong apps/client/src/game/terrainField.ts): mỗi ô chia hai tam giác theo đường chéo u + v ≤ 1.
// Không đọc file ở đây: Load() chỉ là tiện ích đọc byte (System.IO dùng được trong Unity).
// CHỈ DÙNG CHO HIỂN THỊ (render địa hình): logic gameplay (rải đồ vặt, va chạm, server) dùng độ cao giải tích
// ITerrain/WarTerrain (khớp heightAt của TS tới ~1e-14 m), không dùng lưới r16 này.
using System.IO;

namespace TenTides.Core.MapGen
{
    public sealed class HeightField
    {
        private readonly double[] _h;
        public readonly int Resolution;
        /// <summary>Nửa cạnh bản đồ (m): mẫu (i, j) ở x = −Half + i·Spacing, z = −Half + j·Spacing.</summary>
        public readonly double Half;
        public readonly double Spacing;

        /// <summary>Giải mã uint16 little-endian; h(m) = min + v / 65535 · (max − min) như meta.json (decode).</summary>
        public HeightField(byte[] r16, int resolution, double half, double minHeight, double maxHeight)
        {
            int n = resolution * resolution;
            if (r16.Length < n * 2) throw new InvalidDataException($"height.r16: cần {n * 2} byte, có {r16.Length}");
            Resolution = resolution;
            Half = half;
            Spacing = half * 2 / (resolution - 1);
            _h = new double[n];
            for (int k = 0; k < n; k++)
            {
                int v = r16[2 * k] | (r16[2 * k + 1] << 8);
                _h[k] = minHeight + v / 65535.0 * (maxHeight - minHeight);
            }
        }

        /// <summary>Đọc height.r16 từ đường dẫn (thông số lấy từ meta.json).</summary>
        public static HeightField Load(string r16Path, int resolution, double half, double minHeight, double maxHeight) =>
            new HeightField(File.ReadAllBytes(r16Path), resolution, half, minHeight, maxHeight);

        /// <summary>Độ cao tại (x, z) theo nội suy tam giác của lưới (TS: fieldHeight).</summary>
        public double HeightAt(double x, double z)
        {
            double fx = (x + Half) / Spacing;
            double fz = (z + Half) / Spacing;
            int ix = System.Math.Max(0, System.Math.Min(Resolution - 2, (int)System.Math.Floor(fx)));
            int iz = System.Math.Max(0, System.Math.Min(Resolution - 2, (int)System.Math.Floor(fz)));
            double u = fx - ix;
            double v = fz - iz;
            double a = _h[iz * Resolution + ix];
            double b = _h[iz * Resolution + ix + 1];
            double c = _h[(iz + 1) * Resolution + ix];
            double d = _h[(iz + 1) * Resolution + ix + 1];
            return u + v <= 1 ? a + (b - a) * u + (c - a) * v : d + (c - d) * (1 - u) + (b - d) * (1 - v);
        }
    }
}
