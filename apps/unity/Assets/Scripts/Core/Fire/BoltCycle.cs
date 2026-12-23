// Chu trình kéo khoá nòng của súng bắn tỉa lên đạn tay (Kar98k, AWM). Thuần số: cả hình (tay, khoá), tiếng 4 nhịp và rung ống
// ngắm cùng đọc một đường thời gian nên khớp nhau. Không có trong web (web chỉ phát một tiếng bolt sau 0,45 s).
using System;
using TenTides.Core.Audio;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Tư thế tại một thời điểm của chu trình: mọi giá trị 0–1.</summary>
    public struct BoltPose
    {
        /// <summary>Tay phải rời tay cầm tới núm khoá (1 = đang nắm núm).</summary>
        public float Reach;
        /// <summary>Cần khoá nâng lên (1 = nâng hết <see cref="BoltCycle.LiftDegrees"/>).</summary>
        public float Lift;
        /// <summary>Khoá kéo ra sau (1 = lùi hết hành trình, vỏ đạn văng ở đầu pha này).</summary>
        public float Pull;
        /// <summary>0 = nghỉ/đang hồi giật, 1 = tay tới núm, 2 = nâng, 3 = kéo, 4 = giữ, 5 = đẩy, 6 = hạ, 7 = tay về.</summary>
        public int Phase;
    }

    public static class BoltCycle
    {
        /// <summary>Góc nâng cần khoá (độ): 75° như khoá xoay của Kar98k / AWM.</summary>
        public const float LiftDegrees = 75f;
        /// <summary>Sau phát bắn chừng này (s) tay mới rời tay cầm: súng thúc vai xong rồi mới kéo khoá.</summary>
        public const double StartDelay = 0.16;
        /// <summary>Chu trình xong sớm hơn phát kế chừng này (s): người chơi luôn thấy tay đã về chỗ trước khi bắn được.</summary>
        public const double Margin = 0.10;
        public const double MinWindow = 0.5;

        // Mốc pha (phần của cửa sổ): tay tới → nâng → kéo → giữ → đẩy → hạ → tay về.
        private const double ReachEnd = 0.14, LiftEnd = 0.30, PullEnd = 0.56, HoldEnd = 0.62, PushEnd = 0.78, LowerEnd = 0.90;

        /// <summary>Khẩu có chu trình khoá nòng: súng bắn tỉa không tự động.</summary>
        public static bool Applies(WeaponDef def) => def != null && def.Class == "sniper" && !def.Auto;

        /// <summary>Độ dài cửa sổ hoạt ảnh (s): từ lúc tay rời tay cầm tới lúc về, vừa khít nhịp bắn <paramref name="rpm"/>.</summary>
        public static double Window(double rpm)
        {
            double interval = rpm > 0 ? 60.0 / rpm : 1.25;
            return Math.Max(MinWindow, interval - StartDelay - Margin);
        }

        /// <summary>Giây kể từ phát bắn tới lúc vỏ đạn văng ra (đầu pha kéo).</summary>
        public static double EjectAt(double rpm) => StartDelay + Window(rpm) * LiftEnd;

        private static float Smooth(double a, double b, double t)
        {
            double x = Math.Max(0.0, Math.Min(1.0, (t - a) / (b - a)));
            return (float)(x * x * (3.0 - 2.0 * x));
        }

        /// <summary>Tư thế sau <paramref name="since"/> giây kể từ phát bắn. Ngoài chu trình trả toàn 0 (Phase 0).</summary>
        public static void Evaluate(double since, double rpm, out BoltPose p)
        {
            p = default;
            double w = Window(rpm);
            double t = (since - StartDelay) / w;
            if (double.IsNaN(t) || t <= 0.0 || t >= 1.0) return;

            p.Reach = Smooth(0, ReachEnd, t) * (1f - Smooth(LowerEnd, 1.0, t));
            p.Lift = Smooth(ReachEnd, LiftEnd, t) * (1f - Smooth(PushEnd, LowerEnd, t));
            p.Pull = Smooth(LiftEnd, PullEnd, t) * (1f - Smooth(HoldEnd, PushEnd, t));
            p.Phase = t < ReachEnd ? 1 : t < LiftEnd ? 2 : t < PullEnd ? 3 : t < HoldEnd ? 4 : t < PushEnd ? 5 : t < LowerEnd ? 6 : 7;
        }

        /// <summary>
        /// Bốn nhịp tiếng khớp hoạt ảnh: nâng cần, kéo ra, đẩy tới (đập khoá), hạ cần. Trả số sự kiện (4) ghi vào <paramref name="buf"/>.
        /// T tính bằng giây kể từ phát bắn.
        /// </summary>
        public static int Beats(double rpm, GunFoleyEvent[] buf)
        {
            if (buf == null || buf.Length < 4) return 0;
            double w = Window(rpm);
            Set(buf, 0, StartDelay + w * 0.15, GunFoleyKind.BoltOpen, 0.65);
            Set(buf, 1, StartDelay + w * LiftEnd, GunFoleyKind.BoltCycle, 0.8);
            Set(buf, 2, StartDelay + w * 0.74, GunFoleyKind.BoltClose, 0.9);
            Set(buf, 3, StartDelay + w * 0.88, GunFoleyKind.Clack, 0.45);
            return 4;
        }

        private static void Set(GunFoleyEvent[] buf, int i, double t, GunFoleyKind k, double gain)
        {
            buf[i].T = t;
            buf[i].Kind = k;
            buf[i].Gain = gain;
        }
    }
}
