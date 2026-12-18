// Địa Ngục Verdun: rải cây (rừng cháy) và cỏ. Port packages/content/src/warVerdun.ts (trees, grass, frontLine, RIVER, SITES,
// TRENCHES). Không có mìn.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class VerdunMap
    {
        private const double Half = 330;
        private static readonly Pt[] River =
        {
            new Pt(-290, 62), new Pt(-250, 58), new Pt(-180, 78), new Pt(-110, 70), new Pt(-40, 88),
            new Pt(30, 72), new Pt(100, 84), new Pt(175, 66), new Pt(250, 74), new Pt(290, 66),
        };
        private const double RiverBank = 18;
        private const double RiverBed = 9;
        private const double RiverFloor = -2.6;
        private const double FordFloor = -0.7;
        private const double BridgeX = 0;
        private static readonly double[] Fords = { -60, 60 };

        // Đồi dựng địa hình giải tích (TS: HILLS); khai báo trước Sites vì Sites gọi Raw.
        private static readonly (double x, double z, double r, double h)[] Hills =
        {
            (-170, 120, 55, 12), (-160, -130, 55, 11), (170, 125, 55, 11), (165, -125, 55, 12), (0, 150, 70, 10), (15, -150, 60, 8),
        };

        /// <summary>Độ cao thô (TS: raw): gợn, đồi, và mép bản đồ cao dần.</summary>
        public static double Raw(double x, double z)
        {
            double h = 4 + 2.6 * Math.Sin(x * 0.017 + 0.3) * Math.Cos(z * 0.014 + 0.8) + 1.4 * Math.Sin((x + z) * 0.029) + 0.7 * Math.Cos(x * 0.06 - z * 0.05);
            foreach (var hl in Hills)
            {
                double d = JsMath.Hypot(x - hl.x, z - hl.z);
                if (d < hl.r) h += hl.h * Geo.Smooth(hl.r, hl.r * 0.2, d);
            }
            h += 10 * Geo.Smooth(Half - 50, Half - 5, Math.Max(Math.Abs(x), Math.Abs(z)));
            return h;
        }

        private static double RiverZ(double x)
        {
            if (x <= River[0].X) return River[0].Z;
            for (int i = 1; i < River.Length; i++)
            {
                double x1 = River[i].X, z1 = River[i].Z;
                if (x <= x1)
                {
                    double x0 = River[i - 1].X, z0 = River[i - 1].Z;
                    return z0 + ((z1 - z0) * (x - x0)) / (x1 - x0);
                }
            }
            return River[River.Length - 1].Z;
        }

        private static readonly double BridgeZ = RiverZ(BridgeX);
        private static readonly double BridgeTop = Math.Round(((Raw(BridgeX, BridgeZ - 19) + Raw(BridgeX, BridgeZ + 19)) / 2) * 2) / 2;

        public static readonly Site[] Sites =
        {
            SiteTerrain.Make("hqb", -262, 0, 30, 26, 0, Raw),
            SiteTerrain.Make("hqr", 262, 0, 30, 26, Math.PI, Raw),
            SiteTerrain.Make("a", 0, 150, 32, 26, 0, Raw),
            SiteTerrain.Make("b", 15, -150, 24, 20, 0.1, Raw),
            SiteTerrain.Make("c", 0, 0, 28, 24, 0, Raw),
            SiteTerrain.Make("d", -170, 120, 20, 18, 0.2, Raw),
            SiteTerrain.Make("e", -160, -130, 20, 18, -0.2, Raw),
            SiteTerrain.Make("f", 170, 125, 20, 18, 0.3, Raw),
            SiteTerrain.Make("g", 165, -125, 20, 18, -0.3, Raw),
        };

        public static readonly Emplacement[] Emplacements =
        {
            new Emplacement("mortar", -210, 60, Math.PI / 2),
            new Emplacement("mortar", -210, -70, Math.PI / 2),
            new Emplacement("mortar", 210, 60, -Math.PI / 2),
            new Emplacement("mortar", 210, -70, -Math.PI / 2),
            new Emplacement("mortar", 0, 168, Math.PI),
            new Emplacement("hmg_nest", -122, 30, Math.PI / 2),
            new Emplacement("hmg_nest", -122, -60, Math.PI / 2),
            new Emplacement("hmg_nest", 122, -30, -Math.PI / 2),
            new Emplacement("hmg_nest", 122, 60, -Math.PI / 2),
        };

        /// <summary>Tuyến hào chạy bắc nam ở hoành độ x (răng cưa), chừa khoảng trống ở các khu và sông (TS: frontLine).</summary>
        private static List<List<Pt>> FrontLine(double x, double amp)
        {
            var output = new List<List<Pt>>();
            var cur = new List<Pt>();
            int k = 0;
            for (double z = -300; z <= 300; k++, z += 8)
            {
                double px = x + (k % 2 == 1 ? amp : -amp) + 3 * Math.Sin(z * 0.02);
                bool blocked = Geo.PolyDist(River, px, z) < RiverBank + 4;
                foreach (var s in Sites)
                    if (Math.Abs(s.X - x) < s.Rx + 8 && Math.Abs(s.Z - z) < s.Rz + 8) blocked = true;
                if (blocked)
                {
                    if (cur.Count > 2) output.Add(cur);
                    cur = new List<Pt>();
                    continue;
                }
                cur.Add(new Pt(px, z));
            }
            if (cur.Count > 2) output.Add(cur);
            return output;
        }

        private static readonly TrenchField TF = BuildTrenchField();

        private static TrenchField BuildTrenchField()
        {
            var trenches = new List<Trench>();
            // Tiền tuyến, hào yểm trợ của hai phe.
            foreach (var p in FrontLine(-115, 3)) trenches.Add(new Trench(p));
            foreach (var p in FrontLine(-200, 2.5)) trenches.Add(new Trench(p, depth: 1.6));
            foreach (var p in FrontLine(115, 3)) trenches.Add(new Trench(p));
            foreach (var p in FrontLine(200, 2.5)) trenches.Add(new Trench(p, depth: 1.6));
            // Hào giao thông nối tiền tuyến với hào yểm trợ và căn cứ (bỏ z = 100 vì sát bờ sông Meuse).
            foreach (double z in new[] { -90, -30, 40, 170 })
            {
                trenches.Add(new Trench(Geo.Zigzag(new Pt(-197, z), new Pt(-118, z + 6), 2, 7)));
                trenches.Add(new Trench(Geo.Zigzag(new Pt(197, z), new Pt(118, z - 6), 2, 7)));
            }
            trenches.Add(new Trench(Geo.Zigzag(new Pt(-207, 8), new Pt(-203, 6), 2, 6)));
            trenches.Add(new Trench(Geo.Zigzag(new Pt(207, -8), new Pt(203, -6), 2, 6)));
            return new TrenchField(trenches);
        }

        /// <summary>Hào sâu quanh pháo đài Douaumont, chừa cầu đất phía nam (TS: MOAT, moatCut).</summary>
        private const double MoatX = 0, MoatZ = 150, MoatRx = 40, MoatRz = 33, MoatW = 4, MoatDepth = 3;
        private static double MoatCut(double x, double z)
        {
            double dx = Math.Max(0, Math.Abs(x - MoatX) - MoatRx);
            double dz = Math.Max(0, Math.Abs(z - MoatZ) - MoatRz);
            double inner = Math.Max(Math.Abs(x - MoatX) - MoatRx, Math.Abs(z - MoatZ) - MoatRz);
            double d = dx != 0 || dz != 0 ? JsMath.Hypot(dx, dz) : -Math.Min(MoatRx - Math.Abs(x - MoatX), MoatRz - Math.Abs(z - MoatZ));
            if (inner < -MoatW * 2 || d > MoatW) return 0;
            if (Math.Abs(x - MoatX) < 4 && z < MoatZ) return 0;
            return MoatDepth * (1 - Geo.Smooth(MoatW * 0.4, MoatW, Math.Abs(d)));
        }

        /// <summary>Vùng đất không người chi chít hố bom (TS: CRATERS, makeRand 1916 rồi 1917).</summary>
        private static readonly CraterField Craters = BuildCraters();

        private static CraterField BuildCraters()
        {
            var all = CraterField.Scatter(new Rand(1916), 380, -105, -300, 105, 300, 1.4, 5,
                (x, z, r) => Geo.PolyDist(River, x, z) < RiverBank + 4 || Array.Exists(Sites, s => Math.Abs(s.X - x) < s.Rx + 4 && Math.Abs(s.Z - z) < s.Rz + 4));
            all.AddRange(CraterField.Scatter(new Rand(1917), 160, -240, -300, 240, 300, 1.2, 3.5,
                (x, z, r) => Geo.PolyDist(River, x, z) < RiverBank + 4 || TF.Cut(x, z) > 0 || Array.Exists(Sites, s => Math.Abs(s.X - x) < s.Rx + 6 && Math.Abs(s.Z - z) < s.Rz + 6) || Math.Abs(x) > 228));
            return new CraterField(all);
        }

        /// <summary>Độ cao đáy sông theo x (TS: riverFloor): hai khúc cạn -0,7 m, đoạn còn lại -2,6 m.</summary>
        private static double RiverFloorAt(double x)
        {
            double dx = double.PositiveInfinity;
            foreach (double fx in Fords) dx = Math.Min(dx, Math.Abs(x - fx));
            return Geo.Lerp(FordFloor, RiverFloor, Geo.Smooth(9, 15, dx));
        }

        /// <summary>Độ cao trước khi khoét hào: san khu, trừ hào Douaumont, đầu cầu và lòng sông Meuse (TS: ground).</summary>
        public static double Ground(double x, double z)
        {
            double h = SiteTerrain.FlattenSites(Sites, x, z, Raw(x, z), 16) - MoatCut(x, z);
            double bx = Math.Abs(x - BridgeX);
            double bz = Math.Abs(z - BridgeZ);
            if (bx < 16 && bz < 30) h = Geo.Lerp(h, BridgeTop, (1 - Geo.Smooth(5, 16, bx)) * (1 - Geo.Smooth(18, 30, bz)));
            if (z > 30 && z < 120)
            {
                double d = Geo.PolyDist(River, x, z);
                if (d < RiverBank)
                {
                    double floor = RiverFloorAt(x);
                    h = Math.Min(h, floor + (h - floor) * Geo.Smooth(RiverBed, RiverBank, d));
                }
            }
            return h;
        }

        /// <summary>Độ cao giải tích đầy đủ (TS: height).</summary>
        public static double Height(double x, double z) => Ground(x, z) - TF.Cut(x, z) + Craters.Offset(x, z);

        public static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            // Rừng cháy: thân cao trơ trụi, tán nhỏ lơ thơ; còn rừng sau hai tuyến hào (né lòng và bờ sông).
            bool Ok(double x, double z) => Geo.PolyDist(River, x, z) > RiverBank + 3 && !TF.Inside(x, z) && Math.Abs(x) < Half - 6 && Math.Abs(z) < Half - 6;
            var burnt = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 220, Groves = 40, Spread = 44, X0 = -200, Z0 = -300, X1 = 200, Z1 = 300, Kind = "broadleaf",
                H0 = 5, H1 = 9, L0 = 0.3, L1 = 0.55, Gap = 5, Ok = Ok,
            });
            var woods = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 420, Groves = 26, Spread = 60, X0 = -320, Z0 = -320, X1 = 320, Z1 = 320, Kind = "broadleaf",
                H0 = 7, H1 = 11, L0 = 0.85, L1 = 1.2, Gap = 4.5, Ok = (x, z) => Ok(x, z) && Math.Abs(x) > 205, IdFrom = burnt.Count,
            });
            var all = new List<MapTree>(burnt);
            all.AddRange(woods);
            return all;
        }

        public static List<GrassPatch> Grass(Rand rand, IScatterWorld world) =>
            WarKit.GrassPatches(rand, world, 40, -300, -300, 300, 300, (x, z) => Math.Abs(x) > 210 && !TF.Inside(x, z) && Geo.PolyDist(River, x, z) > RiverBank);
    }
}
