// Vũ khí trên trực thăng: rocket mũi (hai ống, nón ngắm, đầu ống, bù rơi) và súng máy cửa hông (cung bắn). TS: aircraft.ts
// HELI_PODS 304-306, POD_DROOP 309, HYDRA 312-325, rocketLead 330-332, ROCKET_CONE 340, clampRocketAim 343-347,
// heliRocketAim 349-355, heliRocketMuzzle 357-366, DOOR_ARC 369, doorCenter 373-375, clampDoor 378-383, inDoorArc 385-388.
using System;
using TenTides.Core.Combat;

namespace TenTides.Core.Air
{
    public static class HeliWeapons
    {
        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        /// <summary>Điểm cần ngắm để rocket (rơi theo trọng lực) chạm đúng (x, y, z) khi bắn từ o: nâng điểm ngắm đúng độ rơi. TS: rocketLead, dòng 330-332.</summary>
        public static V3 RocketLead(V3 o, V3 p)
        {
            double d = JsMath.Hypot(p.X - o.X, p.Y - o.Y, p.Z - o.Z);
            double drop = BulletPhysics.WeaponDrop(HydraSpec.Velocity, d, new Boost(HydraSpec.BoostVmax, HydraSpec.BoostAccel));
            return new V3(p.X, p.Y + drop, p.Z);
        }

        /// <summary>Kẹp hướng ngắm (yaw theo rotY, pitch dương là ngẩng) vào nón rocket quanh mũi. TS: clampRocketAim, dòng 343-347.</summary>
        public static (double Yaw, double Pitch) ClampRocketAim(double rotY, double yaw, double pitch)
        {
            double d = Math.Atan2(Math.Sin(yaw - rotY), Math.Cos(yaw - rotY));
            return (rotY + Clamp(d, -RocketCone.Yaw, RocketCone.Yaw), Clamp(pitch, RocketCone.Down, RocketCone.Up));
        }

        /// <summary>Đầu ống rocket thứ k và hướng bắn theo mũi trực thăng (kể cả chúc). TS: heliRocketMuzzle, dòng 357-366.</summary>
        public static (V3 O, V3 D) Muzzle(HeliPose v, int k)
        {
            double[] pod = HeliPods.Pods[k % HeliPods.Pods.Length];
            double c = Math.Cos(v.RotY);
            double s = Math.Sin(v.RotY);
            double pitch = -v.Tilt - HeliPods.Droop;
            double cp = Math.Cos(pitch);
            double d0 = s * cp;
            double d1 = Math.Sin(pitch);
            double d2 = c * cp;
            var o = new V3(
                v.X + c * pod[0] + s * pod[2] + d0 * 1.2,
                v.Y + pod[1] + d1 * 1.2 - Math.Sin(v.Tilt) * pod[2],
                v.Z - s * pod[0] + c * pod[2] + d2 * 1.2);
            return (o, new V3(d0, d1, d2));
        }

        /// <summary>Rocket thứ k bắn theo hướng ngắm (đã kẹp vào nón quanh mũi): đầu ống và hướng bay. TS: heliRocketAim, dòng 349-355.</summary>
        public static (V3 O, V3 D) Aim(HeliPose v, int k, double yaw, double pitch)
        {
            var a = ClampRocketAim(v.RotY, yaw, pitch);
            V3 o = Muzzle(v, k).O;
            double cp = Math.Cos(a.Pitch);
            return (o, new V3(Math.Sin(a.Yaw) * cp, Math.Sin(a.Pitch), Math.Cos(a.Yaw) * cp));
        }

        /// <summary>Hướng giữa cung bắn của cửa: ghế 1 cửa trái, ghế 2 cửa phải. TS: doorCenter, dòng 373-375.</summary>
        public static double DoorCenter(int seat, double rotY) => rotY + (seat == 1 ? Math.PI / 2 : -Math.PI / 2);

        /// <summary>Kẹp hướng súng cửa về trong cung bắn. TS: clampDoor, dòng 378-383.</summary>
        public static double ClampDoor(int seat, double rotY, double yaw)
        {
            double mid = DoorCenter(seat, rotY);
            double d = Math.Atan2(Math.Sin(yaw - mid), Math.Cos(yaw - mid));
            return mid + Clamp(d, -DoorSpec.Arc, DoorSpec.Arc);
        }

        /// <summary>Hướng yaw có trong cung bắn của cửa không (nới slack). TS: inDoorArc, dòng 385-388.</summary>
        public static bool InDoorArc(int seat, double rotY, double yaw, double slack = 0)
        {
            double mid = DoorCenter(seat, rotY);
            return Math.Abs(Math.Atan2(Math.Sin(yaw - mid), Math.Cos(yaw - mid))) <= DoorSpec.Arc + slack;
        }
    }
}
