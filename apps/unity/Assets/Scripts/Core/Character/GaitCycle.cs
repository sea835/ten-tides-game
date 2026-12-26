// Chu kỳ bước lấy từ clip mocap (đã lấy mẫu sẵn): trộn theo hướng/tốc độ, co giãn pha theo quãng đường, khoá chân trụ.
using System;

namespace TenTides.Core.Character
{
    public enum GaitDir { Forward, Back, Right, Left }

    /// <summary>
    /// Một clip đã lấy mẫu: <see cref="Samples"/> điểm theo pha chu kỳ. Kênh chân tính từ lúc CHÍNH chân đó chạm đất (pha 0);
    /// kênh thân tính từ lúc chân trái chạm đất.
    /// </summary>
    [Serializable]
    public sealed class GaitClip
    {
        public const int Samples = 32;
        // Mỗi chân: Stride (+0,5 trước → −0,5 sau trong pha chạm đất), Lateral (m, sang phải hướng đi), Lift (m), Toe (rad, dương = mũi chúc).
        public const int Stride = 0, Lateral = 1, Lift = 2, Toe = 3, LegChannels = 4, LeftLeg = 0, RightLeg = 4;
        // Thân: nhún (m), lắc ngang (m, sang phải), xoay/nghiêng hông và ngực (rad, quy ước Unity).
        public const int Bob = 8, Sway = 9, PelvisYaw = 10, PelvisRoll = 11, ChestYaw = 12, ChestRoll = 13, Channels = 14;

        public string Name;
        public GaitDir Dir;
        public bool Crouch;
        public float Speed;
        /// <summary>Phần chu kỳ một chân chạm đất trong mocap.</summary>
        public float Duty;
        public float[] Data = new float[Samples * Channels];

        public double Sample(int channel, double u)
        {
            double f = (u - Math.Floor(u)) * Samples;
            int i = (int)f % Samples;
            double k = f - Math.Floor(f);
            double a = Data[i * Channels + channel], b = Data[(i + 1) % Samples * Channels + channel];
            return a + (b - a) * k;
        }
    }

    public static class GaitCycle
    {
        /// <summary>Quãng tối đa chân trụ lướt dưới hông (m): tiến/lùi, đi ngang (hẹp để chân không bắt chéo), ngồi.</summary>
        public const double ContactForward = 0.85, ContactSide = 0.36, ContactCrouch = 0.6;
        private const double MinDuty = 0.28, MinCycle = 0.5;

        public static double MaxContact(double moveAngle, double crouch)
        {
            double side = Math.Abs(Math.Sin(moveAngle));
            double len = ContactForward + (ContactSide - ContactForward) * side;
            return len + (Math.Min(len, ContactCrouch) - len) * crouch;
        }

        /// <summary>Quãng đường một chu kỳ (hai bước). Pha tiến theo quãng đường thật chia cho số này.</summary>
        public static double CycleLength(double speed, double moveAngle, double crouch)
        {
            double stand = 2 * Gait.StrideLen(speed);
            double low = 2 * Gait.StrideLen(speed, GaitMode.Crouch);
            double len = stand + (low - stand) * crouch;
            return Math.Max(MinCycle, Math.Min(len, MaxContact(moveAngle, crouch) / MinDuty));
        }

        /// <summary>Đổi pha chạy (chạm đất chiếm duty) sang pha clip (chạm đất chiếm clipDuty), liên tục.</summary>
        public static double Warp(double u, double duty, double clipDuty)
        {
            u -= Math.Floor(u);
            return u < duty ? u / duty * clipDuty : clipDuty + (u - duty) / (1 - duty) * (1 - clipDuty);
        }

        /// <summary>
        /// Trọng số trộn (tổng 1): hướng theo góc đi (0 tiến, +π/2 sang TRÁI như Gait.MoveAngle, ±π lùi), tiến thì nội suy giữa hai clip
        /// kề tốc độ; ngồi pha sang clip ngồi.
        /// </summary>
        public static void Weights(GaitClip[] clips, double moveAngle, double speed, double crouch, double[] w)
        {
            double c = Math.Cos(moveAngle), s = Math.Sin(moveAngle);
            double sum = Math.Abs(c) + Math.Abs(s);
            bool hasCrouch = false;
            for (int i = 0; i < clips.Length; i++) { w[i] = 0; hasCrouch |= clips[i].Crouch; }
            if (hasCrouch)
                for (int i = 0; i < clips.Length; i++)
                    if (clips[i].Crouch) { w[i] = crouch; break; }
            double stand = hasCrouch ? 1 - crouch : 1;
            Add(clips, w, c >= 0 ? GaitDir.Forward : GaitDir.Back, speed, stand * Math.Abs(c) / sum);
            Add(clips, w, s >= 0 ? GaitDir.Left : GaitDir.Right, speed, stand * Math.Abs(s) / sum);
            double total = 0;
            for (int i = 0; i < clips.Length; i++) total += w[i];
            if (total > 1e-9) for (int i = 0; i < clips.Length; i++) w[i] /= total;
        }

        private static void Add(GaitClip[] clips, double[] w, GaitDir dir, double speed, double amount)
        {
            int lo = -1, hi = -1;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].Dir != dir || clips[i].Crouch) continue;
                float v = clips[i].Speed;
                if (v <= speed && (lo < 0 || v > clips[lo].Speed)) lo = i;
                if (v > speed && (hi < 0 || v < clips[hi].Speed)) hi = i;
            }
            if (lo < 0) lo = hi;
            if (hi < 0) hi = lo;
            if (lo < 0) return;
            double k = hi == lo ? 0 : (speed - clips[lo].Speed) / (clips[hi].Speed - clips[lo].Speed);
            w[lo] += amount * (1 - k);
            w[hi] += amount * k;
        }

        public static double Blend(GaitClip[] clips, double[] w, int channel, double u)
        {
            double v = 0;
            for (int i = 0; i < clips.Length; i++)
                if (w[i] > 1e-4) v += w[i] * clips[i].Sample(channel, u);
            return v;
        }

        /// <summary>Kênh chân, mỗi clip co pha theo duty riêng của nó.</summary>
        public static double BlendLeg(GaitClip[] clips, double[] w, int channel, double u, double duty)
        {
            double v = 0;
            for (int i = 0; i < clips.Length; i++)
                if (w[i] > 1e-4) v += w[i] * clips[i].Sample(channel, Warp(u, duty, clips[i].Duty));
            return v;
        }

        public static double BlendDuty(GaitClip[] clips, double[] w)
        {
            double v = 0;
            for (int i = 0; i < clips.Length; i++) v += w[i] * clips[i].Duty;
            return v;
        }
    }

    /// <summary>Khoá bàn chân trụ theo toạ độ thế giới (mặt phẳng ngang); nhả khi quá tầm, lệch còn lại tan dần.</summary>
    public struct FootLock
    {
        public const double BreakDistance = 0.35, FadeRate = 14;
        public bool Planted;
        private bool _broken;
        private double _ax, _az, _ox, _oz;

        public void Update(double dt, bool contact, ref double x, ref double z)
        {
            if (!contact) _broken = false;
            if (Planted)
            {
                double dx = _ax - x, dz = _az - z;
                if (contact && dx * dx + dz * dz <= BreakDistance * BreakDistance) { x = _ax; z = _az; return; }
                Release(x, z);
                _broken = contact;
            }
            double k = Math.Exp(-FadeRate * dt);
            _ox *= k;
            _oz *= k;
            x += _ox;
            z += _oz;
            if (contact && !_broken) { Planted = true; _ax = x; _az = z; }
        }

        /// <summary>Nhả khoá; (x, z) là đích tự do hiện tại, phần lệch tan dần ở các khung sau.</summary>
        public void Release(double x, double z)
        {
            if (!Planted) return;
            Planted = false;
            _ox = _ax - x;
            _oz = _az - z;
        }

        /// <summary>Đích đang khoá ngoài tầm chân: nhả và không khoá lại trong lần chạm này.</summary>
        public void Break(double x, double z)
        {
            Release(x, z);
            _broken = true;
        }
    }
}
