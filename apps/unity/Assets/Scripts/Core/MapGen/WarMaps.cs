// Rải cây, cỏ, mìn, đồ vặt cho cả bản đồ chiến trường (7 bản đồ) theo seed. Port thứ tự của assembleWarMap
// (packages/content/src/warKit.ts) và war.ts warMap: cùng luồng random, cùng thứ tự gọi.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;

namespace TenTides.Core.MapGen
{
    public static class WarMaps
    {
        /// <summary>Mã bản đồ chiến trường (TS: WAR_MAP_LIST), theo thứ tự danh mục.</summary>
        public static readonly string[] Ids = { "frontier", "dienbien", "normandy", "verdun", "stalingrad", "alamein", "phadin" };

        /// <summary>Hình học khu của bản đồ (TS: sites của từng bản đồ). Hai khu đầu luôn là căn cứ xanh, đỏ.</summary>
        public static Site[] SitesOf(string mapId)
        {
            switch (mapId)
            {
                case "frontier": return FrontierMap.Sites;
                case "dienbien": return DienBienMap.Sites;
                case "normandy": return NormandyMap.Sites;
                case "verdun": return VerdunMap.Sites;
                case "stalingrad": return StalingradMap.Sites;
                case "alamein": return AlameinMap.Sites;
                case "phadin": return PhaDinMap.Sites;
                default: throw new ArgumentException("Không có bản đồ \"" + mapId + "\"");
            }
        }

        /// <summary>Ổ súng, cối đặt sẵn của bản đồ (TS: war.emplacements). Frontier không có.</summary>
        public static Emplacement[] EmplacementsOf(string mapId)
        {
            switch (mapId)
            {
                case "dienbien": return DienBienMap.Emplacements;
                case "normandy": return NormandyMap.Emplacements;
                case "verdun": return VerdunMap.Emplacements;
                case "stalingrad": return StalingradMap.Emplacements;
                case "alamein": return AlameinMap.Emplacements;
                case "phadin": return PhaDinMap.Emplacements;
                default: return new Emplacement[0];
            }
        }

        /// <summary>Độ cao giải tích của bản đồ (TS: world.heightAt của từng bản đồ). Không dùng height.r16 (xem HeightField).</summary>
        public static ITerrain TerrainOf(string mapId)
        {
            switch (mapId)
            {
                case "frontier": return new WarTerrain(FrontierMap.Height);
                case "dienbien": return new WarTerrain(DienBienMap.Height);
                case "normandy": return new WarTerrain(NormandyMap.Height);
                case "verdun": return new WarTerrain(VerdunMap.Height);
                case "stalingrad": return new WarTerrain(StalingradMap.Height);
                case "alamein": return new WarTerrain(AlameinMap.Height);
                case "phadin": return new WarTerrain(PhaDinMap.Height);
                default: throw new ArgumentException("Không có bản đồ \"" + mapId + "\"");
            }
        }

        /// <summary>Rải một bản đồ chiến trường theo seed, độ cao giải tích. layout là khối, cột cờ, đồ rơi, hòm tiếp tế (placements.json).</summary>
        public static ScatterResult Scatter(string mapId, uint seed, MapLayout layout)
        {
            if (seed == 0) seed = 1;
            var sites = SitesOf(mapId);
            var world = new WarWorld(TerrainOf(mapId), sites);
            var result = new ScatterResult();
            List<MapTree> trees;
            List<GrassPatch> grass;

            if (mapId == "frontier")
            {
                // Tiền Tuyến: không lọc rooted, không mìn.
                var rand = new Rand(MapRand.SubSeed(seed, "war"));
                trees = FrontierMap.Trees(rand, world);
                grass = FrontierMap.Grass(rand, world);
            }
            else
            {
                var rand = new Rand(MapRand.SubSeed(seed, mapId));
                var raw = KitTrees(mapId, rand, world);
                var index = Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));
                trees = new List<MapTree>();
                foreach (var t in raw)
                    if (WarKit.Rooted(world, index, t)) trees.Add(t);
                WarKit.RenumberIds(trees);
                grass = KitGrass(mapId, rand, world);
                if (mapId == "alamein")
                    result.Mines.AddRange(AlameinMap.Mines(new Rand(MapRand.SubSeed(seed, mapId + ":mines"))));
            }
            result.Trees.AddRange(trees);
            result.Palms.AddRange(WarKit.PalmsOf(trees));
            result.TallGrass.AddRange(grass);

            // Đồ vặt: căn cứ là hai khu đầu; sân trực thăng ở toWorld(khu, 14, −18) (TS: helipadOf).
            var ctx = new ClutterContext { Label = mapId, Seed = seed, Emplacements = new List<Emplacement>(EmplacementsOf(mapId)), Flags = layout.Flags, Loot = layout.Loot, Supplies = layout.Supplies };
            foreach (var hq in new[] { sites[0], sites[1] })
            {
                ctx.Bases.Add(new Pt(hq.X, hq.Z));
                double c = Math.Cos(hq.Rot);
                double s = Math.Sin(hq.Rot);
                ctx.Helipads.Add(new Pt(hq.X + 14 * c - 18 * s, hq.Z - 14 * s - 18 * c));
            }
            result.Clutter.AddRange(Clutter.Scatter(ctx, world, layout.Boxes, trees));
            return result;
        }

        private static List<MapTree> KitTrees(string mapId, Rand rand, IScatterWorld world)
        {
            switch (mapId)
            {
                case "dienbien": return DienBienMap.Trees(rand, world);
                case "normandy": return NormandyMap.Trees(rand, world);
                case "verdun": return VerdunMap.Trees(rand, world);
                case "stalingrad": return StalingradMap.Trees(rand, world);
                case "alamein": return AlameinMap.Trees(rand, world);
                case "phadin": return PhaDinMap.Trees(rand, world);
                default: throw new ArgumentException("Không có bản đồ \"" + mapId + "\"");
            }
        }

        private static List<GrassPatch> KitGrass(string mapId, Rand rand, IScatterWorld world)
        {
            switch (mapId)
            {
                case "dienbien": return DienBienMap.Grass(rand, world);
                case "normandy": return NormandyMap.Grass(rand, world);
                case "verdun": return VerdunMap.Grass(rand, world);
                case "stalingrad": return StalingradMap.Grass(rand, world);
                case "alamein": return AlameinMap.Grass(rand, world);
                case "phadin": return PhaDinMap.Grass(rand, world);
                default: throw new ArgumentException("Không có bản đồ \"" + mapId + "\"");
            }
        }
    }
}
