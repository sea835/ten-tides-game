// Port packages/content/src/snap.ts: lưới lắp ghép quanh lửa trại (sàn, vách, cầu thang, tháp canh), ô 3 m, nhiều tầng.
// Hàm thuần: server và client cùng dùng để kiểm tra chỗ đặt. Lý do lỗi giữ nguyên tiếng Việt của bản TS.
using System;
using System.Collections.Generic;
using TenTides.Core;

namespace TenTides.Core.Gadgets
{
    /// <summary>Một mảnh đã bắt lưới (SnapPiece). Kind: "floor", "wall", "stairs", "tower".</summary>
    public sealed class SnapPiece
    {
        public string Kind;
        public int I;
        public int J;
        public int Level;
        /// <summary>Vách: 0 cạnh bắc, 1 cạnh tây.</summary>
        public int Side;
        /// <summary>Cầu thang: hướng đi lên (0 bắc −z, 1 đông +x, 2 nam +z, 3 tây −x).</summary>
        public int Dir;
    }

    public struct SnapCell
    {
        public double Base;
        public double Slope;
        public SnapCell(double b, double s) { Base = b; Slope = s; }
    }

    /// <summary>Địa hình lưới quanh trại (SnapTerrain): nền, độ dốc, ô vướng.</summary>
    public interface ISnapTerrain
    {
        SnapCell Cell(int i, int j);
        bool Blocked(int i, int j);
    }

    public static class Snap
    {
        public const double Grid = 3;
        public const int Storey = 3;
        /// <summary>Tầng cao nhất đặt được một mặt sàn.</summary>
        public const int MaxLevel = 3;
        /// <summary>Số mảnh tối đa của cả trại.</summary>
        public const int MaxPieces = 96;
        /// <summary>Nền một ô chênh cao quá chừng này thì không dựng được.</summary>
        public const double MaxSlope = 1.6;
        /// <summary>Sàn tầng trệt nhô lên một chút cho khỏi lấp vào cỏ.</summary>
        public const double FloorLift = 0.25;

        /// <summary>Hướng đi lên của cầu thang theo dir (SNAP_DIRS).</summary>
        public static readonly int[] DiDir = { 0, 1, 0, -1 };
        public static readonly int[] DjDir = { -1, 0, 1, 0 };

        private static readonly double[] DirRot = { Math.PI, Math.PI / 2, 0, -Math.PI / 2 };

        /// <summary>Góc xoay quanh trục y để mặt trước (+z) nhìn theo dir (snapDirRot).</summary>
        public static double SnapDirRot(int dir) => DirRot[dir & 3];

        /// <summary>Hướng gần nhất với góc nhìn yaw (camera nhìn theo −sin, −cos) (dirFromYaw).</summary>
        public static int DirFromYaw(double yaw)
        {
            double fx = -Math.Sin(yaw);
            double fz = -Math.Cos(yaw);
            if (Math.Abs(fx) > Math.Abs(fz)) return fx > 0 ? 1 : 3;
            return fz > 0 ? 2 : 0;
        }

        /// <summary>Chỉ số ô theo trục; +0 để khỏi ra −0 (gridIndex).</summary>
        public static int GridIndex(double v) => (int)JsMath.Round(v / Grid) + 0;

        /// <summary>Bắt điểm (dx, dz) vào lưới (snapPiece): ô gần nhất cho sàn/cầu thang/tháp, cạnh gần nhất cho vách.</summary>
        public static SnapPiece Piece(string kind, double dx, double dz, double level, double rot)
        {
            int lv = (int)Math.Max(0, Math.Min(MaxLevel, JsMath.Round(level)));
            if (kind == "wall")
            {
                int i = GridIndex(dx);
                int j = GridIndex(dz);
                double ox = dx / Grid - i;
                double oz = dz / Grid - j;
                if (Math.Abs(ox) > Math.Abs(oz)) return new SnapPiece { Kind = kind, I = ox > 0 ? i + 1 : i, J = j, Level = lv, Side = 1, Dir = 0 };
                return new SnapPiece { Kind = kind, I = i, J = oz > 0 ? j + 1 : j, Level = lv, Side = 0, Dir = 0 };
            }
            return new SnapPiece { Kind = kind, I = GridIndex(dx), J = GridIndex(dz), Level = lv, Side = 0, Dir = DirFromYaw(rot) };
        }

        /// <summary>Vị trí lưu trong state (dx, dz so với lửa trại, góc xoay) của một mảnh đã bắt lưới (snapOffset).</summary>
        public static (double Dx, double Dz, double Rot) Offset(SnapPiece p)
        {
            if (p.Kind == "wall")
                return p.Side == 0 ? (p.I * Grid, (p.J - 0.5) * Grid, 0) : ((p.I - 0.5) * Grid, p.J * Grid, Math.PI / 2);
            return (p.I * Grid, p.J * Grid, p.Kind == "stairs" ? SnapDirRot(p.Dir) : 0);
        }

        /// <summary>Dựng lại mảnh từ bản ghi trong state (snapFromRecord).</summary>
        public static SnapPiece FromRecord(string kind, double dx, double dz, double rot, int level)
        {
            if (kind == "wall")
            {
                bool vertical = Math.Abs(Math.Sin(rot)) > 0.5;
                return vertical
                    ? new SnapPiece { Kind = kind, I = GridIndex(dx + Grid / 2), J = GridIndex(dz), Level = level, Side = 1, Dir = 0 }
                    : new SnapPiece { Kind = kind, I = GridIndex(dx), J = GridIndex(dz + Grid / 2), Level = level, Side = 0, Dir = 0 };
            }
            // Cầu thang: hướng có góc xoay gần rot nhất (lấy hướng đầu tiên nếu bằng nhau, như reduce của TS).
            int dir = 0;
            if (kind == "stairs")
            {
                double best = Diff(0, rot);
                for (int d = 1; d < 4; d++)
                {
                    double df = Diff(d, rot);
                    if (df < best)
                    {
                        best = df;
                        dir = d;
                    }
                }
            }
            return new SnapPiece { Kind = kind, I = GridIndex(dx), J = GridIndex(dz), Level = level, Side = 0, Dir = dir };
        }

        private static double Diff(int d, double rot)
        {
            double a = SnapDirRot(d) - rot;
            return Math.Abs(Math.Atan2(Math.Sin(a), Math.Cos(a)));
        }

        /// <summary>Hai ô hai bên một vách (wallCells).</summary>
        public static (int I, int J)[] WallCells(SnapPiece p) =>
            p.Side == 0 ? new[] { (p.I, p.J), (p.I, p.J - 1) } : new[] { (p.I, p.J), (p.I - 1, p.J) };

        /// <summary>Ô (i, j) ở tầng L có mặt sàn không: sàn gỗ, hay nóc tháp của tầng dưới (hasDeck).</summary>
        public static bool HasDeck(IReadOnlyList<SnapPiece> pieces, int i, int j, int level)
        {
            foreach (var p in pieces)
                if (p.I == i && p.J == j && ((p.Kind == "floor" && p.Level == level) || (p.Kind == "tower" && p.Level + 1 == level))) return true;
            return false;
        }

        /// <summary>Mặt sàn được đỡ trực tiếp: tầng trệt, nóc tháp, hay có ít nhất hai vách tầng dưới bao quanh ô (propped).</summary>
        private static bool Propped(IReadOnlyList<SnapPiece> pieces, int i, int j, int level)
        {
            if (level == 0) return true;
            foreach (var p in pieces)
                if (p.Kind == "tower" && p.I == i && p.J == j && p.Level + 1 == level) return true;
            int walls = 0;
            foreach (var p in pieces)
            {
                if (p.Kind != "wall" || p.Level != level - 1) continue;
                foreach (var c in WallCells(p))
                    if (c.I == i && c.J == j)
                    {
                        walls++;
                        break;
                    }
            }
            return walls >= 2;
        }

        /// <summary>Kiểm tra đặt mảnh p vào trại đang có pieces (snapProblem). Trả về lý do (tiếng Việt) hoặc null nếu được.</summary>
        public static string Problem(IReadOnlyList<SnapPiece> pieces, SnapPiece p, ISnapTerrain terrain, int reach)
        {
            if (pieces.Count >= MaxPieces) return "Trại đã quá nhiều công trình.";
            if (p.Level < 0 || p.Level > MaxLevel) return "Cao quá rồi.";
            if ((p.Kind == "stairs" || p.Kind == "tower") && p.Level >= MaxLevel) return "Cao quá rồi.";
            var cells = p.Kind == "wall" ? WallCells(p) : new[] { (p.I, p.J) };
            foreach (var c in cells)
                if (Math.Max(Math.Abs(c.Item1), Math.Abs(c.Item2)) > reach) return "Quá xa lửa trại.";
            // Ô lửa trại: tầng trệt để trống (cả các vách bao quanh), trên cao thì được (mái che lửa).
            bool atFire = false;
            foreach (var c in cells)
                if (c.Item1 == 0 && c.Item2 == 0) atFire = true;
            if (p.Level == 0 && atFire && p.Kind != "wall") return "Sát đống lửa quá, cháy nhà mất.";
            bool allFire = true;
            foreach (var c in cells)
                if (!(c.Item1 == 0 && c.Item2 == 0)) allFire = false;
            if (p.Level == 0 && p.Kind == "wall" && allFire) return "Sát đống lửa quá, cháy nhà mất.";

            switch (p.Kind)
            {
                case "floor":
                {
                    if (HasDeck(pieces, p.I, p.J, p.Level)) return "Đã có sàn ở đây.";
                    if (p.Level == 0) return GroundOk(terrain, p.I, p.J);
                    if (BodyAt(pieces, p.I, p.J, p.Level - 1) && !HasTowerAt(pieces, p.I, p.J, p.Level - 1))
                        return "Vướng cầu thang bên dưới."; // sàn đè lên đầu cầu thang thì bịt lối lên
                    if (Propped(pieces, p.I, p.J, p.Level)) return null;
                    // Chìa ra một ô từ sàn kề bên đã được đỡ chắc.
                    for (int k = 0; k < 4; k++)
                    {
                        int ni = p.I + DiDir[k];
                        int nj = p.J + DjDir[k];
                        if (HasDeck(pieces, ni, nj, p.Level) && Propped(pieces, ni, nj, p.Level)) return null;
                    }
                    return "Không có gì đỡ: cần tháp canh, hai vách bên dưới, hay sàn kề bên.";
                }
                case "wall":
                {
                    foreach (var q in pieces)
                        if (q.Kind == "wall" && q.I == p.I && q.J == p.J && q.Side == p.Side && q.Level == p.Level) return "Đã có vách ở đây.";
                    var a = cells[0];
                    var b = cells[1];
                    // Tầng trệt: chỉ cần một bên vách là đất dựng được.
                    if (p.Level == 0)
                        return GroundOk(terrain, a.Item1, a.Item2) == null || GroundOk(terrain, b.Item1, b.Item2) == null ? null : "Vướng cây, nhà hay nước. Dọn chỗ đã.";
                    if (!HasDeck(pieces, a.Item1, a.Item2, p.Level) && !HasDeck(pieces, b.Item1, b.Item2, p.Level)) return "Vách phải dựng trên sàn.";
                    return null;
                }
                default: // stairs, tower
                {
                    if (BodyAt(pieces, p.I, p.J, p.Level)) return "Chỗ này đã có cầu thang hay tháp.";
                    if (p.Kind == "tower" && HasDeck(pieces, p.I, p.J, p.Level + 1)) return "Đã có sàn ở tầng trên.";
                    if (p.Level == 0) return GroundOk(terrain, p.I, p.J);
                    if (!HasDeck(pieces, p.I, p.J, p.Level)) return "Phải đặt trên sàn.";
                    return null;
                }
            }
        }

        private static string GroundOk(ISnapTerrain t, int i, int j)
        {
            if (t.Blocked(i, j)) return "Vướng cây, nhà hay nước. Dọn chỗ đã.";
            if (t.Cell(i, j).Slope > MaxSlope) return "Đất dốc quá.";
            return null;
        }

        private static bool BodyAt(IReadOnlyList<SnapPiece> pieces, int i, int j, int level)
        {
            foreach (var q in pieces)
                if ((q.Kind == "stairs" || q.Kind == "tower") && q.I == i && q.J == j && q.Level == level) return true;
            return false;
        }

        private static bool HasTowerAt(IReadOnlyList<SnapPiece> pieces, int i, int j, int level)
        {
            foreach (var q in pieces)
                if (q.Kind == "tower" && q.I == i && q.J == j && q.Level == level) return true;
            return false;
        }

        /// <summary>Độ cao của tầng level trên ô có nền base (snapY).</summary>
        public static double Y(double baseHeight, int level) => baseHeight + FloorLift + level * Storey;

        /// <summary>Bán kính lưới (số ô) quanh lửa trại (snapReach).</summary>
        public static int Reach(double buildRadius) => (int)Math.Floor(buildRadius / Grid);

        /// <summary>Nền và độ chênh của ô (i, j) quanh trại ở (cx, cz): điểm cao nhất trong năm điểm dò, làm tròn lên 0,25 m (snapCell).</summary>
        public static SnapCell Cell(Func<double, double, double> heightAt, double cx, double cz, int i, int j)
        {
            double x = cx + i * Grid;
            double z = cz + j * Grid;
            double r = Grid / 2 - 0.1;
            double[] hs = { heightAt(x, z), heightAt(x - r, z - r), heightAt(x + r, z - r), heightAt(x - r, z + r), heightAt(x + r, z + r) };
            double hi = hs[0], lo = hs[0];
            for (int k = 1; k < hs.Length; k++)
            {
                if (hs[k] > hi) hi = hs[k];
                if (hs[k] < lo) lo = hs[k];
            }
            return new SnapCell(Math.Ceiling(hi * 4) / 4, hi - lo);
        }

        /// <summary>Nền của một mảnh: vách lấy nền cao hơn của hai ô hai bên (snapBase).</summary>
        public static double Base(Func<double, double, double> heightAt, double cx, double cz, SnapPiece p)
        {
            if (p.Kind != "wall") return Cell(heightAt, cx, cz, p.I, p.J).Base;
            var c = WallCells(p);
            return Math.Max(Cell(heightAt, cx, cz, c[0].Item1, c[0].Item2).Base, Cell(heightAt, cx, cz, c[1].Item1, c[1].Item2).Base);
        }

        /// <summary>Vật cản trên mặt đất quanh trại (cây, nhà kiểu cũ): tâm và bán kính.</summary>
        public struct Obstacle
        {
            public double X, Z, R;
            public Obstacle(double x, double z, double r) { X = x; Z = z; R = r; }
        }

        /// <summary>
        /// Địa hình lưới cho Problem (snapTerrain): ô vướng nếu thấp hơn mực nước, có công trình của bản đồ, hay vật cản
        /// chạm vào ô. structureAt trả true khi có công trình.
        /// </summary>
        public static ISnapTerrain Terrain(Func<double, double, double> heightAt, Func<double, double, bool> structureAt, double cx, double cz, IReadOnlyList<Obstacle> obstacles, double waterline) =>
            new GridTerrain(heightAt, structureAt, cx, cz, obstacles, waterline);

        private sealed class GridTerrain : ISnapTerrain
        {
            private readonly Func<double, double, double> _h;
            private readonly Func<double, double, bool> _s;
            private readonly double _cx, _cz, _waterline;
            private readonly IReadOnlyList<Obstacle> _obs;

            public GridTerrain(Func<double, double, double> h, Func<double, double, bool> s, double cx, double cz, IReadOnlyList<Obstacle> obs, double waterline)
            {
                _h = h; _s = s; _cx = cx; _cz = cz; _obs = obs; _waterline = waterline;
            }

            public SnapCell Cell(int i, int j) => Snap.Cell(_h, _cx, _cz, i, j);

            public bool Blocked(int i, int j)
            {
                double x = _cx + i * Grid;
                double z = _cz + j * Grid;
                var c = Cell(i, j);
                if (c.Base - c.Slope < _waterline || _s(x, z)) return true;
                double half = Grid / 2;
                foreach (var o in _obs)
                    if (Math.Abs(o.X - x) < half + o.R && Math.Abs(o.Z - z) < half + o.R) return true;
                return false;
            }
        }
    }
}
