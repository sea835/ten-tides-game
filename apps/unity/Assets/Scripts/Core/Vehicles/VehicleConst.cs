// Thông số xe cơ giới và vũ khí cố định, port từ TS (không UnityEngine).
// TANK: packages/content/src/squad.ts:293-318. JEEP, BOAT, RHIB, MOUNT, SEATS, HULL_ARMOR, TRACKS/WRECK:
// packages/content/src/vehicles.ts:23-171, 425-437. NEST, MORTAR: packages/content/src/emplacements.ts:23-65.
// Trực thăng (HELI, aircraft.ts) không port ở đây: thuộc Air.
using System;

namespace TenTides.Core.Vehicles
{
    /// <summary>Xe tăng (squad.ts TANK).</summary>
    public static class TankSpec
    {
        public const double Hp = 1000;
        public const double Forward = 8;
        public const double Reverse = 3.5;
        /// <summary>Tốc độ quay thân (rad/s).</summary>
        public const double Turn = 0.9;
        /// <summary>Tốc độ quay tháp pháo (rad/s).</summary>
        public const double TurretRate = 1.4;
        /// <summary>Nửa kích thước thân: ngang, cao, dọc.</summary>
        public static readonly double[] Half = { 1.7, 1.2, 3.1 };
        public const double GunY = 2.05;
        public const double Barrel = 3.4;
        public const double Reload = 4.5;
        public const double Velocity = 260;
        public const double Radius = 6;
        public const double Damage = 140;
        public const double ArmorDamage = 300;
        public const double PitchUp = 0.35;
        public const double PitchDown = -0.12;
        public const double Enter = 4.5;
        public const double BulletFactor = 0.07;
        public const double BlastFactor = 1.4;
        /// <summary>Lội nước sâu tối đa (m dưới mặt nước).</summary>
        public const double Ford = 0.9;
    }

    /// <summary>Xe trinh sát bọc thép (vehicles.ts JEEP, dòng 23-42).</summary>
    public static class JeepSpec
    {
        public const double Hp = 420;
        public const double Forward = 21;
        public const double Reverse = 6;
        public const double Accel = 7;
        public const double Brake = 16;
        public const double Coast = 3;
        public const double Wheelbase = 2.7;
        public const double Steer = 0.55;
        public static readonly double[] Half = { 1.05, 0.95, 2.35 };
        public const double Ford = -0.85;
        public const double WaterSpeed = 0.45;
        public const double Enter = 3.8;
        public const double BulletFactor = 0.45;
        public const double BlastFactor = 1.3;
    }

    /// <summary>Hình dạng và động lực của thuyền (BOAT, RHIB dùng chung bước lái).</summary>
    public sealed class BoatParams
    {
        public readonly double Forward, Reverse, Accel, Brake, Coast, Turn;
        public readonly double[] Half;
        public readonly double Draft, HullDraft;
        public readonly double Enter, BulletFactor, BlastFactor;

        public BoatParams(double forward, double reverse, double accel, double brake, double coast, double turn, double[] half, double draft, double hullDraft, double enter, double bulletFactor, double blastFactor)
        {
            Forward = forward; Reverse = reverse; Accel = accel; Brake = brake; Coast = coast; Turn = turn;
            Half = half; Draft = draft; HullDraft = hullDraft; Enter = enter; BulletFactor = bulletFactor; BlastFactor = blastFactor;
        }
    }

    public static class BoatSpec
    {
        /// <summary>vehicles.ts BOAT, dòng 48-64 (hp 520, 5 chỗ).</summary>
        public static readonly BoatParams Boat = new BoatParams(15, 4, 4, 7, 1.4, 0.75, new[] { 1.35, 0.8, 4.2 }, -0.55, -0.12, 6.2, 0.4, 1.3);
        public const double Hp = 520;
    }

    public static class RhibSpec
    {
        /// <summary>vehicles.ts RHIB, dòng 70-84 (hp 360, 4 chỗ).</summary>
        public static readonly BoatParams Rhib = new BoatParams(26, 5, 7.5, 10, 1.8, 1.05, new[] { 1.15, 0.7, 3.5 }, -0.4, -0.08, 5.4, 0.5, 1.45);
        public const double Hp = 360;
    }

    /// <summary>Súng gắn (đại liên ổ, cửa súng): cung nòng, dài nòng, tốc độ bắn.</summary>
    public static class MountSpec
    {
        public const double PitchUp = 0.6;
        public const double PitchDown = -0.35;
        public const double Barrel = 1.15;
        /// <summary>Đại liên M2/M249 (vehicles.ts HMG, dòng 96: rpm 560).</summary>
        public const double HmgRpm = 560;

        // ---- Cảm giác bắn phía client (đại liên xe / thuyền / súng cửa trực thăng / ụ súng): MountGunState dùng. ----
        /// <summary>Mỗi viên đẩy tâm ngắm lên chừng này độ (ngẫu nhiên trong khoảng) và lệch ngang ±KickSideDeg.</summary>
        public const double KickMinDeg = 0.30, KickMaxDeg = 0.60, KickSideDeg = 0.20;
        /// <summary>Xe chạy hết tốc (SpreadFullSpeed m/s) thì giật và tản đạn nhân tới 1,6 / SpreadMoving.</summary>
        public const double KickMovingBoost = 0.6;
        public const double KickCapDeg = 10;
        /// <summary>Nhả cò quá chừng này giây thì tâm tự hồi: hằng số mũ (1/s) và phần tâm tự về (phần còn lại người chơi tự ghì).</summary>
        public const double KickRecoverDelay = 0.16, KickRecoverRate = 7, KickRecoverApply = 0.55;
        /// <summary>Tản đạn (rad, nửa góc nón): đứng yên và cộng thêm khi xe chạy hết tốc.</summary>
        public const double SpreadBase = 0.004, SpreadMoving = 0.010, SpreadFullSpeed = 20;
        /// <summary>Cứ TracerEvery viên có một vệt đạn; vỏ đạn rơi mỗi CasingEvery viên.</summary>
        public const int TracerEvery = 3, CasingEvery = 2;
        /// <summary>
        /// Nhiệt nòng: mỗi viên cộng HeatPerShot, nguội HeatCoolPerSec mọi lúc. Xả liên tục ~5,5 s (560 v/p) là chạm 1 và kẹt
        /// OverheatLockSeconds; hết kẹt nòng còn HeatResume (không quá nhiệt lại ngay).
        /// Server cũng thêm quá nhiệt: khi server gửi nhiệt thì client ưu tiên số của server (MountHudBus.ServerHeat), số này là dự đoán.
        /// </summary>
        public const double HeatPerShot = 0.0356, HeatCoolPerSec = 0.15, OverheatLockSeconds = 3.0, HeatResume = 0.45;
    }

    /// <summary>Giáp xe tăng theo mặt trúng (vehicles.ts HULL_ARMOR, dòng 425-433).</summary>
    public static class HullArmor
    {
        public const double Front = 0.4;
        public const double Side = 1;
        public const double Rear = 1.4;
        public const double Top = 1;
        /// <summary>cos góc tới nhỏ hơn mức này là đạn sượt.</summary>
        public const double RicochetCos = 0.26;
        public const double RicochetChance = 0.55;
    }

    public static class VehicleTimers
    {
        /// <summary>Đứt xích: giây (vehicles.ts TRACKS_SECONDS, dòng 436).</summary>
        public const double TracksSeconds = 8;
        /// <summary>Xác xe cháy: giây (WRECK_SECONDS, dòng 437).</summary>
        public const double WreckSeconds = 75;
    }

    /// <summary>Ổ đại liên sau bao cát (emplacements.ts NEST, dòng 23-38).</summary>
    public static class NestSpec
    {
        public const double Hp = 360;
        public static readonly double[] Half = { 1.3, 0.5, 1.3 };
        public const double Enter = 2.8;
        public const double BulletFactor = 0.06;
        public const double BlastFactor = 1.1;
        /// <summary>Cung xoay tổng cộng (rad): 120°.</summary>
        public const double Arc = 120 * Math.PI / 180;
        public static readonly V3 Mount = new V3(0, 1.3, 0.35);
        public static readonly V3 Seat = new V3(0, 0.5, -0.6);
    }

    /// <summary>Cối 82 ly (emplacements.ts MORTAR, dòng 41-65).</summary>
    public static class MortarSpec
    {
        public const double Hp = 220;
        public static readonly double[] Half = { 0.9, 0.35, 0.9 };
        public const double Enter = 2.6;
        public const double BulletFactor = 0.12;
        public const double BlastFactor = 1.2;
        public const double Velocity = 54;
        public const double ElevMin = 45 * Math.PI / 180;
        public const double ElevMax = 85 * Math.PI / 180;
        public const double Reload = 3;
        public const double Radius = 6;
        public const double Damage = 120;
        public const double Armor = 180;
        /// <summary>Lệch ngẫu nhiên mỗi phát (rad).</summary>
        public const double Spread = 0.006;
        public static readonly V3 Mount = new V3(0, 0.3, 0);
        public const double Tube = 1.2;
        public static readonly V3 Seat = new V3(0, 0.5, -0.95);
        public const double Whistle = 2.2;
        public const double MaxFlight = 25;
    }

    /// <summary>Mực nước biển (island.ts WATER_LEVEL).</summary>
    public static class WaterLevel
    {
        public const double Level = 0;
    }
}
