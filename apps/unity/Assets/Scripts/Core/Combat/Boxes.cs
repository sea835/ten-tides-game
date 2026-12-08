// Port packages/content/src/battle.ts (phần khối hộp: chỉ mục lưới, tia, điểm trong khối, đạn xuyên tường mỏng).
// Giữ đúng thứ tự duyệt và toán học của bản TS để kết quả khớp từng bit (kiểm bằng CoreTests~/CombatTests.cs).
using System;
using System.Collections.Generic;

namespace TenTides.Core.Combat
{
    public enum BoxMat { Concrete, Plaster, Brick, Metal, Container, Wood, Stone, Sandbag, Road, Hull, Rust, Sign, Fence, Roof }

    public enum BoxPart { None, Base, Wall, Floor, Roof, Prop }

    /// <summary>Khối hộp: tâm (X, Y, Z), kích thước W (trục u), H (đứng), D (trục v), quay Rot quanh trục đứng, nghiêng Pitch.</summary>
    public sealed class BattleBox
    {
        public double X, Y, Z, W, H, D, Rot, Pitch;
        public BoxMat Mat;
        public bool Solid;
        public BoxPart Part;
        /// <summary>Mặt cầu / cầu tàu: xe chạy trên mặt trên (xem Boxes.DeckTop).</summary>
        public bool Deck;
    }

    /// <summary>Chỉ mục khối (TS: BoxIndex). Dead: khối đã vỡ (null = không có khối vỡ).</summary>
    public sealed class BoxIndex
    {
        public double Cell;
        /// <summary>Khoá ô lưới (xem Boxes.CellKey) → các khối đặc chạm ô đó.</summary>
        public Dictionary<long, List<int>> Grid;
        public List<BattleBox> Boxes;
        /// <summary>Trục u, đứng, v của từng khối: 9 số mỗi khối, tính sẵn.</summary>
        public double[] Axes;
        public uint[] Seen;
        public uint Stamp;
        public bool[] Dead;
    }

    /// <summary>Tia cắt khối: khoảng cách và chỉ số khối (-1 nếu không chạm).</summary>
    public readonly struct RayHit
    {
        public readonly double T;
        public readonly int I;
        public RayHit(double t, int i) { T = t; I = i; }
    }

    /// <summary>Một lần đạn xuyên qua khối: khối nào, tại khoảng cách nào, còn lại bao nhiêu sát thương.</summary>
    public readonly struct PenHit
    {
        public readonly int I;
        public readonly double T;
        public readonly double Mult;
        public PenHit(int i, double t, double mult) { I = i; T = t; Mult = mult; }
    }

    public sealed class ThroughResult
    {
        public double T;
        public int I;
        public List<PenHit> Pens;
        public double Mult;
    }

    public static class Boxes
    {
        /// <summary>Đạn xuyên được tấm mỏng tối đa chừng này (m): súng trường.</summary>
        public static readonly double PenMax = Ballistics.PenThick(Caliber.Rifle);
        /// <summary>Sát thương còn lại cũ (chỉ để tương thích, như TS).</summary>
        public const double PenDamage = 0.6;

        public static BoxIndex BuildIndex(IReadOnlyList<BattleBox> boxes, double cell = 16)
        {
            var grid = new Dictionary<long, List<int>>();
            var axes = new double[boxes.Count * 9];
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                WriteBasis(b, axes, i * 9);
                if (!b.Solid) continue;
                double r = BoxRadius(b);
                int gx1 = (int)Math.Floor((b.X + r) / cell);
                int gz1 = (int)Math.Floor((b.Z + r) / cell);
                for (int gx = (int)Math.Floor((b.X - r) / cell); gx <= gx1; gx++)
                    for (int gz = (int)Math.Floor((b.Z - r) / cell); gz <= gz1; gz++)
                    {
                        long key = CellKey(gx, gz);
                        if (grid.TryGetValue(key, out var list)) list.Add(i);
                        else grid[key] = new List<int> { i };
                    }
            }
            var list2 = new List<BattleBox>(boxes);
            return new BoxIndex { Cell = cell, Grid = grid, Boxes = list2, Axes = axes, Seen = new uint[boxes.Count], Stamp = 0 };
        }

        /// <summary>Đạn xuyên qua khối này không: hàng rào lưới thép chỉ chặn người đi.</summary>
        public static bool BulletPasses(BattleBox b) => b.Mat == BoxMat.Fence;

        /// <summary>Tia (o, d chuẩn hoá) chạm khối gần nhất trong max mét: khoảng cách hoặc Infinity.</summary>
        public static double RaycastBoxes(BoxIndex index, V3 o, V3 d, double max, bool bullet = false) =>
            RaycastBoxesHit(index, o, d, max, bullet).T;

        /// <summary>Như RaycastBoxes nhưng trả cả chỉ số khối bị chạm (-1 nếu không chạm gì).</summary>
        public static RayHit RaycastBoxesHit(BoxIndex index, V3 o, V3 d, double max, bool bullet = false, int skip = -1)
        {
            double best = max;
            int bi = -1;
            // Đánh dấu mới cho lần dò này; tràn số thì xoá sạch dấu cũ.
            if (++index.Stamp >= 0xffffffffu)
            {
                Array.Clear(index.Seen, 0, index.Seen.Length);
                index.Stamp = 1;
            }
            uint stamp = index.Stamp;
            double step = index.Cell * 0.5;
            for (double t = 0; t <= best + step; t += step)
            {
                double px = o.X + d.X * Math.Min(t, best);
                double pz = o.Z + d.Z * Math.Min(t, best);
                if (!index.Grid.TryGetValue(CellKeyAt(px, pz, index.Cell), out var list)) continue;
                foreach (int i in list)
                {
                    if (index.Seen[i] == stamp) continue;
                    index.Seen[i] = stamp;
                    if (i == skip || IsDead(index, i)) continue;
                    if (bullet && BulletPasses(index.Boxes[i])) continue;
                    double hit = RayBoxAt(index, i, o, d, best);
                    if (hit < best)
                    {
                        best = hit;
                        bi = i;
                    }
                }
            }
            return best < max ? new RayHit(best, bi) : new RayHit(double.PositiveInfinity, -1);
        }

        /// <summary>Đoạn tia nằm trong khối i: (vào, ra), (Infinity, Infinity) nếu không cắt.</summary>
        public static (double, double) BoxSpan(BoxIndex index, int i, V3 o, V3 d)
        {
            var b = index.Boxes[i];
            var a = index.Axes;
            int k = i * 9;
            double rx = o.X - b.X;
            double ry = o.Y - b.Y;
            double rz = o.Z - b.Z;
            double tmin = double.NegativeInfinity;
            double tmax = double.PositiveInfinity;
            for (int axis = 0; axis < 3; axis++)
            {
                int j = k + axis * 3;
                double lo = rx * a[j] + ry * a[j + 1] + rz * a[j + 2];
                double ld = d.X * a[j] + d.Y * a[j + 1] + d.Z * a[j + 2];
                double half = (axis == 0 ? b.W : axis == 1 ? b.H : b.D) / 2;
                if (Math.Abs(ld) < 1e-9)
                {
                    if (Math.Abs(lo) > half) return (double.PositiveInfinity, double.PositiveInfinity);
                    continue;
                }
                double t1 = (-half - lo) / ld;
                double t2 = (half - lo) / ld;
                if (t1 > t2) { var tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin) tmin = t1;
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) return (double.PositiveInfinity, double.PositiveInfinity);
            }
            return (tmin, tmax);
        }

        /// <summary>Vật liệu đạn súng trường xuyên được khi đủ mỏng (gỗ, vữa, tôn).</summary>
        public static bool Penetrable(BattleBox b) => Ballistics.PenetrableBy(b, Caliber.Rifle);

        /// <summary>Độ bền khối (0: không phá được). Tường, vách, lan can, thùng gỗ, bao cát vỡ được.</summary>
        public static int BoxDurability(BattleBox b)
        {
            if (!b.Solid || b.Part == BoxPart.Base || b.Part == BoxPart.Floor || b.Part == BoxPart.Roof) return 0;
            if (b.Mat == BoxMat.Road || b.Mat == BoxMat.Roof || b.Mat == BoxMat.Metal || b.Mat == BoxMat.Container || b.Mat == BoxMat.Hull || b.Mat == BoxMat.Rust) return 0;
            double thick = Math.Min(b.W, Math.Min(b.H, b.D));
            if (thick > 0.9) return 0;
            // Tấm to thì bền hơn một chút, tối đa gấp 1,4.
            double size = Math.Min(1.4, Math.Max(0.6, Math.Sqrt(b.W * b.H * b.D / 0.5)));
            double hp = BaseDurability(b.Mat);
            return (int)JsMath.Round(hp * size);
        }

        private static double BaseDurability(BoxMat m)
        {
            switch (m)
            {
                case BoxMat.Wood: return 140;
                case BoxMat.Plaster: return 260;
                case BoxMat.Sign: return 40;
                case BoxMat.Fence: return 90;
                case BoxMat.Sandbag: return 380;
                case BoxMat.Brick: return 420;
                case BoxMat.Concrete: return 560;
                case BoxMat.Stone: return 700;
                default: return 0;
            }
        }

        /// <summary>Đạn găm vào vật liệu này mất bao nhiêu sát thương vào khối (so với sát thương vào người).</summary>
        public static double BulletWallFactor(BattleBox b)
        {
            if (b.Mat == BoxMat.Wood || b.Mat == BoxMat.Sign || b.Mat == BoxMat.Fence) return 0.9;
            if (b.Mat == BoxMat.Plaster) return 0.6;
            if (b.Mat == BoxMat.Sandbag) return 0.35;
            return 0.4;
        }

        /// <summary>Đường đạn thẳng từ o theo d trong max mét, có xuyên tường mỏng (TS: bulletThrough).</summary>
        public static ThroughResult BulletThrough(BoxIndex index, V3 o, V3 d, double max, int maxPens = 1, Caliber cal = Caliber.Rifle)
        {
            var pens = new List<PenHit>();
            double from = 0;
            double mult = 1;
            int skip = -1;
            while (true)
            {
                var origin = new V3(o.X + d.X * from, o.Y + d.Y * from, o.Z + d.Z * from);
                var hit = RaycastBoxesHit(index, origin, d, max - from, true, skip);
                if (hit.I < 0) return new ThroughResult { T = double.PositiveInfinity, I = -1, Pens = pens, Mult = mult };
                double t = from + hit.T;
                var b = index.Boxes[hit.I];
                if (pens.Count < maxPens && Ballistics.PenetrableBy(b, cal))
                {
                    var (tin, tout) = BoxSpan(index, hit.I, o, d);
                    double keep = Ballistics.Penetration(b, cal, tout - Math.Max(tin, from));
                    if (keep > 0)
                    {
                        pens.Add(new PenHit(hit.I, t, keep));
                        mult *= keep;
                        from = tout + 0.01;
                        skip = hit.I;
                        if (from >= max) return new ThroughResult { T = double.PositiveInfinity, I = -1, Pens = pens, Mult = mult };
                        continue;
                    }
                }
                return new ThroughResult { T = t, I = hit.I, Pens = pens, Mult = mult };
            }
        }

        /// <summary>Điểm (x, y, z) có nằm trong một khối riêng lẻ không (nới thêm pad).</summary>
        public static bool PointInBox(BattleBox b, double x, double y, double z, double pad = 0)
        {
            double cy = Math.Cos(b.Rot);
            double sy = Math.Sin(b.Rot);
            double cx = Math.Cos(b.Pitch);
            double sx = Math.Sin(b.Pitch);
            double rx = x - b.X;
            double ry = y - b.Y;
            double rz = z - b.Z;
            return
                Math.Abs(rx * cy - rz * sy) < b.W / 2 + pad &&
                Math.Abs(rx * sy * sx + ry * cx + rz * cy * sx) < b.H / 2 + pad &&
                Math.Abs(rx * sy * cx - ry * sx + rz * cy * cx) < b.D / 2 + pad;
        }

        /// <summary>Chỉ số khối đặc chứa điểm (x, y, z) (nới thêm pad), hoặc -1. TS trả về khối; C# trả chỉ số.</summary>
        public static int BoxAt(BoxIndex index, double x, double y, double z, double pad = 0)
        {
            if (!index.Grid.TryGetValue(CellKeyAt(x, z, index.Cell), out var list)) return -1;
            var a = index.Axes;
            foreach (int i in list)
            {
                if (IsDead(index, i)) continue;
                var b = index.Boxes[i];
                int k = i * 9;
                double rx = x - b.X;
                double ry = y - b.Y;
                double rz = z - b.Z;
                if (
                    Math.Abs(rx * a[k] + ry * a[k + 1] + rz * a[k + 2]) < b.W / 2 + pad &&
                    Math.Abs(rx * a[k + 3] + ry * a[k + 4] + rz * a[k + 5]) < b.H / 2 + pad &&
                    Math.Abs(rx * a[k + 6] + ry * a[k + 7] + rz * a[k + 8]) < b.D / 2 + pad)
                    return i;
            }
            return -1;
        }

        /// <summary>Chỉ số các khối đặc có thể chạm hình tròn (x, z, r) trên mặt bằng, theo đúng thứ tự ô lưới (chưa lọc chính xác).</summary>
        public static List<int> BoxesNear(BoxIndex index, double x, double z, double r)
        {
            var output = new List<int>();
            if (++index.Stamp >= 0xffffffffu)
            {
                Array.Clear(index.Seen, 0, index.Seen.Length);
                index.Stamp = 1;
            }
            uint stamp = index.Stamp;
            int gx1 = (int)Math.Floor((x + r) / index.Cell);
            int gz1 = (int)Math.Floor((z + r) / index.Cell);
            for (int gx = (int)Math.Floor((x - r) / index.Cell); gx <= gx1; gx++)
                for (int gz = (int)Math.Floor((z - r) / index.Cell); gz <= gz1; gz++)
                {
                    if (!index.Grid.TryGetValue(CellKey(gx, gz), out var list)) continue;
                    foreach (int i in list)
                    {
                        if (index.Seen[i] == stamp) continue;
                        index.Seen[i] = stamp;
                        if (!IsDead(index, i)) output.Add(i);
                    }
                }
            return output;
        }

        /// <summary>Điểm có nằm trong khối đặc nào không.</summary>
        public static bool InsideBox(BoxIndex index, double x, double y, double z, double pad = 0) =>
            BoxAt(index, x, y, z, pad) >= 0;

        /// <summary>Mặt trên cao nhất của khối deck phủ điểm (x, z), hoặc −Infinity.</summary>
        public static double DeckTop(BoxIndex index, double x, double z)
        {
            double top = double.NegativeInfinity;
            if (!index.Grid.TryGetValue(CellKeyAt(x, z, index.Cell), out var list)) return top;
            foreach (int i in list)
            {
                var b = index.Boxes[i];
                if (!b.Deck || IsDead(index, i)) continue;
                double rx = x - b.X;
                double rz = z - b.Z;
                double c = Math.Cos(b.Rot);
                double s = Math.Sin(b.Rot);
                if (Math.Abs(rx * c - rz * s) < b.W / 2 && Math.Abs(rx * s + rz * c) < b.D / 2)
                    top = Math.Max(top, b.Y + b.H / 2);
            }
            return top;
        }

        // ---------------------------------------------------------------- nội bộ

        private static bool IsDead(BoxIndex index, int i) => index.Dead != null && index.Dead[i];

        /// <summary>Tia cắt khối thứ i trong toạ độ riêng của khối (slab test). Trả tmin hoặc Infinity.</summary>
        private static double RayBoxAt(BoxIndex index, int i, V3 o, V3 d, double max)
        {
            var b = index.Boxes[i];
            var a = index.Axes;
            int k = i * 9;
            double rx = o.X - b.X;
            double ry = o.Y - b.Y;
            double rz = o.Z - b.Z;
            double tmin = 0;
            double tmax = max;
            for (int axis = 0; axis < 3; axis++)
            {
                int j = k + axis * 3;
                double lo = rx * a[j] + ry * a[j + 1] + rz * a[j + 2];
                double ld = d.X * a[j] + d.Y * a[j + 1] + d.Z * a[j + 2];
                double half = (axis == 0 ? b.W : axis == 1 ? b.H : b.D) / 2;
                if (Math.Abs(ld) < 1e-9)
                {
                    if (Math.Abs(lo) > half) return double.PositiveInfinity;
                    continue;
                }
                double t1 = (-half - lo) / ld;
                double t2 = (half - lo) / ld;
                if (t1 > t2) { var tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin) tmin = t1;
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) return double.PositiveInfinity;
            }
            return tmin;
        }

        /// <summary>Ghi ma trận quay YXZ của khối vào axes[off..off+8]: cột u, đứng, v (như basis() của TS).</summary>
        private static void WriteBasis(BattleBox b, double[] axes, int off)
        {
            double cy = Math.Cos(b.Rot);
            double sy = Math.Sin(b.Rot);
            double cx = Math.Cos(b.Pitch);
            double sx = Math.Sin(b.Pitch);
            axes[off] = cy; axes[off + 1] = 0; axes[off + 2] = -sy;
            axes[off + 3] = sy * sx; axes[off + 4] = cx; axes[off + 5] = cy * sx;
            axes[off + 6] = sy * cx; axes[off + 7] = -sx; axes[off + 8] = cy * cx;
        }

        private static double BoxRadius(BattleBox b) => Math.Sqrt(b.W * b.W + b.H * b.H + b.D * b.D) / 2;

        /// <summary>Khoá số ô lưới (gx, gz), cùng công thức với bản TS.</summary>
        private static long CellKey(int gx, int gz) => (long)(gx + 32768) * 65536 + (gz + 32768);

        private static long CellKeyAt(double x, double z, double cell) =>
            CellKey((int)Math.Floor(x / cell), (int)Math.Floor(z / cell));
    }
}
