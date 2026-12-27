using System;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;

namespace TenTides.Map
{
    /// <summary>
    /// Cầu nối placements.json sang Core/MapGen: rải cây, cỏ cao, đồ vặt theo seed bất kỳ (cùng thuật toán với server).
    /// Naval chưa có trình rải trong Core, nên chỉ dùng cây trong placements khi đúng seed đã xuất.
    /// </summary>
    public static class MapScatter
    {
        private static MapPlacements _lastPlacements;
        private static uint _lastSeed;
        private static ScatterResult _last;

        /// <summary>Trả false khi không rải được cho seed này (naval khác seed đã xuất).</summary>
        public static bool TryGenerate(string mapId, uint seed, MapPlacements placements, out ScatterResult result)
        {
            uint effective = seed == 0 ? 1u : seed;
            // Một lần nạp bản đồ hỏi hai lần (cây, rồi dấu vết chiến tranh): giữ kết quả gần nhất.
            if (ReferenceEquals(placements, _lastPlacements) && effective == _lastSeed)
            {
                result = _last;
                return true;
            }

            if (string.Equals(mapId, "naval", StringComparison.Ordinal))
            {
                result = new ScatterResult();
                if (effective != (uint)placements.seed)
                {
                    return false;
                }
                AddPlacedTrees(result, placements);
                return true;
            }

            MapLayout layout = BuildLayout(placements);
            result = string.Equals(mapId, "island", StringComparison.Ordinal)
                ? IslandMap.Scatter(effective, layout)
                : WarMaps.Scatter(mapId, effective, layout);
            (_lastPlacements, _lastSeed, _last) = (placements, effective, result);
            return true;
        }

        /// <summary>Dữ liệu cố định của bản đồ (không phụ thuộc seed) đọc từ placements.json, theo toạ độ web.</summary>
        public static MapLayout BuildLayout(MapPlacements p)
        {
            var layout = new MapLayout();
            if (p.boxes != null)
            {
                foreach (BoxPlacement b in p.boxes)
                {
                    layout.Boxes.Add(new LayoutBox
                    {
                        Box = new BattleBox
                        {
                            X = b.x, Y = b.y, Z = b.z, W = b.w, H = b.h, D = b.d,
                            Rot = b.rot, Pitch = b.pitch, Mat = ParseMat(b.mat), Solid = b.solid,
                            Part = ParsePart(b.part), Deck = b.deck,
                        },
                        Prop = string.IsNullOrEmpty(b.prop) ? null : b.prop,
                    });
                }
            }
            if (p.flags != null)
            {
                foreach (FlagPlacement f in p.flags) layout.Flags.Add(new Pt(f.x, f.z));
            }
            if (p.loot != null)
            {
                foreach (PointPlacement l in p.loot) layout.Loot.Add(new Pt(l.x, l.z));
            }
            if (p.supplies != null)
            {
                foreach (PointPlacement s in p.supplies) layout.Supplies.Add(new Pt(s.x, s.z));
            }
            return layout;
        }

        private static void AddPlacedTrees(ScatterResult result, MapPlacements p)
        {
            if (p.trees == null) return;
            foreach (TreePlacement t in p.trees)
            {
                var tree = new MapTree { Id = t.id, Kind = t.kind, X = t.x, Z = t.z, Height = t.height, Lean = t.lean };
                result.Trees.Add(tree);
                if (t.kind == "palm") result.Palms.Add(tree);
            }
        }

        private static BoxMat ParseMat(string mat)
        {
            return !string.IsNullOrEmpty(mat) && Enum.TryParse(mat, ignoreCase: true, out BoxMat m) ? m : BoxMat.Concrete;
        }

        private static BoxPart ParsePart(string part)
        {
            return !string.IsNullOrEmpty(part) && Enum.TryParse(part, ignoreCase: true, out BoxPart p) ? p : BoxPart.None;
        }
    }
}
