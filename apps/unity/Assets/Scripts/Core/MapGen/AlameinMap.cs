// El Alamein (sa mạc): rải cây (chà là, keo gai), cỏ và mìn của hai dải "Vườn Quỷ". Port packages/content/src/warAlamein.ts
// (trees, grass, mines, inBelt, coastZ, MINEBELTS, OASIS, SITES, TRENCHES, EMPLACEMENTS).
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class AlameinMap
    {
        private const double BeltHalf = 9;
        private const double OasisX = -112;
        private const double OasisZ = -136;
        private const double OasisR = 16;
        private const double RoadZ = 158;
        private const double RailZ = 168;

        /// <summary>Hai dải bãi mìn bắc nam; gaps là các lối mở (z) qua dải (TS: MINEBELTS).</summary>
        private static readonly (double x, double[] gaps)[] MineBelts =
        {
            (-75, new double[] { -170, -20, 110 }),
            (75, new double[] { -120, 20, 120 }),
        };

        private static double CoastZ(double x) => 222 + 5 * Math.Sin(x * 0.025) + 2 * Math.Sin(x * 0.09);

        private static bool InBelt(double x, double z)
        {
            foreach (var belt in MineBelts)
            {
                if (Math.Abs(x - belt.x) > BeltHalf || z > 145 || z < -260) continue;
                foreach (double g in belt.gaps)
                    if (Math.Abs(z - g) < 8) return false;
                return true;
            }
            return false;
        }

        // Địa hình giải tích (TS: RIDGE, KIDNEY, EISA, OASIS, raw); khai báo trước Sites vì Sites gọi Raw.
        private static readonly Pt[] Ridge = { new Pt(-130, -50), new Pt(-40, -64), new Pt(40, -56), new Pt(150, -66) };
        private static readonly (double x, double z, double r, double h)[] Hills =
        {
            (120, 50, 34, 6), // đồi Kidney
            (-180, 185, 36, 9), // đồi Tel el Eisa
        };

        /// <summary>Độ cao thô (TS: raw): sóng cát, sống núi Ruweisat, đồi, ốc đảo lõm.</summary>
        public static double Raw(double x, double z)
        {
            double off = CoastZ(x) - z;
            if (off < 0) return -1.6 * Geo.Smooth(0, 10, -off) - 8 * Geo.Smooth(10, 70, -off);
            double h = 1.6 * Geo.Smooth(0, 30, off) + 2.2 * Geo.Smooth(30, 90, off);
            // Nửa đông soi gương nửa tây: địa hình lệch thì phe đứng phía tây thắng gần hết.
            double ax = -Math.Abs(x);
            // Đụn cát gợn sóng chạy chéo đông bắc – tây nam (đỉnh tròn, chân thoải).
            double dune = Math.Sin((ax * 0.55 + z) * 0.034 + 0.8 * Math.Sin(ax * 0.011));
            h += 3.4 * Math.Pow(Math.Max(0, dune), 1.6) * Geo.Smooth(40, 110, off);
            h += 0.9 * Math.Sin(ax * 0.05 + z * 0.02) * Geo.Smooth(20, 60, off);
            // Gò đá Ruweisat (quanh cờ C), đồi Kidney, đồi Tel el Eisa.
            double dr = Geo.PolyDist(Ridge, ax, z);
            if (dr < 40) h += 5 * Geo.Smooth(40, 8, dr) * (1 - Geo.Smooth(20, 45, -ax));
            foreach (var hl in Hills)
            {
                double d = JsMath.Hypot(x - hl.x, z - hl.z);
                if (d < hl.r) h += hl.h * Geo.Smooth(hl.r, hl.r * 0.2, d);
            }
            // Ốc đảo: lòng chảo nông có hồ nước.
            double dO = JsMath.Hypot(x - OasisX, z - OasisZ);
            if (dO < OasisR * 2.2) h = Math.Min(h, -0.8 + (h + 0.8) * Geo.Smooth(OasisR * 0.5, OasisR * 2.2, dO));
            return h;
        }

        public static readonly Site[] Sites =
        {
            SiteTerrain.Make("hqb", -262, 0, 30, 26, 0, Raw),
            SiteTerrain.Make("hqr", 262, 0, 30, 26, Math.PI, Raw),
            SiteTerrain.Make("a", -40, 176, 26, 18, 0, Raw),
            SiteTerrain.Make("b", -180, 185, 20, 18, 0.3, Raw),
            SiteTerrain.Make("c", 0, -60, 22, 16, -0.1, Raw),
            SiteTerrain.Make("d", -150, -172, 24, 22, 0.1, Raw),
            SiteTerrain.Make("e", 160, -170, 26, 24, -0.15, Raw),
            SiteTerrain.Make("f", 120, 50, 20, 16, 0.4, Raw),
            SiteTerrain.Make("g", 170, 196, 28, 18, 0, Raw),
        };

        public static readonly Emplacement[] Emplacements =
        {
            new Emplacement("mortar", -110, 60, Math.PI / 2),
            new Emplacement("mortar", -110, -110, Math.PI / 2),
            new Emplacement("mortar", 110, 0, -Math.PI / 2),
            new Emplacement("mortar", 110, -140, -Math.PI / 2),
            new Emplacement("mortar", 0, -48, 0),
            new Emplacement("hmg_nest", -100, -20, Math.PI / 2),
            new Emplacement("hmg_nest", 100, 20, -Math.PI / 2),
            new Emplacement("hmg_nest", -20, 160, Math.PI / 2),
        };

        /// <summary>Hộp chữ nhật bằng hào răng cưa (TS: boxRing).</summary>
        private static List<Pt> BoxRing(double cx, double cz, double rx, double rz)
        {
            // Bốn cạnh nối đầu cuối, bỏ điểm đầu của các cạnh sau (trùng điểm cuối cạnh trước).
            var sides = new[]
            {
                Geo.Zigzag(new Pt(cx - rx, cz - rz), new Pt(cx + rx, cz - rz), 2, 7),
                Geo.Zigzag(new Pt(cx + rx, cz - rz), new Pt(cx + rx, cz + rz), 2, 7),
                Geo.Zigzag(new Pt(cx + rx, cz + rz), new Pt(cx - rx, cz + rz), 2, 7),
                Geo.Zigzag(new Pt(cx - rx, cz + rz), new Pt(cx - rx, cz - rz), 2, 7),
            };
            var pts = new List<Pt>(sides[0]);
            for (int k = 1; k < sides.Length; k++) pts.AddRange(sides[k].GetRange(1, sides[k].Count - 1));
            return pts;
        }

        private static readonly TrenchField TF = new TrenchField(new[]
        {
            new Trench(Geo.Zigzag(new Pt(-30, -40), new Pt(30, -38), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(-30, -82), new Pt(30, -78), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(92, 78), new Pt(150, 78), 2, 6)),
            new Trench(Geo.Zigzag(new Pt(-208, 160), new Pt(-208, 212), 2, 6)),
            // Tuyến phòng thủ hai phe ngay sau bãi mìn.
            new Trench(Geo.Zigzag(new Pt(-100, -240), new Pt(-100, 140), 3, 8)),
            new Trench(Geo.Zigzag(new Pt(100, -240), new Pt(100, 140), 3, 8)),
            // Vòng hào "hộp phòng thủ" quanh hai pháo đài.
            new Trench(BoxRing(-150, -172, 36, 32)),
            new Trench(BoxRing(160, -170, 38, 34)),
        });

        /// <summary>Mìn rải trong hai dải "Vườn Quỷ" (chừa lối mở) (TS: mines).</summary>
        public static List<Pt> Mines(Rand rand)
        {
            var output = new List<Pt>();
            foreach (var belt in MineBelts)
            {
                int n = 0;
                for (int tries = 0; n < 70 && tries < 900; tries++)
                {
                    double x = belt.x + (rand.Next() * 2 - 1) * (BeltHalf - 1);
                    double z = -250 + rand.Next() * 390;
                    bool close = false;
                    foreach (var m in output)
                        if (JsMath.Hypot(m.X - x, m.Z - z) < 3) close = true;
                    if (!InBelt(x, z) || close) continue;
                    output.Add(new Pt(x, z));
                    n++;
                }
            }
            return output;
        }

        /// <summary>Độ cao trước khi khoét hào: nền đường ven biển và đường sắt, rồi san khu (TS: ground).</summary>
        public static double Ground(double x, double z)
        {
            double h = Raw(x, z);
            double dz = Math.Abs(z - (RoadZ + RailZ) / 2);
            if (dz < 14 && CoastZ(x) - z > 20) h = h + (2.2 - h) * (1 - Geo.Smooth(9, 14, dz));
            return SiteTerrain.FlattenSites(Sites, x, z, h, 16);
        }

        /// <summary>Độ cao giải tích đầy đủ (TS: height): nền − hào.</summary>
        public static double Height(double x, double z) => Ground(x, z) - TF.Cut(x, z);

        public static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            // Chà là quanh ốc đảo và ven biển, vài bụi keo gai giữa sa mạc.
            var oasis = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 60, Groves = 4, Spread = 50, X0 = OasisX - 20, Z0 = OasisZ - 20, X1 = OasisX + 20, Z1 = OasisZ + 20, Kind = "palm",
                H0 = 6, H1 = 10, L0 = -0.25, L1 = 0.25, Gap = 4,
                Ok = (x, z) => JsMath.Hypot(x - OasisX, z - OasisZ) > OasisR * 0.7,
            });
            var coast = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 70, Groves = 10, Spread = 40, X0 = -300, Z0 = 180, X1 = 300, Z1 = 215, Kind = "palm",
                H0 = 6, H1 = 9, L0 = -0.3, L1 = 0.3, Gap = 5,
                Ok = (x, z) => CoastZ(x) - z > 4 && Math.Abs(z - RoadZ) > 8 && Math.Abs(z - RailZ) > 5,
            });
            var scrub = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 50, Groves = 20, Spread = 60, X0 = -300, Z0 = -300, X1 = 300, Z1 = 140, Kind = "broadleaf",
                H0 = 3, H1 = 4.5, L0 = 0.7, L1 = 1, Gap = 8,
                Ok = (x, z) => !InBelt(x, z) && !TF.Inside(x, z), IdFrom = oasis.Count,
            });
            var all = new List<MapTree>(oasis);
            all.AddRange(coast);
            all.AddRange(scrub);
            return all;
        }

        public static List<GrassPatch> Grass(Rand rand, IScatterWorld world) =>
            WarKit.GrassPatches(rand, world, 14, -260, -260, 260, 150, (x, z) =>
                JsMath.Hypot(x - OasisX, z - OasisZ) < 60 || rand.Next() < 0.15);
    }
}
