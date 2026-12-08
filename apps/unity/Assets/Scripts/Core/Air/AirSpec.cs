// Thông số trực thăng, rocket mũi, súng cửa, IGLA, tên lửa, pháo sáng, UAV và TOW (không UnityEngine).
// HELI, HELI_PODS, POD_DROOP, ROCKET_CONE, DOOR_*, IGLA_LOCK, MISSILE, FLARES: packages/content/src/aircraft.ts
// dòng 12-65, 304-309, 340, 369-370, 393-403. HYDRA: aircraft.ts 312-325 (kế thừa rpg7 trong TS; ở đây chỉ giữ số liệu
// dùng tới). UAV: packages/content/src/streaks.ts:61; TOW: streaks.ts:110.
namespace TenTides.Core.Air
{
    /// <summary>Trực thăng (aircraft.ts HELI, dòng 12-65). Gốc toạ độ ở đáy càng đáp, giữa thân.</summary>
    public static class HeliSpec
    {
        /// <summary>Máu: chịu 2 IGLA (phát thứ 3 thì rơi), 4–5 RPG.</summary>
        public const double Hp = 1000;
        /// <summary>Nửa kích thước hộp thân (ngang, cao, dọc) để dò đạn, nổ.</summary>
        public static readonly double[] Half = { 1.15, 1.2, 3.3 };
        /// <summary>Bán kính bấm F lên trực thăng.</summary>
        public const double Enter = 6;
        public const double BulletFactor = 0.36;
        public const double BlastFactor = 0.8;
        /// <summary>Tốc độ ngang tối đa (m/s), đúng maxSpeed.</summary>
        public const double MaxSpeed = 46;
        public const double Climb = 9;
        public const double Sink = 10;
        public const double VAccel = 7;
        /// <summary>Góc chúc mũi / nghiêng cánh tối đa (rad) và tốc độ đổi góc (rad/s).</summary>
        public const double TiltMax = 0.42;
        public const double RollMax = 0.36;
        public const double TiltRate = 1.3;
        /// <summary>Gia tốc ngang khi chúc hết cỡ (m/s²).</summary>
        public const double Thrust = 13;
        public const double YawRate = 1.3;
        /// <summary>Trần bay (m, độ cao tuyệt đối).</summary>
        public const double Ceiling = 150;
        public const double Rotor = 5.2;
        public const double RotorLow = 2.35;
        public const double RotorHigh = 2.9;
        public const double BodyHw = 1.05;
        public const double BodyHl = 3.4;
        public const double BodyTop = 2.3;
        /// <summary>Đệm khí sát đất (m).</summary>
        public const double GroundEffect = 6;
        public const double SafeSink = 5.5;
        public const double CrashSpeed = 17;
        /// <summary>Rocket mỗi lần nạp, giãn cách hai quả (s).</summary>
        public const int Rockets = 32;
        public const double RocketGap = 0.22;
        /// <summary>Pháo sáng mỗi lần nạp, chờ giữa hai lượt (s).</summary>
        public const int Flares = 6;
        public const double FlareCooldown = 4;
        /// <summary>Vùng an toàn quanh sân đỗ nhà (m), aircraft.ts:58 (máy địch không nhắm trong vùng này).</summary>
        public const double SafeRadius = 150;
        /// <summary>Đáp trong bán kính này quanh sân đỗ thì nạp lại mỗi RearmEvery giây.</summary>
        public const double RearmRadius = 16;
        public const double RearmEvery = 1.2;
        /// <summary>Đậu dưới nước: mất máu mỗi giây.</summary>
        public const double Drown = 45;
    }

    /// <summary>Rocket mũi (aircraft.ts HYDRA, dòng 312-325). Số liệu dùng khi bắn và khi dò đường.</summary>
    public static class HydraSpec
    {
        public const double Velocity = 200;
        public const double HipSpread = 0.006;
        public const double Range = 800;
        public const double ExplosiveRadius = 4.6;
        public const double ExplosiveDamage = 100;
        public const double ExplosiveArmor = 240;
        public const double BoostVmax = 480;
        public const double BoostAccel = 650;
        public const string Id = "hydra";
    }

    /// <summary>Ống rocket mũi (aircraft.ts HELI_PODS, dòng 304-306): hai ống hai bên, x dương là bên trái.</summary>
    public static class HeliPods
    {
        public static readonly double[][] Pods =
        {
            new[] { 1.35, 0.95, 0.5 },
            new[] { -1.35, 0.95, 0.5 },
        };
        /// <summary>Ống chúc xuống thêm chừng này so với mũi (rad), aircraft.ts:309.</summary>
        public const double Droop = 0.045;
    }

    /// <summary>Nón ngắm rocket quanh mũi (aircraft.ts ROCKET_CONE, dòng 340).</summary>
    public static class RocketCone
    {
        public const double Yaw = 0.32;
        public const double Up = 0.22;
        public const double Down = -0.85;
    }

    /// <summary>Súng máy cửa hông (aircraft.ts DOOR_ARC, DOOR_PITCH, dòng 369-370).</summary>
    public static class DoorSpec
    {
        public const double Arc = 1.35;
        public const double PitchUp = 0.5;
        public const double PitchDown = -1.0;
    }

    /// <summary>IGLA vác vai (aircraft.ts IGLA_LOCK, dòng 393).</summary>
    public static class IglaLock
    {
        /// <summary>Giữ tâm ngắm lên trực thăng chừng này giây thì khoá chín.</summary>
        public const double Time = 2.4;
        public const double Range = 400;
        public const double Cone = 0.09;
        /// <summary>Quãng ngắt cho phép (s) trước khi khoá lại từ đầu.</summary>
        public const double Gap = 0.5;
        public const double MinAlt = 3;
        /// <summary>Nới cho trễ mạng (s).</summary>
        public const double Slack = 0.25;
    }

    /// <summary>Tên lửa IGLA (aircraft.ts MISSILE, dòng 400).</summary>
    public static class MissileSpec
    {
        public const double Speed = 55;
        public const double Vmax = 175;
        public const double Accel = 220;
        /// <summary>Tốc độ quay đầu tối đa (rad/s).</summary>
        public const double Turn = 1.5;
        public const double Life = 6;
        /// <summary>Ngòi cận đích (m).</summary>
        public const double Fuse = 4;
        /// <summary>Thời gian vũ trang (s): trong lúc này không dò trúng xe.</summary>
        public const double Arm = 0.3;
        public const double Armor = 390;
        public const double Radius = 3.5;
        public const double Damage = 70;
        /// <summary>Chu kỳ gửi vị trí cho máy vẽ (s), server.</summary>
        public const double Send = 0.1;
    }

    /// <summary>Pháo sáng (aircraft.ts FLARES, dòng 403).</summary>
    public static class FlareSpec
    {
        /// <summary>Cháy bao lâu (s).</summary>
        public const double Burn = 3.5;
        /// <summary>Tên lửa trong tầm này (m) thì có thể bị mồi.</summary>
        public const double Range = 420;
        /// <summary>Xác suất bị mồi (roll &lt; Chance).</summary>
        public const double Chance = 0.95;
    }

    /// <summary>UAV trinh sát (streaks.ts:61).</summary>
    public static class UavSpec
    {
        public const double Seconds = 20;
        public const double Height = 150;
        public const double Orbit = 180;
    }

    /// <summary>Tên lửa TOW dẫn đường bằng dây (streaks.ts:110).</summary>
    public static class TowSpec
    {
        public const double Speed = 95;
        public const double Turn = 2.4;
        public const double Life = 6;
        /// <summary>Điểm đích cách mắt người bắn xa hơn tên lửa chừng này (m).</summary>
        public const double Lead = 30;
        /// <summary>Không nhận lệnh lái quá chừng này giây thì bay thẳng.</summary>
        public const double Wire = 0.45;
    }
}
