// Mô hình bay của trực thăng: dò đất / va chạm (sườn đồi, nhà, đĩa cánh quạt), chỗ đậu được, một bước bay, kiểm gói vị
// trí của phi công, sát thương va chạm. TS: aircraft.ts obbOverlap 91-108, heliGround 110-112, heliProbe 136-167,
// heliFits 169-187, heliCrashDamage 189-194, heliStep 202-290, heliMoveOk 292-302. Dùng VehicleMap (địa hình, khối) và
// VehicleFit.TankGround như xe tăng (TS: tankGround). Cây thân gỗ truyền vào (không có trong lõi): mặc định không có.
using System;
using TenTides.Core.Combat;
using TenTides.Core.Vehicles;

namespace TenTides.Core.Air
{
    /// <summary>Tư thế trực thăng (TS: HeliPose): vị trí, hướng mũi, chúc (dương là chúc xuống), nghiêng cánh (dương là phải).</summary>
    public readonly struct HeliPose
    {
        public readonly double X, Y, Z, RotY, Tilt, Roll;
        public HeliPose(double x, double y, double z, double rotY, double tilt, double roll) { X = x; Y = y; Z = z; RotY = rotY; Tilt = tilt; Roll = roll; }
    }

    /// <summary>Vận tốc theo thế giới (m/s) (TS: HeliMotion).</summary>
    public readonly struct HeliMotion
    {
        public readonly double Vx, Vy, Vz;
        public HeliMotion(double vx, double vy, double vz) { Vx = vx; Vy = vy; Vz = vz; }
    }

    /// <summary>Cần lái, mỗi trục −1…1 (TS: HeliInput). Pitch dương là chúc (W), yaw dương là phải (D), strafe dương là nghiêng phải (E), lift dương là lên (Space), âm là xuống (Shift).</summary>
    public readonly struct HeliInput
    {
        public readonly double Pitch, Yaw, Strafe, Lift;
        public HeliInput(double pitch, double yaw, double strafe, double lift) { Pitch = pitch; Yaw = yaw; Strafe = strafe; Lift = lift; }
    }

    /// <summary>Kết quả dò một tư thế: mặt đỗ cao nhất dưới càng, và có đâm vào gì không.</summary>
    public readonly struct HeliProbe
    {
        public readonly double Floor;
        public readonly bool Hit;
        public HeliProbe(double floor, bool hit) { Floor = floor; Hit = hit; }
    }

    /// <summary>Kết quả một bước bay (TS: heliStep).</summary>
    public readonly struct HeliStepResult
    {
        public readonly HeliPose Pose;
        public readonly HeliMotion Motion;
        public readonly bool Grounded;
        public readonly double Impact;
        public HeliStepResult(HeliPose pose, HeliMotion motion, bool grounded, double impact) { Pose = pose; Motion = motion; Grounded = grounded; Impact = impact; }
    }

    public static class HeliFlight
    {
        /// <summary>Điểm mẫu quanh thân: càng đáp, mũi, đuôi (TS: FOOT, dòng 115-123).</summary>
        private static readonly double[][] Foot =
        {
            new[] { 0.0, 0.0 },
            new[] { 1.05, 1.6 },
            new[] { -1.05, 1.6 },
            new[] { 1.05, -1.4 },
            new[] { -1.05, -1.4 },
            new[] { 0.0, 3.3 },
            new[] { 0.0, -3.6 },
        };

        /// <summary>Đầu cánh quạt theo bốn hướng (TS: TIPS, dòng 125-130).</summary>
        private static readonly double[][] Tips =
        {
            new[] { HeliSpec.Rotor, 0.0 },
            new[] { -HeliSpec.Rotor, 0.0 },
            new[] { 0.0, HeliSpec.Rotor },
            new[] { 0.0, -HeliSpec.Rotor },
        };

        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        /// <summary>JS "a || b": 0 (hoặc NaN) thì lấy b.</summary>
        private static double OrElse(double a, double b) => a == 0 || double.IsNaN(a) ? b : a;

        /// <summary>Hai hình chữ nhật xoay trên mặt bằng có chồng nhau không (TS: obbOverlap, dòng 91-108; cùng thuật toán VehicleFit.RectsOverlap).</summary>
        public static bool ObbOverlap(double ax, double az, double ar, double ahu, double ahv, double bx, double bz, double br, double bhu, double bhv) =>
            VehicleFit.RectsOverlap(ax, az, ar, ahu, ahv, bx, bz, br, bhu, bhv);

        /// <summary>Mặt đỗ dưới điểm (x, z): đất, mặt cầu / cầu tàu, hay mặt nước (đáp xuống biển là ngập máy). TS: heliGround 110-112.</summary>
        public static double Ground(VehicleMap map, double x, double z) => Math.Max(VehicleFit.TankGround(map, x, z), 0);

        /// <summary>
        /// Trực thăng ở (x, y, z) hướng rotY: mặt đỗ cao nhất dưới càng và có đâm vào gì không (sườn đồi, tường cao hơn bụng,
        /// nhà chạm đĩa cánh quạt). TS: heliProbe, dòng 136-167.
        /// </summary>
        public static HeliProbe Probe(VehicleMap map, double x, double y, double z, double rotY)
        {
            double s = Math.Sin(rotY);
            double c = Math.Cos(rotY);
            double floor = double.NegativeInfinity;
            bool hit = false;
            foreach (double[] p in Foot)
            {
                double u = p[0], v = p[1];
                double g = Ground(map, x + c * u + s * v, z - s * u + c * v);
                // Sườn dốc đứng cao hơn bụng: đâm vào, không phải đáp.
                if (g > y + 1.1) hit = true;
                else floor = Math.Max(floor, g);
            }
            foreach (double[] p in Tips)
            {
                double u = p[0], v = p[1];
                if (VehicleFit.TankGround(map, x + c * u + s * v, z - s * u + c * v) > y + HeliSpec.RotorLow) hit = true;
            }
            foreach (int bi in Boxes.BoxesNear(map.Index, x, z, HeliSpec.Rotor + 2))
            {
                BattleBox b = map.Index.Boxes[bi];
                double top = b.Y + b.H / 2;
                double bottom = b.Y - b.H / 2;
                if (bottom > y + HeliSpec.RotorHigh) continue;
                double r = Math.Abs(b.Pitch) > 0.05 ? Math.Max(b.W, b.D) : 0;
                double bw = OrElse(r, b.W) / 2;
                double bd = OrElse(r, b.D) / 2;
                if (top <= y + 0.6)
                {
                    // Mặt trên thấp hơn bụng: là chỗ đáp được (nóc nhà, bệ bê tông) nếu nằm dưới thân.
                    if (ObbOverlap(x, z, rotY, HeliSpec.BodyHw, HeliSpec.BodyHl * 0.6, b.X, b.Z, b.Rot, bw, bd)) floor = Math.Max(floor, top);
                    continue;
                }
                // Cao hơn bụng: đụng thân (dưới nóc cabin) hay đụng đĩa cánh quạt.
                if (bottom < y + HeliSpec.BodyTop && ObbOverlap(x, z, rotY, HeliSpec.BodyHw, HeliSpec.BodyHl, b.X, b.Z, b.Rot, bw, bd)) hit = true;
                else if (top > y + HeliSpec.RotorLow && ObbOverlap(x, z, rotY, HeliSpec.Rotor * 0.75, HeliSpec.Rotor * 0.75, b.X, b.Z, b.Rot, bw, bd)) hit = true;
                if (hit) break;
            }
            // Không có chân nào đỡ được (Number.isFinite trong TS): lấy mặt đất dưới tâm.
            bool finite = !double.IsInfinity(floor) && !double.IsNaN(floor);
            return new HeliProbe(finite ? floor : Ground(map, x, z), hit);
        }

        /// <summary>
        /// Trực thăng đậu được ở (x, z) trên mặt đất không: đất khô, bằng phẳng, không vướng nhà, cánh quạt không chạm cây.
        /// Cây: `trees` là toạ độ (rỗng nếu không có); `treeDead[i]` true thì cây đã đổ (không chặn). TS: heliFits, dòng 169-187.
        /// </summary>
        public static bool Fits(VehicleMap map, double x, double z, double rotY, (double X, double Z)[] trees = null, bool[] treeDead = null)
        {
            double half = map.Half;
            if (Math.Abs(x) > half - 10 || Math.Abs(z) > half - 10) return false;
            double h = VehicleFit.TankGround(map, x, z);
            if (h < 0.5) return false;
            double s = Math.Sin(rotY);
            double c = Math.Cos(rotY);
            foreach (double[] p in Foot)
            {
                double u = p[0], v = p[1];
                if (Math.Abs(VehicleFit.TankGround(map, x + c * u + s * v, z - s * u + c * v) - h) > 0.9) return false;
            }
            HeliProbe pr = Probe(map, x, h + 0.05, z, rotY);
            if (pr.Hit || pr.Floor > h + 0.6) return false;
            double r = HeliSpec.Rotor + 1;
            if (trees != null)
                for (int i = 0; i < trees.Length; i++)
                {
                    var t = trees[i];
                    bool dead = treeDead != null && i < treeDead.Length && treeDead[i];
                    if (Math.Abs(t.X - x) < r && Math.Abs(t.Z - z) < r && JsMath.Hypot(t.X - x, t.Z - z) < r && !dead) return false;
                }
            return true;
        }

        /// <summary>Sát thương khi va chạm ở tốc độ `impact` (m/s): dưới SafeSink thì 0, từ CrashSpeed thì nổ tung (Hp × 10). TS: heliCrashDamage, dòng 189-194.</summary>
        public static double CrashDamage(double impact)
        {
            if (impact <= HeliSpec.SafeSink) return 0;
            if (impact >= HeliSpec.CrashSpeed) return HeliSpec.Hp * 10;
            return JsMath.Round(((impact - HeliSpec.SafeSink) / (HeliSpec.CrashSpeed - HeliSpec.SafeSink)) * HeliSpec.Hp * 0.75);
        }

        /// <summary>
        /// Một bước bay (TS: heliStep, dòng 202-290). Chúc mũi thì lực nâng nghiêng về trước; nghiêng cánh thì trượt ngang;
        /// cản không khí đặt tốc độ đỉnh đúng MaxSpeed. Cần tập thể đặt tốc độ lên / xuống có quán tính; sát đất có đệm khí.
        /// Đâm thì dừng và tính tốc độ va chạm; chạm đất thì đáp (đứng yên khi không kéo cần lên).
        /// </summary>
        public static HeliStepResult Step(VehicleMap map, HeliPose pose, HeliMotion m, HeliInput input, double dt)
        {
            HeliProbe probe0 = Probe(map, pose.X, pose.Y, pose.Z, pose.RotY);
            double alt = pose.Y - probe0.Floor;
            bool onGround = alt < 0.08 && input.Lift <= 0 && m.Vy <= 0.05;
            // Góc chúc mũi, nghiêng cánh đuổi theo cần lái (đang đậu thì về thăng bằng).
            double tiltWant = onGround ? 0 : Clamp(input.Pitch, -1, 1) * HeliSpec.TiltMax;
            double rollWant = onGround ? 0 : Clamp(input.Strafe, -1, 1) * HeliSpec.RollMax + Clamp(input.Yaw, -1, 1) * 0.1;
            double rate = HeliSpec.TiltRate * dt;
            double tilt = pose.Tilt + Clamp(tiltWant - pose.Tilt, -rate, rate);
            double roll = pose.Roll + Clamp(rollWant - pose.Roll, -rate, rate);
            // Quay đầu (đang đậu thì quay chậm trên càng).
            double rotY = pose.RotY - Clamp(input.Yaw, -1, 1) * HeliSpec.YawRate * (onGround ? 0.35 : 1) * dt;
            double fx = Math.Sin(rotY);
            double fz = Math.Cos(rotY);
            // Bên phải của mũi (trục x riêng dương là bên trái).
            double rx = -fz;
            double rz = fx;
            double vx = m.Vx;
            double vz = m.Vz;
            if (onGround)
            {
                // Đậu: ma sát càng đáp hãm hết trớn.
                double k = Math.Max(0, 1 - dt * 6);
                vx *= k;
                vz *= k;
            }
            else
            {
                double af = (HeliSpec.Thrust * tilt) / HeliSpec.TiltMax;
                double ar = (HeliSpec.Thrust * 0.75 * roll) / HeliSpec.RollMax;
                double drag = HeliSpec.Thrust / HeliSpec.MaxSpeed;
                vx += (fx * af + rx * ar - vx * drag) * dt;
                vz += (fz * af + rz * ar - vz * drag) * dt;
                double sp = JsMath.Hypot(vx, vz);
                if (sp > HeliSpec.MaxSpeed)
                {
                    vx *= HeliSpec.MaxSpeed / sp;
                    vz *= HeliSpec.MaxSpeed / sp;
                }
            }
            // Lên xuống: cần tập thể đặt tốc độ đứng; nghiêng nhiều thì hụt chút lực nâng; sát đất có đệm khí.
            double lift = Clamp(input.Lift, -1, 1);
            double vyWant = lift > 0 ? lift * HeliSpec.Climb : lift * HeliSpec.Sink;
            vyWant -= ((Math.Abs(tilt) / HeliSpec.TiltMax + Math.Abs(roll) / HeliSpec.RollMax) * 0.6) * (lift > 0 ? 0 : 1);
            if (alt < HeliSpec.GroundEffect && lift <= 0) vyWant = Math.Max(vyWant, -(1.4 + ((HeliSpec.Sink - 1.4) * Math.Max(0, alt)) / HeliSpec.GroundEffect));
            // Trong đệm khí lực nâng dội lại mạnh: hãm rơi nhanh hơn.
            double va = HeliSpec.VAccel * (alt < HeliSpec.GroundEffect && lift <= 0 && m.Vy < 0 ? 2.4 : 1) * dt;
            double vy = onGround ? 0 : m.Vy + Clamp(vyWant - m.Vy, -va, va);
            double x = pose.X + vx * dt;
            double z = pose.Z + vz * dt;
            // Đang đậu: ngồi hẳn trên mặt đỗ.
            double y = onGround ? probe0.Floor : pose.Y + vy * dt;
            if (y > HeliSpec.Ceiling)
            {
                y = HeliSpec.Ceiling;
                vy = Math.Min(vy, 0);
            }
            double half = map.Half - 6;
            if (Math.Abs(x) > half || Math.Abs(z) > half)
            {
                x = Clamp(x, -half, half);
                z = Clamp(z, -half, half);
                vx = 0;
                vz = 0;
            }
            double impact = 0;
            HeliProbe probe = Probe(map, x, y, z, rotY);
            if (probe.Hit)
            {
                // Đâm ngang (sườn đồi, tường, cánh chạm nhà): dừng lại, dội ra chút ít.
                impact = JsMath.Hypot(vx, vz, Math.Min(0, vy) * 0.5);
                x = pose.X;
                z = pose.Z;
                y = Math.Max(pose.Y, y);
                vx *= -0.15;
                vz *= -0.15;
                probe = Probe(map, x, y, z, rotY);
                if (probe.Hit)
                {
                    // Vẫn kẹt (quay đầu vào tường): giữ hướng cũ.
                    return new HeliStepResult(new HeliPose(x, y, z, pose.RotY, tilt, roll), new HeliMotion(0, Math.Max(0, vy), 0), false, impact);
                }
            }
            bool grounded = false;
            if (y <= probe.Floor)
            {
                // Chạm đất: tốc độ rơi (và trượt ngang nhanh khi đáp) thành va chạm.
                double h = JsMath.Hypot(vx, vz);
                impact = Math.Max(impact, JsMath.Hypot(Math.Max(0, -vy), Math.Max(0, h - 9) * 0.8));
                y = probe.Floor;
                vy = Math.Max(0, vy);
                grounded = lift <= 0;
            }
            return new HeliStepResult(new HeliPose(x, y, z, rotY, tilt, roll), new HeliMotion(vx, vy, vz), grounded, impact);
        }

        /// <summary>
        /// Server kiểm một gói vị trí của phi công (TS: heliMoveOk, dòng 292-302): không bay nhanh hơn trực thăng (nới trễ mạng),
        /// không quá trần, không quá xa mép, không chui xuống đất hay vào nhà. `elapsed` là giây kể từ gói trước.
        /// </summary>
        public static bool MoveOk(VehicleMap map, V3 from, V3 to, double toRotY, double elapsed)
        {
            double flat = JsMath.Hypot(to.X - from.X, to.Z - from.Z);
            if (flat > HeliSpec.MaxSpeed * 1.45 * elapsed + 0.8) return false;
            if (Math.Abs(to.Y - from.Y) > HeliSpec.Sink * 1.6 * elapsed + 0.8) return false;
            if (to.Y > HeliSpec.Ceiling + 1 || JsMath.Hypot(to.X, to.Z) > map.Half * 1.2) return false;
            if (to.Y < Ground(map, to.X, to.Z) - 0.5) return false;
            return !Probe(map, to.X, to.Y + 0.25, to.Z, toRotY).Hit;
        }
    }
}
