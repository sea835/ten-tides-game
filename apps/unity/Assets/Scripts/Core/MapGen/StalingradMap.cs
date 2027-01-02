// Thành Phố Stalingrad: rải cây (phố đổ nát, thảo nguyên) và cỏ. Port packages/content/src/warStalingrad.ts (trees, grass,
// BLOCKS, onStreet, balkaCut-free TRENCHES, SITES). Không có mìn.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class StalingradMap
    {
        private const double Bank = 268;
        private const double KurganX = -10;
        private const double KurganZ = 170;
        private const double KurganR = 78;
        private const double RailX = -50;

        private static readonly Pt[] Balka =
        {
            new Pt(-120, -100), new Pt(-40, -112), new Pt(40, -104), new Pt(130, -116), new Pt(210, -108), new Pt(Bank + 10, -112),
        };

        private static double Inland(double x, double z) => Bank - x + 3 * Math.Sin(z * 0.03);

        private const double KurganH = 24;
        /// <summary>Khe Tsaritsa và hai chỗ lấp (TS: BALKA_FILLS).</summary>
        private static readonly double[] BalkaFills = { -40, 130 };

        /// <summary>Độ cao thô (TS: raw): bờ sông dốc, Kurgan, thảo nguyên gợn.</summary>
        public static double Raw(double x, double z)
        {
            double off = Inland(x, z);
            if (off < 0) return -1.5 * Geo.Smooth(0, 6, -off) - 7 * Geo.Smooth(6, 40, -off);
            // Bờ sông dốc đứng cao 6 m (vách đất sét), thành phố trên cao.
            double h = 4 + 4 * Geo.Smooth(2, 16, off) + 1.2 * Math.Sin(x * 0.021) * Math.Cos(z * 0.018) + 0.6 * Math.Sin((x - z) * 0.05);
            double dk = JsMath.Hypot(x - KurganX, z - KurganZ);
            if (dk < KurganR) h += KurganH * Geo.Smooth(KurganR, 12, dk);
            h += 2.5 * Geo.Smooth(-120, -220, x) * Math.Sin(z * 0.012 + x * 0.01);
            return h;
        }

        public static readonly Site[] Sites =
        {
            SiteTerrain.Make("hqb", -262, 0, 30, 26, 0, Raw),
            SiteTerrain.Make("hqr", 228, 0, 30, 26, Math.PI, Raw),
            SiteTerrain.Make("a", KurganX, KurganZ, 18, 16, 0, Raw),
            SiteTerrain.Make("b", 160, 205, 40, 30, 0, Raw),
            SiteTerrain.Make("c", RailX + 22, 10, 22, 26, 0, Raw),
            SiteTerrain.Make("d", 105, 30, 26, 24, 0, Raw),
            SiteTerrain.Make("e", 70, -175, 26, 22, 0, Raw),
            SiteTerrain.Make("f", -165, 165, 30, 24, 0.15, Raw),
            SiteTerrain.Make("g", -165, -160, 26, 22, -0.2, Raw),
            SiteTerrain.Make("lab", -20, -38, 20, 12, 0, Raw),
        };

        public static readonly Emplacement[] Emplacements =
        {
            new Emplacement("mortar", -25, 160, 0),
            new Emplacement("mortar", 210, 70, -Math.PI / 2),
            new Emplacement("mortar", 210, -70, -Math.PI / 2),
            new Emplacement("mortar", -215, 70, Math.PI / 2),
            new Emplacement("mortar", -215, -70, Math.PI / 2),
            new Emplacement("hmg_nest", 90, 4, -Math.PI / 2),
            new Emplacement("hmg_nest", 5, 150, Math.PI / 2),
            new Emplacement("hmg_nest", 60, -150, Math.PI / 2),
        };

        private static readonly TrenchField TF = new TrenchField(new[]
        {
            // Vòng hào trên đỉnh và sườn Mamayev Kurgan.
            new Trench(Geo.Ring(KurganX, KurganZ, 26, 14, 2)),
            new Trench(Geo.Ring(KurganX, KurganZ, 46, 20, 2.5), depth: 1.4),
            // Tuyến hào thảo nguyên của phe Xanh, tuyến hào bờ sông của phe Đỏ.
            new Trench(Geo.Zigzag(new Pt(-205, -250), new Pt(-205, -40), 3, 8)),
            new Trench(Geo.Zigzag(new Pt(-205, 40), new Pt(-205, 250), 3, 8)),
            new Trench(Geo.Zigzag(new Pt(205, -250), new Pt(205, -40), 3, 8)),
            new Trench(Geo.Zigzag(new Pt(205, 40), new Pt(205, 250), 3, 8)),
            // Hào quanh Nhà Pavlov.
            new Trench(Geo.Zigzag(new Pt(75, 4), new Pt(75, 56), 2, 6)),
            new Trench(Geo.Zigzag(new Pt(136, 4), new Pt(136, 56), 2, 6)),
        });

        /// <summary>Ô phố: lưới 50 m, mỗi ô vài nhà đổ nát, trừ chỗ có khu, đồi, khe, đường sắt (TS: BLOCKS).</summary>
        /// <summary>Nền viện nghiên cứu (nới 2 m): không hố bom, cây.</summary>
        private static bool InLab(double x, double z) => Math.Abs(x + 20) < 24 && Math.Abs(z + 38) < 17;

        private static readonly List<Pt> Blocks = BuildBlocks();

        private static List<Pt> BuildBlocks()
        {
            var output = new List<Pt>();
            for (int x = -110; x <= 220; x += 50)
                for (int z = -280; z <= 280; z += 50)
                {
                    if (Math.Abs(x - RailX) < 22) continue;
                    if (JsMath.Hypot(x - KurganX, z - KurganZ) < KurganR - 6) continue;
                    if (Geo.PolyDist(Balka, x, z) < 26) continue;
                    bool nearSite = false;
                    foreach (var s in Sites)
                        if (s.Id != "lab" && Math.Abs(s.X - x) < s.Rx + 22 && Math.Abs(s.Z - z) < s.Rz + 22) nearSite = true;
                    if (nearSite) continue;
                    output.Add(new Pt(x, z));
                }
            return output;
        }

        /// <summary>Đường phố (giữa các ô) trải nhựa (TS: onStreet).</summary>
        private static bool OnStreet(double x, double z)
        {
            if (x < -135 || x > Bank - 10) return false;
            double mx = ((x + 135) % 50 + 50) % 50;
            double mz = ((z + 305) % 50 + 50) % 50;
            return mx < 4 || mx > 46 || mz < 4 || mz > 46;
        }

        /// <summary>Khe Tsaritsa đào sâu 6 m, hai chỗ lấp thoải (TS: balkaCut).</summary>
        private static double BalkaCut(double x, double z)
        {
            if (z < -150 || z > -70 || x < -130) return 0;
            double d = Geo.PolyDist(Balka, x, z);
            if (d > 16) return 0;
            double fill = Array.Exists(BalkaFills, fx => Math.Abs(x - fx) < 7) ? 0.85 : 0;
            return 6 * (1 - Geo.Smooth(4, 16, d)) * (1 - fill) * Geo.Smooth(-130, -110, x);
        }

        /// <summary>Hố bom trong phố và thảo nguyên (TS: CRATERS, makeRand(1942)).</summary>
        private static readonly CraterField Craters = new CraterField(CraterField.Scatter(new Rand(1942), 140, -240, -300, 250, 300, 1.4, 4,
            (x, z, r) => Blocks.Exists(b => Math.Abs(b.X - x) < 20 + r && Math.Abs(b.Z - z) < 20 + r)
                || Array.Exists(Sites, s => s.Id != "lab" && Math.Abs(s.X - x) < s.Rx + 6 && Math.Abs(s.Z - z) < s.Rz + 6) || Math.Abs(x - RailX) < 8));

        /// <summary>Độ cao trước khi khoét hào: san khu, khe Tsaritsa, đường sắt đắp cao 1,2 m (TS: ground).</summary>
        public static double Ground(double x, double z)
        {
            double h = SiteTerrain.FlattenSites(Sites, x, z, Raw(x, z), 14);
            h -= BalkaCut(x, z);
            if (Math.Abs(x - RailX) < 9) h += 1.2 * (1 - Geo.Smooth(4, 9, Math.Abs(x - RailX)));
            return h;
        }

        /// <summary>Độ cao giải tích đầy đủ (TS: height).</summary>
        public static double Height(double x, double z) => Ground(x, z) - TF.Cut(x, z) + (InLab(x, z) ? 0 : Craters.Offset(x, z));

        public static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            bool Ok(double x, double z)
            {
                if (!(Inland(x, z) > 8 && !TF.Inside(x, z) && Math.Abs(x - RailX) > 12 && !OnStreet(x, z))) return false;
                foreach (var b in Blocks)
                    if (Math.Abs(b.X - x) < 18 && Math.Abs(b.Z - z) < 18) return false;
                return true;
            }
            // Hàng cây trụi lá dọc phố, rừng bạch dương ven thảo nguyên.
            var city = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 160, Groves = 40, Spread = 30, X0 = -130, Z0 = -300, X1 = 250, Z1 = 300, Kind = "broadleaf",
                H0 = 6, H1 = 9, L0 = 0.6, L1 = 0.85, Gap = 5, Ok = Ok,
            });
            var steppe = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 260, Groves = 18, Spread = 50, X0 = -320, Z0 = -320, X1 = -140, Z1 = 320, Kind = "broadleaf",
                H0 = 7, H1 = 11, L0 = 0.75, L1 = 1.05, Gap = 4.5, Ok = Ok, IdFrom = city.Count,
            });
            var all = new List<MapTree>(city);
            all.AddRange(steppe);
            all.RemoveAll(t => InLab(t.X, t.Z));
            return all;
        }

        public static List<GrassPatch> Grass(Rand rand, IScatterWorld world) =>
            WarKit.GrassPatches(rand, world, 50, -320, -300, -140, 300, (x, z) => !TF.Inside(x, z));
    }
}
