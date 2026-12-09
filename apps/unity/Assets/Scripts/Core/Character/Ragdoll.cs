// Port ragdoll.ts: hình nộm verlet 13 điểm khi chết, kẹp trên mặt đất, ma sát. Thân là khối cứng (giằng chéo), đùi và
// cẳng chân dài cố định, tay là dây. Mảng p, q là (x,y,z) nối tiếp, 13 điểm × 3. Số xác mô phỏng cùng lúc có trần (static).
// Mapping: Float64Array → double[]; Link (tuple TS) → struct Link; biến module `sims` → static _sims.
//
// MỞ RỘNG so với web (B-MOV-2, không có trong ragdoll.ts): (a) Ragdoll.Kick đẩy xác theo hướng phát hạ hay tâm nổ;
// (b) xác va tối đa 8 hộp định hướng gần đó (RagdollBox) ngoài mặt đất, để không xuyên tường. Không đặt hộp thì mọi
// phép tính y hệt bản web (vector đối chiếu character.json không đổi).
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;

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

    /// <summary>
    /// Hộp định hướng mà xác phải đứng ngoài: tâm, nửa kích thước theo ba trục u, đứng, v và 9 số trục (u, đứng, v) dạng
    /// hệ web. Dựng từ BattleBox (Core) hoặc từ BoxCollider của Unity (đổi X → −X ở lớp hiển thị).
    /// </summary>
    public sealed class RagdollBox
    {
        public double X, Y, Z, Hx, Hy, Hz;
        /// <summary>Trục u, đứng, v (mỗi trục 3 số), đơn vị.</summary>
        public readonly double[] Axes = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };

        /// <summary>Dựng từ kích thước đầy đủ (w, h, d), quay Rot quanh trục đứng rồi nghiêng Pitch (giống BattleBox).</summary>
        public static RagdollBox FromBattleBox(BattleBox b)
        {
            var r = new RagdollBox { X = b.X, Y = b.Y, Z = b.Z, Hx = b.W / 2, Hy = b.H / 2, Hz = b.D / 2 };
            double cy = Math.Cos(b.Rot), sy = Math.Sin(b.Rot), cx = Math.Cos(b.Pitch), sx = Math.Sin(b.Pitch);
            double[] a = r.Axes;
            a[0] = cy; a[1] = 0; a[2] = -sy;
            a[3] = sy * sx; a[4] = cx; a[5] = cy * sx;
            a[6] = sy * cx; a[7] = -sx; a[8] = cy * cx;
            return r;
        }

        /// <summary>Khoảng cách từ điểm tới mặt hộp (0 nếu nằm trong).</summary>
        public double DistanceTo(double x, double y, double z)
        {
            double dx = x - X, dy = y - Y, dz = z - Z;
            double lu = Math.Max(0, Math.Abs(dx * Axes[0] + dy * Axes[1] + dz * Axes[2]) - Hx);
            double ly = Math.Max(0, Math.Abs(dx * Axes[3] + dy * Axes[4] + dz * Axes[5]) - Hy);
            double lv = Math.Max(0, Math.Abs(dx * Axes[6] + dy * Axes[7] + dz * Axes[8]) - Hz);
            return Math.Sqrt(lu * lu + ly * ly + lv * lv);
        }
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

        /// <summary>Số hộp tối đa một xác va (mở rộng B-MOV-2).</summary>
        public const int MAX_BOXES = 8;

        /// <summary>Bán kính va chạm đất từng điểm (m).</summary>
        static readonly double[] Radius = { 0.11, 0.09, 0.1, 0.07, 0.07, 0.04, 0.04, 0.08, 0.08, 0.06, 0.06, 0.05, 0.05 };
        const double Gravity = 9.8;

        /// <summary>
        /// Hệ số theo điểm cho Kick: thân trên nhận đủ lực, chân chậm hơn nên xác ngã theo hướng bị bắn thay vì trượt nguyên khối.
        /// </summary>
        static readonly double[] KickWeight = { 1.0, 1.0, 0.75, 1.0, 1.0, 0.7, 0.7, 0.5, 0.5, 0.3, 0.3, 0.12, 0.12 };

        static int _sims;

        public readonly double[] P;
        public readonly double[] Q;
        public readonly List<Link> Links = new List<Link>();
        public readonly GroundPlane Ground;
        /// <summary>Hộp đang va (mở rộng B-MOV-2): BoxCount hộp đầu của Obstacles có nghĩa.</summary>
        public readonly RagdollBox[] Obstacles = new RagdollBox[MAX_BOXES];
        public int BoxCount;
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

        /// <summary>
        /// Mở rộng B-MOV-2 (a): thêm vận tốc (dx, dy, dz) × speed (m/s) cho xác, nặng ở thân trên (KickWeight).
        /// Chỉ đổi vị trí cũ Q nên áp ngay sau Make hay giữa lúc mô phỏng đều được. (dx, dy, dz) không cần chuẩn hoá.
        /// </summary>
        public static void Kick(Ragdoll r, double dx, double dy, double dz, double speed, double dt = 1.0 / 60)
        {
            double len = JsMath.Hypot(dx, dy, dz);
            if (len < 1e-9 || speed == 0) return;
            double k = speed * dt / len;
            for (int i = 0; i < POINTS; i++)
            {
                double w = KickWeight[i] * k;
                r.Q[i * 3] -= dx * w;
                r.Q[i * 3 + 1] -= dy * w;
                r.Q[i * 3 + 2] -= dz * w;
            }
            r.Sleeping = false;
            r.Still = 0;
        }

        /// <summary>Mở rộng B-MOV-2 (b): đặt các hộp cần tránh, lấy tối đa MAX_BOXES hộp đầu danh sách.</summary>
        public static void SetBoxes(Ragdoll r, IReadOnlyList<RagdollBox> boxes)
        {
            int n = boxes == null ? 0 : Math.Min(boxes.Count, MAX_BOXES);
            for (int i = 0; i < MAX_BOXES; i++) r.Obstacles[i] = i < n ? boxes[i] : null;
            r.BoxCount = n;
        }

        /// <summary>
        /// Mở rộng B-MOV-2 (b): chọn tối đa MAX_BOXES khối đặc (BoxIndex) gần (x, y, z) nhất trong tầm radius, xếp gần trước.
        /// </summary>
        public static void NearbyBoxes(BoxIndex index, double x, double y, double z, double radius, List<RagdollBox> output)
        {
            output.Clear();
            if (index == null) return;
            var near = new List<(double, RagdollBox)>();
            foreach (int i in Combat.Boxes.BoxesNear(index, x, z, radius))
            {
                BattleBox b = index.Boxes[i];
                if (!b.Solid) continue;
                RagdollBox rb = RagdollBox.FromBattleBox(b);
                double d = rb.DistanceTo(x, y, z);
                if (d <= radius) near.Add((d, rb));
            }
            near.Sort((a, c) => a.Item1.CompareTo(c.Item1));
            for (int i = 0; i < near.Count && i < MAX_BOXES; i++) output.Add(near[i].Item2);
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
                if (r.BoxCount > 0) CollideBoxes(r);
            }
            for (int i = 0; i < POINTS * 3; i++) moved = Math.Max(moved, Math.Abs(p[i] - q[i]));
            r.Still = moved / h < 0.05 ? r.Still + h : 0;
            if (r.Still > 0.4)
            {
                r.Sleeping = true;
                ReleaseSim(r);
            }
        }

        /// <summary>
        /// Đẩy mọi điểm ra khỏi các hộp theo trục xuyên ít nhất (kể cả mặt trên: xác nằm được trên mái, sàn), rồi cũng chịu
        /// ma sát như chạm đất.
        /// </summary>
        static void CollideBoxes(Ragdoll r)
        {
            double[] p = r.P, q = r.Q;
            for (int bi = 0; bi < r.BoxCount; bi++)
            {
                RagdollBox b = r.Obstacles[bi];
                if (b == null) continue;
                double[] a = b.Axes;
                for (int i = 0; i < POINTS; i++)
                {
                    int o = i * 3;
                    double rad = Radius[i];
                    double dx = p[o] - b.X, dy = p[o + 1] - b.Y, dz = p[o + 2] - b.Z;
                    double lu = dx * a[0] + dy * a[1] + dz * a[2];
                    double ly = dx * a[3] + dy * a[4] + dz * a[5];
                    double lv = dx * a[6] + dy * a[7] + dz * a[8];
                    double pu = b.Hx + rad - Math.Abs(lu);
                    double py = b.Hy + rad - Math.Abs(ly);
                    double pv = b.Hz + rad - Math.Abs(lv);
                    if (pu <= 0 || py <= 0 || pv <= 0) continue;
                    int axis;
                    double pen;
                    if (pu <= py && pu <= pv) { axis = 0; pen = pu; }
                    else if (py <= pv) { axis = 1; pen = py; }
                    else { axis = 2; pen = pv; }
                    double l = axis == 0 ? lu : axis == 1 ? ly : lv;
                    double sgn = l >= 0 ? 1 : -1;
                    int j = axis * 3;
                    p[o] += a[j] * sgn * pen;
                    p[o + 1] += a[j + 1] * sgn * pen;
                    p[o + 2] += a[j + 2] * sgn * pen;
                    for (int k = 0; k < 3; k++) q[o + k] = q[o + k] + (p[o + k] - q[o + k]) * 0.35;
                }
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
