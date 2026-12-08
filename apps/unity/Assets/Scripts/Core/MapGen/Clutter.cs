// Đồ vặt quanh công sự (hộp đạn, can xăng, lốp): chỉ để vẽ. Port packages/content/src/clutter.ts (scatterClutter).
// Giữ đúng thứ tự gọi random: mỗi lần xáo, chọn chỗ tựa, dựng cụm đều theo luồng makeRand(subSeed(seed, "clutter:" + nhãn)).
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;

namespace TenTides.Core.MapGen
{
    /// <summary>Phần còn lại của bản đồ mà đồ vặt cần: nhãn (id bản đồ, hoặc "island"), seed thế giới, và các điểm cố định.</summary>
    public sealed class ClutterContext
    {
        public string Label;
        public uint Seed;
        /// <summary>Căn cứ hai phe (x, z), sân trực thăng (x, z), cối/ổ súng đặt sẵn: chỉ có ở chiến trường.</summary>
        public List<Pt> Bases = new List<Pt>();
        public List<Pt> Helipads = new List<Pt>();
        public List<Emplacement> Emplacements = new List<Emplacement>();
        public List<Pt> Flags = new List<Pt>();
        public List<Pt> Loot = new List<Pt>();
        public List<Pt> Supplies = new List<Pt>();
    }

    public static class Clutter
    {
        /// <summary>Tổng số món tối đa mỗi bản đồ.</summary>
        public const int Max = 240;
        public const double MaxScale = 1.15;
        /// <summary>Bề dày lốp (m, mô hình thật) để xếp chồng.</summary>
        private const double TireH = 0.165;
        /// <summary>Bán kính chiếm chỗ của từng loại (m).</summary>
        private const double RAmmo = 0.16, RJerry = 0.22, RTire = 0.32;
        /// <summary>Hai cụm cách nhau ít nhất chừng này (m).</summary>
        private const double Gap = 7;

        private static double Radius(string prop) => prop == "tire" ? RTire : prop == "jerrycan" ? RJerry : RAmmo;

        private sealed class Anchor
        {
            public string Kind;
            public double X, Z;
            /// <summary>Pháp tuyến hướng ra khỏi vật tựa (0 nếu không có).</summary>
            public double Nx, Nz;
            /// <summary>Khối tựa (null nếu điểm tựa không phải khối).</summary>
            public BattleBox Box;
            /// <summary>Toạ độ dọc tường của điểm tựa và khoảng cách từ mặt tường.</summary>
            public double Along, Off;
        }

        private sealed class Slab { public double X, Z, W, D, Rot; }

        private static readonly (string kind, int quota)[] Quota =
        {
            ("wall", 110), ("depot", 40), ("gun", 30), ("lot", 40), ("wreck", 20),
        };

        private static double Sqr(double v) => v * v;

        public static List<ClutterItem> Scatter(ClutterContext ctx, IScatterWorld world, IReadOnlyList<LayoutBox> boxes, IReadOnlyList<MapTree> trees)
        {
            var rand = new Rand(MapRand.SubSeed(ctx.Seed, "clutter:" + ctx.Label));
            var blist = WarKit.ToBattleBoxes(boxes);
            var index = Boxes.BuildIndex(blist);

            // Chỗ phải tránh (m): chỗ xuất phát căn cứ, sân trực thăng, cột cờ, đồ rơi, hòm tiếp tế.
            var keep = new List<(double x, double z, double r)>();
            foreach (var p in ctx.Bases) keep.Add((p.X, p.Z, 9));
            foreach (var p in ctx.Helipads) keep.Add((p.X, p.Z, 8));
            foreach (var p in ctx.Flags) keep.Add((p.X, p.Z, 4.5));
            foreach (var p in ctx.Loot) keep.Add((p.X, p.Z, 1));
            foreach (var p in ctx.Supplies) keep.Add((p.X, p.Z, 1.2));
            // Tấm đường lớn (bãi xe, đường băng) không đặt lên, chỉ đặt ra mép.
            var slabs = new List<Slab>();
            foreach (var b in blist)
                if (!b.Solid && b.Mat == BoxMat.Road && b.W * b.D >= 200)
                    slabs.Add(new Slab { X = b.X, Z = b.Z, W = b.W, D = b.D, Rot = b.Rot });

            // Trên cạn, đất phẳng (không ở mép hào, hố bom, bờ nước); tránh cây, khu, khối đặc.
            double? Ok(double x, double z, double r, Anchor wall)
            {
                double[] g = { world.HeightAt(x, z), world.HeightAt(x + r, z), world.HeightAt(x - r, z), world.HeightAt(x, z + r), world.HeightAt(x, z - r) };
                double top = g[0], low = g[0];
                foreach (double v in g)
                {
                    top = Math.Max(top, v);
                    low = Math.Min(low, v);
                }
                if (low < 0.9 || top - low > 0.25) return null;
                foreach (var f in keep)
                    if (Sqr(x - f.x) + Sqr(z - f.z) < Sqr(f.r + r)) return null;
                foreach (var t in trees)
                    if (Sqr(x - t.X) + Sqr(z - t.Z) < Sqr(RTire + r)) return null;
                foreach (var s in slabs)
                {
                    double dx = x - s.X;
                    double dz = z - s.Z;
                    double c = Math.Cos(s.Rot);
                    double sn = Math.Sin(s.Rot);
                    if (Math.Abs(dx * c - dz * sn) < s.W / 2 + r && Math.Abs(dx * sn + dz * c) < s.D / 2 + r) return null;
                }
                // Không nằm trong khối đặc (sát đất tới ngang gối) và không dưới sàn, mái.
                foreach (double dy in new[] { 0.05, 0.25, 0.5 })
                    if (Boxes.BoxAt(index, x, top + dy, z, r) >= 0) return null;
                foreach (double dy in new[] { 1.3, 2.3, 3.6 })
                    if (Boxes.BoxAt(index, x, top + dy, z, 0) >= 0) return null;
                // Cạnh tường: hai bên vẫn còn tường (không phải đầu tường, khe hở, cửa).
                if (wall != null && wall.Box != null)
                {
                    var b = wall.Box;
                    double c = Math.Cos(b.Rot);
                    double sn = Math.Sin(b.Rot);
                    foreach (double a in new[] { -1.2, 1.2 })
                    {
                        double u = wall.Along + a;
                        if (Boxes.BoxAt(index, b.X + u * c, b.Y, b.Z - u * sn, 0.05) < 0) return null;
                    }
                }
                return top - 0.02;
            }

            // Chỗ tựa.
            var anchors = new Dictionary<string, List<Anchor>>
            {
                ["wall"] = new List<Anchor>(), ["depot"] = new List<Anchor>(), ["gun"] = new List<Anchor>(), ["lot"] = new List<Anchor>(), ["wreck"] = new List<Anchor>(),
            };
            foreach (var lb in boxes)
            {
                var b = lb.Box;
                if (b.Pitch != 0) continue;
                double c = Math.Cos(b.Rot);
                double s = Math.Sin(b.Rot);
                bool longAxis = b.W >= b.D;
                // Trục dài, trục ngắn (thế giới).
                double ux, uz, vx, vz, len, thick;
                if (longAxis) { ux = c; uz = -s; vx = s; vz = c; len = b.W; thick = b.D; }
                else { ux = s; uz = c; vx = c; vz = -s; len = b.D; thick = b.W; }
                void At(double side, double along, double off, string kind) =>
                    anchors[kind].Add(new Anchor
                    {
                        Kind = kind,
                        X = b.X + ux * along + vx * side * (thick / 2 + off),
                        Z = b.Z + uz * along + vz * side * (thick / 2 + off),
                        Nx = vx * side, Nz = vz * side, Box = b, Along = along, Off = off,
                    });
                if (b.Solid && b.Mat == BoxMat.Sandbag && len >= 1.5)
                {
                    foreach (double side in new[] { -1.0, 1.0 }) At(side, (rand.Next() - 0.5) * (len - 1), 0.3 + rand.Next() * 0.5, "wall");
                }
                else if (b.Solid && lb.Prop != null && lb.Prop != "barrier")
                {
                    foreach (double side in new[] { -1.0, 1.0 }) At(side, 0, 0.5 + rand.Next() * 0.5, "depot");
                }
                else if (b.Solid && (b.Mat == BoxMat.Rust || b.Mat == BoxMat.Hull) && len >= 2 && b.H <= 2.5)
                {
                    foreach (double side in new[] { -1.0, 1.0 }) At(side, (rand.Next() - 0.5) * len * 0.6, 0.35 + rand.Next() * 0.4, "wreck");
                }
            }
            foreach (var s in slabs)
            {
                double c = Math.Cos(s.Rot);
                double sn = Math.Sin(s.Rot);
                foreach (double side in new[] { -1.0, 1.0 })
                {
                    // Mép dọc theo trục u và trục v của tấm (thứ tự gọi random như bản TS).
                    double a1 = (rand.Next() - 0.5) * s.W * 0.8;
                    double p1 = side * (s.D / 2 + 0.9 + rand.Next() * 1.4);
                    double a2 = side * (s.W / 2 + 0.9 + rand.Next() * 1.4);
                    double p2 = (rand.Next() - 0.5) * s.D * 0.8;
                    foreach (var (along, perp) in new[] { (a1, p1), (a2, p2) })
                        anchors["lot"].Add(new Anchor { Kind = "lot", X = s.X + along * c + perp * sn, Z = s.Z - along * sn + perp * c });
                }
            }
            foreach (var e in ctx.Emplacements)
                anchors["gun"].Add(new Anchor { Kind = "gun", X = e.X + Math.Sin(e.RotY + Math.PI) * 2.2, Z = e.Z + Math.Cos(e.RotY + Math.PI) * 2.2 });
            foreach (var p in ctx.Supplies)
            {
                double x = p.X + (rand.Next() - 0.5) * 3;
                double z = p.Z + (rand.Next() - 0.5) * 3;
                anchors["depot"].Add(new Anchor { Kind = "depot", X = x, Z = z });
            }

            // Dựng cụm 2–5 món quanh mỗi chỗ tựa được chọn.
            ClutterItem Pose(string prop, double x, double z, Anchor a, bool lean)
            {
                double? y = Ok(x, z, lean ? 0.12 : Radius(prop), a.Box != null ? a : null);
                if (y == null) return null;
                double scale = 0.95 + rand.Next() * 0.17;
                // Lốp tựa tường nghiêng nên chiếm ngang hẹp hơn lốp nằm.
                if (lean)
                    return new ClutterItem { Prop = prop, X = x, Y = y.Value, Z = z, Yaw = Math.Atan2(a.Nx, a.Nz), Tilt = 1.15, Scale = Math.Min(scale, 1.05) };
                return new ClutterItem { Prop = prop, X = x, Y = y.Value, Z = z, Yaw = rand.Next() * Math.PI * 2, Tilt = 0, Scale = Math.Min(scale, MaxScale) };
            }

            var output = new List<ClutterItem>();
            var centers = new List<Pt>();
            foreach (var (kind, quota) in Quota)
            {
                int left = quota;
                foreach (var a in rand.Shuffle(anchors[kind]))
                {
                    if (left <= 0 || output.Count >= Max) break;
                    bool near = false;
                    foreach (var p in centers)
                        if (Sqr(p.X - a.X) + Sqr(p.Z - a.Z) < Sqr(Gap)) near = true;
                    if (near) continue;
                    int want = rand.Int(2, 5);
                    var cluster = new List<ClutterItem>();
                    for (int k = 0; k < want * 3 && cluster.Count < want; k++)
                    {
                        double px = a.X + (rand.Next() - 0.5) * 1.4;
                        double pz = a.Z + (rand.Next() - 0.5) * 1.4;
                        bool overlap = false;
                        foreach (var i in cluster)
                            if (Sqr(i.X - px) + Sqr(i.Z - pz) < Sqr(Radius(i.Prop) + 0.3)) overlap = true;
                        if (overlap) continue;
                        double roll = rand.Next();
                        string prop;
                        if (kind == "lot" || kind == "wreck") prop = roll < 0.65 ? "tire" : "jerrycan";
                        else if (kind == "wall") prop = roll < 0.55 ? "ammo_box" : roll < 0.85 ? "jerrycan" : "tire";
                        else if (kind == "depot") prop = roll < 0.4 ? "jerrycan" : roll < 0.8 ? "ammo_box" : "tire";
                        else prop = roll < 0.75 ? "ammo_box" : "jerrycan";
                        // Lốp tựa vào vật có pháp tuyến: dựng nghiêng sát chân tường, không thì nằm hay xếp chồng.
                        bool lean = prop == "tire" && a.Box != null && rand.Next() < 0.6;
                        // Lốp tựa: chân lốp cách mặt tường ~0,2 m.
                        var it = lean
                            ? Pose(prop, a.X - a.Nx * (a.Off - 0.2), a.Z - a.Nz * (a.Off - 0.2), a, true)
                            : Pose(prop, px, pz, a, false);
                        if (it == null) continue;
                        if (lean)
                        {
                            bool tooClose = false;
                            foreach (var i in cluster)
                                if (Sqr(i.X - it.X) + Sqr(i.Z - it.Z) < Sqr(0.45)) tooClose = true;
                            if (tooClose) continue;
                        }
                        cluster.Add(it);
                        if (prop == "tire" && !lean && rand.Next() < 0.4)
                            cluster.Add(new ClutterItem { Prop = prop, X = it.X, Y = it.Y + TireH, Z = it.Z, Yaw = rand.Next() * Math.PI * 2, Tilt = it.Tilt, Scale = it.Scale });
                    }
                    if (cluster.Count < 2) continue;
                    centers.Add(new Pt(a.X, a.Z));
                    output.AddRange(cluster);
                    left -= cluster.Count;
                }
            }
            return output.GetRange(0, Math.Min(Max, output.Count));
        }
    }
}
