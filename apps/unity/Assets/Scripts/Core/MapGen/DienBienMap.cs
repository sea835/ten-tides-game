// Lòng Chảo Điện Biên: rải cây và cỏ. Port packages/content/src/warDienBien.ts (trees, grass, RIVER, RUNWAY, basinE,
// SITES, TRENCHES). Không có mìn.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class DienBienMap
    {
        private const double Half = 336;
        private const double BasinAx = 300;
        private const double BasinAz = 168;
        private static readonly Pt[] River =
        {
            new Pt(40, 340), new Pt(30, 165), new Pt(14, 62), new Pt(24, 0), new Pt(10, -82), new Pt(26, -172), new Pt(16, -340),
        };
        private const double RiverBank = 18;
        private const double RiverBed = 9;
        private const double RiverFloor = -2.6;
        private const double FordFloor = -0.7;
        private static readonly double[] Fords = { 95, -150 };
        private const double RunwayX = -120;
        private const double RunwayHalf = 14;
        /// <summary>Sân đỗ phía tây đường băng (TS: APRON): không cây, cỏ, hố bom; nền san phẳng.</summary>
        private static bool OnApron(double x, double z) => x > -164 && x < -134 && z > -80 && z < 18;

        // Đồi dựng địa hình giải tích (TS: HILLS); phải khai báo trước Sites vì Sites gọi Raw.
        private static readonly (double x, double z, double r, double h)[] Hills =
        {
            (175, 120, 46, 13), (-60, 150, 42, 14), (70, -15, 38, 11), (78, 42, 24, 6), (112, -62, 24, 6),
            (-150, -120, 42, 10), (60, -155, 36, 9), (-200, 110, 40, 7), (200, -115, 38, 7),
        };

        /// <summary>Độ cao thô (TS: raw): lòng chảo 2,2 m, vòng núi dựng đứng, đồi.</summary>
        public static double Raw(double x, double z)
        {
            double e = BasinE(x, z);
            double h = 2.2 + 0.35 * Math.Sin(x * 0.03 + 0.4) * Math.Cos(z * 0.027);
            double up = Geo.Smooth(0.96, 1.5, e);
            h += up * (30 + 7 * Math.Sin(x * 0.021 + 1.3) * Math.Cos(z * 0.017) + 4 * Math.Sin((x + z) * 0.04));
            foreach (var hl in Hills)
            {
                double d = JsMath.Hypot(x - hl.x, z - hl.z);
                if (d < hl.r) h += hl.h * Geo.Smooth(hl.r, hl.r * 0.18, d) * (0.9 + 0.1 * Math.Sin(x * 0.2 + z * 0.15));
            }
            return h;
        }

        public static readonly Site[] Sites =
        {
            SiteTerrain.Make("hqb", -262, 0, 30, 26, 0, Raw),
            SiteTerrain.Make("hqr", 262, 0, 30, 26, Math.PI, Raw),
            SiteTerrain.Make("a", 175, 120, 20, 18, 0.4, Raw),
            SiteTerrain.Make("b", -60, 150, 20, 18, -0.3, Raw),
            SiteTerrain.Make("c", 70, -15, 22, 20, 0.15, Raw),
            SiteTerrain.Make("d", -30, 10, 22, 20, 0, Raw),
            SiteTerrain.Make("e", RunwayX, -30, 18, 34, 0, Raw),
            SiteTerrain.Make("f", 60, -155, 20, 18, 0.2, Raw),
            SiteTerrain.Make("g", -150, -120, 20, 18, -0.5, Raw),
            SiteTerrain.Make("school", -32, -17, 20, 18, Math.PI, Raw, Math.Max(2, JsMath.Round(Raw(-30, 10) * 2) / 2)),
        };

        private static readonly Site[] ApronPad = { new Site("apron", -149, -31, 15, 49, 0) { H = 2 } };

        public static readonly Emplacement[] Emplacements =
        {
            new Emplacement("mortar", 160, 104, -2.2),
            new Emplacement("mortar", -46, 136, 2.6),
            new Emplacement("mortar", 56, -30, -1.6),
            new Emplacement("mortar", -136, -106, 1.2),
            new Emplacement("mortar", -48, 30, 1.6),
            new Emplacement("hmg_nest", 97, -14, -Math.PI / 2),
            new Emplacement("hmg_nest", -8, 30, Math.PI / 2),
        };

        /// <summary>Nền trường (nới 2 m): không hố bom, cây, cỏ.</summary>
        private static bool InSchool(double x, double z) => Math.Abs(x + 32) < 22 && Math.Abs(z + 17) < 20;

        /// <summary>Vòng hào quanh hầm chỉ huy, cắt cung nam đi ngang sân trường (TS: TRENCHES[0]).</summary>
        private static Pt[] CommandRing()
        {
            var r = Geo.Ring(-30, 10, 34, 16, 2.2);
            var output = new List<Pt> { r[14], r[15] };
            for (int i = 0; i < 10; i++) output.Add(r[i]);
            output.Add(new Pt(-56, -9.8));
            return output.ToArray();
        }

        private static readonly TrenchField TF = new TrenchField(new[]
        {
            new Trench(CommandRing()),
            // Hai đầu hào cắt nông dần về phía sân: lối đi vào (TS: ENTRIES).
            new Trench(new[] { Geo.Ring(-30, 10, 34, 16, 2.2)[14], new Pt(-9.1, -13.8) }, depth: 1),
            new Trench(new[] { new Pt(-9.1, -13.8), new Pt(-10.7, -15) }, depth: 0.5),
            new Trench(new[] { new Pt(-56, -9.8), new Pt(-54.4, -11) }, depth: 1),
            new Trench(new[] { new Pt(-54.4, -11), new Pt(-52.8, -12.3) }, depth: 0.5),
            new Trench(Geo.Ring(70, -15, 27, 14, 2), depth: 1.4),
            new Trench(Geo.Ring(175, 120, 23, 12, 1.8), depth: 1.3),
            new Trench(Geo.Ring(-150, -120, 23, 12, 1.8), depth: 1.3),
            new Trench(Geo.Zigzag(new Pt(-226, 22), new Pt(-140, 34), 3, 7)),
            new Trench(Geo.Zigzag(new Pt(-98, 26), new Pt(-64, 16), 2.5, 6)),
            new Trench(Geo.Zigzag(new Pt(226, -22), new Pt(150, -34), 3, 7)),
            new Trench(Geo.Zigzag(new Pt(150, -34), new Pt(97, -22), 2.5, 6)),
            new Trench(Geo.Zigzag(new Pt(-58, 128), new Pt(-36, 46), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(62, -135), new Pt(70, -43), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(-170, -100), new Pt(-170, 90), 3, 8)),
            new Trench(Geo.Zigzag(new Pt(170, -100), new Pt(182, 96), 3, 8)),
            new Trench(Geo.Zigzag(new Pt(-200, -40), new Pt(-150, -100), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(195, 40), new Pt(175, 96), 2.5, 7)),
        });

        private static double BasinE(double x, double z) => JsMath.Hypot(x / BasinAx, z / BasinAz);

        /// <summary>Hố bom quanh đồi A1, hầm Đờ Cát và sân bay (TS: CRATERS, makeRand(1954)).</summary>
        private static readonly CraterField Craters = new CraterField(CraterField.Scatter(new Rand(1954), 70, -110, -90, 140, 80, 1.6, 4.2,
            (x, z, r) => Geo.PolyDist(River, x, z) < RiverBank + 4 || Math.Abs(x - RunwayX) < RunwayHalf + 4 || Array.Exists(Sites, s => s.Id != "school" && JsMath.Hypot(s.X - x, s.Z - z) < 14)));

        /// <summary>Độ cao đáy sông theo z (TS: riverFloor): hai khúc cạn -0,7 m, đoạn còn lại -2,6 m.</summary>
        private static double RiverFloorAt(double z)
        {
            double dz = double.PositiveInfinity;
            foreach (double fz in Fords) dz = Math.Min(dz, Math.Abs(z - fz));
            return Geo.Lerp(FordFloor, RiverFloor, Geo.Smooth(9, 15, dz));
        }

        /// <summary>Độ cao trước khi khoét hào: san khu, lòng sông sâu hai khúc cạn, bờ thoải (TS: ground).</summary>
        public static double Ground(double x, double z)
        {
            double h = SiteTerrain.FlattenSites(ApronPad, x, z, SiteTerrain.FlattenSites(Sites, x, z, Raw(x, z)), 6);
            if (x > -40 && x < 90)
            {
                double d = Geo.PolyDist(River, x, z);
                if (d < RiverBank)
                {
                    double floor = RiverFloorAt(z);
                    h = Math.Min(h, floor + (h - floor) * Geo.Smooth(RiverBed, RiverBank, d));
                }
            }
            return h;
        }

        /// <summary>Độ cao giải tích đầy đủ (TS: height): nền − hào + hố bom.</summary>
        public static double Height(double x, double z) => Ground(x, z) - TF.Cut(x, z) + (OnApron(x, z) || InSchool(x, z) ? 0 : Craters.Offset(x, z));

        private static bool Open(double x, double z) =>
            Geo.PolyDist(River, x, z) > RiverBank + 3 && !TF.Inside(x, z) && Math.Abs(x - RunwayX) > RunwayHalf + 8 && !OnApron(x, z);

        public static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            // Rừng già trên vòng núi và sườn đồi, rừng thưa trong lòng chảo, chuối dừa quanh bản.
            var forest = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 900, Groves = 70, Spread = 70, X0 = -Half, Z0 = -Half, X1 = Half, Z1 = Half, Kind = "broadleaf",
                H0 = 7, H1 = 12, L0 = 0.95, L1 = 1.4, Gap = 4.2,
                Ok = (x, z) => Math.Abs(x) < Half - 6 && Math.Abs(z) < Half - 6 && BasinE(x, z) > 0.9 && Open(x, z),
            });
            var valley = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 220, Groves = 30, Spread = 40, X0 = -240, Z0 = -140, X1 = 240, Z1 = 140, Kind = "broadleaf",
                H0 = 5, H1 = 9, L0 = 0.85, L1 = 1.25, Gap = 5,
                Ok = (x, z) => BasinE(x, z) < 0.92 && Open(x, z), IdFrom = forest.Count,
            });
            var palms = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 70, Groves = 10, Spread = 30, X0 = -240, Z0 = -160, X1 = 240, Z1 = 160, Kind = "palm",
                H0 = 6, H1 = 9, L0 = -0.2, L1 = 0.2, Gap = 4,
                Ok = (x, z) => BasinE(x, z) < 0.95 && Open(x, z),
            });
            var all = new List<MapTree>(forest);
            all.AddRange(valley);
            all.AddRange(palms);
            all.RemoveAll(t => InSchool(t.X, t.Z));
            return all;
        }

        public static List<GrassPatch> Grass(Rand rand, IScatterWorld world) =>
            WarKit.GrassPatches(rand, world, 90, -250, -150, 250, 150, (x, z) =>
                BasinE(x, z) < 0.9 && Geo.PolyDist(River, x, z) > RiverBank && Math.Abs(x - RunwayX) > RunwayHalf + 6 && !TF.Inside(x, z) && !OnApron(x, z) && !InSchool(x, z));
    }
}
