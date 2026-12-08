// Nhiệt nòng: đếm loạt bắn để bật khí nóng méo hình (sau hơn 10 viên) và khói mỏng sau loạt. Port từ
// apps/client/src/game/battle/barrelHeat.ts. Thời gian tính bằng giây.
using System;

namespace TenTides.Core.Weapons
{
    public sealed class BarrelHeat
    {
        /// <summary>Hai phát cách nhau quá chừng này (giây) là loạt mới.</summary>
        public const double StreakGap = 0.45;
        /// <summary>Bắn liên tục quá ngần này viên thì nòng bốc khí nóng.</summary>
        public const int HeatShots = 10;
        /// <summary>Khí nóng còn bốc chừng này giây sau phát cuối.</summary>
        public const double ShimmerHold = 2.6;

        /// <summary>Số viên của loạt đang bắn / vừa bắn.</summary>
        public int Streak;
        /// <summary>Lúc bắn phát cuối (giây).</summary>
        public double LastShot = -1e9;
        /// <summary>Khí nóng bốc tới lúc này (giây); 0 là nòng nguội.</summary>
        public double ShimmerUntil;
        /// <summary>Khói sau loạt: từ lúc này, tới lúc này, mật độ ban đầu (làn/giây).</summary>
        public double SmokeFrom;
        public double SmokeUntil;
        public double SmokeRate;
        /// <summary>Phát to (bắn tỉa, shotgun, DMR): một phát cũng đủ bốc khói.</summary>
        public bool Heavy;

        /// <summary>Ghi nhận `n` phát bắn lúc `now` (giây).</summary>
        public void Shot(double now, int n, bool heavy)
        {
            if (now - LastShot > StreakGap) Streak = 0;
            Streak += n;
            LastShot = now;
            Heavy = heavy;
            // Đang bắn thì khói loạt trước tắt (khói mới tính khi loạt này dứt).
            SmokeUntil = 0;
            if (Streak > HeatShots) ShimmerUntil = now + ShimmerHold;
        }

        /// <summary>Mức khí nóng (0–1) lúc `now`: đầy khi đang xả, nhạt dần trong giây cuối.</summary>
        public double ShimmerLevel(double now)
        {
            if (now >= ShimmerUntil) return 0;
            double left = ShimmerUntil - now;
            // Đang xả thì còn mạnh hơn khi nòng vừa dứt.
            double warm = Math.Min(1, (Streak - HeatShots) / 12.0 + 0.55);
            return warm * Math.Min(1, left / 1.2);
        }

        /// <summary>
        /// Lượng khói (làn/giây) lúc `now`. Loạt dứt (không bắn thêm 0,12 s) thì bắt đầu bốc khói: loạt càng dài khói càng
        /// đặc, càng lâu (tối đa ~3 s), nhạt dần. Đang xả dài (sau 6 viên) cũng rỉ chút khói.
        /// Hàm này có ghi nhớ khoảng khói (như bản TS), nên thứ tự gọi ảnh hưởng kết quả.
        /// </summary>
        public double SmokeRateAt(double now)
        {
            double since = now - LastShot;
            if (since < 0.12) return Streak > 6 ? 3 : 0;
            if (SmokeUntil == 0 && (Streak >= 3 || (Heavy && Streak >= 1)))
            {
                double size = Math.Min(1, (Heavy ? 4 : 0) / 12.0 + Streak / 14.0);
                SmokeFrom = LastShot + 0.12;
                SmokeUntil = SmokeFrom + 1.2 + size * 1.8;
                SmokeRate = 5 + size * 9;
            }
            if (now >= SmokeUntil) return 0;
            double k = (now - SmokeFrom) / (SmokeUntil - SmokeFrom);
            return SmokeRate * (1 - k) * (1 - k);
        }
    }
}
