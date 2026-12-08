// Một phát bắn của máy mình, gom đủ theo thứ tự fire() (Shooter.tsx dòng 814–1073): điểm muốn bắn, đầu nòng, các tia
// (độ toả, shotgun), dò đường, và giật. Cò / lịch bắn đã xử lý ở FireTrigger.Frame (trả Fired).
using System;
using System.Collections.Generic;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Đầu vào một phát: camera, tư thế, thế giới dò, và những người địch (đã lọc IsEnemy).</summary>
    public sealed class ShotRequest
    {
        public WeaponDef Def;
        public AttachmentStats Eff;
        public FireStance Stance;
        public V3 CamPos;
        /// <summary>Hướng nhìn đã chuẩn hoá (sau cú hất màn hình, như TS).</summary>
        public V3 Fwd;
        /// <summary>Chân nhân vật của mình (LocalPlayer.localPosition).</summary>
        public V3 LocalPos;
        /// <summary>Đầu nòng khẩu trên tay (góc ba), null nếu không đo được.</summary>
        public V3? HeldMuzzle;
        public double Now;
        public IShotWorld World;
        public IReadOnlyList<ShotTarget> Enemies;
    }

    public sealed class ShotResult
    {
        public FireMessage Message;
        /// <summary>Đầu mút vệt đạn từng viên (vẽ vệt).</summary>
        public List<V3> Ends = new List<V3>();
        public ShotKick Kick;
        /// <summary>Độ toả đã dùng cho phát này (sau phạt rút súng).</summary>
        public double Spread;
        /// <summary>Điểm muốn bắn (p trong TS).</summary>
        public V3 Aim;
        public V3 Muzzle;
    }

    public static class FireShot
    {
        /// <summary>Thực hiện một phát (fire()). `rand` là Math.random theo đúng thứ tự TS.</summary>
        public static ShotResult Fire(FireState s, ShotRequest q, Func<double> rand)
        {
            WeaponDef def = q.Def;
            FireStance st = q.Stance;
            double spread = s.Spread;
            // Súng vừa rút xong: phát đầu còn toả hơn và giật thêm một chút (dòng 819–822).
            if (q.Now < s.Gun.RaiseUntil)
            {
                s.Recoil.PendPitch += def.Recoil * FireConst.RaiseRecoilFactor;
                spread = spread * FireConst.RaiseSpreadMul + FireConst.RaiseSpreadAdd;
            }

            // Điểm muốn bắn (dòng 825–839).
            double maxRange = WeaponRules.MaxRangeOf(def);
            V3 aim = FireOrigin.AimPoint(q.CamPos, q.Fwd, q.LocalPos, st.FirstPerson, maxRange, q.World, q.Enemies);

            // Đầu nòng (dòng 843–862).
            V3 right = FireOrigin.RightOf(q.Fwd);
            V3 muzzle = st.FirstPerson
                ? FireOrigin.FirstPersonMuzzle(q.CamPos, q.Fwd, right)
                : FireOrigin.ThirdPersonMuzzle(q.LocalPos, q.Fwd, right, st.Prone, st.Crouching, st.Lean);
            if (!st.FirstPerson) muzzle = FireOrigin.HeldMuzzleOrFallback(muzzle, q.HeldMuzzle, q.LocalPos);
            V3 from = st.FirstPerson ? q.CamPos : FireOrigin.ThirdPersonFrom(q.LocalPos, q.Fwd, right, st.Prone, st.Crouching, st.Lean);
            muzzle = FireOrigin.ClipToWall(muzzle, from, (o, dir, len) => q.World.Cast(o, dir, len)?.T);

            // Tia: độ toả và thước ngắm (dòng 863–885), rồi dò đường (dòng 889–948).
            double lift = FireRules.LiftFor(def, st.Zero);
            var msg = new FireMessage { Weapon = def.Id, O = (muzzle.X, muzzle.Y, muzzle.Z) };
            var result = new ShotResult { Message = msg, Spread = spread, Aim = aim, Muzzle = muzzle };
            for (int k = 0; k < def.Pellets; k++)
            {
                V3 d = FireRules.PelletRay(aim, muzzle, right, spread, def.Pellets, lift, rand);
                msg.Rays.Add((d.X, d.Y, d.Z));
                // RPG: server dò đường bay và báo nổ; không dò trúng người như đạn thường.
                if (def.Explosive != null) continue;
                RayTrace rt = FireTrace.TraceRay(def, muzzle, d, k, q.World, q.Enemies);
                msg.Hits.AddRange(rt.Hits);
                result.Ends.Add(rt.End);
            }

            // Giật (dòng 1056–1073): sau khi gửi tin, như TS.
            result.Kick = FireRecoil.ApplyShot(s, def, q.Eff, st, rand);
            return result;
        }
    }
}
