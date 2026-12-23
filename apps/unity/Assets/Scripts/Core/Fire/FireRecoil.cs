// Giật và hất màn hình của máy mình (Shooter.tsx updateRecoil dòng 778–812 và phần giật trong fire() dòng 1054–1073).
// Góc nhìn (look) là đầu vào/ra; kẹp góc ngẩng để bên gọi truyền vào (camera.ts clampPitch).
using System;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Giật: phần chưa dồn vào góc nhìn (pend*), phần đã dồn (pitch/yaw), hất màn hình (punch*, v*), lùi báng (kick).</summary>
    public sealed class RecoilState
    {
        public double Pitch, Yaw;
        public double PendPitch, PendYaw;
        public double PunchPitch, PunchYaw, PunchRoll;
        public double VPitch, VYaw, VRoll;
        public double Kick, Power;
        /// <summary>Số phát liên tiếp trong loạt (0 là phát đầu).</summary>
        public int Shot;
        public int Fired;
    }

    /// <summary>Góc nhìn chuột (look.pitch dương là cúi, như TS).</summary>
    public sealed class LookState
    {
        public double Pitch, Yaw;
    }

    /// <summary>Độ giật vừa áp cho một phát (radian), để bên gọi xem / kiểm.</summary>
    public readonly struct ShotKick
    {
        public readonly double Up, Side;
        public ShotKick(double up, double side) { Up = up; Side = side; }
    }

    public static class FireRecoil
    {
        /// <summary>
        /// Mỗi khung: rải phần giật còn nợ vào góc nhìn (~35 ms), thả cò đủ lâu thì tâm ngắm hồi về chỗ cũ, cú hất màn hình
        /// dao động tắt dần như lò xo. `rpm` là def.rpm (0 nếu không có súng: chu kỳ 100 ms như TS).
        /// </summary>
        public static void UpdateFrame(RecoilState r, LookState look, double dt, double now, double lastShot, double rpm, Func<double, double> clampPitch)
        {
            double take = 1 - Math.Exp(-dt / FireConst.RecoilTakeTau);
            double dp = r.PendPitch * take;
            double dy = r.PendYaw * take;
            r.PendPitch -= dp;
            r.PendYaw -= dy;
            look.Pitch = clampPitch(look.Pitch - dp);
            look.Yaw += dy;
            r.Pitch += dp;
            r.Yaw += dy;

            double interval = rpm > 0 ? FireRules.IntervalMs(rpm) : FireConst.NoWeaponIntervalMs;
            double idle = now - lastShot;
            if (idle > Math.Max(FireConst.RecoilIdleMin, interval * FireConst.RecoilIdleMul))
            {
                // Loạt bắn kết thúc: về lại phát đầu, tâm ngắm trôi về chỗ cũ.
                r.Shot = 0;
                double back = 1 - Math.Exp(-dt * FireConst.RecoilBackRate);
                double bp = r.Pitch * back;
                double by = r.Yaw * back;
                r.Pitch -= bp;
                r.Yaw -= by;
                look.Pitch = clampPitch(look.Pitch + bp);
                look.Yaw -= by;
            }

            // Lò xo tắt dần: hất lên rồi về, không nảy qua lại.
            double k = FireConst.PunchStiffness, damp = FireConst.PunchDamping;
            r.VPitch += (-k * r.PunchPitch - damp * r.VPitch) * dt;
            r.VYaw += (-k * r.PunchYaw - damp * r.VYaw) * dt;
            r.VRoll += (-k * r.PunchRoll - damp * r.VRoll) * dt;
            r.PunchPitch += r.VPitch * dt;
            r.PunchYaw += r.VYaw * dt;
            r.PunchRoll += r.VRoll * dt;
            r.Kick = Math.Max(0, r.Kick - dt * FireConst.KickDecay);
        }

        /// <summary>
        /// Chỉ Unity gọi (sau <see cref="UpdateFrame"/>): súng lên đạn chậm (xem <see cref="FireConst.SlowGunIntervalMs"/>) thì sau
        /// <see cref="FireConst.SlowGunSettleDelayMs"/> kéo tâm ngắm về chỗ cũ nhanh, không đợi 1,3 × chu kỳ như UpdateFrame.
        /// Không đụng súng thường (trả ngay). Cùng quy ước dấu với nhánh "loạt bắn kết thúc" của UpdateFrame.
        /// </summary>
        public static void SettleSlowGun(RecoilState r, LookState look, double dt, double now, double lastShot, double rpm, Func<double, double> clampPitch)
        {
            if (rpm <= 0 || FireRules.IntervalMs(rpm) < FireConst.SlowGunIntervalMs) return;
            if (now - lastShot < FireConst.SlowGunSettleDelayMs) return;
            double back = 1 - Math.Exp(-dt * FireConst.SlowGunBackRate);
            double bp = r.Pitch * back;
            double by = r.Yaw * back;
            r.Pitch -= bp;
            r.Yaw -= by;
            look.Pitch = clampPitch(look.Pitch + bp);
            look.Yaw -= by;
        }

        /// <summary>
        /// Giật của một phát vừa bắn (fire() dòng 1056–1073): giật gốc của khẩu × phụ kiện × bipod × ống ngắm, dồn vào
        /// pend (góc nhìn), hất màn hình, lùi báng, cộng độ toả hồi. `rand` là Math.random đúng thứ tự TS: hai số trong
        /// recoilFor, rồi vYaw, rồi vRoll. Gọi TRƯỚC khi tăng Shot (như TS: recoilFor dùng shot cũ).
        /// </summary>
        public static ShotKick ApplyShot(FireState s, WeaponDef def, AttachmentStats eff, FireStance st, Func<double> rand)
        {
            RecoilState r = s.Recoil;
            var rs = new RecoilStance { Aiming = st.Aiming, Crouching = st.Crouching, Prone = st.Prone, Moving = st.Moving, Airborne = st.Airborne };
            RecoilKick raw = Recoil.RecoilFor(def, r.Shot, rs, rand);
            // Chân chống chỉ đỡ khi nằm sấp và đứng yên.
            double bipod = st.Prone && !st.Moving ? eff.ProneRecoil : 1;
            // Qua ống phóng đại: cùng góc giật nhìn thành nhảy quá xa, giảm theo căn mức phóng.
            double scopeK = st.Aiming && st.Scoped ? Math.Min(1, Math.Sqrt(4 / st.Zoom)) : 1;
            double up = raw.Up * eff.RecoilV * bipod * scopeK;
            double side = raw.Side * eff.RecoilH * bipod * scopeK;
            r.Shot++;
            r.PendPitch += up;
            r.PendYaw += side;
            PunchSpec punch = FireConst.Punch[def.Class];
            r.VPitch += up * punch.Pitch * 60;
            r.VYaw += side * 35 + (rand() - 0.5) * up * 12;
            r.VRoll += (rand() - 0.5) * 2 * punch.Roll * 70 * scopeK;
            r.Kick = Math.Min(FireConst.KickMax, r.Kick + punch.Body);
            r.Fired++;
            r.Power = punch.Body;
            s.Bloom = FireRules.BloomAfterShot(s.Bloom, def);
            return new ShotKick(up, side);
        }
    }
}
