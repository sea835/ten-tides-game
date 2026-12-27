// Cổng server cho một gói bắn (apps/server/src/battle/BattleRoom.ts fire(), dòng 1250–1294; streaks.ts allowShot).
// Thứ tự kiểm tra giữ đúng như TS; lần bắn bị từ chối không tiêu đạn và không đặt mốc tần số.
using System;
using System.Collections.Generic;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    public enum FireReject
    {
        None,
        Dead,
        NotGunSlot,
        Reloading,
        TooFast,
        EmptyMag,
        MinigunNotAllowed,
        OriginTooFar,
    }

    /// <summary>Phần trạng thái người bắn server dùng để kiểm tra (PlayerState + kit + lastShotAt).</summary>
    public sealed class ServerShooter
    {
        public bool Alive = true;
        public bool InVehicle;
        public double X, Y, Z;
        /// <summary>kit.reloading: đang nạp băng.</summary>
        public bool Reloading;
        /// <summary>Băng thật của ô đang cầm.</summary>
        public int Mag;
        /// <summary>Mặc giáp Juggernaut (điều kiện cho Minigun).</summary>
        public bool Juggernaut;
        /// <summary>Mốc phát bắn gần nhất (ms), 0 nếu chưa bắn.</summary>
        public double LastShotAt;
    }

    /// <summary>Một loạt Minigun của người bắn: bắt đầu và lần bắn cuối (streaks.ts bursts).</summary>
    public sealed class MinigunBurst
    {
        public double Start;
        public double Last;
    }

    public static class ServerGate
    {
        /// <summary>Lề cho phép tia bắt đầu quanh người: 4 m ngang, từ 1 m dưới chân tới 3 m trên (dòng 1278–1279).</summary>
        public const double OriginReach = 4;
        public const double OriginBelow = 1;
        public const double OriginAbove = 3;

        /// <summary>Phát bắn được tới sớm tối đa chừng này ms (lagComp.ts LAG_FIRE_BURST, gói nghẽn mạng tới dồn cục); trung bình vẫn đúng rpm.</summary>
        public const double LagFireBurstMs = 250;

        /// <summary>Nhịp quay nòng Minigun: từ chối phát nhanh hơn 80% chu kỳ (streaks.ts allowShot).</summary>
        public const double RpmGate = 0.8;

        /// <summary>
        /// Kiểm tra một gói bắn theo đúng thứ tự TS. `slotIsGun` = isGunSlot(kit.active); `slotWeapon` = kit[slot] (id súng ở ô).
        /// `bursts` chỉ dùng cho Minigun (allowShot, có thể cập nhật khi cho qua, như TS).
        /// </summary>
        public static FireReject Check(ServerShooter p, bool slotIsGun, string slotWeapon, string weaponId, WeaponDef def, double now, V3 origin, string shooterId, IDictionary<string, MinigunBurst> bursts)
        {
            if (!p.Alive || p.InVehicle) return FireReject.Dead;
            if (!slotIsGun || slotWeapon != weaponId || def == null) return FireReject.NotGunSlot;
            // Đang thay đạn thì không bắn được, trừ súng nạp từng viên (bắn là dừng nạp).
            if (p.Reloading && def.Shell <= 0) return FireReject.Reloading;
            if (now - p.LastShotAt < 60000 / def.Rpm - LagFireBurstMs) return FireReject.TooFast;
            if (p.Mag <= 0) return FireReject.EmptyMag;
            if (!AllowShot(bursts, shooterId, p.Juggernaut, def, now)) return FireReject.MinigunNotAllowed;
            if (JsMath.Hypot(origin.X - p.X, origin.Z - p.Z) > OriginReach || origin.Y < p.Y - OriginBelow || origin.Y > p.Y + OriginAbove)
                return FireReject.OriginTooFar;
            return FireReject.None;
        }

        /// <summary>Sau khi qua cổng: ghi mốc bắn và trừ một viên trong băng (fire() dòng 1282–1285).</summary>
        public static void Commit(ServerShooter p, WeaponDef def, double now)
        {
            // Giờ "lý thuyết" của phát này: tới sớm thì nợ dồn lại cho phát sau.
            p.LastShotAt = Math.Max(p.LastShotAt + 60000 / def.Rpm, now);
            p.Mag -= 1;
        }

        /// <summary>Minigun (streaks.ts allowShot): chỉ bắn khi có giáp Juggernaut và nhịp quay nòng theo minigunRpm.</summary>
        public static bool AllowShot(IDictionary<string, MinigunBurst> bursts, string id, bool jugg, WeaponDef def, double now)
        {
            if (def.Id != "minigun") return true;
            if (!jugg) return false;
            MinigunBurst b;
            if (!bursts.TryGetValue(id, out b) || now - b.Last > WeaponRules.MinigunIdle)
            {
                bursts[id] = new MinigunBurst { Start = now, Last = now };
                return true;
            }
            if (now - b.Last < (60000 / WeaponRules.MinigunRpm(def.Rpm, now - b.Start)) * RpmGate) return false;
            b.Last = now;
            return true;
        }
    }
}
