// Hằng số bắn súng của máy mình (Shooter.tsx) và của server (BattleRoom.fire / shootRays). Mốc thời gian tính bằng ms
// (performance.now) như bản TS; giây chỉ dùng cho độ toả và giật.
using System.Collections.Generic;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Cú hất màn hình theo loại súng (Shooter.tsx PUNCH). Chỉ để nhìn; hướng đạn nhận phần còn lại.</summary>
    public readonly struct PunchSpec
    {
        public readonly double Pitch, Roll, Body;
        public PunchSpec(double pitch, double roll, double body) { Pitch = pitch; Roll = roll; Body = body; }
    }

    public static class FireConst
    {
        /// <summary>Giữ lần bấm chuột / R trong chừng này (ms) (Shooter.tsx BUFFER_INPUT, dòng 69).</summary>
        public const double BufferInput = 180;
        /// <summary>Vừa ngừng chạy: còn chừng này (ms) súng chưa "lên" hẳn (RAISE_TIME, dòng 89; dòng 581).</summary>
        public const double RaiseTime = 220;
        /// <summary>Phần cú hất màn hình bù ngược khỏi hướng đạn: đạn chỉ nhận 1 − 0,7 = 30% (PUNCH_BULLET_CUT, dòng 99).</summary>
        public const double PunchBulletCut = 0.7;

        /// <summary>Độ toả hồi theo thời gian: 0,03 rad/s (dòng 610).</summary>
        public const double BloomRecoverPerSec = 0.03;
        /// <summary>Mỗi phát cộng vào độ toả: giật × 0,25, không quá độ toả hông (dòng 1073).</summary>
        public const double BloomShotFactor = 0.25;

        /// <summary>Buông ngắm thì về nhanh bằng 0,6 lần thời gian đưa lên (dòng 588).</summary>
        public const double AdsReleaseFactor = 0.6;
        /// <summary>Không có súng: thời gian ngắm mặc định (dòng 587).</summary>
        public const double AdsTimeNoWeapon = 0.2;

        /// <summary>Phát đầu sau khi rút súng xong nhưng còn trong RaiseTime: giật thêm 0,5 × giật, toả × 1,35 + 0,004 (dòng 819–822).</summary>
        public const double RaiseRecoilFactor = 0.5;
        public const double RaiseSpreadMul = 1.35;
        public const double RaiseSpreadAdd = 0.004;

        /// <summary>Khoảng sau phát cuối (ms) sau đó coi là ngừng bắn: ngưỡng để mag được đồng bộ lại (dòng 564).</summary>
        public const double MagResyncIdle = 350;

        /// <summary>Thay đạn: sau khi xong còn chừng này (ms) mới xoá mốc reloadUntil (dòng 570).</summary>
        public const double ReloadExpireGrace = 400;
        /// <summary>Bắn lúc đang nạp từng viên thì coi như thôi nạp sau chừng này (ms) (dòng 572).</summary>
        public const double ShellBreakGrace = 500;
        /// <summary>Hết băng thì nạp lại sau chừng này (ms) (dòng 1077 setTimeout 200).</summary>
        public const double EmptyReloadDelay = 200;

        /// <summary>Nhả chuột phải nhanh: loạt bắn kết thúc nếu im hơn max(140, chu kỳ × 1,3) ms (dòng 789–791).</summary>
        public const double RecoilIdleMin = 140;
        public const double RecoilIdleMul = 1.3;
        /// <summary>Tâm ngắm trôi về chỗ cũ: tốc độ 7/s (dòng 794).</summary>
        public const double RecoilBackRate = 7;
        /// <summary>Hồi giật vào góc nhìn: hằng thời gian 0,035 s (dòng 779).</summary>
        public const double RecoilTakeTau = 0.035;
        /// <summary>Lò xo cú hất: độ cứng 260, tắt dần 27 (dòng 803–804).</summary>
        public const double PunchStiffness = 260;
        public const double PunchDamping = 27;
        /// <summary>Súng trên tay: lùi báng tắt dần 5/s, tối đa 1,4 (dòng 811, 1070).</summary>
        public const double KickDecay = 5;
        public const double KickMax = 1.4;

        /// <summary>
        /// Súng lên đạn chậm (bolt/pump/tên lửa: chu kỳ ≥ 600 ms, tức ≤ 100 rpm): sau 90 ms tâm ngắm đã hồi về chỗ cũ với tốc độ 16/s
        /// (~0,3 s). Bản TS (và vector kiểm thử) đợi tới 1,3 × chu kỳ ≈ 1,6 s nên bắn tỉa ngẩng lên trời. Chỉ <see cref="FireRecoil.SettleSlowGun"/> dùng,
        /// không đổi <see cref="FireRecoil.UpdateFrame"/> nên vector TS vẫn khớp.
        /// </summary>
        public const double SlowGunIntervalMs = 600;
        public const double SlowGunSettleDelayMs = 90;
        public const double SlowGunBackRate = 16;

        /// <summary>Chu kỳ mặc định khi không có súng (ms) (dòng 789).</summary>
        public const double NoWeaponIntervalMs = 100;

        /// <summary>Cú hất theo loại súng (dòng 105–114).</summary>
        public static readonly IReadOnlyDictionary<string, PunchSpec> Punch = new Dictionary<string, PunchSpec>
        {
            ["pistol"] = new PunchSpec(0.9, 0.012, 0.7),
            ["smg"] = new PunchSpec(0.55, 0.006, 0.45),
            ["ar"] = new PunchSpec(0.7, 0.01, 0.6),
            ["lmg"] = new PunchSpec(0.7, 0.012, 0.65),
            ["dmr"] = new PunchSpec(0.9, 0.02, 0.85),
            ["sniper"] = new PunchSpec(1.1, 0.035, 1),
            ["shotgun"] = new PunchSpec(1.1, 0.03, 1),
            ["launcher"] = new PunchSpec(1.3, 0.03, 1.2),
        };

        /// <summary>Thời gian rút súng (s) theo món: dao / ném / mìn 0,35; súng lục 0,4; bắn tỉa, súng máy 0,75; còn lại 0,55 (dòng 553).</summary>
        public static double SwapDuration(string slot, WeaponDef def)
        {
            if (string.IsNullOrEmpty(slot)) return 0.35;
            if (slot == "frag" || slot == "smoke" || slot == "flash" || slot == "mine") return 0.35;
            if (def == null) return 0.55;
            if (def.Class == "pistol") return 0.4;
            if (def.Class == "sniper" || def.Class == "lmg") return 0.75;
            return 0.55;
        }
    }
}
