// Luật phía máy khách của đèn gắn súng và việc giữ E sửa máy phát (W32). Server vẫn là nơi quyết.
namespace TenTides.Core.Combat
{
    /// <summary>Công tắc đèn: phản hồi ngay ở máy mình, sau <see cref="PredictSeconds"/> thì theo bit `GAIT.light` của server.</summary>
    public sealed class LightSwitch
    {
        public const double MinInterval = 0.3; // nhịp tối thiểu của server
        public const double PredictSeconds = 1.0;
        private double _sentAt = -10, _until = -10;
        private bool _want;

        public bool Shown(bool hasLamp, bool server, double now)
        {
            if (server == _want) _until = -10;
            return hasLamp && (now < _until ? _want : server);
        }

        /// <summary>True thì gửi `light { on }`. Không có đèn hay bấm quá nhanh thì không gửi gì.</summary>
        public bool Press(bool hasLamp, bool server, double now, out bool on)
        {
            on = !Shown(hasLamp, server, now);
            if (!hasLamp || now - _sentAt < MinInterval) return false;
            _sentAt = now;
            _want = on;
            _until = now + PredictSeconds;
            return true;
        }
    }

    public static class LampExposure
    {
        public const double FullDistance = 14; // tính từ đèn (đi trước camera ~0,7 m): mặt cách camera 15 m trở ra giữ nguyên
        private const double NearLevel = 0.55; // độ rọi mặt gần so với mặt ở FullDistance

        /// <summary>
        /// Hệ số cường độ theo khoảng cách tới mặt đang soi: bù nghịch đảo bình phương để tường gần không cháy,
        /// dưới 8 m độ rọi không đổi, từ đó tăng dần về đúng như cũ.
        /// </summary>
        public static float NearDim(float distance)
        {
            if (distance >= FullDistance) return 1f;
            double d = System.Math.Max(0.1f, distance);
            double t = System.Math.Max(0.0, (d - 8.0) / (FullDistance - 8.0));
            return (float)(d * d / (FullDistance * FullDistance) * (NearLevel + (1.0 - NearLevel) * t));
        }
    }

    public static class NearestLights
    {
        /// <summary>Đánh dấu tối đa <paramref name="max"/> phần tử gần nhất. Không cấp phát.</summary>
        public static void Pick(float[] distSq, int count, int max, bool[] chosen)
        {
            for (int i = 0; i < count; i++) chosen[i] = false;
            for (int k = 0; k < max; k++)
            {
                int best = -1;
                for (int i = 0; i < count; i++)
                    if (!chosen[i] && (best < 0 || distSq[i] < distSq[best])) best = i;
                if (best < 0) return;
                chosen[best] = true;
            }
        }
    }

    /// <summary>Giữ E sửa máy phát: nhả phím, rời xa hay mất máu thì huỷ, phải nhấn lại.</summary>
    public sealed class RepairHold
    {
        public const double Reach = 2.5, Seconds = 4;

        public bool Holding { get; private set; }
        public float Progress { get; private set; }
        private double _hp;

        /// <summary>Trả về true/false khi cần gửi `repairPower { hold }`, null thì không gửi.</summary>
        public bool? Tick(bool pressed, bool held, bool canRepair, double hp, float dt)
        {
            if (Holding)
            {
                if (held && canRepair && hp >= _hp)
                {
                    Progress = System.Math.Min(1f, Progress + dt / (float)Seconds);
                    return null;
                }

                Cancel();
                return false;
            }

            if (!pressed || !canRepair) return null;
            Holding = true;
            Progress = dt / (float)Seconds;
            _hp = hp;
            return true;
        }

        public void Cancel()
        {
            Holding = false;
            Progress = 0f;
        }
    }
}
