// Kiểu dữ liệu của âm học (client/src/game/sound/acoustics.ts): điểm đường đạn gần tai nhất, thời điểm tiếng nứt, đầu dò môi
// trường, hình dáng đuôi vang, tiếng dội, đường bao giảm tiếng. Không đụng Web Audio / UnityEngine.
using System;

namespace TenTides.Core.Audio
{
    /// <summary>Loại môi trường quanh một điểm (TS: Acoustic, dòng 91).</summary>
    public enum Acoustic { Open, Hilltop, Forest, Urban, Indoor }

    /// <summary>Loại tiếng khi đạn bay ngang tai (TS: FlybyZone, dòng 55). None: không có tiếng ngang.</summary>
    public enum FlybyZone { Snap, Whiz, Crack, None }

    /// <summary>Điểm trên đường đạn gần tai nhất (TS: Approach, dòng 20–32).</summary>
    public sealed class Approach
    {
        /// <summary>Quãng đường đạn đã bay tới điểm gần nhất (m, tính từ đầu nòng).</summary>
        public double T;
        /// <summary>Khoảng cách từ điểm gần nhất tới tai (m).</summary>
        public double Miss;
        /// <summary>Điểm gần nhất.</summary>
        public double X, Y, Z;
        /// <summary>Độ dài cả đoạn đường đạn.</summary>
        public double Len;
    }

    /// <summary>Kết quả flybyTiming (TS: FlybyTiming, dòng 57–70).</summary>
    public sealed class FlybyResult
    {
        /// <summary>Đạn nhanh hơn âm thanh (và không giảm thanh): có tiếng nứt.</summary>
        public bool Supersonic;
        /// <summary>Lúc tiếng nứt / rít tới tai (giây kể từ lúc bắn).</summary>
        public double CrackDelay;
        /// <summary>Lúc tiếng nổ đầu nòng tới tai (giây): khoảng cách người bắn / 343, có trần.</summary>
        public double ReportDelay;
        public FlybyZone Zone;
    }

    /// <summary>Đầu dò môi trường quanh một điểm (TS: EnvProbe, dòng 98–108).</summary>
    public sealed class EnvProbe
    {
        /// <summary>Khoảng cách tới khối đặc gần nhất theo từng hướng (Infinity nếu không chạm trong PROBE_REACH).</summary>
        public System.Collections.Generic.IReadOnlyList<double> Walls;
        /// <summary>Khoảng cách tới trần / mái ngay trên đầu (Infinity nếu trời trống).</summary>
        public double Roof;
        /// <summary>Số cây quanh trong 15 m.</summary>
        public double Trees;
        /// <summary>Mặt đất ở đây cao hơn trung bình xung quanh (vòng 35 m) bao nhiêu mét.</summary>
        public double Rise;
    }

    /// <summary>Hình dáng đuôi vang theo môi trường (TS: EnvShape, dòng 126–140).</summary>
    public sealed class EnvShape
    {
        /// <summary>Nhân độ to đuôi vang ngoài trời.</summary>
        public readonly double Tail;
        /// <summary>Nhân lượng gửi sang hồi âm chung.</summary>
        public readonly double Reverb;
        /// <summary>Đuôi vang bị cắt sau Hold giây, tắt trong Fade giây (Infinity: để tự tắt).</summary>
        public readonly double Hold;
        public readonly double Fade;
        /// <summary>Lọc thấp đuôi vang (Hz): rừng nuốt cao tần.</summary>
        public readonly double Cut;
        /// <summary>Độ "ùng" của phản xạ sớm dày đặc trong phòng (0 = không).</summary>
        public readonly double Boom;
        /// <summary>Độ to tiếng dội rời từ vách (0 = không).</summary>
        public readonly double Slap;

        public EnvShape(double tail, double reverb, double hold, double fade, double cut, double boom, double slap)
        {
            Tail = tail; Reverb = reverb; Hold = hold; Fade = fade; Cut = cut; Boom = boom; Slap = slap;
        }
    }

    /// <summary>Một tiếng dội rời từ vách (TS: EchoTap, dòng 154–160).</summary>
    public sealed class EchoTap
    {
        /// <summary>Trễ so với tiếng thẳng (giây).</summary>
        public double Delay;
        public double Gain;
        /// <summary>Lệch trái phải, −0,8…0,8.</summary>
        public double Pan;
    }

    /// <summary>Một lần giảm tiếng: ù tai, bị áp chế (TS: Duck, dòng 196–206).</summary>
    public sealed class Duck
    {
        /// <summary>Lúc bắt đầu (giây, đồng hồ bất kỳ).</summary>
        public double Start;
        /// <summary>Tổng thời gian (giây).</summary>
        public double Seconds;
        /// <summary>Độ giảm tối đa (0–1).</summary>
        public double Depth;
        /// <summary>Thời gian giảm xuống (giây).</summary>
        public double Attack;
    }
}
