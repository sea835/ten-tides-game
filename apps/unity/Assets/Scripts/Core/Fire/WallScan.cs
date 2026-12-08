// Dò tường phía server cho một tia (BattleRoom.shootRays dòng 1316–1344, phần khối công trình): xuyên vách mỏng
// (Ballistics), đạn nảy trên kim loại / bê tông (Ballistics.Ricochet). Địa hình, thân cây, vỏ xe không thuộc Core: bên
// gọi trả về quãng gần nhất của các vật đó qua `otherT` (Infinity nếu không có).
using System;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    public static class WallScan
    {
        /// <summary>
        /// Một tia (gốc o, hướng d đơn vị) trên server. `otherT(a, cd, len)` trả quãng tới địa hình / cây / xe trong đoạn len
        /// (Infinity nếu không có); `otherRicoT(from, dir, max)` cho quãng bay của viên nảy. Trả về RayStops của tia.
        /// </summary>
        public static RayStops ScanRay(WeaponDef def, BoxIndex index, V3 o, V3 d, Func<V3, V3, double, double> otherT, Func<V3, V3, double, double> otherRicoT)
        {
            double maxRange = WeaponRules.MaxRangeOf(def);
            var steps = BulletPhysics.BulletSteps(def.Velocity, maxRange);
            var cal = Ballistics.CaliberOf(def.Ammo, def.Pellets);
            var st = new RayStops();
            for (int i = 1; i < steps.Count; i++)
            {
                V3 a = BulletPhysics.BulletAt(o, d, def.Velocity, steps[i - 1]);
                V3 b = BulletPhysics.BulletAt(o, d, def.Velocity, steps[i]);
                double rawLen = JsMath.Hypot(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
                double len = rawLen == 0 ? 1 : rawLen;
                // Như TS: chia (không nhân 1/len) khi tính hướng đoạn.
                var cd = new V3((b.X - a.X) / len, (b.Y - a.Y) / len, (b.Z - a.Z) / len);
                double s0 = steps[i - 1], s1 = steps[i];
                Func<double, double> sAt = t => s0 + (t / len) * (s1 - s0);

                // Vách gỗ, tường vữa mỏng: đạn xuyên qua (mỗi tia tối đa một lần, tính cả lần đã xuyên trước đó).
                ThroughResult wall = index == null
                    ? new ThroughResult { T = double.PositiveInfinity, I = -1, Pens = new System.Collections.Generic.List<PenHit>(), Mult = 1 }
                    : Boxes.BulletThrough(index, a, cd, len, 1 - st.Pens.Count, cal);
                foreach (PenHit pen in wall.Pens) st.Pens.Add(new PenStop { S = sAt(pen.T), Mult = pen.Mult });

                double t = Math.Min(wall.T, otherT(a, cd, len));
                int box = t == wall.T ? wall.I : -1;
                if (t < len)
                {
                    st.Wall = sAt(t);
                    if (box >= 0) st.Rico = RicochetPath(index, box, new V3(a.X + cd.X * t, a.Y + cd.Y * t, a.Z + cd.Z * t), cd, sAt(t), otherRicoT);
                    return st;
                }
            }
            st.Wall = maxRange;
            return st;
        }

        /// <summary>Đạn chạm khối ở p: nếu sượt đủ để nảy thì dò quãng bay thẳng của viên nảy (ricochetPath dòng 1346–1355).</summary>
        public static RicoStop RicochetPath(BoxIndex index, int box, V3 p, V3 cd, double s, Func<V3, V3, double, double> otherRicoT)
        {
            RicochetResult? r = Ballistics.Ricochet(index, box, p, cd);
            if (!r.HasValue) return null;
            V3 rd = r.Value.D;
            var from = new V3(p.X + rd.X * 0.02, p.Y + rd.Y * 0.02, p.Z + rd.Z * 0.02);
            double len = Math.Min(Ballistics.RicochetRange, Math.Min(Boxes.RaycastBoxes(index, from, rd, Ballistics.RicochetRange, true), otherRicoT(from, rd, Ballistics.RicochetRange)));
            return new RicoStop { S = s, P = p, D = rd, Len = len, Mult = r.Value.Mult };
        }
    }
}
