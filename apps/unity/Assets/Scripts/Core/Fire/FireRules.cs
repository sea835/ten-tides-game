// Quy tắc bắn của máy mình, thuần (không Unity): độ toả, độ toả hồi, đưa súng lên ngắm, lịch bắn, hướng từng viên.
// Mỗi hàm ghi dòng Shooter.tsx gốc. Hàm vector (CoreTests~/Vectors/fire.json) sinh từ đúng đoạn TS đó.
using System;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    public static class FireRules
    {
        // ---- Vector toán học giống three.js (Vector3.normalize = nhân 1/độ dài, không chia) ----

        public static V3 Norm(V3 v)
        {
            double len = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
            if (len == 0) len = 1;
            double inv = 1 / len;
            return new V3(v.X * inv, v.Y * inv, v.Z * inv);
        }

        /// <summary>a × b (three.js crossVectors).</summary>
        public static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        // ---- Độ toả (Shooter.tsx 608–626) ----

        /// <summary>
        /// Độ toả thật của phát bắn (stance.spread, dòng 613–625): trộn hông → ngắm theo smoothstep, nhân theo tư thế
        /// (chạy, nhảy, nằm, ngồi), phụ kiện (tay cầm, choke), phát đầu khi đã ngắm, cộng độ toả hồi `bloom`.
        /// `recoilShot` là số phát đã bắn trong loạt (recoil.shot); `attSpread` là withAttachments(def).spread.
        /// </summary>
        public static double SpreadFor(WeaponDef def, FireStance st, double attSpread, int recoilShot, double bloom)
        {
            // Trộn toả hông → toả ngắm theo tiến độ đưa súng lên (ease smoothstep).
            double adsK = st.AdsT * st.AdsT * (3 - 2 * st.AdsT);
            double spread = def.HipSpread + (def.AdsSpread - def.HipSpread) * adsK;
            if (st.Moving) spread *= st.Aiming ? 1.6 : st.Speed > 6.5 ? 1.9 : 1.5;
            if (st.Airborne) spread *= 3;
            // Ngồi xổm giảm 35% độ toả; nằm yên giảm một nửa.
            if (st.Prone) spread *= st.Moving ? 1 : 0.5;
            else if (st.Crouching) spread *= 0.65;
            // Phụ kiện: tay cầm nghiêng chụm hơn khi bắn hông, choke làm chùm đạn shotgun chụm lại.
            spread *= attSpread;
            // Phát đầu của loạt khi đã ngắm: còn 20% độ toả nền (chỉ với súng một viên).
            if (recoilShot == 0 && def.Pellets <= 1) spread *= 1 - 0.8 * adsK;
            return spread + bloom;
        }

        /// <summary>Độ toả hồi hồi phục: giảm 0,03 rad/s mỗi khung (dòng 610).</summary>
        public static double BloomDecay(double bloom, double dt) => Math.Max(0, bloom - dt * FireConst.BloomRecoverPerSec);

        /// <summary>Phát bắn cộng độ toả: không quá độ toả hông (dòng 1073).</summary>
        public static double BloomAfterShot(double bloom, WeaponDef def) => Math.Min(def.HipSpread, bloom + def.Recoil * FireConst.BloomShotFactor);

        // ---- Ngắm (Shooter.tsx 583–588) ----

        /// <summary>Đang muốn ngắm (dòng 583): có lệnh ngắm, có súng, không nạp, không chạy, đã rút xong.</summary>
        public static bool WantAim(bool aimIntent, bool hasDef, bool reloading, bool sprinting, double now, double readyAt) =>
            aimIntent && hasDef && !reloading && !sprinting && now >= readyAt;

        /// <summary>Tiến độ đưa súng lên ngắm (dòng 587–588): theo adsTime của súng, buông ngắm thì về nhanh hơn.</summary>
        public static double AdsStep(WeaponDef def, double adsT, bool wantAim, double dt)
        {
            double adsDur = def != null ? WeaponRules.AdsTime(def) : FireConst.AdsTimeNoWeapon;
            return wantAim
                ? Math.Min(1, adsT + dt / adsDur)
                : Math.Max(0, adsT - dt / (adsDur * FireConst.AdsReleaseFactor));
        }

        // ---- Lịch bắn (dòng 714–731) ----

        /// <summary>
        /// Tốc độ bắn của khung này (streakRpm, streaks.ts). Súng thường giữ nguyên def.Rpm; Minigun phải quay nòng 450 ms
        /// trước (trả 0), rồi tăng dần theo vòng quay. Nòng dừng quá 240 ms (0,8 × idle) thì quay lại từ đầu.
        /// </summary>
        public static double StreakRpm(WeaponDef def, double now, MinigunSpin spin)
        {
            if (def.Id != "minigun") return def.Rpm;
            if (now - spin.Last > WeaponRules.MinigunIdle * 0.8)
            {
                spin.Start = now;
                spin.Burst = 0;
            }
            spin.Last = now;
            if (now - spin.Start < WeaponRules.MinigunSpinup) return 0;
            return WeaponRules.MinigunRpm(def.Rpm, spin.Burst != 0 ? now - spin.Burst : 0);
        }

        /// <summary>Ghi nhận phát Minigun đầu của loạt (streaks.ts noteStreakShot).</summary>
        public static void NoteStreakShot(WeaponDef def, double now, MinigunSpin spin)
        {
            if (def.Id == "minigun" && spin.Burst == 0) spin.Burst = now;
        }

        /// <summary>Chu kỳ bắn (ms) = 60000 / rpm (dòng 720).</summary>
        public static double IntervalMs(double rpm) => 60000 / rpm;

        // ---- Hướng từng viên (Shooter.tsx 875–884) ----

        /// <summary>
        /// Hướng một viên: từ đầu nòng tới điểm nhắm `aim`, lệch ngẫu nhiên trong hình nón độ toả `stanceSpread`, rồi nâng
        /// theo thước ngắm (`lift` = độ rơi ở cự ly chỉnh / cự ly chỉnh). `rand` là Math.random theo đúng thứ tự TS:
        /// (1) nếu chỉ một viên: hệ số 0,5 + r × 0,5; (2) góc a; (3) căn r.
        /// </summary>
        public static V3 PelletRay(V3 aim, V3 muzzle, V3 right, double stanceSpread, int pellets, double lift, Func<double> rand)
        {
            V3 d = Norm(aim - muzzle);
            // Shotgun (nhiều viên): không nhân hệ số ngẫu nhiên (TS không gọi Math.random ở nhánh này).
            double spread = stanceSpread * (pellets > 1 ? 1 : 0.5 + rand() * 0.5);
            double a = rand() * Math.PI * 2;
            double r = Math.Sqrt(rand()) * spread;
            V3 up = Norm(Cross(d, right));
            double s1 = Math.Cos(a) * r;
            double s2 = Math.Sin(a) * r;
            // addScaledVector(right, s1).addScaledVector(up, s2), đúng thứ tự cộng của TS.
            double x = d.X + right.X * s1 + up.X * s2;
            double y = d.Y + right.Y * s1 + up.Y * s2;
            double z = d.Z + right.Z * s1 + up.Z * s2;
            // Nâng theo thước ngắm: dùng y đã lệch (dòng 883), rồi chuẩn hoá lại.
            y += lift * Math.Sqrt(1 - y * y);
            return Norm(new V3(x, y, z));
        }

        /// <summary>Độ rơi ở cự ly chỉnh thước chia cho cự ly: nâng nòng để đường đạn cắt tâm ngắm đúng ở cự ly đó (dòng 868).</summary>
        public static double LiftFor(WeaponDef def, double zero) => BulletPhysics.WeaponDrop(def.Velocity, zero, def.Boost) / zero;
    }
}
