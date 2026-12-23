using System;

namespace TenTides.Weapons
{
    /// <summary>
    /// Đồng hồ khựng hình (hitstop) thuần logic, thời gian `nowMs` do người gọi truyền vào (không đọc đồng hồ thật).
    /// Chỉ áp lên súng trên tay: camera/chuột, di chuyển, HUD, âm thanh không nhân hệ số này.
    /// TS: runtime.ts dòng 203–229 (hitStop, stopHit, SNIPER_KILL_STOP, hitStopScale).
    /// </summary>
    public sealed class HitStopClock
    {
        /// <summary>Khựng khi hạ bằng súng khoá nòng: thời lượng (ms). TS: runtime.ts dòng 224.</summary>
        public const double SniperKillMs = 40.0;
        /// <summary>Khựng khi hạ bằng súng khoá nòng: hệ số thời gian (0,15 = chậm còn 15%). TS: runtime.ts dòng 224.</summary>
        public const float SniperKillScale = 0.15f;
        /// <summary>Phát bắn cuối phải nằm trong khoảng này (ms) mới tính là hạ do súng. TS: killConfirm.ts dòng 68–76.</summary>
        public const double SniperKillWindowMs = 1500.0;
        /// <summary>Khựng nhẹ khi hạ gục bằng phát trúng đầu (mọi súng, W23): thời lượng (ms).</summary>
        public const double HeadKillMs = 30.0;
        /// <summary>Hệ số thời gian của cú khựng hạ-đầu (0,35: chậm còn 35%, nhẹ hơn súng tỉa 0,15).</summary>
        public const float HeadKillScale = 0.35f;
        /// <summary>Đánh dấu khi server báo hạ gục (hệ số 1: chỉ đánh dấu, không chậm). TS: Shooter.tsx dòng 155–170, 416.</summary>
        public const double KillMarkMs = 90.0;
        /// <summary>Đánh dấu khi server báo trúng thường (hệ số 1). TS: Shooter.tsx dòng 155–170, 416.</summary>
        public const double HitMarkMs = 45.0;
        /// <summary>Trần dt mỗi khung của súng trên tay (giây). TS: ViewModel.tsx dòng 284.</summary>
        public const float MaxDt = 0.05f;

        /// <summary>Súng khoá nòng được khựng khi hạ gục. TS: runtime.ts dòng 224 (weapons awm, kar98k).</summary>
        private static readonly string[] SniperWeapons = { "awm", "kar98k" };

        /// <summary>Thời điểm (ms) hết khựng.</summary>
        public double Until { get; private set; }

        /// <summary>Hệ số của lần khựng đang ghi.</summary>
        public float StopScale { get; private set; } = 1f;

        /// <summary>
        /// Bật khựng tới `nowMs + ms` với hệ số `scale`. Lần khựng thật đang chạy không bị lần nhẹ hơn ghi đè.
        /// TS: runtime.ts dòng 212–217.
        /// </summary>
        public void Stop(double nowMs, double ms, float scale = 1f)
        {
            if (nowMs < Until && StopScale < scale) return;
            Until = nowMs + ms;
            StopScale = scale;
        }

        /// <summary>Hệ số thời gian tại `nowMs` (1 = bình thường). TS: runtime.ts dòng 227–229.</summary>
        public float ScaleAt(double nowMs)
        {
            return nowMs < Until ? StopScale : 1f;
        }

        /// <summary>
        /// dt đưa vào viewmodel: kẹp dt thô ở 0,05 rồi nhân hệ số (đúng thứ tự web).
        /// TS: ViewModel.tsx dòng 284–285.
        /// </summary>
        public float ScaledDt(double nowMs, float rawDt)
        {
            return Math.Min(rawDt, MaxDt) * ScaleAt(nowMs);
        }

        /// <summary>
        /// Phát hạ gục này có thuộc súng khoá nòng vừa bắn không (không tính nổ xe có `crew`, lựu đạn khi đang cầm súng tỉa).
        /// TS: killConfirm.ts dòng 68–76.
        /// </summary>
        public static bool IsSniperKill(string weaponId, bool hasCrew, double lastShotMs, double nowMs)
        {
            if (hasCrew || string.IsNullOrEmpty(weaponId)) return false;
            if (Array.IndexOf(SniperWeapons, weaponId) < 0) return false;
            return nowMs - lastShotMs < SniperKillWindowMs;
        }

        /// <summary>
        /// Xử lý một tin `hit` từ server. Hạ gục bằng súng khoá nòng thì khựng 40 ms ở 0,15; sau đó đánh dấu 90 ms (kill)
        /// hoặc 45 ms (còn lại) với hệ số 1 mà không cắt cú khựng thật. TS: killConfirm.ts dòng 68–76; Shooter.tsx dòng 155–170.
        /// </summary>
        public void OnServerHit(string kind, bool hasCrew, string weaponId, double lastShotMs, double nowMs, bool headKill = false)
        {
            bool kill = kind == "kill";
            if (kill && IsSniperKill(weaponId, hasCrew, lastShotMs, nowMs)) Stop(nowMs, SniperKillMs, SniperKillScale);
            else if (kill && headKill && !hasCrew) Stop(nowMs, HeadKillMs, HeadKillScale); // "đã tay" khi hạ bằng đầu
            Stop(nowMs, kill ? KillMarkMs : HitMarkMs);
        }
    }
}
