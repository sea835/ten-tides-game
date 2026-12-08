// Sống Núi Pha Đin: rải cây (rừng thông lưng núi, lùm cây chân núi) và cỏ. Port packages/content/src/warPhaDin.ts
// (trees, grass, creekDist, gullyCut, arc, splitBy, SITES, TRENCHES, EMPLACEMENTS). Không có mìn.
// Độ cao giải tích (Raw, Ground, Height) port từ warPhaDin.ts; trees/grass nhận ITerrain từ ngoài.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class PhaDinMap
    {
        private const double Half = 336;
        private const double GullyBed = 1.5;
        private const double GullyBank = 10.5;
        private const double GullyDepth = 2.6;
        private const double CreekBed = 4;
        private const double CreekBank = 15;
        private const double CreekFloor = -0.6;
        // Sống núi: tim |x| = 140, đỉnh phẳng ±16, chân 88, cao 24 (TS: RIDGE)
        private const double RidgeX = 140;
        private const double RidgeH = 24;
        private const double RidgeCrest = 16;
        private const double RidgeFoot = 88;

        /// <summary>Đồi thấp và mỏm đá của thung lũng (TS: HILLS); khai báo trước Sites vì Sites gọi Raw.</summary>
        private static readonly (double x, double z, double r, double h)[] Hills =
        {
            (0, 130, 58, 8), (0, -130, 58, 8),
            (-140, 110, 30, 5), (-140, -110, 30, 5), (140, 110, 30, 5), (140, -110, 30, 5),
            (-140, 178, 14, 3), (-140, -178, 14, 3), (140, 178, 14, 3), (140, -178, 14, 3),
        };

        /// <summary>Sống núi hai bên, đứt ở đèo z ≈ 0 (TS: ridge).</summary>
        private static double Ridge(double x, double z)
        {
            double d = Math.Abs(Math.Abs(x) - RidgeX);
            return RidgeH * (1 - Geo.Smooth(RidgeCrest, RidgeFoot, d)) * Geo.Smooth(6, 36, Math.Abs(z));
        }

        /// <summary>Độ cao thô (TS: raw).</summary>
        public static double Raw(double x, double z)
        {
            double h = 3 + 0.45 * Math.Sin(x * 0.021 + 0.3) * Math.Cos(z * 0.017 + 0.8) + 0.3 * Math.Sin((x + z) * 0.045);
            h += Ridge(x, z);
            foreach (var hl in Hills)
            {
                double d = JsMath.Hypot(x - hl.x, z - hl.z);
                if (d < hl.r) h += hl.h * Geo.Smooth(hl.r, hl.r * 0.2, d);
            }
            // Mép bản đồ cao dần (khỏi lộ chân trời phẳng).
            h += 10 * Geo.Smooth(Half - 50, Half - 5, Math.Max(Math.Abs(x), Math.Abs(z)));
            return h;
        }

        private static readonly Pt[][] Gullies =
        {
            new[] { new Pt(-52, 66), new Pt(-44, 48), new Pt(-36, 26) },
            new[] { new Pt(-52, -66), new Pt(-44, -48), new Pt(-36, -26) },
            new[] { new Pt(52, 66), new Pt(44, 48), new Pt(36, 26) },
            new[] { new Pt(52, -66), new Pt(44, -48), new Pt(36, -26) },
        };

        public static readonly Site[] Sites =
        {
            SiteTerrain.Make("hqb", -262, 0, 30, 26, 0, Raw),
            SiteTerrain.Make("hqr", 262, 0, 30, 26, Math.PI, Raw),
            SiteTerrain.Make("a", 0, 130, 20, 18, 0, Raw),
            SiteTerrain.Make("b", 0, -130, 20, 18, 0, Raw),
            SiteTerrain.Make("c", 0, 0, 28, 24, 0, Raw),
            SiteTerrain.Make("d", -140, 110, 16, 16, 0, Raw),
            SiteTerrain.Make("e", -140, -110, 16, 16, 0, Raw),
            SiteTerrain.Make("f", 140, 110, 16, 16, Math.PI, Raw),
            SiteTerrain.Make("g", 140, -110, 16, 16, Math.PI, Raw),
            SiteTerrain.Make("w1", -140, 48, 15, 7, Math.PI / 2, Raw),
            SiteTerrain.Make("w2", -140, -48, 15, 7, -Math.PI / 2, Raw),
            SiteTerrain.Make("e1", 140, 48, 15, 7, Math.PI / 2, Raw),
            SiteTerrain.Make("e2", 140, -48, 15, 7, -Math.PI / 2, Raw),
            SiteTerrain.Make("w3", -140, 178, 7, 7, 0, Raw),
            SiteTerrain.Make("w4", -140, -178, 7, 7, 0, Raw),
            SiteTerrain.Make("e3", 140, 178, 7, 7, Math.PI, Raw),
            SiteTerrain.Make("e4", 140, -178, 7, 7, Math.PI, Raw),
        };

        /// <summary>Cối, ổ súng máy đặt sẵn (TS: EMPLACEMENTS), đúng thứ tự gốc (ảnh hưởng thứ tự xáo của đồ vặt).</summary>
        public static readonly Emplacement[] Emplacements = BuildEmplacements();

        private static Emplacement[] BuildEmplacements()
        {
            var output = new List<Emplacement>();
            // Cối sau mỗi đỉnh: bốn khẩu trên lưng sống núi mỗi bên, hai khẩu sau gò A, B, hai khẩu ở bãi trước căn cứ.
            foreach (int sx in new[] { -1, 1 })
                foreach (double z in new double[] { 70, -70, 160, -160 })
                    output.Add(new Emplacement("mortar", sx * 156, z, sx < 0 ? Math.PI / 2 : -Math.PI / 2));
            output.Add(new Emplacement("mortar", 0, 168, Math.PI));
            output.Add(new Emplacement("mortar", 0, -168, 0));
            output.Add(new Emplacement("mortar", -226, 60, Math.PI / 2));
            output.Add(new Emplacement("mortar", 226, -60, -Math.PI / 2));
            // Ổ súng máy nặng trên đỉnh sống núi, nhìn xuống thung lũng.
            foreach (int sx in new[] { -1, 1 })
                foreach (double z in new double[] { 72, -72, 150, -150, 210, -210 })
                    output.Add(new Emplacement("hmg_nest", sx * 136, z, sx < 0 ? Math.PI / 2 : -Math.PI / 2));
            return output.ToArray();
        }

        /// <summary>Độ cao trước khi khoét hào: san khu, lòng suối hạ dần, khe cạn (TS: ground).</summary>
        public static double Ground(double x, double z)
        {
            double h = SiteTerrain.FlattenSites(Sites, x, z, Raw(x, z), 24);
            double d = CreekDist(x, z);
            if (d < CreekBank)
            {
                // Lòng suối nâng dần về mặt đất ở hai đầu (suối bắt nguồn trước gò A, B).
                double floor = Geo.Lerp(CreekFloor, h, Geo.Smooth(60, 90, Math.Abs(z)));
                h = Math.Min(h, floor + (h - floor) * Geo.Smooth(CreekBed, CreekBank, d));
            }
            return h - GullyCut(x, z);
        }

        /// <summary>Độ cao giải tích đầy đủ (TS: height): nền − hào.</summary>
        public static double Height(double x, double z) => Ground(x, z) - TF.Cut(x, z);

        /// <summary>Suối Nậm Lũng: tim theo z (TS: creekX).</summary>
        private static double CreekX(double z) => 14 + 10 * Math.Sin(z / 45);

        private static double CreekDist(double x, double z)
        {
            double s = (CreekX(z + 1) - CreekX(z - 1)) / 2;
            return Math.Abs(x - CreekX(z)) / JsMath.Hypot(1, s);
        }

        /// <summary>Khoảng cách tới đoạn (bản của warPhaDin.ts, không có chốt l² nhỏ).</summary>
        private static double SegDistGully(double x, double z, Pt a, Pt b)
        {
            double dx = b.X - a.X;
            double dz = b.Z - a.Z;
            double t = Math.Max(0, Math.Min(1, ((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz)));
            return JsMath.Hypot(x - a.X - dx * t, z - a.Z - dz * t);
        }

        private static double GullyCut(double x, double z)
        {
            if (Math.Abs(x) < 30 || Math.Abs(x) > 90 || Math.Abs(z) < 16 || Math.Abs(z) > 78) return 0;
            double d = double.PositiveInfinity;
            foreach (var g in Gullies)
                for (int i = 1; i < g.Length; i++) d = Math.Min(d, SegDistGully(x, z, g[i - 1], g[i]));
            return GullyDepth * (1 - Geo.Smooth(GullyBed, GullyBank, d));
        }

        private static readonly TrenchField TF = BuildTrenchField();

        private static TrenchField BuildTrenchField()
        {
            var trenches = new List<Trench>();
            // Hai dải hào chữ chi ở |x| 100 và 118 trên sườn núi, mỗi dải đứt khúc, chừa đèo và khe cạn.
            foreach (int sx in new[] { -1, 1 })
                foreach (double ax in new double[] { 100, 118 })
                    for (double z0 = -300; z0 < 300; z0 += 64)
                    {
                        double z1 = z0 + 52;
                        if (Math.Min(Math.Abs(z0), Math.Abs(z1)) < 40 && z0 * z1 <= 0) continue;
                        if (Math.Abs(z0 + 26) < 40) continue;
                        trenches.Add(new Trench(Geo.Zigzag(new Pt(sx * ax, z0), new Pt(sx * ax, z1), 2.2, 7)));
                    }
            // Hào bao cát quanh bản C (bốn cung, chừa lối ở bốn hướng, bỏ phần ra bờ suối).
            for (int k = 0; k < 4; k++)
            {
                var arc = Geo.Arc(0, 0, 36, k * Math.PI / 2 + 0.2, (k + 1) * Math.PI / 2 - 0.2, 1.8);
                foreach (var pts in Geo.SplitBy(arc, p => CreekDist(p.X, p.Z) > 20)) trenches.Add(new Trench(pts));
            }
            // Hào vòng quanh bốn mỏm đá D–G (hai cung, chừa lối về phía tâm và phía lưng núi).
            foreach (var s in Sites)
            {
                if (!(s.Id == "d" || s.Id == "e" || s.Id == "f" || s.Id == "g")) continue;
                foreach (double a0 in new[] { 0.35, Math.PI + 0.35 })
                    trenches.Add(new Trench(Geo.Arc(s.X, s.Z, 24, a0, a0 + Math.PI - 0.7, 1.6)));
            }
            return new TrenchField(trenches);
        }

        private static bool Away(double x, double z)
        {
            foreach (var e in Emplacements)
                if (JsMath.Hypot(e.X - x, e.Z - z) <= 6) return false;
            return true;
        }

        public static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            bool Base(double x, double z) =>
                !TF.Inside(x, z) && Math.Abs(x) < Half - 6 && Math.Abs(z) < Half - 6 && world.HeightAt(x, z) > 1.2 && GullyCut(x, z) < 0.1 && Away(x, z);
            // Rừng thông ở lưng núi (sườn ngoài và đồng sau núi), chừa đường xe và bãi xe tăng trước căn cứ.
            var back = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 290, Groves = 34, Spread = 46, X0 = -330, Z0 = -330, X1 = 330, Z1 = 330, Kind = "broadleaf",
                H0 = 8, H1 = 13, L0 = 0.55, L1 = 0.85, Gap = 5.5,
                Ok = (x, z) => Base(x, z) && Math.Abs(x) > 164 && !(Math.Abs(z) < 22 && Math.Abs(x) < 250),
            });
            // Vài lùm cây thưa dưới chân núi và quanh gò (vật che mềm, không bít tầm nhìn).
            var foot = WarKit.GroveTrees(rand, world, new GroveOpts
            {
                N = 70, Groves = 12, Spread = 26, X0 = -100, Z0 = -300, X1 = 100, Z1 = 300, Kind = "broadleaf",
                H0 = 6, H1 = 10, L0 = 0.6, L1 = 0.9, Gap = 7, IdFrom = back.Count,
                Ok = (x, z) => Base(x, z) && Math.Abs(x) > 40 && Math.Abs(x) < 100 && Math.Abs(z) > 30 && CreekDist(x, z) > 18,
            });
            var all = new List<MapTree>(back);
            all.AddRange(foot);
            return all;
        }

        public static List<GrassPatch> Grass(Rand rand, IScatterWorld world) =>
            WarKit.GrassPatches(rand, world, 40, -85, -300, 85, 300, (x, z) =>
                Math.Abs(x) < 85 && world.HeightAt(x, z) > 1.2 && GullyCut(x, z) < 0.1 && CreekDist(x, z) > 8);
    }
}
