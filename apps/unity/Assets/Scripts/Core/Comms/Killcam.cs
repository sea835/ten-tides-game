// Killcam: luật mở và đóng khung phát lại (phần không phải hình). TS: apps/client/src/game/battle/Killcam.tsx dòng 16–22
// (hằng số), 62–101 (khi nào bắt đầu, khi nào dừng). Băng và phát lại nằm trong ReplayBuffer.cs.
using System;

namespace TenTides.Core.Comms
{
    /// <summary>Khung phát lại đã mở: đoạn băng [T0, TEnd] (giây), bắt đầu lúc `Started` (giây thực).</summary>
    public sealed class KillcamWindow
    {
        public double T0;
        public double TEnd;
        public double Started;
        /// <summary>Thời lượng (giây) để vẽ thanh tiến độ (Killcam.tsx dòng 93).</summary>
        public double Duration => TEnd - T0;
    }

    public static class KillcamRules
    {
        /// <summary>Chiếu lại chừng này giây trước lúc gục (Killcam.tsx dòng 17).</summary>
        public const double Before = 5;
        /// <summary>Thêm chút sau đó (Killcam.tsx dòng 18).</summary>
        public const double After = 0.6;
        /// <summary>Băng ngắn hơn mức này (vừa vào phòng) thì thôi (Killcam.tsx dòng 20).</summary>
        public const double MinWindow = 1;
        /// <summary>Chờ dòng "ai hạ ai" tới chừng này giây (Killcam.tsx dòng 22).</summary>
        public const double FeedWait = 0.8;

        /// <summary>
        /// Mở khung (Killcam.tsx dòng 73–96). Điều kiện: có kẻ hạ mình (không phải mình, không phải vùng độc / ngã), kẻ đó còn
        /// trong phòng và có băng; cửa sổ = min(Before, now − oldestTime) không dưới MinWindow. Trả null nếu không mở.
        /// `now`, `oldestTime` tính bằng giây.
        /// </summary>
        public static KillcamWindow Start(double now, double oldestTime, bool killerPresent, bool killerTracked)
        {
            double window = Math.Min(Before, now - oldestTime);
            if (!(killerPresent && killerTracked && window >= MinWindow)) return null;
            return new KillcamWindow { T0 = now - window, TEnd = now + After, Started = now };
        }

        /// <summary>
        /// Có dừng không (Killcam.tsx dòng 101–103): mình sống lại, hết trận (không còn prep/battle), bấm bỏ qua, phát hết
        /// khung, hay kẻ hạ rời phòng. `rt` là giờ đang phát trong băng.
        /// </summary>
        public static bool ShouldStop(bool alive, bool fighting, bool skipRequested, double rt, double tEnd, bool killerPresent) =>
            alive || !fighting || skipRequested || rt >= tEnd || !killerPresent;

        /// <summary>Giờ đang phát trong băng lúc `now` (Killcam.tsx dòng 100): t0 + (now − started).</summary>
        public static double PlayheadAt(KillcamWindow w, double now) => w.T0 + (now - w.Started);

        /// <summary>
        /// Chờ dòng "ai hạ ai" (Killcam.tsx dòng 97): sau FeedWait giây không thấy thì bỏ chờ. `pendingAt` là lúc vừa gục.
        /// </summary>
        public static bool FeedWaitExpired(double now, double pendingAt) => now - pendingAt > FeedWait;

        /// <summary>
        /// Băng phải phủ được độ trễ phát hiện gục của server: lúc gục đến lúc client thấy (cộng giới hạn tua lag comp và
        /// chờ dòng feed), cộng thêm Before và After. Server không có hằng số "death delay" riêng: lấy trần tua lag comp
        /// (lagComp.ts dòng 16) và FeedWait làm độ trễ.
        /// </summary>
        public static bool BufferCovers(double deathDelay) => ReplayBufferSpan >= Before + After + deathDelay;

        /// <summary>Đồng nhất với KillcamBuffer.Span (16 s), dùng để kiểm tra phủ.</summary>
        public static double ReplayBufferSpan => KillcamBuffer.Span;
    }

    /// <summary>
    /// Góc nhìn của kẻ hạ mình lúc phát lại (Killcam.tsx dòng 125–146): camera sát vai phải, nhìn theo hướng ngắm; chiều
    /// cao mắt theo tư thế; camera đuổi theo mục tiêu bằng nội suy tuyến tính với hệ số min(1, dt·14).
    /// </summary>
    public static class KillcamView
    {
        /// <summary>Chiều cao mắt của kẻ hạ (Killcam.tsx dòng 128): nằm 0,45; ngồi 1,2; đứng 1,62.</summary>
        public static double EyeHeight(bool prone, bool crouching) => prone ? 0.45 : crouching ? 1.2 : 1.62;

        /// <summary>Vị trí camera mong muốn (dòng 134): lùi 0,75 m theo hướng nhìn, lệch phải 0,38 m, cao hơn mắt 0,12 m.</summary>
        public static V3 CameraWant(double x, double y, double z, double rotY, double eyeHeight)
        {
            double eyeY = y + eyeHeight;
            return new V3(
                x - Math.Sin(rotY) * 0.75 - Math.Cos(rotY) * 0.38,
                eyeY + 0.12,
                z - Math.Cos(rotY) * 0.75 + Math.Sin(rotY) * 0.38);
        }

        /// <summary>Điểm nhìn mong muốn (dòng 135): 30 m dọc theo hướng ngắm (yaw, góc ngắm đứng).</summary>
        public static V3 LookWant(double x, double y, double z, double rotY, double aimPitch, double eyeHeight)
        {
            double eyeY = y + eyeHeight;
            double cp = Math.Cos(aimPitch);
            double fx = Math.Sin(rotY) * cp;
            double fy = Math.Sin(aimPitch);
            double fz = Math.Cos(rotY) * cp;
            return new V3(x + fx * 30, eyeY + fy * 30, z + fz * 30);
        }

        /// <summary>Đuổi tới mục tiêu: cur + (want − cur)·min(1, dt·14) (dòng 141–143). Khung đầu tiên đặt thẳng (camInit).</summary>
        public static V3 Smooth(V3 cur, V3 want, double dt)
        {
            double a = Math.Min(1, dt * 14);
            return new V3(cur.X + (want.X - cur.X) * a, cur.Y + (want.Y - cur.Y) * a, cur.Z + (want.Z - cur.Z) * a);
        }

        /// <summary>
        /// Con trỏ phát bắn (dòng 108, 114): vệt đạn được vẽ cho các phát trong (lastShot, min(rt, now − 0,05)]; con trỏ mới
        /// là max(lastShot, min(rt, now − 0,05)).
        /// </summary>
        public static double ShotCursorEnd(double rt, double now) => Math.Min(rt, now - 0.05);

        public static double ShotCursorNext(double lastShot, double rt, double now) => Math.Max(lastShot, ShotCursorEnd(rt, now));
    }
}
