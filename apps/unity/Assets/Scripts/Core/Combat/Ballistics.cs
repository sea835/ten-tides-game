// Port packages/content/src/ballistics.ts: cỡ đạn, xuyên tường mỏng, đạn nảy (bản TS dùng chung cho client và server).
using System;

namespace TenTides.Core.Combat
{
    /// <summary>Cỡ đạn theo sức xuyên: Heavy 7.62/.300, Rifle 5.56, Light 9mm/.45, Pellet viên chì shotgun.</summary>
    public enum Caliber { Heavy, Rifle, Light, Pellet }

    /// <summary>Kết quả nảy: hướng mới (đơn vị), pháp tuyến mặt chạm, sát thương còn lại.</summary>
    public readonly struct RicochetResult
    {
        public readonly V3 D;
        public readonly V3 N;
        public readonly double Mult;
        public RicochetResult(V3 d, V3 n, double mult) { D = d; N = n; Mult = mult; }
    }

    public static class Ballistics
    {
        /// <summary>Tấm kim loại mỏng hơn (m) là tôn, vách thép mỏng: súng trường xuyên được.</summary>
        public const double SheetMetal = 0.12;

        /// <summary>Đạn nảy: góc sượt tối đa theo vật liệu (độ), và phần sát thương còn lại.</summary>
        public const double RicochetMetalDeg = 15;
        public const double RicochetHardDeg = 8;
        public const double RicochetRange = 25;
        public const double RicochetDamage = 0.5;

        // Thứ tự cột: Heavy, Rifle, Light, Pellet (theo (int)Caliber).
        private static readonly double[] PenThickArr = { 0.5, 0.45, 0.3, 0.2 };
        private static readonly double[] WoodRow = { 1, 1, 0.7, 0.45 };
        private static readonly double[] SignRow = { 1, 1, 0.75, 0.5 };
        private static readonly double[] PlasterRow = { 0.9, 0.8, 0.5, 0 };
        private static readonly double[] SheetRow = { 0.9, 0.8, 0, 0 };

        public static double PenThick(Caliber cal) => PenThickArr[(int)cal];

        /// <summary>Cỡ đạn của súng: pellets > 1 hoặc 12g là shotgun.</summary>
        public static Caliber CaliberOf(string ammo, int pellets)
        {
            if (pellets > 1 || ammo == "12g") return Caliber.Pellet;
            if (ammo == "762" || ammo == "300") return Caliber.Heavy;
            if (ammo == "556") return Caliber.Rifle;
            return Caliber.Light;
        }

        /// <summary>Phần sát thương còn lại khi đạn cỡ cal xuyên khối b dày thick mét (0: không xuyên).</summary>
        public static double Penetration(BattleBox b, Caliber cal, double thick)
        {
            if (thick > PenThick(cal)) return 0;
            var row = PenRow(b);
            return row == null ? 0 : row[(int)cal];
        }

        /// <summary>Khối này có cho đạn cỡ cal xuyên không, bất kể độ dày.</summary>
        public static bool PenetrableBy(BattleBox b, Caliber cal)
        {
            var row = PenRow(b);
            return row != null && row[(int)cal] > 0;
        }

        /// <summary>Bảng xuyên của khối (null: không xuyên được). Kim loại đủ mỏng coi như tôn (bảng "sheet").</summary>
        private static double[] PenRow(BattleBox b)
        {
            if ((b.Mat == BoxMat.Metal || b.Mat == BoxMat.Rust || b.Mat == BoxMat.Container) && Math.Min(b.W, Math.Min(b.H, b.D)) <= SheetMetal) return SheetRow;
            switch (b.Mat)
            {
                case BoxMat.Wood: return WoodRow;
                case BoxMat.Sign: return SignRow;
                case BoxMat.Plaster: return PlasterRow;
                default: return null;
            }
        }

        /// <summary>Góc sượt tối đa (radian) để đạn nảy trên vật liệu này; 0 là không nảy.</summary>
        public static double RicochetLimit(BoxMat mat)
        {
            if (mat == BoxMat.Metal || mat == BoxMat.Container || mat == BoxMat.Hull || mat == BoxMat.Rust || mat == BoxMat.Sign)
                return (RicochetMetalDeg * Math.PI) / 180;
            if (mat == BoxMat.Concrete || mat == BoxMat.Stone || mat == BoxMat.Road)
                return (RicochetHardDeg * Math.PI) / 180;
            return 0;
        }

        /// <summary>Pháp tuyến hướng ra ngoài của mặt khối i gần điểm p nhất.</summary>
        public static V3 BoxNormalAt(BoxIndex index, int i, V3 p)
        {
            var b = index.Boxes[i];
            var a = index.Axes;
            int k = i * 9;
            double rx = p.X - b.X;
            double ry = p.Y - b.Y;
            double rz = p.Z - b.Z;
            double best = double.NegativeInfinity;
            int axis = 0;
            double sign = 1;
            for (int j = 0; j < 3; j++)
            {
                int o = k + j * 3;
                double l = rx * a[o] + ry * a[o + 1] + rz * a[o + 2];
                double half = (j == 0 ? b.W : j == 1 ? b.H : b.D) / 2;
                // Mặt gần nhất: toạ độ cục bộ sát nửa cạnh nhất.
                double q = Math.Abs(l) - half;
                if (q > best)
                {
                    best = q;
                    axis = j;
                    sign = l >= 0 ? 1 : -1;
                }
            }
            int off = k + axis * 3;
            return new V3(a[off] * sign, a[off + 1] * sign, a[off + 2] * sign);
        }

        /// <summary>
        /// Đạn theo hướng d chạm khối i ở p: nảy hay không, nảy theo hướng nào (phản xạ gương qua mặt khối).
        /// Trả null nếu găm lại.
        /// </summary>
        public static RicochetResult? Ricochet(BoxIndex index, int i, V3 p, V3 d)
        {
            if (i < 0 || i >= index.Boxes.Count) return null;
            double limit = RicochetLimit(index.Boxes[i].Mat);
            if (limit <= 0) return null;
            var n = BoxNormalAt(index, i, p);
            double dn = d.X * n.X + d.Y * n.Y + d.Z * n.Z;
            // Đạn phải đi vào mặt (dn < 0) và sượt dưới góc giới hạn: sin(góc sượt) = |d·n|.
            if (dn >= 0 || -dn >= Math.Sin(limit)) return null;
            double rx = d.X - 2 * dn * n.X;
            double ry = d.Y - 2 * dn * n.Y;
            double rz = d.Z - 2 * dn * n.Z;
            double l = JsMath.Hypot(rx, ry, rz);
            if (!(l > 0)) l = 1;
            return new RicochetResult(new V3(rx / l, ry / l, rz / l), n, RicochetDamage);
        }
    }
}
