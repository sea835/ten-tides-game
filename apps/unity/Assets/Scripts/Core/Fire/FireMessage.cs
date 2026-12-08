// Gói tin bắn (protocol FireMessage, packages/protocol/src/index.ts dòng 1004–1010) và điểm trúng máy mình báo lên.
using System.Collections.Generic;
using TenTides.Core.Combat;

namespace TenTides.Core.Fire
{
    /// <summary>Một điểm trúng máy mình báo: ai, phần nào, đi bao xa (m) trên tia số `Ray`.</summary>
    public sealed class FireHit
    {
        public string Target;
        public HitPart Part;
        public double D;
        public int Ray;
    }

    /// <summary>Gói bắn: gốc (đầu nòng), các tia (shotgun nhiều tia), điểm trúng máy mình thấy.</summary>
    public sealed class FireMessage
    {
        public string Weapon;
        public (double X, double Y, double Z) O;
        public List<(double X, double Y, double Z)> Rays = new List<(double X, double Y, double Z)>();
        public List<FireHit> Hits = new List<FireHit>();
    }
}
