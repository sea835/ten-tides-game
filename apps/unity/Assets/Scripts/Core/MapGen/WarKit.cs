// Tiện ích rải cây/cỏ dùng chung của bản đồ chiến trường: groveTrees, grassPatches, bộ lọc `rooted`, thế giới chiến trường.
// Port packages/content/src/warKit.ts (groveTrees, grassPatches, assembleWarMap.rooted/isClear, toWorld...).
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;

namespace TenTides.Core.MapGen
{
    /// <summary>Tham số cụm cây (TS: groveTrees o). Ok là điều kiện vị trí, IdFrom là số bắt đầu của id.</summary>
    public sealed class GroveOpts
    {
        public int N;
        public int Groves;
        public double Spread;
        public double X0, Z0, X1, Z1;
        public string Kind;
        public double H0, H1, L0, L1;
        public double Gap;
        public Func<double, double, bool> Ok;
        public int IdFrom;
    }

    /// <summary>Thế giới chiến trường có khu (TS: world của assembleWarMap / war.ts): độ cao giải tích, chỗ trống theo khu.</summary>
    public sealed class WarWorld : IScatterWorld
    {
        public readonly ITerrain Terrain;
        public readonly IReadOnlyList<Site> Sites;

        public WarWorld(ITerrain terrain, IReadOnlyList<Site> sites)
        {
            Terrain = terrain;
            Sites = sites;
        }

        public double HeightAt(double x, double z) => Terrain.HeightAt(x, z);

        public bool IsClear(double x, double z, double margin) => SiteMath.InSite(Sites, x, z, margin) == null;
    }

    public static class WarKit
    {
        /// <summary>Bán kính thân cây (TS: trunkRadius).</summary>
        public static double TrunkRadius(MapTree t) => t.Kind == "palm" ? 0.3 : 0.35 * t.Lean;

        /// <summary>Tiện ích rải cây theo cụm (TS: groveTrees).</summary>
        public static List<MapTree> GroveTrees(Rand rand, IScatterWorld world, GroveOpts o)
        {
            var trees = new List<MapTree>();
            var centers = new List<Pt>();
            for (int k = 0; k < o.Groves; k++)
            {
                double cx = o.X0 + (o.X1 - o.X0) * rand.Next();
                double cz = o.Z0 + (o.Z1 - o.Z0) * rand.Next();
                centers.Add(new Pt(cx, cz));
            }
            bool Near(double x, double z)
            {
                foreach (var t in trees)
                    if (Math.Abs(t.X - x) < o.Gap && Math.Abs(t.Z - z) < o.Gap && JsMath.Hypot(t.X - x, t.Z - z) < o.Gap) return true;
                return false;
            }
            for (int tries = 0; trees.Count < o.N && tries < o.N * 20; tries++)
            {
                var g = centers[(int)Math.Floor(rand.Next() * centers.Count)];
                double x = g.X + (rand.Next() - 0.5) * o.Spread;
                double z = g.Z + (rand.Next() - 0.5) * o.Spread;
                if (!o.Ok(x, z) || !world.IsClear(x, z, 6) || Near(x, z)) continue;
                string id = (o.Kind == "palm" ? "p" : "b") + (o.IdFrom + trees.Count);
                double height = o.H0 + rand.Next() * (o.H1 - o.H0);
                double lean = o.L0 + rand.Next() * (o.L1 - o.L0);
                trees.Add(new MapTree { Id = id, Kind = o.Kind, X = x, Z = z, Height = height, Lean = lean });
            }
            return trees;
        }

        /// <summary>Đám cỏ cao rải ngẫu nhiên trong (x0, z0)–(x1, z1) chỗ ok (TS: grassPatches).</summary>
        public static List<GrassPatch> GrassPatches(Rand rand, IScatterWorld world, int n, double x0, double z0, double x1, double z1, Func<double, double, bool> ok)
        {
            var output = new List<GrassPatch>();
            for (int tries = 0; output.Count < n && tries < n * 30; tries++)
            {
                double x = x0 + (x1 - x0) * rand.Next();
                double z = z0 + (z1 - z0) * rand.Next();
                if (!ok(x, z) || !world.IsClear(x, z, 10)) continue;
                output.Add(new GrassPatch { X = x, Z = z, Radius = 5 + rand.Next() * 8 });
            }
            return output;
        }

        /// <summary>Bỏ cây mọc trong khối đã dựng, dưới nước/sát mép nước, hay dưới đáy hào (TS: rooted trong assembleWarMap và battleMap).</summary>
        public static bool Rooted(IScatterWorld world, BoxIndex index, MapTree t)
        {
            double h = world.HeightAt(t.X, t.Z);
            if (h < 0.8) return false;
            double rim = (world.HeightAt(t.X + 3, t.Z) + world.HeightAt(t.X - 3, t.Z) + world.HeightAt(t.X, t.Z + 3) + world.HeightAt(t.X, t.Z - 3)) / 4;
            if (rim - h > 0.6) return false;
            double pad = TrunkRadius(t) + 0.2;
            foreach (double dy in new[] { 0.4, 1.2, 2.5 })
                if (Boxes.InsideBox(index, t.X, h + dy, t.Z, pad)) return false;
            return true;
        }

        /// <summary>Đánh số lại id theo thứ tự sau khi lọc: p0, p1… cho dừa, b0, b1… cho cây rừng (TS: map(t => ({...t, id}))).</summary>
        public static void RenumberIds(List<MapTree> trees)
        {
            int palms = 0;
            int broad = 0;
            foreach (var t in trees) t.Id = t.Kind == "palm" ? "p" + palms++ : "b" + broad++;
        }

        public static List<BattleBox> ToBattleBoxes(IReadOnlyList<LayoutBox> boxes)
        {
            var output = new List<BattleBox>(boxes.Count);
            foreach (var b in boxes) output.Add(b.Box);
            return output;
        }

        /// <summary>Dẫn xuất cây dừa (TS: world.palms = trees.filter(kind === 'palm')).</summary>
        public static List<MapTree> PalmsOf(IEnumerable<MapTree> trees)
        {
            var output = new List<MapTree>();
            foreach (var t in trees) if (t.Kind == "palm") output.Add(t);
            return output;
        }
    }
}
