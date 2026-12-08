// Hải chiến: độ cao đáy biển và đảo đá (TS: navalHeight, NAVAL_ISLETS trong packages/content/src/naval.ts). Hàm giải tích,
// không dùng height.r16.
using System;

namespace TenTides.Core.MapGen
{
    public static class NavalMap
    {
        public const double Half = 1000;

        private struct Islet
        {
            public double X, Z, R, H;
            public Islet(double x, double z, double r, double h) { X = x; Z = z; R = r; H = h; }
        }

        private static readonly Islet[] Islets =
        {
            new Islet(-55, 215, 58, 26),
            new Islet(120, -255, 48, 20),
            new Islet(-230, -80, 33, 14),
            new Islet(255, 120, 38, 17),
            new Islet(0, -25, 22, 11),
            new Islet(-430, 405, 42, 22),
            new Islet(445, -420, 42, 22),
            new Islet(-520, -420, 30, 15),
            new Islet(530, 430, 30, 15),
        };

        /// <summary>Độ cao đáy biển / đảo tại (x, z) (TS: navalHeight).</summary>
        public static double Height(double x, double z)
        {
            double h = -32 + 3 * Math.Sin(x * 0.006 + 0.4) * Math.Cos(z * 0.005);
            for (int i = 0; i < Islets.Length; i++)
            {
                var it = Islets[i];
                double dx = x - it.X;
                double dz = z - it.Z;
                double d = JsMath.Hypot(dx, dz);
                if (d > it.R * 2.3) continue;
                // Bờ méo: bán kính đổi theo góc (vài thuỳ, mỗi đảo một kiểu).
                double a = Math.Atan2(dz, dx);
                double r = it.R * (1 + 0.16 * Math.Sin(3 * a + i * 1.7) + 0.08 * Math.Sin(5 * a + i * 2.9) + 0.05 * Math.Sin(9 * a + i));
                double u = d / r;
                if (u >= 2.2) continue;
                double g;
                if (u > 1)
                {
                    // Thềm đá ngầm: từ đáy sâu dốc dần lên tới −2,5 m ở mép đảo.
                    double t = (2.2 - u) / 1.2;
                    g = -32 + 29.5 * t * t * (3 - 2 * t);
                }
                else if (u > 0.78)
                {
                    // Bãi cát: từ −2,5 m nhô lên +1,8 m.
                    double t = (1 - u) / 0.22;
                    g = -2.5 + 4.3 * t * t * (3 - 2 * t);
                }
                else
                {
                    // Khối đá giữa đảo: nhiều đỉnh, chân đá liền với bãi cát.
                    double t = 1 - u / 0.78;
                    double bumps = 0.78 + 0.14 * Math.Sin(x * 0.11 + z * 0.07 + i) + 0.1 * Math.Sin(x * 0.05 - z * 0.13 + i * 2.3) + 0.06 * Math.Sin(2 * a + i);
                    g = 1.8 + (it.H - 1.8) * Math.Pow(t, 0.9) * bumps;
                }
                h = Math.Max(h, g);
            }
            return h;
        }
        /// <summary>Cây dừa đứng trên đảo đá (TS: navalMap, naval.ts 665-679): vài cây mỗi đảo, theo luồng random subSeed(seed, "naval").</summary>
        public struct Palm
        {
            public readonly double X, Z, Height, Lean;
            public Palm(double x, double z, double height, double lean) { X = x; Z = z; Height = height; Lean = lean; }
        }

        /// <summary>Rải dừa cho bản đồ hải chiến với hạt seed (đúng thứ tự gọi random của TS: góc, bán kính, cao, nghiêng).</summary>
        public static System.Collections.Generic.List<Palm> Palms(uint seed)
        {
            var rand = new Rand(MapRand.SubSeed(seed, "naval"));
            var palms = new System.Collections.Generic.List<Palm>();
            foreach (var it in Islets)
            {
                int n = (int)JsMath.Round(it.R / 6);
                for (int k = 0; k < n; k++)
                {
                    double a = rand.Next() * System.Math.PI * 2;
                    double r = it.R * (0.3 + rand.Next() * 0.45);
                    double x = it.X + System.Math.Cos(a) * r;
                    double z = it.Z + System.Math.Sin(a) * r;
                    if (Height(x, z) < 1.5) continue;
                    double height = 6 + rand.Next() * 3;
                    double lean = (rand.Next() - 0.5) * 0.4;
                    palms.Add(new Palm(x, z, height, lean));
                }
            }
            return palms;
        }
    }
}
