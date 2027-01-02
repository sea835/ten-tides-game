// Vết đạn trên người lính (W30): chọn đoạn xương, điểm đạn đi vào thân, mã ô vết cho shader. Thuần số để test ở CoreTests~.
using System;

namespace TenTides.Core.Combat
{
    public static class WoundMarks
    {
        public const int MaxPerSoldier = 8;
        public const int SoldierSlots = 128;
        public const int VectorsPerWound = 3;
        /// <summary>Cỡ mảng _TTWounds trong TenTidesSoldierWound.shader: đổi ở đây thì đổi cả trong shader.</summary>
        public const int VectorCount = SoldierSlots * MaxPerSoldier * VectorsPerWound;

        /// <summary>Giá trị renderer cho shader: 4 bit thấp là số vết, phần còn lại là chỉ số vết đầu tiên.</summary>
        public static uint UserValue(int slot, int count) => count <= 0 ? 0u : (uint)(((slot * MaxPerSoldier) << 4) | Math.Min(count, MaxPerSoldier));

        /// <summary>Bán kính loang tối đa (m) theo vùng và độ nặng 0–1: tay mảnh nên nhỏ hơn đùi; đầu chỉ một vết nhỏ.</summary>
        public static float SoakRadius(string zone, float severity)
        {
            float s = Math.Max(0f, Math.Min(1f, severity));
            switch (zone)
            {
                case "head": return 0.016f;
                case "neck": return 0.022f;
                case "arm": return 0.028f + 0.014f * s;
                default: return 0.05f + 0.04f * s; // chân, thân
            }
        }

        /// <summary>Đoạn thân để bám vết; A, B là chỉ số xương SoldierRig, B = -1 là đỉnh đầu; Attach là xương vết đi theo.</summary>
        public readonly struct Segment
        {
            public readonly int A, B, Attach;
            public readonly double Radius;
            public Segment(int a, int b, int attach, double radius) { A = a; B = b; Attach = attach; Radius = radius; }
        }

        private static readonly Segment[] Head = { new Segment(3, -1, 3, 0.11) };
        private static readonly Segment[] Neck = { new Segment(2, 3, 2, 0.065) };
        private static readonly Segment[] Torso = { new Segment(1, 2, 1, 0.14), new Segment(2, 3, 2, 0.15) };
        private static readonly Segment[] ArmL = { new Segment(10, 11, 10, 0.055), new Segment(11, 12, 11, 0.045) };
        private static readonly Segment[] ArmR = { new Segment(13, 14, 13, 0.055), new Segment(14, 15, 14, 0.045) };
        private static readonly Segment[] LegL = { new Segment(4, 5, 4, 0.085), new Segment(5, 6, 5, 0.062) };
        private static readonly Segment[] LegR = { new Segment(7, 8, 7, 0.085), new Segment(8, 9, 8, 0.062) };

        /// <summary>zone như tin `wound`; side -1 trái, 1 phải (của người bị trúng).</summary>
        public static Segment[] SegmentsFor(string zone, int side)
        {
            switch (zone)
            {
                case "head": return Head;
                case "neck": return Neck;
                case "arm": return side < 0 ? ArmL : ArmR;
                case "leg": return side < 0 ? LegL : LegR;
                default: return Torso;
            }
        }

        private static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        private static V3 Unit(V3 a) => a.Length < 1e-9 ? new V3(0, 0, 1) : a * (1.0 / a.Length);

        public static double DistanceToSegment(V3 p, V3 a, V3 b) => (p - Closest(p, a, b)).Length;

        private static V3 Closest(V3 p, V3 a, V3 b)
        {
            V3 ab = b - a;
            double len = Dot(ab, ab);
            double t = len < 1e-12 ? 0 : Math.Max(0, Math.Min(1, Dot(p - a, ab) / len));
            return a + ab * t;
        }

        /// <summary>
        /// Chỗ đường đạn (điểm server <paramref name="hit"/>, hướng <paramref name="dir"/>) đi vào đoạn thân bán kính r quanh ab.
        /// Lệch ngang bị kẹp 0,6 r để vết không bao giờ lơ lửng ngoài người khi máy này thấy người đó lệch chỗ.
        /// </summary>
        public static V3 Entry(V3 hit, V3 dir, V3 a, V3 b, double r)
        {
            V3 c = Closest(hit, a, b);
            V3 axis = Unit(b - a);
            V3 back = Unit(dir) * -1.0;
            V3 n = back - axis * Dot(back, axis);
            if (n.Length < 0.2) return c + back * r; // bắn dọc thân (nằm sấp, từ trên xuống)
            n = Unit(n);
            V3 lat = hit - c;
            lat = lat - axis * Dot(lat, axis);
            lat = lat - n * Dot(lat, n);
            if (lat.Length > 0.6 * r) lat = Unit(lat) * (0.6 * r);
            return c + lat + n * Math.Sqrt(r * r - Dot(lat, lat));
        }

        /// <summary>Bit mất chi → chỉ số xương SoldierRig bị thu về 0 (cẳng tay, cẳng chân).</summary>
        public static readonly int[] LimbBone = { 11, 14, 5, 8 };
        public static readonly int[] LimbBit = { WoundState.Bits.LostArmL, WoundState.Bits.LostArmR, WoundState.Bits.LostLegL, WoundState.Bits.LostLegR };
        public const int LostMask = WoundState.Bits.LostArmL | WoundState.Bits.LostArmR | WoundState.Bits.LostLegL | WoundState.Bits.LostLegR;
    }
}
