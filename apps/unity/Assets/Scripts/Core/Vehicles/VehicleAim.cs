// Tháp pháo, súng gắn, ngắm và phím lái (TS: emplacements.ts clampTraverse/inTraverse/clampElevation 91-110;
// vehicles.ts aim, move, driveAI 432-689 (phần không ngẫu nhiên); client apps/client/src/game/battle/Vehicles.tsx
// TankDriver (throttle/steer, aim solve, reload) và Emplacements.tsx (ổ đại liên, cối, ELEV_RATE/ELEV_NOTCH dòng 28-29).
// Hàm ngẫu nhiên (bắn lệch) để bên gọi truyền vào.
using System;

namespace TenTides.Core.Vehicles
{
    public static class VehicleAim
    {
        /// <summary>Góc về [−π, π] (TS: wrap = atan2(sin, cos)).</summary>
        public static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>Đuổi góc `cur` về `want` mỗi bước tối đa `rate` (theo hướng ngắn nhất). Tương đương `cur += clamp(wrap(want-cur))`.</summary>
        public static double SlewAngle(double cur, double want, double rate) => cur + Math.Max(-rate, Math.Min(rate, Wrap(want - cur)));

        /// <summary>Đuổi giá trị thường về `want` mỗi bước tối đa `rate`.</summary>
        public static double SlewLinear(double cur, double want, double rate) => cur + Math.Max(-rate, Math.Min(rate, want - cur));

        /// <summary>Kẹp hướng xoay ổ đại liên trong cung NEST.Arc quanh hướng đặt; cối và xe khác xoay tròn. TS: clampTraverse.</summary>
        public static double ClampTraverse(string kind, double rotY, double yaw)
        {
            if (kind != "hmg_nest") return yaw;
            double half = NestSpec.Arc / 2;
            double d = Wrap(yaw - rotY);
            return rotY + Math.Max(-half, Math.Min(half, d));
        }

        /// <summary>Hướng `yaw` có nằm trong cung xoay (nới `slack` rad) không. TS: inTraverse.</summary>
        public static bool InTraverse(string kind, double rotY, double yaw, double slack = 0)
        {
            if (kind != "hmg_nest") return true;
            return Math.Abs(Wrap(yaw - rotY)) <= NestSpec.Arc / 2 + slack;
        }

        /// <summary>Kẹp góc ngẩng cối trong [45°, 85°]. TS: clampElevation.</summary>
        public static double ClampElevation(double elev) => Math.Max(MortarSpec.ElevMin, Math.Min(MortarSpec.ElevMax, elev));



        /// <summary>Phím lái: throttle −1…1 (W/↑ tiến, S/↓ lùi); đang gõ chữ thì 0 (TS: TankDriver throttle).</summary>
        public static double Throttle(bool typing, bool forwardKey, bool backKey) =>
            typing ? 0 : (forwardKey ? 1 : 0) - (backKey ? 1 : 0);

        /// <summary>Phím lái: steer −1…1 (D/→ phải, A/← trái) (TS: TankDriver steer).</summary>
        public static double Steer(bool typing, bool rightKey, bool leftKey) =>
            typing ? 0 : (rightKey ? 1 : 0) - (leftKey ? 1 : 0);

        /// <summary>
        /// Máy mình ngắm xe tăng: tháp pháo đuổi về hướng điểm ngắm (rate TankSpec.TurretRate·dt), nòng ngẩng theo đường
        /// đạn cong (rate 0,5·dt). Trả (tháp, nòng) mới. TS: TankDriver, Vehicles.tsx 436-446.
        /// </summary>
        public static (double Turret, double Pitch) TankAimStep(VehiclePose p, double turret, double pitch, V3 aim, double dt)
        {
            double wantTurret = Math.Atan2(aim.X - p.X, aim.Z - p.Z);
            double diff = Wrap(wantTurret - turret);
            double turn = TankSpec.TurretRate * dt;
            double newTurret = turret + Math.Max(-turn, Math.Min(turn, diff));
            double flat = JsMath.Hypot(aim.X - p.X, aim.Z - p.Z);
            double wantPitch = VehicleGeometry.CannonPitch(flat - TankSpec.Barrel, aim.Y - (p.Y + TankSpec.GunY));
            double newPitch = pitch + Math.Max(-0.5 * dt, Math.Min(0.5 * dt, wantPitch - pitch));
            return (newTurret, newPitch);
        }

        /// <summary>
        /// Điểm vẽ vòng "chỗ nòng đang chĩa tới" trên HUD (toạ độ thế giới; chiếu lên màn hình do Unity làm): cách đầu nòng
        /// `max(10, flat)` theo hướng nòng, trừ rơi của đạn. TS: TankDriver, Vehicles.tsx 470-473.
        /// </summary>
        public static V3 TankReachPoint(VehiclePose p, double turret, double pitch, double flat)
        {
            Muzzle m = VehicleGeometry.CannonMuzzle(p, turret, pitch);
            double reach = Math.Max(10, flat);
            double q = reach / TankSpec.Velocity;
            double drop = 9.81 * (q * q) / 2;
            return new V3(m.O.X + m.D.X * reach, m.O.Y + m.D.Y * reach - drop, m.O.Z + m.D.Z * reach);
        }

        /// <summary>Độ nạp đạn 0–1 cho HUD: 1 − (còn chờ / thời gian nạp) (TS: TankHud, Emplacements.tsx reload).</summary>
        public static double ReloadFraction(double readyAt, double now, double reloadSeconds)
        {
            double f = 1 - (readyAt - now) / (reloadSeconds * 1000);
            return Math.Max(0, Math.Min(1, f));
        }

        /// <summary>Cối: góc ngẩng đổi theo phím (ELEV_RATE 12°/s) và lăn chuột (ELEV_NOTCH 0,5°/nấc), rồi kẹp 45°–85°.</summary>
        public const double ElevRate = 12 * Math.PI / 180;
        public const double ElevNotch = 0.5 * Math.PI / 180;

        public static double MortarPitchStep(double pitch, double elevIn, double wheel, double dt) =>
            ClampElevation(pitch + elevIn * ElevRate * dt + wheel * ElevNotch);

        /// <summary>Ổ đại liên, máy mình ngắm (TS: Emplacements.tsx 363-389): xoay đuổi về điểm ngắm trong cung, rate 3·dt.</summary>
        public static (double Yaw, double Pitch, bool Clamped) NestAimStep(double yaw, double pitch, double rotY, double pivotX, double pivotY, double pivotZ, V3 aim, double dt)
        {
            double rawYaw = Math.Atan2(aim.X - pivotX, aim.Z - pivotZ);
            double wantYaw = ClampTraverse("hmg_nest", rotY, rawYaw);
            double wantPitch = Math.Max(MountSpec.PitchDown, Math.Min(MountSpec.PitchUp, Math.Atan2(aim.Y - pivotY, JsMath.Hypot(aim.X - pivotX, aim.Z - pivotZ))));
            double turn = 3 * dt;
            double newYaw = ClampTraverse("hmg_nest", rotY, yaw + Math.Max(-turn, Math.Min(turn, Wrap(wantYaw - yaw))));
            double newPitch = pitch + Math.Max(-turn, Math.Min(turn, wantPitch - pitch));
            bool clamped = Math.Abs(Wrap(rawYaw - wantYaw)) > 0.02;
            return (newYaw, newPitch, clamped);
        }

        /// <summary>Phương vị la bàn (độ) từ hướng bắn `az` (TS: bearing, EmplacementHud.tsx 12).</summary>
        public static double Bearing(double az)
        {
            double x = -az * 180 / Math.PI;
            double deg = ((x % 360) + 360) % 360;
            return JsMath.Round(deg) % 360;
        }

        /// <summary>Góc thị trường kính ngắm pháo thủ: 2·atan(tan(FOV/2)/4) (TS: TankDriver zoom FOV, Vehicles.tsx 524).</summary>
        public static double ZoomFov(double baseFovDeg) =>
            2 * Math.Atan(Math.Tan(baseFovDeg * Math.PI / 360) / 4) * 180 / Math.PI;

        /// <summary>
        /// Xe mình có đè lên xe khác không (client chặn trước khi đi): bước mới gần xe `o` hơn 6 m và gần hơn vị trí cũ
        /// thì coi là chặn. TS: TankDriver blocked, Vehicles.tsx 438-443.
        /// </summary>
        public static bool BlockedByVehicle(double stepX, double stepZ, double driveX, double driveZ, double ox, double oz)
        {
            double dNew = JsMath.Hypot(ox - stepX, oz - stepZ);
            return dNew < 6 && dNew < JsMath.Hypot(ox - driveX, oz - driveZ);
        }
    }
}
