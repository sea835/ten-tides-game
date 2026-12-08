// Chỗ trống cho công sự dựng giữa trận (bao cát của lính Quân Nhu): port battle.ts withDynamicSlots (991–1004) và
// setDynamicBox (1018–1041). Lưới và trục của khối dựng mới lấy từ Boxes.BuildIndex trên đúng một khối (cùng công thức
// với bản đồ gốc), nên không chép lại logic ô lưới.
using System.Collections.Generic;
using TenTides.Core.Combat;

namespace TenTides.Core.Destruction
{
    public static class DynamicSlots
    {
        /// <summary>Chỗ trống không đặc, không nằm trong lưới, xa tít dưới đất (TS: EMPTY_SLOT).</summary>
        public static readonly BattleBox Empty = new BattleBox { X = 0, Y = -1000, Z = 0, W = 0.01, H = 0.01, D = 0.01, Rot = 0, Pitch = 0, Mat = BoxMat.Sandbag, Solid = false };

        /// <summary>
        /// Chỉ số đầu tiên của chỗ trống (= số khối cũ) và chỉ mục mới có thêm n chỗ trống cuối danh sách. Lưới, mảng khối
        /// được chép riêng; bản gốc không đổi (TS: withDynamicSlots).
        /// </summary>
        public static BoxIndex With(BoxIndex @base, int n, out int from)
        {
            from = @base.Boxes.Count;
            var boxes = new List<BattleBox>(@base.Boxes);
            for (int k = 0; k < n; k++) boxes.Add(Empty);
            var axes = new double[boxes.Count * 9];
            System.Array.Copy(@base.Axes, axes, @base.Axes.Length);
            var dead = new bool[boxes.Count];
            if (@base.Dead != null) System.Array.Copy(@base.Dead, dead, @base.Dead.Length);
            for (int i = from; i < boxes.Count; i++) dead[i] = true;
            var grid = new Dictionary<long, List<int>>();
            foreach (var kv in @base.Grid) grid[kv.Key] = new List<int>(kv.Value);
            return new BoxIndex { Cell = @base.Cell, Grid = grid, Boxes = boxes, Axes = axes, Seen = new uint[boxes.Count], Stamp = 0, Dead = dead };
        }

        /// <summary>
        /// Dựng (box) hay dỡ (null) công sự ở chỗ trống i (≥ from): cập nhật trục, lưới, cờ vỡ. False nếu i không phải chỗ
        /// trống của bản đồ này (TS: setDynamicBox).
        /// </summary>
        public static bool Set(BoxIndex index, int from, int i, BattleBox box)
        {
            if (i < from || i >= index.Boxes.Count) return false;
            var old = index.Boxes[i];
            if (old.Solid)
                foreach (long key in Boxes.BuildIndex(new[] { old }, index.Cell).Grid.Keys)
                {
                    if (index.Grid.TryGetValue(key, out var list)) list.Remove(i);
                }
            var b = box ?? Empty;
            index.Boxes[i] = b;
            var single = Boxes.BuildIndex(new[] { b }, index.Cell);
            System.Array.Copy(single.Axes, 0, index.Axes, i * 9, 9);
            if (index.Dead != null) index.Dead[i] = box == null;
            if (box != null && box.Solid)
                foreach (long key in single.Grid.Keys)
                {
                    if (index.Grid.TryGetValue(key, out var list)) list.Add(i);
                    else index.Grid[key] = new List<int> { i };
                }
            return true;
        }
    }
}
