// Đảo sinh tồn (battleMap, solo/đội): địa hình giải tích, khu, cây, cỏ và mìn. Port packages/content/src/battle.ts
// (battleMap, battleTrees, battleGrass, siteHeight, rawHeight, shoreR, BATTLE_SITES, isClear của đảo).
// Khác bản chiến trường: không có height.r16 cho đảo nên độ cao được port nguyên (đủ nhỏ, không phải lưới).
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    /// <summary>Thế giới đảo: độ cao giải tích và chỗ trống theo khu (TS: world của battleMap).</summary>
    public sealed class IslandWorld : IScatterWorld
    {
        public double HeightAt(double x, double z) => IslandMap.SiteHeight(x, z);

        public bool IsClear(double x, double z, double margin)
        {
            if (IslandMap.InSite(x, z, margin) != null) return false;
            return !(x > IslandMap.PortQuayX - margin && Math.Abs(z + 20) < 64 + margin);
        }
    }

    public static class IslandMap
    {
        public const double PortQuayX = 188;
        private static readonly (double x, double z, double r, double h) Mountain = (-25, -40, 64, 24);
        private static readonly (double x, double z, double r, double h) FortHill = (-110, -95, 48, 12);

        /// <summary>Khu của đảo (TS: BATTLE_SITES). Thứ tự: city, port, fortress, minefield, armory, v1…v5.</summary>
        public static readonly Site[] Sites =
        {
            new Site("city", 35, 30, 50, 42, 0),
            new Site("port", 158, -20, 30, 60, 0),
            new Site("fortress", -110, -95, 27, 27, 0.2),
            new Site("minefield", -105, 70, 32, 22, 0.3),
            new Site("armory", 30, -130, 28, 20, -0.15),
            new Site("v1", -40, 138, 16, 12, 0.4),
            new Site("v2", -150, -5, 14, 14, -0.3),
            new Site("v3", 110, 108, 14, 12, 0.8),
            new Site("v4", 95, -75, 14, 12, 0.1),
            new Site("v5", -55, -145, 14, 12, -0.6),
        };

        /// <summary>Chiều cao nền của từng khu (TS: BATTLE_SITES[i].h), cùng thứ tự với Sites.</summary>
        private static readonly double[] SiteH = { 3.5, 2.2, 14, 2.5, 5, 2.6, 3, 3, 3.5, 3 };

        private static double Clamp01(double v) => Math.Min(1, Math.Max(0, v));

        private static double Smoothstep(double a, double b, double x)
        {
            double t = Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        private static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>Bán kính bờ đảo theo hướng (TS: shoreR).</summary>
        private static double ShoreR(double x, double z)
        {
            double a = Math.Atan2(z, x);
            return 186 + 9 * Math.Sin(3 * a + 0.4) + 6 * Math.Sin(5 * a + 1.3) + 3 * Math.Sin(9 * a + 2.1);
        }

        private static double RawHeight(double x, double z)
        {
            double r = JsMath.Hypot(x, z);
            double inland = ShoreR(x, z) - r;
            double h;
            if (inland < 0)
            {
                double off = -inland;
                h = -5 * Smoothstep(0, 18, off) - 10 * Smoothstep(20, 90, off);
                h += 0.7 * Math.Sin(x * 0.05 + Math.Cos(z * 0.03)) * Math.Cos(z * 0.045) * Smoothstep(20, 45, off);
            }
            else
            {
                h = 1.3 * Smoothstep(0, 14, inland) + 2.4 * Smoothstep(14, 60, inland);
                h += (3.2 * Math.Sin(x * 0.043 + 1.1) * Math.Cos(z * 0.051) + 1.8 * Math.Sin((x + z) * 0.087) + 1.1 * Math.Cos(x * 0.13 - z * 0.07)) * Smoothstep(20, 70, inland);
                // Núi giữa đảo (dài theo hướng đông tây) và đồi pháo đài.
                double dm = JsMath.Hypot((x - Mountain.x) / 1.35, z - Mountain.z);
                h += Mountain.h * Smoothstep(Mountain.r, 0, dm) * (0.85 + 0.15 * Math.Sin(x * 0.2 + z * 0.13));
                double df = JsMath.Hypot(x - FortHill.x, z - FortHill.z);
                h += FortHill.h * Smoothstep(FortHill.r, 18, df);
            }
            return h;
        }

        /// <summary>Độ cao đảo (TS: siteHeight): địa hình thô, san nền các khu, bờ kè cảng.</summary>
        public static double SiteHeight(double x, double z)
        {
            double h = RawHeight(x, z);
            for (int i = 0; i < Sites.Length; i++)
            {
                var site = Sites[i];
                if (SiteMath.FarFrom(site, x, z, 16)) continue;
                double outside = SiteMath.Outside(site, x, z);
                if (outside > 16) continue;
                h = Lerp(h, SiteH[i], 1 - Smoothstep(0, 16, outside));
            }
            // Cảng: bờ kè thẳng đứng, ra khỏi bờ kè là nước sâu.
            var port = Sites[1];
            if (z > port.Z - port.Rz - 4 && z < port.Z + port.Rz + 4 && x > PortQuayX)
            {
                double edge = x - PortQuayX;
                h = Math.Min(h, Lerp(SiteH[1], -9, Smoothstep(0, 1.2, edge)));
            }
            return h;
        }

        /// <summary>Khu đầu tiên mà (x, z) nằm trong nới grow mét (TS: inSite của battleMap: không có lọc farFrom).</summary>
        public static Site InSite(double x, double z, double grow)
        {
            foreach (var s in Sites)
                if (SiteMath.Outside(s, x, z, grow) == 0) return s;
            return null;
        }

        private static List<MapTree> Trees(Rand rand, IScatterWorld world)
        {
            var trees = new List<MapTree>();
            bool Near(double x, double z, double r)
            {
                foreach (var t in trees)
                    if (Math.Abs(t.X - x) < r && Math.Abs(t.Z - z) < r && JsMath.Hypot(t.X - x, t.Z - z) < r) return true;
                return false;
            }
            // Dừa ven biển.
            for (int tries = 0; trees.Count < 150 && tries < 4000; tries++)
            {
                double a = rand.Next() * Math.PI * 2;
                double r = ShoreR(Math.Cos(a), Math.Sin(a)) - 4 - rand.Next() * 24;
                double x = Math.Cos(a) * r;
                double z = Math.Sin(a) * r;
                if (world.HeightAt(x, z) < 0.7 || !world.IsClear(x, z, 4) || Near(x, z, 5)) continue;
                double height = 6 + rand.Next() * 3;
                double lean = (rand.Next() - 0.5) * 0.4;
                trees.Add(new MapTree { Id = "p" + trees.Count, Kind = "palm", X = x, Z = z, Height = height, Lean = lean });
            }
            // Rừng cây tán rộng thành từng cụm trong đảo và trên sườn núi.
            int palms = trees.Count;
            var groves = new List<Pt>();
            for (int k = 0; k < 26; k++)
            {
                double a = rand.Next() * Math.PI * 2;
                double r = 30 + rand.Next() * 130;
                groves.Add(new Pt(Math.Cos(a) * r, Math.Sin(a) * r));
            }
            for (int tries = 0; trees.Count - palms < 420 && tries < 9000; tries++)
            {
                var g = groves[(int)Math.Floor(rand.Next() * groves.Count)];
                double x = g.X + (rand.Next() - 0.5) * 60;
                double z = g.Z + (rand.Next() - 0.5) * 60;
                double inland = ShoreR(x, z) - JsMath.Hypot(x, z);
                if (inland < 22 || world.HeightAt(x, z) > 22 || !world.IsClear(x, z, 5) || Near(x, z, 4.5)) continue;
                double height = 5 + rand.Next() * 4;
                double lean = 0.85 + rand.Next() * 0.45;
                trees.Add(new MapTree { Id = "b" + trees.Count, Kind = "broadleaf", X = x, Z = z, Height = height, Lean = lean });
            }
            return trees;
        }

        private static List<GrassPatch> Grass(Rand rand, IScatterWorld world)
        {
            var output = new List<GrassPatch>();
            for (int tries = 0; output.Count < 34 && tries < 800; tries++)
            {
                double a = rand.Next() * Math.PI * 2;
                double r = 25 + rand.Next() * 140;
                double x = Math.Cos(a) * r;
                double z = Math.Sin(a) * r;
                double h = world.HeightAt(x, z);
                if (h < 1 || h > 16 || !world.IsClear(x, z, 8)) continue;
                output.Add(new GrassPatch { X = x, Z = z, Radius = 5 + rand.Next() * 7 });
            }
            return output;
        }

        /// <summary>Mìn chôn sẵn trong bãi mìn (TS: battleMap, phần mines).</summary>
        private static List<Pt> Mines(uint seed)
        {
            var mf = Sites[3];
            var mines = new List<Pt>();
            var mineRand = new Rand(MapRand.SubSeed(seed, "mines"));
            for (int tries = 0; mines.Count < 42 && tries < 500; tries++)
            {
                double u = (mineRand.Next() * 2 - 1) * (mf.Rx - 1.5);
                double v = (mineRand.Next() * 2 - 1) * (mf.Rz - 1.5);
                if (JsMath.Hypot(u - 4, v + 2) < 5) continue;
                double c = Math.Cos(mf.Rot);
                double s = Math.Sin(mf.Rot);
                var p = new Pt(mf.X + u * c + v * s, mf.Z - u * s + v * c);
                bool close = false;
                foreach (var m in mines)
                    if (JsMath.Hypot(m.X - p.X, m.Z - p.Z) < 2.2) close = true;
                if (close) continue;
                mines.Add(p);
            }
            return mines;
        }

        /// <summary>Rải đảo sinh tồn của một seed (TS: battleMap(seed)). Boxes/loot là dữ liệu cố định của đảo (xem mapgen.json).</summary>
        public static ScatterResult Scatter(uint seed, MapLayout layout)
        {
            if (seed == 0) seed = 1;
            var world = new IslandWorld();
            var rand = new Rand(MapRand.SubSeed(seed, "battle"));
            var result = new ScatterResult();
            var index = TenTides.Core.Combat.Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));
            // Bỏ cây mọc trong khối, dưới nước, sát mép nước, hay dưới đáy hố (phép lọc rooted).
            var raw = Trees(rand, world);
            foreach (var t in raw)
                if (WarKit.Rooted(world, index, t)) result.Trees.Add(t);
            result.Palms.AddRange(WarKit.PalmsOf(result.Trees));
            result.TallGrass.AddRange(Grass(rand, world));
            result.Mines.AddRange(Mines(seed));
            result.Clutter.AddRange(Clutter.Scatter(new ClutterContext { Label = "island", Seed = seed, Loot = layout.Loot }, world, layout.Boxes, result.Trees));
            return result;
        }
    }
}
