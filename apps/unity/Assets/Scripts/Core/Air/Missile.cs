// Khoá IGLA, tên lửa đuổi theo và pháo sáng mồi. TS: aircraft.ts advanceLock 413-417, lockReady 419-422, MissileState
// 424-435, turnToward 437-466, missileStep 468-488, flareDecoys 491-493.
using System;

namespace TenTides.Core.Air
{
    /// <summary>Khoá đang giữ: trực thăng nào (vid), đã giữ bao lâu (s), lần cuối thấy (ms) (TS: LockState).</summary>
    public sealed class LockState
    {
        public readonly string Vid;
        public readonly double Held;
        public readonly double At;
        public LockState(string vid, double held, double at) { Vid = vid; Held = held; At = at; }
    }

    /// <summary>Tên lửa đang bay (TS: MissileState). Decoy là chỗ pháo sáng đã mồi được nó (HasDecoy false: không mồi).</summary>
    public class MissileState
    {
        public double X, Y, Z, Dx, Dy, Dz, Speed, Age;
        /// <summary>Id xe đuổi theo (rỗng: bay thẳng).</summary>
        public string Target = "";
        public bool HasDecoy;
        public V3 Decoy;
    }

    public static class MissileMath
    {
        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        /// <summary>Thấy lại trực thăng `vid` trong tâm ngắm lúc now (ms): giữ liên tục thì cộng dồn, đứt quãng thì khoá lại. TS: advanceLock.</summary>
        public static LockState AdvanceLock(LockState lk, string vid, double now)
        {
            if (lk == null || lk.Vid != vid || now - lk.At > IglaLock.Gap * 1000) return new LockState(vid, 0, now);
            return new LockState(vid, lk.Held + (now - lk.At) / 1000, now);
        }

        /// <summary>Khoá đã chín (giữ đủ lâu, chưa đứt quãng); nới Slack cho trễ mạng. TS: lockReady.</summary>
        public static bool LockReady(LockState lk, double now) =>
            lk != null && lk.Held >= IglaLock.Time - IglaLock.Slack && now - lk.At <= IglaLock.Gap * 1000;

        /// <summary>Quay vector đơn vị d về phía want (đã chuẩn hoá) nhưng không quá maxAngle rad. TS: turnToward, dòng 437-466.</summary>
        public static V3 TurnToward(V3 d, V3 want, double maxAngle)
        {
            double wl = JsMath.Hypot(want.X, want.Y, want.Z);
            if (wl < 1e-6) return d;
            var w = new V3(want.X / wl, want.Y / wl, want.Z / wl);
            double cos = Clamp(d.X * w.X + d.Y * w.Y + d.Z * w.Z, -1, 1);
            double ang = Math.Acos(cos);
            if (ang <= maxAngle) return w;
            // Thành phần vuông góc với d trong mặt phẳng (d, w).
            double px = w.X - d.X * cos;
            double py = w.Y - d.Y * cos;
            double pz = w.Z - d.Z * cos;
            double pl = JsMath.Hypot(px, py, pz);
            if (pl < 1e-6)
            {
                // Ngược hẳn chiều: quay lên trên.
                px = 0;
                py = 1;
                pz = 0;
            }
            else
            {
                px /= pl;
                py /= pl;
                pz /= pl;
            }
            double c = Math.Cos(maxAngle);
            double s = Math.Sin(maxAngle);
            return new V3(d.X * c + px * s, d.Y * c + py * s, d.Z * c + pz * s);
        }

        /// <summary>
        /// Một bước bay của tên lửa: tăng tốc tới Vmax, quay đầu về aim (sau 0,15 s, tối đa Turn rad/s); không aim thì võng nhẹ.
        /// Sửa thẳng m, trả quãng đã đi (m). TS: missileStep, dòng 468-488.
        /// </summary>
        public static double Step(MissileState m, bool hasAim, V3 aim, double dt)
        {
            m.Age += dt;
            m.Speed = Math.Min(MissileSpec.Vmax, m.Speed + MissileSpec.Accel * dt);
            if (hasAim && m.Age > 0.15)
            {
                var d = TurnToward(new V3(m.Dx, m.Dy, m.Dz), new V3(aim.X - m.X, aim.Y - m.Y, aim.Z - m.Z), MissileSpec.Turn * dt);
                m.Dx = d.X;
                m.Dy = d.Y;
                m.Dz = d.Z;
            }
            else if (!hasAim)
            {
                // Bay thẳng thì võng nhẹ theo trọng lực.
                var d = TurnToward(new V3(m.Dx, m.Dy, m.Dz), new V3(m.Dx, m.Dy - 0.05, m.Dz), 0.05 * dt);
                m.Dx = d.X;
                m.Dy = d.Y;
                m.Dz = d.Z;
            }
            double s = m.Speed * dt;
            m.X += m.Dx * s;
            m.Y += m.Dy * s;
            m.Z += m.Dz * s;
            return s;
        }

        /// <summary>Pháo sáng có mồi được tên lửa cách trực thăng dist mét không (roll 0–1). TS: flareDecoys, dòng 491-493.</summary>
        public static bool FlareDecoys(double dist, double roll) => dist <= FlareSpec.Range && roll < FlareSpec.Chance;
    }
}
