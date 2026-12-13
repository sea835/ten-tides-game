// Địa hình giải tích (TS: heightAt, siteOn, flattenSites, CraterField, scatterCraters của packages/content/src). Đây là nguồn
// độ cao cho rải cây/cỏ/đồ vặt và kiểm tra va chạm, khớp TS; HeightField (height.r16) chỉ dùng để hiển thị.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    /// <summary>Độ cao giải tích tại (x, z) (TS: world.heightAt).</summary>
    public interface ITerrain
    {
        double HeightAt(double x, double z);
    }

    /// <summary>Địa hình giải tích của một bản đồ, lấy từ một hàm (ví dụ DienBienMap.Height).</summary>
    public sealed class WarTerrain : ITerrain
    {
        private readonly Func<double, double, double> _height;

        public WarTerrain(Func<double, double, double> height) { _height = height; }

        public double HeightAt(double x, double z) => _height(x, z);
    }

    /// <summary>Khu: độ cao nền và san phẳng (TS: siteOn, flattenSites, padded trong warKit.ts).</summary>
    public static class SiteTerrain
    {
        /// <summary>Bãi đỗ xe tăng của căn cứ nhô ra tới u = rx + 21 (TS: HQ_APRON).</summary>
        private const double HqApron = 24;
        private static readonly Dictionary<Site, Site> PaddedCache = new Dictionary<Site, Site>();

        /// <summary>Khu có độ nền h: ghi sẵn nếu không NaN, không thì lấy raw ở tâm làm tròn nửa mét, tối thiểu 2 (TS: siteOn).</summary>
        public static Site Make(string id, double x, double z, double rx, double rz, double rot, Func<double, double, double> raw, double h = double.NaN)
        {
            double level = double.IsNaN(h) ? Math.Max(2, JsMath.Round(raw(x, z) * 2) / 2) : h;
            return new Site(id, x, z, rx, rz, rot) { H = level };
        }

        /// <summary>Nền khu có đệm bãi đỗ xe tăng cho căn cứ "hq…" (TS: padded).</summary>
        private static Site Padded(Site s)
        {
            if (!s.Id.StartsWith("hq", StringComparison.Ordinal)) return s;
            if (PaddedCache.TryGetValue(s, out Site p)) return p;
            double u = HqApron / 2;
            p = new Site(s.Id, s.X + u * Math.Cos(s.Rot), s.Z - u * Math.Sin(s.Rot), s.Rx + u, s.Rz, s.Rot) { H = s.H };
            PaddedCache[s] = p;
            return p;
        }

        /// <summary>Nền h san về độ cao từng khu trong `blend` mét ngoài mép (TS: flattenSites).</summary>
        public static double FlattenSites(IReadOnlyList<Site> sites, double x, double z, double h, double blend = 18)
        {
            // for theo chỉ số: foreach trên IReadOnlyList đóng hộp enumerator, mỗi lần HeightAt của xe cấp phát (wave M perf-gc2).
            for (int i = 0; i < sites.Count; i++)
            {
                var s = Padded(sites[i]);
                if (SiteMath.FarFrom(s, x, z, blend)) continue;
                double o = SiteMath.Outside(s, x, z);
                if (o > blend) continue;
                h = Geo.Lerp(h, s.H, 1 - Geo.Smooth(0, blend, o));
            }
            return h;
        }
    }

    /// <summary>Hố bom (TS: scatterCraters): tâm, bán kính R, độ sâu D.</summary>
    public sealed class Crater
    {
        public double X, Z, R, D;
    }

    /// <summary>Độ cao cộng thêm của hố bom (TS: CraterField). Chia ô 32 m như bản TS, thứ tự cộng giữ nguyên.</summary>
    public sealed class CraterField
    {
        private readonly Dictionary<long, List<Crater>> _cells = new Dictionary<long, List<Crater>>();

        public CraterField(IEnumerable<Crater> craters)
        {
            foreach (var c in craters)
            {
                double pad = c.R * 1.4;
                for (int gx = (int)Math.Floor((c.X - pad) / 32); gx <= (int)Math.Floor((c.X + pad) / 32); gx++)
                    for (int gz = (int)Math.Floor((c.Z - pad) / 32); gz <= (int)Math.Floor((c.Z + pad) / 32); gz++)
                    {
                        long key = CellKey(gx, gz);
                        if (!_cells.TryGetValue(key, out List<Crater> list)) _cells[key] = list = new List<Crater>();
                        list.Add(c);
                    }
            }
        }

        private static long CellKey(int gx, int gz) => (long)gx * 4096 + gz;

        public double Offset(double x, double z)
        {
            if (!_cells.TryGetValue(CellKey((int)Math.Floor(x / 32), (int)Math.Floor(z / 32)), out List<Crater> list)) return 0;
            double h = 0;
            foreach (var c in list)
            {
                double t = JsMath.Hypot(x - c.X, z - c.Z) / c.R;
                if (t >= 1.4) continue;
                if (t < 1) h -= c.D * (1 - t * t) * (1 - t * t * 0.3);
                else h += c.D * 0.3 * Math.Sin(((t - 1) / 0.4) * Math.PI) * (t < 1.2 ? 1 : 0.6);
            }
            return h;
        }

        /// <summary>Rải tối đa n hố trong hình chữ nhật, bỏ chỗ avoid trả true (TS: scatterCraters, cùng thứ tự gọi rand).</summary>
        public static List<Crater> Scatter(Rand rand, int n, double x0, double z0, double x1, double z1, double r0, double r1, Func<double, double, double, bool> avoid = null)
        {
            var output = new List<Crater>();
            for (int tries = 0; output.Count < n && tries < n * 8; tries++)
            {
                double r = r0 + (r1 - r0) * rand.Next() * rand.Next();
                double x = x0 + (x1 - x0) * rand.Next();
                double z = z0 + (z1 - z0) * rand.Next();
                if (avoid != null && avoid(x, z, r)) continue;
                output.Add(new Crater { X = x, Z = z, R = r, D = r * (0.28 + rand.Next() * 0.12) });
            }
            return output;
        }
    }
}
