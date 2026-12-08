// Port ragdoll.ts: hình nộm verlet 13 điểm khi chết, kẹp trên mặt đất, ma sát. Thân là khối cứng (giằng chéo), đùi và
// cẳng chân dài cố định, tay là dây. Mảng p, q là (x,y,z) nối tiếp, 13 điểm × 3. Số xác mô phỏng cùng lúc có trần (static).
// Mapping: Float64Array → double[]; Link (tuple TS) → struct Link; biến module `sims` → static _sims.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Character
{
    /// <summary>Ràng buộc: hai điểm, độ dài nghỉ, kiểu (0 cứng, 1 chỉ không cho dãn quá, 2 chỉ không cho co quá).</summary>
    public readonly struct Link
    {
        public readonly int A, B;
        public readonly double Rest;
        public readonly int Kind;
        public Link(int a, int b, double rest, int kind) { A = a; B = b; Rest = rest; Kind = kind; }
    }

    /// <summary>Mặt đất: một điểm trên mặt và pháp tuyến đơn vị.</summary>
    public sealed class GroundPlane
    {
        public double X, Y, Z, Nx, Ny, Nz;
    }

    /// <summary>Tầm vóc dựng ràng buộc (khớp Character.tsx).</summary>
    public readonly struct RagdollBuild
    {
        public readonly double Thigh, Shin, Arm;
        public RagdollBuild(double thigh, double shin, double arm) { Thigh = thigh; Shin = shin; Arm = arm; }
    }

    public sealed class Ragdoll
    {
        public const int HEAD = 0;
        public const int NECK = 1;
        public const int PELVIS = 2;
        public const int SH_L = 3;
        public const int SH_R = 4;
        public const int HAND_L = 5;
        public const int HAND_R = 6;
        public const int HIP_L = 7;
        public const int HIP_R = 8;
        public const int KNEE_L = 9;
        public const int KNEE_R = 10;
        public const int FOOT_L = 11;
        public const int FOOT_R = 12;
        public const int POINTS = 13;

        /// <summary>Số xác mô phỏng cùng lúc tối đa.</summary>
        public const int MAX_SIMS = 8;

        /// <summary>Bán kính va chạm đất từng điểm (m).</summary>
        static readonly double[] Radius = { 0.11, 0.09, 0.1, 0.07, 0.07, 0.04, 0.04, 0.08, 0.08, 0.06, 0.06, 0.05, 0.05 };
        const double Gravity = 9.8;

        static int _sims;

        public readonly double[] P;
        public readonly double[] Q;
        public readonly List<Link> Links = new List<Link>();
        public readonly GroundPlane Ground;
        /// <summary>Đã nằm yên bao lâu (giây).</summary>
        public double Still;
        public bool Sleeping;
        /// <summary>Đang giữ một chỗ mô phỏng.</summary>
        public bool Slot;

        Ragdoll(double[] p, double[] q, GroundPlane ground)
        {
            P = p;
            Q = q;
            Ground = ground;
        }

        /// <summary>Số xác đang mô phỏng (cho kiểm thử, gỡ lỗi).</summary>
        public static int ActiveSims() => _sims;

        static double D3(double[] p, int i, int j)
        {
            return JsMath.Hypot(p[i * 3] - p[j * 3], p[i * 3 + 1] - p[j * 3 + 1], p[i * 3 + 2] - p[j * 3 + 2]);
        }

        /// <summary>Dựng hình nộm từ 13 điểm lúc chết (pts, thế giới) và vận tốc ban đầu (m/s).</summary>
        public static Ragdoll Make(double[] pts, double vx, double vy, double vz, RagdollBuild build, GroundPlane ground, double dt = 1.0 / 60)
        {
            double[] p = (double[])pts.Clone();
            double[] q = new double[p.Length];
            for (int i = 0; i < POINTS; i++)
            {
                q[i * 3] = p[i * 3] - vx * dt;
                q[i * 3 + 1] = p[i * 3 + 1] - vy * dt;
                q[i * 3 + 2] = p[i * 3 + 2] - vz * dt;
            }
            var r = new Ragdoll(p, q, new GroundPlane
            {
                X = ground.X, Y = ground.Y, Z = ground.Z, Nx = ground.Nx, Ny = ground.Ny, Nz = ground.Nz,
            });
            var links = r.Links;
            int[] rigid = { NECK, PELVIS, SH_L, SH_R, HIP_L, HIP_R };
            for (int a = 0; a < rigid.Length; a++)
                for (int b = a + 1; b < rigid.Length; b++)
                    links.Add(new Link(rigid[a], rigid[b], D3(p, rigid[a], rigid[b]), 0));
            foreach (int s in new[] { NECK, SH_L, SH_R }) links.Add(new Link(HEAD, s, D3(p, HEAD, s), 0));
            links.Add(new Link(HIP_L, KNEE_L, build.Thigh, 0));
            links.Add(new Link(HIP_R, KNEE_R, build.Thigh, 0));
            links.Add(new Link(KNEE_L, FOOT_L, build.Shin, 0));
            links.Add(new Link(KNEE_R, FOOT_R, build.Shin, 0));
            // Gối không gập hẳn, tay không dãn quá tầm, hai gối không xuyên qua nhau.
            links.Add(new Link(HIP_L, FOOT_L, 0.45, 2));
            links.Add(new Link(HIP_R, FOOT_R, 0.45, 2));
            links.Add(new Link(KNEE_L, KNEE_R, 0.14, 2));
            links.Add(new Link(FOOT_L, FOOT_R, 0.1, 2));
            links.Add(new Link(SH_L, HAND_L, build.Arm, 1));
            links.Add(new Link(SH_R, HAND_R, build.Arm, 1));
            links.Add(new Link(SH_L, HAND_L, 0.22, 2));
            links.Add(new Link(SH_R, HAND_R, 0.22, 2));
            // Tay không xuyên vào thân.
            links.Add(new Link(HAND_L, PELVIS, 0.16, 2));
            links.Add(new Link(HAND_R, PELVIS, 0.16, 2));
            links.Add(new Link(HAND_L, NECK, 0.14, 2));
            links.Add(new Link(HAND_R, NECK, 0.14, 2));
            return r;
        }

        /// <summary>Xin một chỗ mô phỏng; hết chỗ thì trả false.</summary>
        public static bool AcquireSim(Ragdoll r)
        {
            if (r.Slot) return true;
            if (_sims >= MAX_SIMS) return false;
            _sims++;
            r.Slot = true;
            return true;
        }

        /// <summary>Trả chỗ mô phỏng.</summary>
        public static void ReleaseSim(Ragdoll r)
        {
            if (!r.Slot) return;
            _sims--;
            r.Slot = false;
        }

        /// <summary>Một bước mô phỏng dt giây. Nằm yên đủ lâu thì ngủ (trả chỗ).</summary>
        public static void Step(Ragdoll r, double dt)
        {
            if (r.Sleeping || dt <= 0) return;
            double[] p = r.P, q = r.Q;
            GroundPlane g = r.Ground;
            double h = Math.Min(dt, 1.0 / 30);
            double moved = 0;
            // Verlet: giữ quán tính, cản không khí nhẹ, trọng lực.
            for (int i = 0; i < POINTS * 3; i += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    double v = (p[i + k] - q[i + k]) * 0.985;
                    q[i + k] = p[i + k];
                    p[i + k] = p[i + k] + v - (k == 1 ? Gravity * h * h : 0);
                }
            }
            for (int it = 0; it < 8; it++)
            {
                foreach (Link l in r.Links)
                {
                    int ax = l.A * 3, bx = l.B * 3;
                    double dx = p[bx] - p[ax];
                    double dy = p[bx + 1] - p[ax + 1];
                    double dz = p[bx + 2] - p[ax + 2];
                    double d = JsMath.Hypot(dx, dy, dz);
                    if (d == 0 || double.IsNaN(d)) d = 1e-6;
                    if ((l.Kind == 1 && d <= l.Rest) || (l.Kind == 2 && d >= l.Rest)) continue;
                    double k = (0.5 * (d - l.Rest)) / d;
                    p[ax] = p[ax] + dx * k;
                    p[ax + 1] = p[ax + 1] + dy * k;
                    p[ax + 2] = p[ax + 2] + dz * k;
                    p[bx] = p[bx] - dx * k;
                    p[bx + 1] = p[bx + 1] - dy * k;
                    p[bx + 2] = p[bx + 2] - dz * k;
                }
                // Kẹp trên mặt đất; điểm chạm đất chịu ma sát (kéo vị trí cũ theo).
                for (int i = 0; i < POINTS; i++)
                {
                    int o = i * 3;
                    double pen = Radius[i] - ((p[o] - g.X) * g.Nx + (p[o + 1] - g.Y) * g.Ny + (p[o + 2] - g.Z) * g.Nz);
                    if (pen <= 0) continue;
                    p[o] = p[o] + g.Nx * pen;
                    p[o + 1] = p[o + 1] + g.Ny * pen;
                    p[o + 2] = p[o + 2] + g.Nz * pen;
                    for (int k = 0; k < 3; k++) q[o + k] = q[o + k] + (p[o + k] - q[o + k]) * 0.35;
                }
            }
            for (int i = 0; i < POINTS * 3; i++) moved = Math.Max(moved, Math.Abs(p[i] - q[i]));
            r.Still = moved / h < 0.05 ? r.Still + h : 0;
            if (r.Still > 0.4)
            {
                r.Sleeping = true;
                ReleaseSim(r);
            }
        }

        /// <summary>Giải ngay cho xác nằm yên (hết chỗ mô phỏng, hay dựng lại nhân vật đã chết).</summary>
        public static void Settle(Ragdoll r, int maxSteps = 240)
        {
            for (int i = 0; i < maxSteps && !r.Sleeping; i++) Step(r, 1.0 / 30);
            r.Sleeping = true;
            ReleaseSim(r);
        }
    }
}
