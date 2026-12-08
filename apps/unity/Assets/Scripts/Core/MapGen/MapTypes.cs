// Kiểu dữ liệu chung của phần rải cây/cỏ/mìn/đồ vặt (TS: Tree, GrassPatch, ClutterItem, BattleSite, BattleBox theo bản đồ).
using System.Collections.Generic;
using TenTides.Core.Combat;

namespace TenTides.Core.MapGen
{
    /// <summary>Điểm (x, z) trên mặt bằng.</summary>
    public readonly struct Pt
    {
        public readonly double X, Z;
        public Pt(double x, double z) { X = x; Z = z; }
    }

    /// <summary>Thế giới mà các hàm rải cần: độ cao (heightAt) và chỗ trống (isClear). Cây/cỏ/mìn/đồ vặt chỉ dùng hai hàm này.</summary>
    public interface IScatterWorld
    {
        double HeightAt(double x, double z);
        /// <summary>Không nằm trong khu nào (nới thêm margin mét).</summary>
        bool IsClear(double x, double z, double margin);
    }

    /// <summary>Cây (TS: Tree). Kind: "palm" hoặc "broadleaf".</summary>
    public sealed class MapTree
    {
        public string Id;
        public string Kind;
        public double X, Z;
        /// <summary>Chiều cao thân (m).</summary>
        public double Height;
        /// <summary>Dừa: độ nghiêng; cây rừng: độ to tán.</summary>
        public double Lean;
    }

    /// <summary>Đám cỏ cao (TS: GrassPatch).</summary>
    public sealed class GrassPatch
    {
        public double X, Z, Radius;
    }

    /// <summary>Đồ vặt chỉ để vẽ (TS: ClutterItem).</summary>
    public sealed class ClutterItem
    {
        public string Prop;
        public double X, Y, Z, Yaw, Tilt, Scale;
    }

    /// <summary>Ổ súng / cối đặt sẵn (TS: WarEmplacement).</summary>
    public sealed class Emplacement
    {
        public string Kind;
        public double X, Z, RotY;
        public Emplacement(string kind, double x, double z, double rotY) { Kind = kind; X = x; Z = z; RotY = rotY; }
    }

    /// <summary>Khu (TS: BattleSite): tâm, nửa cỡ theo trục u, v, góc quay, và độ nền H (m) để san phẳng địa hình.</summary>
    public sealed class Site
    {
        public string Id;
        public double X, Z, Rx, Rz, Rot;
        public double H;
        public Site(string id, double x, double z, double rx, double rz, double rot)
        {
            Id = id; X = x; Z = z; Rx = rx; Rz = rz; Rot = rot;
        }
    }

    /// <summary>Khối trên bản đồ kèm tên đồ vật (TS: BattleBox.prop; BattleBox C# chưa có trường prop).</summary>
    public sealed class LayoutBox
    {
        public BattleBox Box;
        /// <summary>Đồ vật có mô hình thật (vd. "barrel"), null nếu không có.</summary>
        public string Prop;
    }

    /// <summary>Dữ liệu cố định của bản đồ (không phụ thuộc seed): khối dựng, cột cờ, đồ rơi, hòm tiếp tế. Đọc từ placements.json.</summary>
    public sealed class MapLayout
    {
        public List<LayoutBox> Boxes = new List<LayoutBox>();
        /// <summary>Toạ độ cột cờ (x, z).</summary>
        public List<Pt> Flags = new List<Pt>();
        /// <summary>Toạ độ đồ rơi (x, z).</summary>
        public List<Pt> Loot = new List<Pt>();
        /// <summary>Toạ độ hòm tiếp tế (x, z).</summary>
        public List<Pt> Supplies = new List<Pt>();
    }

    /// <summary>Kết quả rải cho một bản đồ và seed (TS: world.trees, world.palms, world.tallGrass, clutter, mines).</summary>
    public sealed class ScatterResult
    {
        public List<MapTree> Trees = new List<MapTree>();
        public List<MapTree> Palms = new List<MapTree>();
        public List<GrassPatch> TallGrass = new List<GrassPatch>();
        public List<ClutterItem> Clutter = new List<ClutterItem>();
        public List<Pt> Mines = new List<Pt>();
    }

    /// <summary>Hình học khu (TS: toLocal, outside, farFrom, inSite trong battle.ts / warKit.ts / war.ts).</summary>
    public static class SiteMath
    {
        public static void ToLocal(Site s, double x, double z, out double u, out double v)
        {
            double dx = x - s.X;
            double dz = z - s.Z;
            double c = System.Math.Cos(s.Rot);
            double sn = System.Math.Sin(s.Rot);
            u = dx * c - dz * sn;
            v = dx * sn + dz * c;
        }

        /// <summary>Khoảng cách ra ngoài hình chữ nhật của khu (0 là ở trong).</summary>
        public static double Outside(Site s, double x, double z, double grow = 0)
        {
            ToLocal(s, x, z, out double u, out double v);
            double du = System.Math.Max(0, System.Math.Abs(u) - s.Rx - grow);
            double dv = System.Math.Max(0, System.Math.Abs(v) - s.Rz - grow);
            return JsMath.Hypot(du, dv);
        }

        /// <summary>Chắc chắn ngoài đường tròn bao khu (loại nhanh trước khi tính đúng).</summary>
        public static bool FarFrom(Site s, double x, double z, double margin)
        {
            double dx = x - s.X;
            double dz = z - s.Z;
            double r = s.Rx + s.Rz + margin;
            return dx * dx + dz * dz > r * r;
        }

        /// <summary>Khu đầu tiên chứa (x, z) nới grow mét, hoặc null (TS: inSite có farFrom).</summary>
        public static Site InSite(IReadOnlyList<Site> sites, double x, double z, double grow)
        {
            foreach (var s in sites)
                if (!FarFrom(s, x, z, grow * 2) && Outside(s, x, z, grow) == 0) return s;
            return null;
        }
    }
}
