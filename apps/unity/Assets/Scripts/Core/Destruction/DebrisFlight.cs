// Đất đá văng khi nổ (client: apps/client/src/game/battle/Debris.tsx). Phần thuần: số cục theo mức đồ hoạ, dữ liệu
// từng cục lúc nổ (spawnDebris 55–98), nghiệm thời gian chạm đất (hit, 73–76), và vị trí theo thời gian như shader
// debrisPosition (118–156) để kiểm đúng công thức. Vệt bụi, màu, xoay và bộ đệm GPU không port (chỉ vẽ).
// Các số ngẫu nhiên lấy từ `rand` đúng thứ tự gọi của TS (xem ghi chú từng bước).
using System;
using System.Collections.Generic;

namespace TenTides.Core.Destruction
{
    public struct DebrisChunk
    {
        /// <summary>Điểm bắt đầu bay (x0, y0, z0).</summary>
        public double X0, Y0, Z0;
        /// <summary>Vận tốc ban đầu và thời gian sống (vx, vy, vz, life).</summary>
        public double Vx, Vy, Vz, Life;
        /// <summary>Thời điểm chạm đất, độ cao mặt đỡ + nửa cỡ, vận tốc nảy, tốc độ xoay (Land).</summary>
        public double TLand, GroundTop, Bounce, Spin;
        /// <summary>Cỡ, độ tối sáng, góc lệch ban đầu (Shape: size, shade, rot1, rot2).</summary>
        public double Size, Shade, Rot1, Rot2;
    }

    public static class DebrisFlight
    {
        /// <summary>Gia tốc trọng trường như shader (9.8, Debris.tsx: G).</summary>
        public const double G = 9.8;

        /// <summary>Số cục đất mỗi vụ nổ theo mức đồ hoạ (Debris.tsx: PER_BLAST, dòng 22).</summary>
        public static int PerBlast(string quality)
        {
            switch (quality)
            {
                case "high": return 22;
                case "low": return 8;
                default: return 15;
            }
        }

        /// <summary>
        /// Thời điểm chạm đất khi mặt đỡ ở độ cao `ground`: nghiệm phương trình bay từ độ cao y0 với vận tốc đứng vy
        /// (Debris.tsx: hit, 73–76).
        /// </summary>
        public static double HitTime(double vy, double y0, double ground, double size)
        {
            double c = y0 - (ground + size * 0.5);
            return (vy + Math.Sqrt(vy * vy + 2 * G * Math.Max(0, c))) / G;
        }

        /// <summary>
        /// Dữ liệu các cục đất của một vụ nổ ở (x, y, z) (Debris.tsx: spawnDebris 55–98, bỏ phần vệt bụi). `floorAt(x, z,
        /// top)` là mặt đỡ (sàn, khối hay địa hình); không có dò vật lý thì dùng địa hình.
        /// </summary>
        public static List<DebrisChunk> Spawn(double x, double y, double z, bool big, string quality, Func<double> rand, Func<double, double, double, double> floorAt)
        {
            var output = new List<DebrisChunk>();
            int n = (int)JsMath.Round(PerBlast(quality) * (big ? 1.4 : 1));
            for (int k = 0; k < n; k++)
            {
                // Thứ tự gọi rand: góc, tốc ngang, tốc đứng, cỡ (hai lần), đời sống, xoay; rồi bóng và hai góc lệch.
                double a = rand() * Math.PI * 2;
                double outV = (3 + rand() * 7) * (big ? 1.3 : 1);
                double x0 = x + Math.Cos(a) * 0.5;
                double y0 = y + 0.3;
                double z0 = z + Math.Sin(a) * 0.5;
                double vx = Math.Cos(a) * outV;
                double vy = (6 + rand() * 9) * (big ? 1.25 : 1);
                double vz = Math.Sin(a) * outV;
                double m1 = rand();
                double size = (0.07 + m1 * rand() * 0.22) * (big ? 1.2 : 1);
                double life = 3 + rand() * 1.5;
                double tHit = HitTime(vy, y0, floorAt(x0, z0, y0), size);
                double ground = floorAt(x0 + vx * tHit, z0 + vz * tHit, y0 + 0.4);
                tHit = HitTime(vy, y0, ground, size);
                double vHit = G * tHit - vy;
                double bounce = vHit > 1.5 ? vHit * 0.28 : 0;
                double spin = 4 + rand() * 10;
                output.Add(new DebrisChunk
                {
                    X0 = x0, Y0 = y0, Z0 = z0,
                    Vx = vx, Vy = vy, Vz = vz, Life = life,
                    TLand = tHit, GroundTop = ground + size * 0.5, Bounce = bounce, Spin = spin,
                    Size = size, Shade = rand(), Rot1 = rand() * 6, Rot2 = rand() * 6,
                });
            }
            return output;
        }

        /// <summary>
        /// Vị trí cục đất khi đã sống `age` giây (shader debrisPosition, 118–156): bay theo trọng lực; chạm đất nảy một
        /// cái (bay lại, chậm đi một nửa theo phương ngang), rồi trượt chậm dần (lực cản e^(−6t)); cuối đời lún xuống.
        /// </summary>
        public static (double X, double Y, double Z) PositionAt(DebrisChunk c, double age)
        {
            double tHit = c.TLand;
            double ground = c.GroundTop;
            double bounce = c.Bounce;
            // Trước khi chạm đất: đạn đạo.
            double flyX = c.X0 + c.Vx * age;
            double flyY = c.Y0 + c.Vy * age - age * age * 4.9;
            double flyZ = c.Z0 + c.Vz * age;
            // Sau khi chạm đất.
            double landX = c.X0 + c.Vx * tHit;
            double landZ = c.Z0 + c.Vz * tHit;
            double tb = bounce * 2 / 9.8;
            double s = age - tHit;
            double u = s - tb;
            double bounceX = landX + c.Vx * 0.55 * s;
            double bounceY = ground + bounce * s - s * s * 4.9;
            double bounceZ = landZ + c.Vz * 0.55 * s;
            double slideX = landX + c.Vx * 0.55 * tb + c.Vx * 0.3 * (1 - Math.Exp(u * -6)) / 6;
            double slideZ = landZ + c.Vz * 0.55 * tb + c.Vz * 0.3 * (1 - Math.Exp(u * -6)) / 6;
            bool inBounce = s < tb;
            double gx = inBounce ? bounceX : slideX;
            double gy = inBounce ? bounceY : ground;
            double gz = inBounce ? bounceZ : slideZ;
            bool flying = age < tHit;
            double px = flying ? flyX : gx;
            double py = flying ? flyY : gy;
            double pz = flying ? flyZ : gz;
            // Cuối đời lún dần xuống đất.
            double sink = Math.Max(0, age - (c.Life - 0.8)) / 0.8;
            py -= sink * c.Size;
            return (px, py, pz);
        }
    }
}
