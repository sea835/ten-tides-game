// Bãi Omaha (Normandy): rải cây và cỏ, cùng bờ giậu (bocage) cố định. Port packages/content/src/warNormandy.ts
// (trees, grass, HEDGES, coastZ, head, inland, onRoad, ROADS, SITES, TRENCHES). Không có mìn.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class NormandyMap
    {
        private const double Half = 336;

        private static double Head(double x) => Geo.Smooth(205, 236, x);

        private static double CoastZ(double x) =>
            Geo.Lerp(150 + 6 * Math.Sin(x * 0.02) + 3 * Math.Sin(x * 0.07), 205, Head(x));

        private static double Inland(double x, double z) => CoastZ(x) - z;

        private const double Plateau0 = 18;
        /// <summary>Ba hẻm (draw) có đường lên cao nguyên (TS: DRAWS).</summary>
        private static readonly double[] Draws = { -180, 0, 170 };

        private static double FootZ(double x) => Geo.Lerp(96, 199, Head(x));
        private static double TopZ(double x) => Geo.Lerp(68, 195, Head(x));

        private static double Drawness(double x)
        {
            double d = 0;
            foreach (double dx in Draws) d = Math.Max(d, 1 - Geo.Smooth(14, 32, Math.Abs(x - dx)));
            return d * (1 - Head(x));
        }

        /// <summary>Độ cao thô (TS: raw): vách đá ngoài biển, bãi, cao nguyên gợn và hẻm.</summary>
        public static double Raw(double x, double z)
        {
            double off = Inland(x, z);
            if (off < 0) return -2.2 * Geo.Smooth(0, 10, -off) - 9 * Geo.Smooth(12, 80, -off) - 6 * Head(x) * Geo.Smooth(0, 4, -off);
            double beach = 2.2 * Geo.Smooth(0, CoastZ(x) - FootZ(x), off);
            double dw = Drawness(x);
            double steep = Geo.Smooth(FootZ(x), TopZ(x), z);
            double gentle = Geo.Smooth(118, 18, z);
            double climb = Geo.Lerp(steep, gentle, dw);
            double plateau = Plateau0 + 2.2 * Math.Sin(x * 0.019 + 0.6) * Math.Cos(z * 0.021) + 1.2 * Math.Sin((x - z) * 0.033);
            // Vách đá mũi Hoc rơi thẳng xuống biển (không có bãi).
            return Geo.Lerp(beach, plateau, climb) * (1 - Head(x)) + plateau * Head(x) * Geo.Smooth(0, 3, off);
        }

        public static readonly Site[] Sites =
        {
            SiteTerrain.Make("hqb", -262, 122, 30, 22, 0, Raw, 2.5),
            SiteTerrain.Make("hqr", 240, -205, 30, 26, -2.45, Raw),
            SiteTerrain.Make("a", -110, 122, 22, 16, 0, Raw, 1.9),
            SiteTerrain.Make("b", -180, 58, 20, 16, 0, Raw),
            SiteTerrain.Make("c", 0, 56, 20, 16, 0, Raw),
            SiteTerrain.Make("d", -70, -80, 28, 24, 0.1, Raw),
            SiteTerrain.Make("e", 150, 52, 20, 16, 0, Raw),
            SiteTerrain.Make("f", 268, 150, 22, 20, 0, Raw),
            SiteTerrain.Make("g", 140, -95, 26, 22, -0.2, Raw),
        };

        public static readonly Emplacement[] Emplacements =
        {
            new Emplacement("mortar", -150, 20, 0.2),
            new Emplacement("mortar", -20, 18, -0.1),
            new Emplacement("mortar", 120, 14, -0.3),
            new Emplacement("mortar", 250, 120, -0.6),
            new Emplacement("mortar", -230, 105, 1.3),
            new Emplacement("hmg_nest", -200, 50, 0.6),
            new Emplacement("hmg_nest", 40, 48, -0.3),
            new Emplacement("hmg_nest", 200, 52, 0.2),
        };

        /// <summary>Đường đất (TS: ROADS).</summary>
        private static readonly Pt[][] Roads =
        {
            new[] { new Pt(-180, 110), new Pt(-182, 40), new Pt(-120, -40), new Pt(-70, -80) },
            new[] { new Pt(0, 110), new Pt(2, 20), new Pt(-40, -60) },
            new[] { new Pt(170, 110), new Pt(165, 30), new Pt(140, -95), new Pt(200, -170) },
            new[] { new Pt(-70, -80), new Pt(40, -90), new Pt(140, -95) },
        };

        private static bool OnRoad(double x, double z, double grow = 0)
        {
            foreach (var r in Roads)
                if (Geo.PolyDist(r, x, z) < 3.5 + grow) return true;
            return false;
        }

        private static readonly TrenchField TF = new TrenchField(new[]
        {
            new Trench(Geo.Zigzag(new Pt(-236, 50), new Pt(-200, 46), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(-160, 44), new Pt(-22, 44), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(22, 42), new Pt(128, 40), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(172, 36), new Pt(230, 60), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(-110, 40), new Pt(-80, -50), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(90, 38), new Pt(130, -70), 2.5, 7)),
            new Trench(Geo.Zigzag(new Pt(250, 130), new Pt(285, 130), 2, 6), depth: 1.3),
        });

        /// <summary>Hố bom trên mũi Hoc và cao nguyên (TS: CRATERS, makeRand 66 rồi 67).</summary>
        private static readonly CraterField Craters = BuildCraters();

        private static CraterField BuildCraters()
        {
            var all = CraterField.Scatter(new Rand(66), 55, 235, 110, 300, 196, 2, 6, (x, z, r) => Inland(x, z) < 6 || JsMath.Hypot(x - 268, z - 150) < 9);
            all.AddRange(CraterField.Scatter(new Rand(67), 40, -230, -250, 220, 30, 1.6, 4,
                (x, z, r) => OnRoad(x, z, 3) || Array.Exists(Sites, s => JsMath.Hypot(s.X - x, s.Z - z) < Math.Max(s.Rx, s.Rz) + 6)));
            return new CraterField(all);
        }

        /// <summary>Độ cao trước khi khoét hào: đường đất hạ 0,15 m, rồi san khu (TS: ground).</summary>
        public static double Ground(double x, double z)
        {
            double h = Raw(x, z);
            if (OnRoad(x, z, 2)) h -= 0.15;
            return SiteTerrain.FlattenSites(Sites, x, z, h, 16);
        }

        /// <summary>Độ cao giải tích đầy đủ (TS: height).</summary>
        public static double Height(double x, double z) => Ground(x, z) - TF.Cut(x, z) + Craters.Offset(x, z);

        /// <summary>Bờ giậu (TS: HEDGES): sinh bằng luồng cố định makeRand(1944), lọc theo đường, khu và hào.</summary>
        private static readonly List<(Pt a, Pt c)> Hedges = BuildHedges();

        private static List<(Pt a, Pt c)> BuildHedges()
        {
            var rand = new Rand(1944);
            var raw = new List<(Pt, Pt)>();
            for (int gx = -230; gx < 220; gx += 64)
                for (int gz = -300; gz < 0; gz += 56)
                {
                    double x = gx + (rand.Next() - 0.5) * 14;
                    double z = gz + (rand.Next() - 0.5) * 12;
                    // Hai cạnh của ô: cạnh đông tây và cạnh bắc nam (chừa cổng giữa).
                    raw.Add((new Pt(x + 4, z), new Pt(x + 30, z + (rand.Next() - 0.5) * 6)));
                    raw.Add((new Pt(x + 36, z), new Pt(x + 60, z + (rand.Next() - 0.5) * 6)));
                    raw.Add((new Pt(x, z + 4), new Pt(x + (rand.Next() - 0.5) * 6, z + 26)));
                    raw.Add((new Pt(x, z + 32), new Pt(x + (rand.Next() - 0.5) * 6, z + 52)));
                }
            var output = new List<(Pt a, Pt c)>();
            foreach (var (a, c) in raw)
            {
                double mx = (a.X + c.X) / 2;
                double mz = (a.Z + c.Z) / 2;
                bool nearSite = false;
                foreach (var s in Sites)
                    if (JsMath.Hypot(s.X - mx, s.Z - mz) < Math.Max(s.Rx, s.Rz) + 14) nearSite = true;
                if (!OnRoad(mx, mz, 6) && !nearSite && !TF.Inside(mx, mz) && Math.Abs(mx) < Half - 20 && mz > -Half + 20)
                    output.Add((a, c));
            }
            return output;
        }

        public static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            bool Ok(double x, double z) => Inland(x, z) > 70 && !OnRoad(x, z, 3) && !TF.Inside(x, z) && Head(x) < 0.5;
            // Cây trên bờ giậu (thành hàng) và các lùm cây trong ruộng.
            var hedge = new List<MapTree>();
            foreach (var (a, c) in Hedges)
            {
                double len = JsMath.Hypot(c.X - a.X, c.Z - a.Z);
                for (double t = 5; t < len - 3; t += 9 + rand.Next() * 6)
                {
                    double x = a.X + (c.X - a.X) * t / len + (rand.Next() - 0.5);
                    double z = a.Z + (c.Z - a.Z) * t / len + (rand.Next() - 0.5);
                    double height = 5 + rand.Next() * 3;
                    double lean = 0.8 + rand.Next() * 0.35;
                    hedge.Add(new MapTree { Id = "b" + hedge.Count, Kind = "broadleaf", X = x, Z = z, Height = height, Lean = lean });
                }
            }
            var woods = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 260, Groves = 22, Spread = 46, X0 = -300, Z0 = -320, X1 = 300, Z1 = 20, Kind = "broadleaf",
                H0 = 6, H1 = 10, L0 = 0.9, L1 = 1.3, Gap = 4.5, Ok = Ok, IdFrom = hedge.Count,
            });
            var all = new List<MapTree>(hedge);
            all.AddRange(woods);
            return all;
        }

        public static List<GrassPatch> Grass(Rand rand, IScatterWorld world) =>
            WarKit.GrassPatches(rand, world, 80, -300, -310, 300, 30, (x, z) => Inland(x, z) > 80 && !OnRoad(x, z, 4) && !TF.Inside(x, z));
    }
}
