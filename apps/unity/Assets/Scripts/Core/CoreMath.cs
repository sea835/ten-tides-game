// Logic thuần của game (không UnityEngine): port từ TS, chạy được cả trong Unity lẫn `dotnet test` (apps/unity/CoreTests~).
// Toạ độ trong Core giữ đúng quy ước của game web (three.js, tay phải, x như TS); đổi sang Unity (Ux = −x) ở lớp hiển thị.
using System;

namespace TenTides.Core
{
    public readonly struct V3
    {
        public readonly double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, double k) => new V3(a.X * k, a.Y * k, a.Z * k);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public override string ToString() => $"({X}, {Y}, {Z})";
    }
}
