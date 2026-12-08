// Tiền Tuyến Sông Xanh (bản đồ gốc): rải cây và cỏ. Port packages/content/src/war.ts (warTrees, warGrass, treeFree,
// warInland, riverX, onValleyRoad, onBridgeRoad và hình học khu WAR_SITES). Không có mìn; không lọc `rooted`.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class FrontierMap
    {
        private const double LandX = 300;
        private const double LandZ = 252;

        /// <summary>Dòng sông (TS: RIVER), chảy từ bờ bắc xuống bờ nam.</summary>
        private static readonly Pt[] River =
        {
            new Pt(-10, 290), new Pt(0, 215), new Pt(5, 178), new Pt(5, 140), new Pt(-5, 90), new Pt(0, 45),
            new Pt(0, 0), new Pt(0, -45), new Pt(10, -100), new Pt(30, -160), new Pt(35, -290),
        };

        /// <summary>Thung lũng Làng Suối (TS: VALLEY).</summary>
        private const double ValleyX = 165;
        private const double ValleyZ = 115;
        private static readonly double ValleyAx = -2 / Math.Sqrt(5);
        private static readonly double ValleyAz = -1 / Math.Sqrt(5);

        /// <summary>Hoành độ tim sông ở độ z (TS: riverX).</summary>
        public static double RiverX(double z)
        {
            if (z >= River[0].Z) return River[0].X;
            for (int i = 1; i < River.Length; i++)
            {
                double x1 = River[i].X, z1 = River[i].Z;
                if (z >= z1)
                {
                    double x0 = River[i - 1].X, z0 = River[i - 1].Z;
                    return x0 + (x1 - x0) * (z0 - z) / (z0 - z1);
                }
            }
            return River[River.Length - 1].X;
        }

        /// <summary>Hai khúc cạn trên sông (TS: WAR_FORDS).</summary>
        private static readonly Pt[] Fords = { new Pt(RiverX(90), 90), new Pt(RiverX(-100), -100) };

        /// <summary>Cây cầu qua sông ở Đồn Biên Phòng (TS: WAR_BRIDGE): tâm, dài theo x, rộng theo z.</summary>
        private static readonly double BridgeX = RiverX(178);
        private const double BridgeZ = 178;

        /// <summary>Đồi thoải và gò (TS: HILLS); khai báo trước Sites vì Sites gọi Raw.</summary>
        private static readonly (double x, double z, double r, double h)[] Hills =
        {
            (-95, 70, 80, 16), (95, -70, 80, 16), (-210, -170, 60, 11), (210, 170, 60, 11), (-85, 120, 50, 7),
            (85, -120, 50, 7), (-165, -115, 75, 13), (-160, 125, 58, 6), (50, 180, 46, 6),
        };

        /// <summary>Độ cao thô (TS: rawWarHeight): đồi, sườn thung lũng, gợn; biển sâu và bờ.</summary>
        public static double Raw(double x, double z)
        {
            double inland = Inland(x, z);
            if (inland < 0)
            {
                double off = -inland;
                return -5 * Geo.Smooth(0, 18, off) - 10 * Geo.Smooth(20, 90, off);
            }
            double h = 1.3 * Geo.Smooth(0, 14, inland) + 2.2 * Geo.Smooth(14, 60, inland);
            // Đồi thoải (xe tăng leo được), gợn nhẹ.
            h += (2.6 * Math.Sin(x * 0.021 + 1.1) * Math.Cos(z * 0.018) + 1.4 * Math.Sin((x - z) * 0.035) + 0.8 * Math.Cos(x * 0.07 + z * 0.05)) * Geo.Smooth(20, 80, inland);
            foreach (var hl in Hills)
            {
                double d = JsMath.Hypot(x - hl.x, z - hl.z);
                if (d < hl.r) h += hl.h * Geo.Smooth(hl.r, hl.r * 0.2, d);
            }
            h += ValleyRidge(x, z);
            // Trong đất liền không có vũng trũng dưới mực nước.
            return inland > 30 ? Math.Max(h, 1.2 + 0.02 * Math.Min(40, inland - 30)) : h;
        }

        /// <summary>Khu (TS: WAR_SITES). Thứ tự: hqb, hqr (căn cứ), a…g; độ nền H tính từ Raw ở tâm.</summary>
        public static readonly Site[] Sites =
        {
            SiteTerrain.Make("hqb", -262, 0, 30, 26, 0, Raw),
            SiteTerrain.Make("hqr", 262, 0, 30, 26, Math.PI, Raw),
            SiteTerrain.Make("a", -165, -115, 26, 22, 0.3, Raw),
            SiteTerrain.Make("b", -160, 125, 27, 27, -0.2, Raw),
            SiteTerrain.Make("c", -62, -168, 28, 20, 0.1, Raw),
            SiteTerrain.Make("d", 0, 0, 50, 42, 0, Raw),
            SiteTerrain.Make("e", 52, 178, 24, 20, 0, Raw),
            SiteTerrain.Make("f", ValleyX, ValleyZ, 26, 20, Math.Atan2(-ValleyAz, ValleyAx), Raw),
            SiteTerrain.Make("g", 200, -207, 38, 26, 0, Raw),
        };

        private static Site SiteG => Sites[8];

        /// <summary>Mặt cầu ngang mặt sân đồn biên phòng (TS: BRIDGE_TOP = SITE_E.h).</summary>
        private static double BridgeTop => Sites[6].H;

        /// <summary>Vũng nước sâu cho thuyền cập phía tây nhà máy (TS: HARBOUR, toạ độ riêng khu G).</summary>
        private static double HarbourU0 => -SiteG.Rx - 6;
        private const double HarbourU1 = 2;
        private static double HarbourV0 => -SiteG.Rz - 48;
        private static double HarbourV1 => -SiteG.Rz;

        /// <summary>Sườn núi dựng đứng hai bên thung lũng Làng Suối (TS: valleyRidge).</summary>
        private static double ValleyRidge(double x, double z)
        {
            if (Math.Abs(x - ValleyX) > 110 || Math.Abs(z - ValleyZ) > 110) return 0;
            double dx = x - ValleyX;
            double dz = z - ValleyZ;
            double s = dx * ValleyAx + dz * ValleyAz;
            double p = -dx * ValleyAz + dz * ValleyAx;
            double absS = Math.Abs(s), absP = Math.Abs(p);
            if (absS > 85 || absP > 90) return 0;
            // Nửa bề rộng lòng thung lũng (TS: valleyFloor).
            double w = Geo.Lerp(27, 5, Geo.Smooth(30, 44, absS));
            return 15 * Geo.Smooth(w, w + 12, absP) * (1 - Geo.Smooth(60, 85, absS)) * (1 - Geo.Smooth(60, 90, absP));
        }

        /// <summary>Khoảng cách vào sâu trong đất liền (âm là ngoài biển) (TS: warInland).</summary>
        public static double Inland(double x, double z)
        {
            double ex = Math.Abs(x) / LandX;
            double ez = Math.Abs(z) / LandZ;
            double edge = Math.Pow(Math.Pow(ex, 4) + Math.Pow(ez, 4), 0.25);
            double a = Math.Atan2(z, x);
            return (1 - edge) * 250 + 6 * Math.Sin(5 * a + 0.7) + 3.5 * Math.Sin(11 * a + 2.1);
        }

        private const double RiverX0 = -40, RiverX1 = 65;
        private const double RiverDepth = 3.6, RiverBed = 6, RiverBank = 18, FordDepth = 0.45, FordBank = 26;
        private const double BridgeTopZone = 18;

        /// <summary>Khoảng cách tới tim sông, đường gấp khúc (TS: riverDist).</summary>
        private static double RiverDist(double x, double z)
        {
            double best = double.PositiveInfinity;
            for (int i = 1; i < River.Length; i++)
            {
                double ax = River[i - 1].X, az = River[i - 1].Z;
                double dx = River[i].X - ax, dz = River[i].Z - az;
                double t = Math.Max(0, Math.Min(1, ((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz)));
                best = Math.Min(best, JsMath.Hypot(x - ax - dx * t, z - az - dz * t));
            }
            return best;
        }

        /// <summary>Mức khúc cạn ở (x, z): 1 giữa khúc cạn, 0 ở xa (TS: fordness).</summary>
        private static double Fordness(double x, double z)
        {
            double f = 0;
            foreach (var fd in Fords) f = Math.Max(f, 1 - Geo.Smooth(10, 26, JsMath.Hypot(x - fd.X, z - fd.Z)));
            return f;
        }

        /// <summary>Khoét lòng sông vào độ cao h: sâu phải bơi, khúc cạn thoải (TS: riverCut).</summary>
        private static double RiverCut(double x, double z, double h)
        {
            if (x < RiverX0 || x > RiverX1) return h;
            double d = RiverDist(x, z);
            if (d >= FordBank) return h;
            double ford = Fordness(x, z);
            // Qua thị trấn: kênh đào bờ kè đứng (không lấn vào phố), ra khỏi thị trấn bờ thoải dần.
            double canal = 1 - Geo.Smooth(0, 15, SiteMath.Outside(Sites[5], x, z));
            double bank = Geo.Lerp(Geo.Lerp(RiverBank, FordBank, ford), RiverBed + 1, canal);
            if (d >= bank) return h;
            double bed = -Geo.Lerp(RiverDepth, FordDepth, ford);
            return Math.Min(h, Geo.Lerp(bed, Math.Max(h, bed), Geo.Smooth(RiverBed, bank, d)));
        }

        /// <summary>Độ cao giải tích đầy đủ (TS: warHeight): san khu, đáy vũng bến tàu, mặt cầu, khoét sông.</summary>
        public static double Height(double x, double z)
        {
            double h = SiteTerrain.FlattenSites(Sites, x, z, Raw(x, z), 18);
            var s = SiteG;
            double o = SiteMath.FarFrom(s, x, z, 18) ? double.PositiveInfinity : SiteMath.Outside(s, x, z);
            if (o > 0 && o <= 18)
            {
                // Phía biển của nhà máy: kè đứng, vũng nước sâu cho thuyền cập (phía tây); phía đông là bãi cát thoải.
                SiteMath.ToLocal(s, x, z, out double u, out double v);
                if (v < HarbourV1)
                {
                    double du = Math.Max(0, Math.Max(HarbourU0 - u, u - HarbourU1));
                    double dv = Math.Max(0, HarbourV0 - v);
                    double basin = JsMath.Hypot(du, dv);
                    if (basin < 8) h = Math.Min(h, Geo.Lerp(-4.5, h, Geo.Smooth(0, 8, basin)));
                }
            }
            // Hai đầu cầu: đường dẫn san phẳng ngang mặt cầu.
            double bx = Math.Abs(x - BridgeX);
            double bz = Math.Abs(z - BridgeZ);
            if (bx < 50 && bz < BridgeTopZone) h = Geo.Lerp(h, BridgeTop, (1 - Geo.Smooth(6, 16, bz)) * (1 - Geo.Smooth(36, 50, bx)));
            return RiverCut(x, z, h);
        }

        private static bool OnBridgeRoad(double x, double z, double grow = 0) =>
            Math.Abs(z - BridgeZ) < 4.5 + grow && Math.Abs(x - BridgeX) < 42 + grow;

        private static bool OnValleyRoad(double x, double z, double grow = 0)
        {
            if (Math.Abs(x - ValleyX) > 90 || Math.Abs(z - ValleyZ) > 90) return false;
            double dx = x - ValleyX;
            double dz = z - ValleyZ;
            double s = dx * ValleyAx + dz * ValleyAz;
            double p = -dx * ValleyAz + dz * ValleyAx;
            return Math.Abs(s) < 78 && Math.Abs(p) < 3.5 + grow;
        }

        private static bool TreeFree(IScatterWorld world, double x, double z)
        {
            if (world.HeightAt(x, z) < 0.8) return false;
            if (OnBridgeRoad(x, z, 8) || OnValleyRoad(x, z, 4)) return false;
            foreach (var f in Fords)
                if (JsMath.Hypot(x - f.X, z - f.Z) < 34) return false;
            return SiteMath.Outside(SiteG, x, z, 32) > 0;
        }

        private static bool NearAny(List<MapTree> trees, double x, double z, double r)
        {
            foreach (var t in trees)
                if (Math.Abs(t.X - x) < r && Math.Abs(t.Z - z) < r && JsMath.Hypot(t.X - x, t.Z - z) < r) return true;
            return false;
        }

        /// <summary>Cây chiến trường Tiền Tuyến (TS: warTrees): dừa ven biển, rừng thông quanh Làng Thông, rừng cụm.</summary>
        public static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            var trees = new List<MapTree>();
            // Dừa ven biển.
            for (int tries = 0; trees.Count < 180 && tries < 5000; tries++)
            {
                double x = (rand.Next() * 2 - 1) * LandX;
                double z = (rand.Next() * 2 - 1) * LandZ;
                double inland = Inland(x, z);
                if (inland < 4 || inland > 26 || world.HeightAt(x, z) < 0.7 || !world.IsClear(x, z, 5) || !TreeFree(world, x, z) || NearAny(trees, x, z, 5)) continue;
                double height = 6 + rand.Next() * 3;
                double lean = (rand.Next() - 0.5) * 0.4;
                trees.Add(new MapTree { Id = "p" + trees.Count, Kind = "palm", X = x, Z = z, Height = height, Lean = lean });
            }
            // Rừng thông dày quanh đồi Làng Thông (site a).
            var pines = Sites[2];
            int start = trees.Count;
            for (int tries = 0; trees.Count - start < 260 && tries < 6000; tries++)
            {
                double a = rand.Next() * Math.PI * 2;
                double r = 34 + Math.Sqrt(rand.Next()) * 55;
                double x = pines.X + Math.Cos(a) * r;
                double z = pines.Z + Math.Sin(a) * r;
                if (Inland(x, z) < 26 || !world.IsClear(x, z, 6) || !TreeFree(world, x, z) || NearAny(trees, x, z, 3.4)) continue;
                double height = 8 + rand.Next() * 4;
                double lean = 0.7 + rand.Next() * 0.25;
                trees.Add(new MapTree { Id = "b" + trees.Count, Kind = "broadleaf", X = x, Z = z, Height = height, Lean = lean });
            }
            // Rừng từng cụm giữa các cứ điểm (chừa đường xe tăng).
            int before = trees.Count;
            var groves = new List<Pt>();
            for (int k = 0; k < 40; k++)
            {
                double gx = (rand.Next() * 2 - 1) * (LandX - 50);
                double gz = (rand.Next() * 2 - 1) * (LandZ - 40);
                groves.Add(new Pt(gx, gz));
            }
            for (int tries = 0; trees.Count - before < 640 && tries < 14000; tries++)
            {
                var g = groves[(int)Math.Floor(rand.Next() * groves.Count)];
                double x = g.X + (rand.Next() - 0.5) * 50;
                double z = g.Z + (rand.Next() - 0.5) * 50;
                if (Inland(x, z) < 26 || !world.IsClear(x, z, 8) || !TreeFree(world, x, z) || NearAny(trees, x, z, 4.5)) continue;
                double height = 5 + rand.Next() * 4;
                double lean = 0.85 + rand.Next() * 0.45;
                trees.Add(new MapTree { Id = "b" + trees.Count, Kind = "broadleaf", X = x, Z = z, Height = height, Lean = lean });
            }
            return trees;
        }

        /// <summary>Đám cỏ cao (TS: warGrass).</summary>
        public static List<GrassPatch> Grass(Rand rand, IScatterWorld world)
        {
            var output = new List<GrassPatch>();
            for (int tries = 0; output.Count < 70 && tries < 2000; tries++)
            {
                double x = (rand.Next() * 2 - 1) * (LandX - 40);
                double z = (rand.Next() * 2 - 1) * (LandZ - 30);
                if (Inland(x, z) < 20 || !world.IsClear(x, z, 10) || !TreeFree(world, x, z)) continue;
                output.Add(new GrassPatch { X = x, Z = z, Radius = 5 + rand.Next() * 8 });
            }
            return output;
        }
    }
}
