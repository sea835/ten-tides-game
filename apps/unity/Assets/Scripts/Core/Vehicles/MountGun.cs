// Cảm giác đại liên gắn (xe trinh sát, thuyền, súng cửa trực thăng, ụ súng): giật tâm ngắm, tản đạn theo tốc độ, nhiệt nòng + kẹt quá nhiệt.
// Thuần C# (không UnityEngine): controller gọi Fire/Tick, test trong CoreTests~/MountGunTests.cs. Hằng số: MountSpec (VehicleConst.cs).
using System;

namespace TenTides.Core.Vehicles
{
    public struct MountShotResult
    {
        /// <summary>Độ đẩy tâm lên (độ) và lệch ngang (độ) của viên này; controller cộng vào góc nhìn.</summary>
        public double KickPitchDeg, KickYawDeg;
        /// <summary>Nửa góc nón tản đạn (rad).</summary>
        public double SpreadRad;
        public bool Tracer, Casing;
        /// <summary>Viên này làm nòng chạm ngưỡng và bị kẹt.</summary>
        public bool Overheated;
    }

    public sealed class MountGunState
    {
        public double Heat;
        public bool Locked;
        public double LockedUntil;
        /// <summary>
        /// Đã nhận nhiệt/kẹt từ server (<see cref="SyncServer"/>): số của server là sự thật, client không tự cộng nhiệt, tự khoá hay tự nguội
        /// (khỏi lệch server), và không tự toả đạn vì server đã toả theo nhiệt (HMG_HEAT.bloom): toả đôi sẽ trượt oan.
        /// </summary>
        public bool ServerDriven;
        public int Shots;
        /// <summary>Phần giật đã cộng dồn chưa hồi (độ): dương = nòng đang ngẩng; yaw dương = lệch theo chiều đẩy.</summary>
        public double KickPitch, KickYaw;
        private double _lastShot = -1e9;

        public bool CanFire => !Locked;

        public void Reset()
        {
            Heat = 0; Locked = false; LockedUntil = 0; ServerDriven = false; Shots = 0; KickPitch = 0; KickYaw = 0; _lastShot = -1e9;
        }

        /// <summary>
        /// Mỗi khung hình khi ngồi ghế súng: nguội nòng / hết kẹt, và hồi tâm sau khi nhả cò. `recoverDownDeg`/`recoverYawDeg` là độ
        /// controller trả lại cho góc nhìn (xuống / ngược chiều đẩy ngang); chỉ KickRecoverApply phần giật tự về, phần còn lại người chơi ghì.
        /// </summary>
        public void Tick(double now, double dt, out double recoverDownDeg, out double recoverYawDeg)
        {
            if (!ServerDriven) // có số server thì nhiệt và kẹt do SyncServer đặt
            {
                if (Locked)
                {
                    double left = LockedUntil - now;
                    if (left <= 0) { Locked = false; Heat = MountSpec.HeatResume; }
                    else Heat = MountSpec.HeatResume + (1 - MountSpec.HeatResume) * (left / MountSpec.OverheatLockSeconds);
                }
                else Heat = Math.Max(0, Heat - MountSpec.HeatCoolPerSec * dt);
            }

            recoverDownDeg = recoverYawDeg = 0;
            if (now - _lastShot <= MountSpec.KickRecoverDelay || (KickPitch == 0 && KickYaw == 0)) return;
            double k = 1 - Math.Exp(-MountSpec.KickRecoverRate * dt);
            double dp = KickPitch * k, dy = KickYaw * k;
            KickPitch -= dp;
            KickYaw -= dy;
            if (Math.Abs(KickPitch) < 1e-3) KickPitch = 0;
            if (Math.Abs(KickYaw) < 1e-3) KickYaw = 0;
            recoverDownDeg = dp * MountSpec.KickRecoverApply;
            recoverYawDeg = -dy * MountSpec.KickRecoverApply;
        }

        /// <summary>
        /// Nhận nhiệt (0–1) và kẹt từ state server (VehicleState.heat/100, jam). Trả true đúng lúc nòng vừa bị kẹt (để phát tiếng xì).
        /// Từ lần gọi đầu, <see cref="ServerDriven"/> bật tới khi <see cref="Reset"/>.
        /// </summary>
        public bool SyncServer(double now, double heat01, bool jam)
        {
            ServerDriven = true;
            Heat = Math.Max(0, Math.Min(1, heat01));
            bool justJammed = jam && !Locked;
            Locked = jam;
            LockedUntil = jam ? now + MountSpec.OverheatLockSeconds : 0;
            return justJammed;
        }

        /// <summary>Một viên: r1, r2 ∈ [0,1) ngẫu nhiên từ ngoài; speed là tốc độ xe (m/s, 0 với ụ súng).</summary>
        public MountShotResult Fire(double now, double r1, double r2, double speed)
        {
            Shots++;
            if (!ServerDriven) Heat = Math.Min(1, Heat + MountSpec.HeatPerShot);
            bool over = false;
            if (!ServerDriven && Heat >= 1 && !Locked)
            {
                Locked = true;
                LockedUntil = now + MountSpec.OverheatLockSeconds;
                over = true;
            }
            double moving = Math.Min(1, Math.Abs(speed) / MountSpec.SpreadFullSpeed);
            double mult = 1 + MountSpec.KickMovingBoost * moving;
            double up = (MountSpec.KickMinDeg + (MountSpec.KickMaxDeg - MountSpec.KickMinDeg) * r1) * mult;
            double side = (r2 * 2 - 1) * MountSpec.KickSideDeg * mult;
            KickPitch = Math.Min(MountSpec.KickCapDeg, KickPitch + up);
            KickYaw = Math.Max(-MountSpec.KickCapDeg, Math.Min(MountSpec.KickCapDeg, KickYaw + side));
            _lastShot = now;
            return new MountShotResult
            {
                KickPitchDeg = up,
                KickYawDeg = side,
                SpreadRad = ServerDriven ? 0 : MountSpec.SpreadBase + MountSpec.SpreadMoving * moving,
                Tracer = Shots % MountSpec.TracerEvery == 0,
                Casing = Shots % MountSpec.CasingEvery == 0,
                Overheated = over,
            };
        }

        /// <summary>Lệch hướng bắn `d` (đã chuẩn hoá) ngẫu nhiên trong nón nửa góc `spread` (rad); r3, r4 ∈ [0,1).</summary>
        public static V3 Spread(V3 d, double spread, double r3, double r4)
        {
            if (spread <= 0) return d;
            // Hai trục vuông góc với d.
            double ux = Math.Abs(d.Y) < 0.95 ? 0 : 1, uy = Math.Abs(d.Y) < 0.95 ? 1 : 0;
            double ax = d.Y * 0 - d.Z * uy, ay = d.Z * ux - d.X * 0, az = d.X * uy - d.Y * ux;
            double al = Math.Sqrt(ax * ax + ay * ay + az * az);
            ax /= al; ay /= al; az /= al;
            double bx = d.Y * az - d.Z * ay, by = d.Z * ax - d.X * az, bz = d.X * ay - d.Y * ax;
            double ang = r3 * Math.PI * 2, mag = spread * Math.Sqrt(r4);
            double c = Math.Cos(ang) * mag, s = Math.Sin(ang) * mag;
            double x = d.X + ax * c + bx * s, y = d.Y + ay * c + by * s, z = d.Z + az * c + bz * s;
            double l = Math.Sqrt(x * x + y * y + z * z);
            return new V3(x / l, y / l, z / l);
        }
    }

    /// <summary>
    /// Cầu nối controller xe / trực thăng (assembly khác) → HudView: nhiệt nòng, kẹt, vị trí tâm. HUD chỉ vẽ khi bản ghi còn mới
    /// (controller dừng cập nhật là thanh tự ẩn). ServerHeat: nếu ≥ 0 (nhiệt server gửi trong VehicleState) thì HUD ưu tiên số này.
    /// </summary>
    public static class MountHudBus
    {
        public const double StaleSeconds = 0.3;
        public static double Stamp;
        public static bool Active;
        public static float Heat;
        public static float ServerHeat = -1f;
        public static bool Locked;
        public static bool AimOn;
        public static float AimX = 0.5f, AimY = 0.5f;

        public static void Set(double nowSec, float heat, bool locked, bool aimOn, float aimX, float aimY)
        {
            Stamp = nowSec; Active = true; Heat = heat; Locked = locked; AimOn = aimOn; AimX = aimX; AimY = aimY;
        }

        public static void Clear() { Active = false; ServerHeat = -1f; }

        public static bool IsLive(double nowSec) => Active && nowSec - Stamp < StaleSeconds;

        public static float EffectiveHeat => ServerHeat >= 0f ? ServerHeat : Heat;
    }
}
