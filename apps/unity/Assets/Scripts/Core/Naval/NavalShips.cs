// Hình năm lớp chiến hạm (TS: packages/content/src/navalShips.ts, toàn bộ). Toạ độ riêng của tàu: x ngang (dương là mạn
// trái khi nhìn về mũi), y cao tính từ mặt nước, z dọc (dương là mũi). Mỗi hàm builder giữ đúng thứ tự gọi và phép tính
// của TS để số thực khớp từng bit (vector: CoreTests~/Vectors/naval.json).
using System;
using System.Collections.Generic;
using System.Linq;

namespace TenTides.Core.Naval
{
    /// <summary>Dáng thân tàu (TS: HullSpec navalShips.ts 9-25).</summary>
    public sealed class HullSpec
    {
        public double L, B, Deck, Draft, Sheer, SternSheer, BowStart, SternStart, Transom;
        /// <summary>Tàu ngầm: mặt cắt tròn, boong là sàn hẹp trên lưng.</summary>
        public bool Round;
    }

    /// <summary>Khối va chạm / trúng đạn (TS: ShipBox naval.ts 28-45). Pitch null = không nghiêng.</summary>
    public sealed class ShipBox
    {
        public double X, Y, Z, W, H, D;
        public double? Pitch;
        public string Mat;
        public bool Solid;
        public string Part;
        public bool Hidden;
    }

    /// <summary>Ụ vũ khí (TS: ShipMount naval.ts 47-58).</summary>
    public sealed class ShipMount
    {
        public string Weapon;
        public V3 Pivot;
        public double Rest, Arc;
        public int Barrels;
        public double Barrel;
    }

    /// <summary>Bộ phận trúng đạn (TS: ShipPart naval.ts 60-69). Hp là phần trăm (khoang: 99999, không hỏng).</summary>
    public sealed class ShipPart
    {
        public string Id, Name, Kind;
        public double Hp;
        public V3 At;
        public double R;
        public ShipMount Mount;
    }

    /// <summary>Vai trên tàu (TS: ShipRole naval.ts 71-83).</summary>
    public sealed class ShipRole
    {
        public string Role, Name, Brief;
        public V3 Station;
        public double Face;
        public string[] Weapons;
        public bool Helm;
    }

    /// <summary>Chi tiết chỉ để vẽ (TS: ShipDecor navalShips.ts 52-66). Null nghĩa là không đặt.</summary>
    public sealed class ShipDecor
    {
        public string Kind;
        public double X, Y, Z;
        public double? W, H, D, R, Rot, N;
        public string Mat, Part;
    }

    /// <summary>Lớp tàu đầy đủ (TS: ShipClass naval.ts 85-106).</summary>
    public sealed class ShipClass
    {
        public string Id, Name, Brief;
        public double Hp, Length, Beam, Deck, Draft, Speed, Reverse, Accel, Turn;
        public ShipRole[] Roles;
        public List<ShipPart> Parts;
        public List<ShipBox> Boxes;
        public HullSpec Hull;
        public List<ShipDecor> Decor;

        /// <summary>Bộ phận có ụ vũ khí `weapon` (TS: mountsOf naval.ts 239).</summary>
        public List<ShipPart> MountsOf(string weapon)
        {
            var list = new List<ShipPart>();
            foreach (var p in Parts) if (p.Mount != null && p.Mount.Weapon == weapon) list.Add(p);
            return list;
        }
    }

    public static class NavalShips
    {
        // ------------------------------------------------------------------ hình học dáng thân

        /// <summary>Nửa bề ngang thân tàu ở mặt boong tại z (TS: halfBeamAt navalShips.ts 69-80).</summary>
        public static double HalfBeamAt(HullSpec h, double z)
        {
            double hb = h.B / 2;
            if (z > h.BowStart)
            {
                double t = Math.Min(1, (z - h.BowStart) / (h.L / 2 - h.BowStart));
                return hb * Math.Pow(Math.Max(0, 1 - t * t), 0.62);
            }
            if (z < h.SternStart)
            {
                double t = Math.Min(1, (h.SternStart - z) / (h.L / 2 + h.SternStart));
                return hb * (1 - (1 - h.Transom) * t * t);
            }
            return hb;
        }

        /// <summary>Độ cao mặt boong chính tại z (TS: deckAt navalShips.ts 83-87).</summary>
        public static double DeckAt(HullSpec h, double z)
        {
            double f = Math.Max(0, z / (h.L / 2));
            double a = Math.Max(0, -z / (h.L / 2));
            return h.Deck + h.Sheer * Math.Pow(f, 2.2) + h.SternSheer * Math.Pow(a, 2.5);
        }

        // ------------------------------------------------------------------ khối dựng chung

        /// <summary>Thân tàu cắt lát dọc (TS: hullSlices navalShips.ts 94-129).</summary>
        private static void HullSlices(HullSpec h, List<ShipBox> outBoxes, double slice = 4, bool rails = true, double walkWidth = 3.4)
        {
            double step = slice;
            int n = (int)Math.Ceiling(h.L / step);
            double prevHw = -1;
            for (int i = 0; i < n; i++)
            {
                double z0 = -h.L / 2 + i * step;
                double z1 = Math.Min(h.L / 2, z0 + step);
                double zc = (z0 + z1) / 2;
                double hw = Math.Max(0.4, Math.Min(HalfBeamAt(h, z0), HalfBeamAt(h, z1)) - 0.12);
                double top = DeckAt(h, zc);
                string part = zc > h.L * 0.2 ? "bow" : zc < -h.L * 0.2 ? "stern" : "mid";
                if (h.Round)
                {
                    double walk = Math.Min(hw, walkWidth / 2);
                    outBoxes.Add(new ShipBox { X = 0, Y = (-h.Draft + 0.6) / 2, Z = zc, W = hw * 2, H = h.Draft + 0.6, D = z1 - z0 + 0.02, Mat = "hull", Solid = true, Part = part, Hidden = true });
                    outBoxes.Add(new ShipBox { X = 0, Y = (0.6 + top) / 2, Z = zc, W = walk * 2, H = top - 0.6, D = z1 - z0 + 0.02, Mat = "hull", Solid = true, Part = part, Hidden = true });
                    continue;
                }
                outBoxes.Add(new ShipBox { X = 0, Y = (top - h.Draft) / 2, Z = zc, W = hw * 2, H = top + h.Draft, D = z1 - z0 + 0.02, Mat = "hull", Solid = true, Part = part, Hidden = true });
                if (rails)
                {
                    foreach (double s in new[] { -1.0, 1.0 })
                    {
                        outBoxes.Add(new ShipBox { X = s * (hw - 0.05), Y = top + 0.55, Z = zc, W = 0.1, H = 1.1, D = z1 - z0 + 0.04, Mat = "rail", Solid = true });
                        // Vách nối hai đoạn lan can lệch nhau (mép boong thu hẹp về mũi, về đuôi): không lách ra ngoài được.
                        if (prevHw > 0 && Math.Abs(prevHw - hw) > 0.05)
                        {
                            double a = Math.Min(prevHw, hw);
                            double b = Math.Max(prevHw, hw);
                            outBoxes.Add(new ShipBox { X = s * (a + b) / 2, Y = top + 0.55, Z = z0, W = b - a + 0.1, H = 1.1, D = 0.1, Mat = "rail", Solid = true });
                        }
                    }
                    // Mũi, đuôi: thanh chắn ngang.
                    if (i == n - 1 || i == 0)
                        outBoxes.Add(new ShipBox { X = 0, Y = top + 0.55, Z = i == 0 ? z0 + 0.05 : z1 - 0.05, W = hw * 2, H = 1.1, D = 0.1, Mat = "rail", Solid = true });
                }
                prevHw = hw;
            }
        }

        private static void Block(List<ShipBox> outBoxes, double x, double y0, double z, double w, double h, double d, string part, string mat = "steel")
        {
            outBoxes.Add(new ShipBox { X = x, Y = y0 + h / 2, Z = z, W = w, H = h, D = d, Mat = mat, Solid = true, Part = part });
        }

        /// <summary>Lan can quanh mép sàn trên của một khối thượng tầng (TS: roofRails navalShips.ts 139-174).</summary>
        private static void RoofRails(List<ShipBox> outBoxes, double x, double top, double z, double w, double d, IList<double[]> gaps = null)
        {
            gaps = gaps ?? new List<double[]>();
            double y = top + 0.55;
            const double GAP = 1.2;
            // Một cạnh từ a tới b (theo trục dọc cạnh), cắt bỏ các khoảng quanh lối lên.
            void Edge(string along, double fixedCoord, double a, double b, List<double> holes)
            {
                // Sắp xếp ổn định như Array.sort của JS (List.Sort của C# không ổn định).
                var cuts = new List<double[]>();
                foreach (double c in holes) cuts.Add(new[] { c - GAP, c + GAP });
                cuts = cuts.OrderBy(c => c[0]).ToList();
                double from = a;
                void Put(double lo, double hi)
                {
                    if (hi - lo < 0.2) return;
                    double mid = (lo + hi) / 2;
                    if (along == "z") outBoxes.Add(new ShipBox { X = fixedCoord, Y = y, Z = mid, W = 0.1, H = 1.1, D = hi - lo, Mat = "rail", Solid = true });
                    else outBoxes.Add(new ShipBox { X = mid, Y = y, Z = fixedCoord, W = hi - lo, H = 1.1, D = 0.1, Mat = "rail", Solid = true });
                }
                foreach (var c in cuts)
                {
                    Put(from, Math.Min(b, c[0]));
                    from = Math.Max(from, c[1]);
                }
                Put(from, b);
            }
            double x0 = x - w / 2;
            double x1 = x + w / 2;
            double z0 = z - d / 2;
            double z1 = z + d / 2;
            // Lối lên gần cạnh nào thì chừa ở cạnh đó (gap trong phạm vi 2,5 m của cạnh gần nhất).
            List<double> Near(string side)
            {
                var res = new List<double>();
                foreach (var g in gaps)
                {
                    double gx = g[0], gz = g[1];
                    double dx0 = Math.Abs(gx - x0), dx1 = Math.Abs(gx - x1), dz0 = Math.Abs(gz - z0), dz1 = Math.Abs(gz - z1);
                    double best = Math.Min(Math.Min(dx0, dx1), Math.Min(dz0, dz1));
                    double dist = side == "x0" ? dx0 : side == "x1" ? dx1 : side == "z0" ? dz0 : dz1;
                    if (dist == best && best < 2.5) res.Add(side == "x0" || side == "x1" ? gz : gx);
                }
                return res;
            }
            Edge("z", x0 + 0.05, z0, z1, Near("x0"));
            Edge("z", x1 - 0.05, z0, z1, Near("x1"));
            Edge("x", z0 + 0.05, x0, x1, Near("z0"));
            Edge("x", z1 - 0.05, x0, x1, Near("z1"));
        }

        /// <summary>Cầu thang (dốc) từ độ cao y0 lên y1 dọc theo z (TS: stairs navalShips.ts 177-182).</summary>
        private static void Stairs(List<ShipBox> outBoxes, double x, double y0, double y1, double z0, double z1, double w = 1.4)
        {
            double rise = y1 - y0;
            double run = z1 - z0;
            double len = JsMath.Hypot(rise, run);
            outBoxes.Add(new ShipBox { X = x, Y = (y0 + y1) / 2 - 0.1, Z = (z0 + z1) / 2, W = w, H = 0.2, D = len, Pitch = -Math.Atan2(rise, run), Mat = "steel", Solid = true });
        }

        /// <summary>Bệ tháp pháo cố định (TS: barbette navalShips.ts 185-187).</summary>
        private static void Barbette(List<ShipBox> outBoxes, ShipMount m, string part, double size, double depth)
        {
            outBoxes.Add(new ShipBox { X = m.Pivot.X, Y = m.Pivot.Y - depth / 2, Z = m.Pivot.Z, W = size, H = depth, D = size, Mat = "dark", Solid = true, Part = part });
        }

        private static ShipRole Role(string r, string name, string brief, V3 station, double face, string[] weapons, bool helm = false)
        {
            return new ShipRole { Role = r, Name = name, Brief = brief, Station = station, Face = face, Weapons = weapons, Helm = helm };
        }

        /// <summary>Ba khoang (mũi, giữa, đuôi): không hỏng, chỉ là chỗ cháy (TS: sections navalShips.ts 193-200).</summary>
        private static List<ShipPart> Sections(HullSpec h, double deck)
        {
            double r = Math.Max(h.B * 0.75, 6);
            return new List<ShipPart>
            {
                new ShipPart { Id = "bow", Name = "Khoang mũi", Kind = "section", Hp = 99999, At = new V3(0, deck - 1, h.L * 0.33), R = r },
                new ShipPart { Id = "mid", Name = "Khoang giữa", Kind = "section", Hp = 99999, At = new V3(0, deck - 1, 0), R = r },
                new ShipPart { Id = "stern", Name = "Khoang đuôi", Kind = "section", Hp = 99999, At = new V3(0, deck - 1, -h.L * 0.35), R = r },
            };
        }

        /// <summary>Chi tiết chỉ để vẽ (TS: D, navalShips.ts 202).</summary>
        private static ShipDecor D(string kind, double x, double y, double z, double? w = null, double? h = null, double? d = null, double? r = null, double? rot = null, double? n = null, string mat = null, string part = null)
        {
            return new ShipDecor { Kind = kind, X = x, Y = y, Z = z, W = w, H = h, D = d, R = r, Rot = rot, N = n, Mat = mat, Part = part };
        }

        /// <summary>Cọc buộc dây, nắp hầm, cửa sổ thân tàu, neo: chi tiết boong chung cho tàu nổi (TS: deckDetail 205-219).</summary>
        private static void DeckDetail(HullSpec h, List<ShipDecor> decor, Func<double, bool> skip = null)
        {
            skip = skip ?? (_ => false);
            // Neo hai bên mũi.
            double za = h.L / 2 - h.L * 0.09;
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("anchor", s * (HalfBeamAt(h, za) - 0.1), DeckAt(h, za) - 1.6, za, r: Math.Max(0.7, h.B * 0.045), rot: s));
            // Cọc buộc dây dọc mép boong.
            for (double z = -h.L / 2 + 6; z < h.L / 2 - 8; z += 14)
            {
                if (skip(z)) continue;
                foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("cyl", s * (HalfBeamAt(h, z) - 1.1), DeckAt(h, z) + 0.3, z, r: 0.22, h: 0.6, mat: "dark"));
            }
            // Hàng cửa sổ tròn trên thân (dải tối).
            for (double z = -h.L / 2 + 10; z < h.L / 2 - 14; z += 2.6)
            {
                if (Math.Abs(z) > h.L * 0.38) continue;
                foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("window", s * (HalfBeamAt(h, z) + 0.02), DeckAt(h, z) - 1.4, z, w: 0.06, h: 0.45, d: 0.45, mat: "glass", n: 1));
            }
        }

        /// <summary>Chân vịt, bánh lái dưới đuôi (TS: propulsion navalShips.ts 222-231).</summary>
        private static void Propulsion(HullSpec h, List<ShipDecor> decor, int screws)
        {
            double z = -h.L / 2 + h.L * 0.05;
            double y = -h.Draft * 0.7;
            double r = Math.Min(h.Draft * 0.32, 2.6);
            for (int i = 0; i < screws; i++)
            {
                double x = screws == 1 ? 0 : (i - (screws - 1) / 2.0) * (h.B * 0.28);
                decor.Add(D("prop", x, y, z, r: r));
            }
            decor.Add(D("fin", 0, y, z - r - 0.6, w: 0.4, h: h.Draft * 0.7, d: r * 1.6, mat: "dark"));
        }

        private static ShipMount Gun(string weapon, double z, double y, double rest, double arc, int barrels, double barrel) =>
            new ShipMount { Weapon = weapon, Pivot = new V3(0, y, z), Rest = rest, Arc = arc, Barrels = barrels, Barrel = barrel };

        private static ShipMount Aa(double x, double y, double z, double rest, double arc, int barrels, double barrel) =>
            new ShipMount { Weapon = "aa", Pivot = new V3(x, y, z), Rest = rest, Arc = arc, Barrels = barrels, Barrel = barrel };

        private static ShipMount Torp(double x, double y, double z, double rest, double arc, int barrels, double barrel) =>
            new ShipMount { Weapon = "torpedo", Pivot = new V3(x, y, z), Rest = rest, Arc = arc, Barrels = barrels, Barrel = barrel };

        private static void AddAaBoxes(List<ShipBox> boxes, IList<ShipMount> aas, double w, double h, double d, double yOff)
        {
            for (int i = 0; i < aas.Count; i++)
            {
                var m = aas[i];
                boxes.Add(new ShipBox { X = m.Pivot.X, Y = m.Pivot.Y - yOff, Z = m.Pivot.Z, W = w, H = h, D = d, Mat = "dark", Solid = true, Part = "aa" + (i + 1) });
            }
        }

        // ------------------------------------------------------------------ thiết giáp hạm

        private static ShipClass Battleship()
        {
            var h = new HullSpec { L = 170, B = 30, Deck = 7, Draft = 9.5, Sheer = 3.6, SternSheer = 0.6, BowStart = 28, SternStart = -46, Transom = 0.62 };
            var boxes = new List<ShipBox>();
            var decor = new List<ShipDecor>();
            HullSlices(h, boxes);
            Func<double, double> dk = z => DeckAt(h, z);
            var t1 = Gun("bbGun", 54, dk(54) + 2.4, 0, 2.4, 3, 18);
            var t2 = Gun("bbGun", 36, dk(36) + 6, 0, 2.4, 3, 18);
            var t3 = Gun("bbGun", -58, dk(-58) + 2.4, Math.PI, 2.4, 3, 18);
            Barbette(boxes, t1, "t1", 11, 5);
            Barbette(boxes, t2, "t2", 11, 8.5);
            Barbette(boxes, t3, "t3", 11, 5);

            // Thượng tầng: tầng 1 rộng (sàn đi lại quanh ống khói), tháp chỉ huy, buồng lái, tháp quan sát, thượng tầng sau.
            double D1 = dk(0);
            double s1z = -4, s1d = 52, s1w = 20, s1h = 4.6;
            Block(boxes, 0, D1, s1z, s1w, s1h, s1d, "mid");
            double top1 = D1 + s1h;
            RoofRails(boxes, 0, top1, s1z, s1w, s1d, new List<double[]> { new[] { 8, s1z - s1d / 2 } });
            Block(boxes, 0, top1, 13, 13, 4, 18, "bridge");
            double top2 = top1 + 4;
            Block(boxes, 0, top2, 16.5, 10, 3.4, 9, "bridge", "glass");
            double top3 = top2 + 3.4;
            boxes.Add(new ShipBox { X = 0, Y = top3 + 0.15, Z = 16.5, W = 11, H = 0.3, D = 10, Mat = "deck", Solid = true, Part = "bridge" });
            RoofRails(boxes, 0, top3 + 0.3, 16.5, 11, 10, new List<double[]> { new[] { -3.2, 11.5 } });
            // Tháp quan sát (cột ăn-ten ba chân) trên buồng lái.
            Block(boxes, 0, top3 + 0.3, 20, 3.2, 9, 3.2, "bridge", "steel");
            decor.Add(D("box", 0, top3 + 9.6, 20, w: 6, h: 1.2, d: 5, mat: "steel", part: "bridge"));
            decor.Add(D("mast", 0, top3 + 10.2, 20, h: 11, r: 0.35, part: "radar"));
            decor.Add(D("radar", 0, top3 + 17.5, 20, w: 5, part: "radar"));
            decor.Add(D("dish", 0, top3 + 12, 21.2, r: 1.4, rot: 0.3, part: "radar"));
            decor.Add(D("flag", 0, top3 + 21, 20, h: 2.2));
            // Cửa kính buồng lái, kính phía trước tháp chỉ huy.
            decor.Add(D("window", 0, top2 + 2.3, 21.05, w: 9.4, h: 1.1, d: 0.06, mat: "glass"));
            decor.Add(D("window", 0, top1 + 2.6, 22.05, w: 11, h: 0.8, d: 0.06, mat: "glass"));
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("window", s * 5.03, top2 + 2.3, 16.5, w: 0.06, h: 1.1, d: 8, mat: "glass"));
            // Hai ống khói (buồng máy) và cột ăn-ten chính phía sau.
            foreach (double fz in new[] { -7.0, -20.0 })
            {
                Block(boxes, 0, top1, fz, 5.4, 9.5, 7.4, "engine", "dark");
                decor.Add(D("funnel", 0, top1, fz, w: 6, d: 8, h: 10.5, rot: 0.06, part: "engine"));
            }
            decor.Add(D("mast", 0, top1, -26, h: 18, r: 0.4));
            decor.Add(D("radar", 0, top1 + 15, -26, w: 3.6));
            // Thượng tầng sau, cần cẩu và máy phóng thuỷ phi cơ ở đuôi.
            Block(boxes, 0, dk(-38), -38, 12, 3.6, 12, "mid");
            RoofRails(boxes, 0, dk(-38) + 3.6, -38, 12, 12);
            decor.Add(D("box", 0, dk(-38) + 3.6, -38, w: 4, h: 3, d: 4, mat: "steel"));
            decor.Add(D("dish", 0, dk(-38) + 7.2, -38, r: 1.2, rot: 0.4));
            decor.Add(D("crane", 0, dk(-76), -76, h: 9, d: 14, rot: Math.PI * 0.85));
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("box", s * 8, dk(-70) + 0.6, -70, w: 1.2, h: 1.2, d: 14, mat: "dark", rot: s * 0.3));
            decor.Add(D("jet", -8, dk(-70) + 1.8, -70, rot: 0.3, r: 0.6));
            // Pháo phụ 127 ly hai bên tầng 1 (chỉ để vẽ), đèn pha, xuồng cứu sinh.
            foreach (double s in new[] { -1.0, 1.0 })
            {
                foreach (double z in new[] { 8.0, -2.0, -14.0 }) decor.Add(D("gun", s * 8.3, top1, z, w: 3.2, d: 3.6, h: 1.8, n: 2, r: 5.5, rot: s * Math.PI / 2));
                decor.Add(D("light", s * 5.6, top2, 21, r: 0.6));
                foreach (double z in new[] { -28.0, -33.0 }) decor.Add(D("boat", s * 8.6, top1 + 1.4, z, w: 2.4, d: 8.5));
            }
            // Cầu thang: boong chính → tầng 1 (sau), tầng 1 → tháp chỉ huy, tháp chỉ huy → nóc buồng lái.
            Stairs(boxes, 8, dk(-41), top1, -41.5, s1z - s1d / 2 + 0.6, 1.6);
            Stairs(boxes, 4, top1, top2, -1.5, 4.6, 1.4);
            Stairs(boxes, -3.2, top2, top3 + 0.3, 6.6, 12.1, 1.3);

            // Phòng không 40 ly bốn nòng: hai bên tầng 1 phía trước, phía sau, và boong đuôi.
            var aas = new List<ShipMount>
            {
                Aa(8.4, top1 + 1, 18, Math.PI / 2, 1.9, 4, 3.2),
                Aa(-8.4, top1 + 1, 18, -Math.PI / 2, 1.9, 4, 3.2),
                Aa(8.4, top1 + 1, -24, Math.PI / 2, 1.9, 4, 3.2),
                Aa(-8.4, top1 + 1, -24, -Math.PI / 2, 1.9, 4, 3.2),
                Aa(9.5, dk(-50) + 1, -50, Math.PI * 0.7, 1.9, 4, 3.2),
                Aa(-9.5, dk(-50) + 1, -50, -Math.PI * 0.7, 1.9, 4, 3.2),
            };
            AddAaBoxes(boxes, aas, 3, 1, 3, 0.5);
            var tp1 = Torp(12.6, D1 + 0.9, 30, Math.PI / 2, 0.85, 3, 6);
            var tp2 = Torp(-12.6, D1 + 0.9, 30, -Math.PI / 2, 0.85, 3, 6);
            boxes.Add(new ShipBox { X = 12.6, Y = D1 + 0.45, Z = 30, W = 1.8, H = 0.9, D = 4, Mat = "dark", Solid = true, Part = "tp1" });
            boxes.Add(new ShipBox { X = -12.6, Y = D1 + 0.45, Z = 30, W = 1.8, H = 0.9, D = 4, Mat = "dark", Solid = true, Part = "tp2" });
            DeckDetail(h, decor);
            Propulsion(h, decor, 4);

            var parts = Sections(h, h.Deck);
            parts.Add(new ShipPart { Id = "bridge", Name = "Cầu chỉ huy", Kind = "bridge", Hp = 750, At = new V3(0, top2 + 1.5, 16), R = 7 });
            parts.Add(new ShipPart { Id = "engine", Name = "Buồng máy", Kind = "engine", Hp = 850, At = new V3(0, top1 + 3, -13), R = 8 });
            parts.Add(new ShipPart { Id = "radar", Name = "Ra-đa", Kind = "radar", Hp = 260, At = new V3(0, top3 + 16, 20), R = 3.5 });
            parts.Add(new ShipPart { Id = "t1", Name = "Tháp pháo 1", Kind = "turret", Hp = 680, At = t1.Pivot, R = 6.5, Mount = t1 });
            parts.Add(new ShipPart { Id = "t2", Name = "Tháp pháo 2", Kind = "turret", Hp = 680, At = t2.Pivot, R = 6.5, Mount = t2 });
            parts.Add(new ShipPart { Id = "t3", Name = "Tháp pháo 3", Kind = "turret", Hp = 680, At = t3.Pivot, R = 6.5, Mount = t3 });
            for (int i = 0; i < aas.Count; i++) parts.Add(new ShipPart { Id = "aa" + (i + 1), Name = "Phòng không " + (i + 1), Kind = "aa", Hp = 170, At = aas[i].Pivot, R = 2.6, Mount = aas[i] });
            parts.Add(new ShipPart { Id = "tp1", Name = "Ống phóng ngư lôi trái", Kind = "torpedo", Hp = 280, At = tp1.Pivot, R = 3, Mount = tp1 });
            parts.Add(new ShipPart { Id = "tp2", Name = "Ống phóng ngư lôi phải", Kind = "torpedo", Hp = 280, At = tp2.Pivot, R = 3, Mount = tp2 });

            return new ShipClass
            {
                Id = "battleship",
                Name = "Thiết giáp hạm",
                Brief = "Dài 170 m, máu trâu, ba tháp pháo chính 406 ly (mỗi tháp ba nòng) bắn xa nhất, sáu ổ phòng không, ngư lôi hai mạn. Chậm, quay chậm.",
                Hp = 13500,
                Length = h.L,
                Beam = h.B,
                Deck = h.Deck,
                Draft = h.Draft,
                Speed = 14.5,
                Reverse = 4.5,
                Accel = 0.8,
                Turn = 0.05,
                Roles = new[]
                {
                    Role("captain", "Thuyền trưởng", "Lái tàu (W/S tốc độ, A/D bẻ lái), bắn ngư lôi hai mạn (chuột trái).", new V3(0, top3 + 0.3, 14), 0, new[] { "torpedo" }, true),
                    Role("gunner", "Pháo thủ chính", "Ba tháp pháo chính: ngắm vào mặt biển, máy tự tính góc nâng; chuột trái bắn loạt.", new V3(5.5, top1, -26), 0, new[] { "bbGun" }),
                    Role("aa", "Phòng không", "Sáu ổ pháo phòng không: bắn máy bay, tên lửa, lính trên boong tàu địch.", new V3(-7.6, top1, 0), -Math.PI / 2, new[] { "aa" }),
                },
                Parts = parts,
                Boxes = boxes,
                Hull = h,
                Decor = decor,
            };
        }

        // ------------------------------------------------------------------ tàu khu trục

        private static ShipClass Destroyer()
        {
            var h = new HullSpec { L = 115, B = 12.5, Deck = 5, Draft = 4.6, Sheer = 2.4, SternSheer = 0.3, BowStart = 16, SternStart = -36, Transom = 0.68 };
            var boxes = new List<ShipBox>();
            var decor = new List<ShipDecor>();
            HullSlices(h, boxes, slice: 3);
            Func<double, double> dk = z => DeckAt(h, z);
            var g1 = Gun("ddGun", 38, dk(38) + 1.6, 0, 2.5, 2, 6.5);
            var g2 = Gun("ddGun", -42, dk(-42) + 1.6, Math.PI, 2.5, 2, 6.5);
            // Thượng tầng giữa: tầng 1, buồng lái kính, cột ra-đa; nhà sau đỡ tháp pháo bắn vượt.
            double D1 = dk(18);
            Block(boxes, 0, D1, 19, 8, 3.2, 14, "mid");
            double top1 = D1 + 3.2;
            RoofRails(boxes, 0, top1, 19, 8, 14, new List<double[]> { new[] { 2.4, 12 } });
            Block(boxes, 0, top1, 21, 6, 2.6, 7, "bridge", "glass");
            double top2 = top1 + 2.6;
            boxes.Add(new ShipBox { X = 0, Y = top2 + 0.15, Z = 21, W = 6.6, H = 0.3, D = 7.6, Mat = "deck", Solid = true, Part = "bridge" });
            RoofRails(boxes, 0, top2 + 0.3, 21, 6.6, 7.6, new List<double[]> { new[] { -2.4, 17.2 } });
            decor.Add(D("window", 0, top1 + 1.6, 24.55, w: 5.6, h: 0.9, d: 0.06, mat: "glass"));
            decor.Add(D("mast", 0, top2 + 0.3, 19.5, h: 12, r: 0.25, part: "radar"));
            decor.Add(D("radar", 0, top2 + 9, 19.5, w: 3.2, part: "radar"));
            decor.Add(D("flag", 0, top2 + 12.3, 19.5, h: 1.6));
            Block(boxes, 0, top2 + 0.3, 19.2, 0.8, 4, 0.8, "radar", "dark");
            Block(boxes, 0, dk(-28), -28, 6, 2.6, 10, "mid");
            double topA = dk(-28) + 2.6;
            var g3 = Gun("ddGun", -30, topA + 1.5, Math.PI, 2.3, 2, 6.5);
            Barbette(boxes, g1, "g1", 4.6, 2.4);
            Barbette(boxes, g2, "g2", 4.6, 2.4);
            Barbette(boxes, g3, "g3", 4.6, 1.6);
            // Hai ống khói nghiêng, ống phóng ngư lôi giữa tàu, giá bom chìm ở đuôi.
            foreach (double fz in new[] { 4.0, -8.0 })
            {
                Block(boxes, 0, dk(fz), fz, 3, 6, 4, "engine", "dark");
                decor.Add(D("funnel", 0, dk(fz), fz, w: 3.4, d: 4.6, h: 7.2, rot: 0.12, part: "engine"));
            }
            var tpm = Torp(0, dk(-17) + 1, -17, Math.PI / 2, Math.PI, 4, 7);
            boxes.Add(new ShipBox { X = 0, Y = dk(-17) + 0.45, Z = -17, W = 2.4, H = 0.9, D = 2.4, Mat = "dark", Solid = true, Part = "tp1" });
            var dc = new ShipMount { Weapon = "depth", Pivot = new V3(0, dk(-54) + 0.7, -54), Rest = Math.PI, Arc = 0.2, Barrels = 2, Barrel = 1 };
            foreach (double s in new[] { -1.0, 1.0 }) boxes.Add(new ShipBox { X = s * 2.2, Y = dk(-54) + 0.6, Z = -54, W = 1.2, H = 1.2, D = 4, Mat = "dark", Solid = true, Part = "dc" });
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("cyl", s * 4.5, dk(-46) + 0.6, -46, r: 0.35, h: 1.2, mat: "dark", part: "dc"));
            // Phòng không: hai bên tầng 1, một ụ trên bệ cao giữa hai ống khói.
            var aas = new List<ShipMount>
            {
                Aa(3.1, top1 + 0.9, 14, Math.PI / 2, 1.9, 2, 2.8),
                Aa(-3.1, top1 + 0.9, 14, -Math.PI / 2, 1.9, 2, 2.8),
                Aa(0, dk(-1) + 2.6, -1.5, Math.PI, 1.9, 2, 2.8),
            };
            AddAaBoxes(boxes, aas, 2, 1, 2, 0.5);
            boxes.Add(new ShipBox { X = 0, Y = dk(-1) + 0.8, Z = -1.5, W = 2, H = 1.6, D = 2, Mat = "steel", Solid = true });
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("boat", s * 4.6, dk(-2) + 1.6, -4, w: 1.6, d: 6));
            // Cầu thang: boong → tầng 1 (sau), tầng 1 → nóc buồng lái.
            Stairs(boxes, 2.4, dk(8), top1, 7.2, 12.6, 1.2);
            Stairs(boxes, -2.4, top1, top2 + 0.3, 13.4, 17.8, 1.0);
            DeckDetail(h, decor);
            Propulsion(h, decor, 2);

            var parts = Sections(h, h.Deck);
            parts.Add(new ShipPart { Id = "bridge", Name = "Cầu chỉ huy", Kind = "bridge", Hp = 460, At = new V3(0, top1 + 1.5, 21), R = 4.5 });
            parts.Add(new ShipPart { Id = "engine", Name = "Buồng máy", Kind = "engine", Hp = 520, At = new V3(0, dk(-2) + 2, -2), R = 6 });
            parts.Add(new ShipPart { Id = "radar", Name = "Ra-đa", Kind = "radar", Hp = 190, At = new V3(0, top2 + 9, 19.5), R = 2.6 });
            parts.Add(new ShipPart { Id = "g1", Name = "Tháp pháo mũi", Kind = "turret", Hp = 380, At = g1.Pivot, R = 3.2, Mount = g1 });
            parts.Add(new ShipPart { Id = "g2", Name = "Tháp pháo đuôi", Kind = "turret", Hp = 380, At = g2.Pivot, R = 3.2, Mount = g2 });
            parts.Add(new ShipPart { Id = "g3", Name = "Tháp pháo sau", Kind = "turret", Hp = 380, At = g3.Pivot, R = 3.2, Mount = g3 });
            parts.Add(new ShipPart { Id = "tp1", Name = "Ống phóng ngư lôi", Kind = "torpedo", Hp = 260, At = tpm.Pivot, R = 2.8, Mount = tpm });
            parts.Add(new ShipPart { Id = "dc", Name = "Giá bom chìm", Kind = "depth", Hp = 220, At = dc.Pivot, R = 3, Mount = dc });
            for (int i = 0; i < aas.Count; i++) parts.Add(new ShipPart { Id = "aa" + (i + 1), Name = "Phòng không " + (i + 1), Kind = "aa", Hp = 150, At = aas[i].Pivot, R = 2, Mount = aas[i] });

            return new ShipClass
            {
                Id = "destroyer",
                Name = "Tàu khu trục",
                Brief = "Như thiết giáp hạm thu nhỏ: ba tháp pháo 127 ly bắn nhanh (sát thương thấp hơn), ngư lôi bốn ống, bom chìm diệt tàu ngầm. Nhanh, quay gắt, máu mỏng.",
                Hp = 8000,
                Length = h.L,
                Beam = h.B,
                Deck = h.Deck,
                Draft = h.Draft,
                Speed = 20,
                Reverse = 5.5,
                Accel = 1.6,
                Turn = 0.1,
                Roles = new[]
                {
                    Role("captain", "Thuyền trưởng", "Lái tàu, bắn ngư lôi (chuột trái), ném bom chìm vào tàu ngầm gần (chuột phải).", new V3(0, top2 + 0.3, 21.6), 0, new[] { "torpedo", "depth" }, true),
                    Role("gunner", "Pháo thủ", "Ba tháp pháo 127 ly: ngắm mặt biển, chuột trái bắn.", new V3(0, top1, 14.4), 0, new[] { "ddGun" }),
                    Role("aa", "Phòng không", "Ba ổ phòng không: máy bay, tên lửa, lính trên boong địch.", new V3(-4.2, dk(-12), -12), -Math.PI / 2, new[] { "aa" }),
                },
                Parts = parts,
                Boxes = boxes,
                Hull = h,
                Decor = decor,
            };
        }

        // ------------------------------------------------------------------ tàu tên lửa

        private static ShipClass Cruiser()
        {
            var h = new HullSpec { L = 140, B = 17, Deck = 6, Draft = 7, Sheer = 2.6, SternSheer = 0.2, BowStart = 22, SternStart = -46, Transom = 0.82 };
            var boxes = new List<ShipBox>();
            var decor = new List<ShipDecor>();
            HullSlices(h, boxes);
            Func<double, double> dk = z => DeckAt(h, z);
            // Giếng phóng thẳng đứng mũi, đuôi (ô nắp phẳng mặt boong).
            Func<double, ShipMount> vls = z => new ShipMount { Weapon = "missile", Pivot = new V3(0, dk(z) + 0.3, z), Rest = 0, Arc = Math.PI, Barrels = 1, Barrel = 1 };
            var v1 = vls(42);
            var v2 = vls(-46);
            foreach (var pair in new[] { new KeyValuePair<string, ShipMount>("v1", v1), new KeyValuePair<string, ShipMount>("v2", v2) })
            {
                var m = pair.Value;
                boxes.Add(new ShipBox { X = 0, Y = m.Pivot.Y - 0.15, Z = m.Pivot.Z, W = 6.4, H = 0.3, D = 8, Mat = "dark", Solid = true, Part = pair.Key });
                decor.Add(D("cells", 0, m.Pivot.Y, m.Pivot.Z, w: 6, d: 7.6, n: 8, part: pair.Key));
            }
            // Nhà trước (ra-đa mảng pha bốn mặt, buồng lái trên nóc), nhà sau; hai cụm ống khói vuông.
            double DF = dk(18);
            Block(boxes, 0, DF, 19, 13, 7, 30, "mid");
            double topF = DF + 7;
            RoofRails(boxes, 0, topF, 19, 13, 30, new List<double[]> { new[] { -3.0, 4 } });
            Block(boxes, 0, topF, 28.5, 11, 3, 9, "bridge", "glass");
            double topB = topF + 3;
            boxes.Add(new ShipBox { X = 0, Y = topB + 0.15, Z = 28.5, W = 11.4, H = 0.3, D = 9.4, Mat = "deck", Solid = true, Part = "bridge" });
            RoofRails(boxes, 0, topB + 0.3, 28.5, 11.4, 9.4, new List<double[]> { new[] { 0.0, 23.8 } });
            decor.Add(D("window", 0, topF + 2, 33.05, w: 10.4, h: 1, d: 0.06, mat: "glass"));
            var panels = new[] { new[] { 0, 34.05, 0 }, new[] { 6.55, 22, Math.PI / 2 }, new[] { -6.55, 22, -Math.PI / 2 } };
            foreach (var p in panels) decor.Add(D("panel", p[0], DF + 4.6, p[1], r: 2.4, rot: p[2], part: "radar"));
            double DA = dk(-20);
            Block(boxes, 0, DA, -20, 12, 6, 28, "mid");
            double topA = DA + 6;
            RoofRails(boxes, 0, topA, -20, 12, 28, new List<double[]> { new[] { 3.0, -6 } });
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("panel", s * 6.05, DA + 3.6, -10, r: 2.2, rot: s * Math.PI / 2, part: "radar"));
            Block(boxes, 0, topF, 12, 2.6, 4, 2.6, "radar", "steel");
            decor.Add(D("mast", 0, topF + 4, 12, h: 9, r: 0.3, part: "radar"));
            decor.Add(D("radar", 0, topF + 10, 12, w: 4.4, part: "radar"));
            decor.Add(D("dish", 0, topF + 6.5, 12.9, r: 0.9, rot: 0.2, part: "radar"));
            decor.Add(D("flag", 0, topF + 13.2, 12, h: 1.8));
            decor.Add(D("mast", 0, topA, -14, h: 8, r: 0.3));
            decor.Add(D("dish", 0, topA + 6, -14, r: 1.1, rot: 0.5));
            foreach (var fp in new[] { new[] { 6, topF }, new[] { -31, topA } })
            {
                double fz = fp[0], fy = fp[1];
                Block(boxes, 0, fy, fz, 4.2, 3.4, 3.4, "engine", "dark");
                foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("funnel", s * 1.2, fy, fz, w: 1.8, d: 3.2, h: 3.8, rot: 0, part: "engine"));
            }
            // Pháo 127 ly tự động mũi, đuôi (chỉ để vẽ), sàn trực thăng đuôi.
            decor.Add(D("gun", 0, dk(56), 56, w: 3.4, d: 4.4, h: 2.2, n: 1, r: 7, rot: 0));
            decor.Add(D("gun", 0, dk(-36), -36, w: 3.4, d: 4.4, h: 2.2, n: 1, r: 7, rot: Math.PI));
            decor.Add(D("pad", 0, dk(-58) + 0.03, -58, r: 6));
            // Phòng không (pháo bắn nhanh) và ống phóng mồi nhử.
            var aas = new List<ShipMount>
            {
                Aa(0, topB + 1.2, 31.6, 0, 2.6, 1, 2.6),
                Aa(4.8, topA + 1, -31, Math.PI / 2, 1.9, 1, 2.6),
                Aa(-4.8, topA + 1, -31, -Math.PI / 2, 1.9, 1, 2.6),
            };
            AddAaBoxes(boxes, aas, 2, 1.2, 2, 0.6);
            var dec = new ShipMount { Weapon = "decoy", Pivot = new V3(5, topF + 0.5, 8), Rest = Math.PI / 2, Arc = Math.PI, Barrels = 2, Barrel = 1 };
            boxes.Add(new ShipBox { X = 5, Y = topF + 0.3, Z = 8, W = 1.6, H = 0.6, D = 1.6, Mat = "dark", Solid = true, Part = "decoy" });
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("boat", s * 7.4, dk(0) + 1.4, 0, w: 2, d: 6.5));
            // Cầu thang: boong → nhà trước (lên từ phía sau), boong → nhà sau (xuống về phía trước), nhà trước → nóc buồng lái.
            Stairs(boxes, -3, dk(-4), topF, -4.5, 4.6, 1.4);
            Stairs(boxes, 3, topA, dk(0), -6.6, 3.4, 1.4);
            Stairs(boxes, 0, topF, topB + 0.3, 17.5, 24.4, 1.2);
            DeckDetail(h, decor, z => Math.Abs(z - 42) < 5 || Math.Abs(z + 46) < 5);
            Propulsion(h, decor, 2);

            var parts = Sections(h, h.Deck);
            parts.Add(new ShipPart { Id = "bridge", Name = "Cầu chỉ huy", Kind = "bridge", Hp = 560, At = new V3(0, topF + 1.5, 28.5), R = 5.5 });
            parts.Add(new ShipPart { Id = "engine", Name = "Buồng máy", Kind = "engine", Hp = 620, At = new V3(0, DF, -2), R = 7 });
            parts.Add(new ShipPart { Id = "radar", Name = "Ra-đa", Kind = "radar", Hp = 280, At = new V3(0, topF + 7, 12), R = 3.5 });
            parts.Add(new ShipPart { Id = "v1", Name = "Giếng phóng mũi", Kind = "vls", Hp = 480, At = v1.Pivot, R = 4.2, Mount = v1 });
            parts.Add(new ShipPart { Id = "v2", Name = "Giếng phóng đuôi", Kind = "vls", Hp = 480, At = v2.Pivot, R = 4.2, Mount = v2 });
            parts.Add(new ShipPart { Id = "decoy", Name = "Ống phóng mồi nhử", Kind = "decoy", Hp = 200, At = dec.Pivot, R = 1.8, Mount = dec });
            for (int i = 0; i < aas.Count; i++) parts.Add(new ShipPart { Id = "aa" + (i + 1), Name = "Phòng không " + (i + 1), Kind = "aa", Hp = 160, At = aas[i].Pivot, R = 2, Mount = aas[i] });

            return new ShipClass
            {
                Id = "cruiser",
                Name = "Tàu tên lửa",
                Brief = "Hai cụm giếng phóng tên lửa chống hạm: người phóng nhìn từ đầu tên lửa, tự lái vào mục tiêu (tên lửa bay chậm, phòng không bắn hạ được). Hoa tiêu lái tàu, phóng mồi nhử, ra-đa soi tàu ngầm.",
                Hp = 9000,
                Length = h.L,
                Beam = h.B,
                Deck = h.Deck,
                Draft = h.Draft,
                Speed = 17.5,
                Reverse = 5,
                Accel = 1.2,
                Turn = 0.075,
                Roles = new[]
                {
                    Role("navigator", "Hoa tiêu", "Lái tàu; chuột phải phóng mồi nhử (lừa tên lửa, ngư lôi địch); ra-đa soi tàu ngầm trong 450 m.", new V3(0, topB + 0.3, 27), 0, new[] { "decoy" }, true),
                    Role("missile", "Sĩ quan tên lửa", "Chuột trái phóng tên lửa, nhìn từ đầu tên lửa, rê chuột lái vào tàu địch. Tránh lưới phòng không.", new V3(4.2, topF, 17), 0, new[] { "missile" }),
                    Role("aa", "Phòng không", "Ba ổ pháo bắn nhanh: máy bay, tên lửa, lính trên boong địch.", new V3(0, topA, -22), Math.PI, new[] { "aa" }),
                },
                Parts = parts,
                Boxes = boxes,
                Hull = h,
                Decor = decor,
            };
        }

        // ------------------------------------------------------------------ tàu sân bay

        private static ShipClass Carrier()
        {
            var h = new HullSpec { L = 220, B = 34, Deck = 10, Draft = 10.5, Sheer = 1.2, SternSheer = 0, BowStart = 50, SternStart = -82, Transom = 0.82 };
            const double FD = 20;
            var boxes = new List<ShipBox>();
            var decor = new List<ShipDecor>();
            HullSlices(h, boxes, slice: 5, rails: false);
            // Vách nhà chứa máy bay hai bên, sàn bay rộng chìa ra hai mạn (phần chéo bên trái là đường hạ cánh).
            foreach (double s in new[] { -1.0, 1.0 })
                boxes.Add(new ShipBox { X = s * 16.4, Y = (h.Deck + FD) / 2, Z = 0, W = 1, H = FD - h.Deck, D = 186, Mat = "hull", Solid = true, Part = "mid", Hidden = true });
            double[] deckMain = { 1, 2, 50, 212 }; // x, z, w, d
            double[] deckAngle = { 29.5, -35, 7, 90 };
            foreach (var p in new[] { deckMain, deckAngle })
                boxes.Add(new ShipBox { X = p[0], Y = FD - 0.5, Z = p[1], W = p[2], H = 1, D = p[3], Mat = "flight", Solid = true, Part = "mid" });
            // Vách nhà chứa nhìn thấy được: men theo mép thân từ boong thân lên tới gầm sàn bay, mỗi bên vài cửa nhà chứa.
            double z0 = -h.L / 2 + 4;
            double z1 = h.L / 2 - 8;
            double step = 6;
            foreach (double sd in new[] { -1.0, 1.0 })
            {
                for (double z = z0; z < z1; z += step)
                {
                    double za = z;
                    double zb = Math.Min(z1, z + step);
                    double xa = sd * Math.Max(1, HalfBeamAt(h, za) - 0.35);
                    double xb = sd * Math.Max(1, HalfBeamAt(h, zb) - 0.35);
                    double bas = Math.Min(DeckAt(h, za), DeckAt(h, zb)) - 0.2;
                    decor.Add(D("box", (xa + xb) / 2, bas, (za + zb) / 2, w: 0.6, h: FD - 0.9 - bas, d: JsMath.Hypot(xb - xa, zb - za) + 0.15, rot: Math.Atan2(xb - xa, zb - za), mat: "hull"));
                }
                foreach (double z in new[] { -50.0, -10.0, 30.0 }) decor.Add(D("box", sd * (h.B / 2 - 0.02), h.Deck + 1.2, z, w: 0.1, h: 6.5, d: 16, mat: "dark"));
            }
            // Vách đầu (mũi) và đuôi nhà chứa.
            foreach (double z in new[] { z0, z1 })
                decor.Add(D("box", 0, DeckAt(h, z) - 0.2, z, w: Math.Max(2, 2 * HalfBeamAt(h, z) - 0.7), h: FD - 0.9 - DeckAt(h, z) + 0.2, d: 0.6, mat: "hull"));
            // Tầng hành lang dưới sàn bay, giá đỡ chéo dưới phần chìa ra.
            decor.Add(D("box", deckMain[0], FD - 3.4, deckMain[1], w: deckMain[2] - 2, h: 2.4, d: deckMain[3] - 4, mat: "hull"));
            for (double z = -90; z <= 90; z += 18)
            {
                double hb = HalfBeamAt(h, z);
                foreach (double sd in new[] { -1.0, 1.0 })
                {
                    double edge = sd > 0 ? deckMain[0] + deckMain[2] / 2 - 2 : deckMain[0] - deckMain[2] / 2 + 2;
                    double span = Math.Abs(edge) - hb;
                    if (span < 2) continue;
                    double len = JsMath.Hypot(span, 7);
                    // Thanh chéo từ mạn thân (thấp) vươn ra mép sàn (cao): nghiêng quanh trục dọc tàu.
                    decor.Add(D("strut", sd * (hb + span / 2), FD - 7.4, z, w: 1, h: len, d: 1, rot: -sd * Math.Atan2(span, 7), mat: "dark"));
                }
            }
            // Lan can quanh mép sàn bay.
            double railY = FD + 0.55;
            boxes.Add(new ShipBox { X = -23.95, Y = railY, Z = deckMain[1], W = 0.1, H = 1.1, D = deckMain[3], Mat = "rail", Solid = true });
            boxes.Add(new ShipBox { X = 25.95, Y = railY, Z = (108 + -80 + 10) / 2.0 + 20, W = 0.1, H = 1.1, D = 98, Mat = "rail", Solid = true });
            boxes.Add(new ShipBox { X = 25.95, Y = railY, Z = -92, W = 0.1, H = 1.1, D = 24, Mat = "rail", Solid = true });
            boxes.Add(new ShipBox { X = 32.95, Y = railY, Z = deckAngle[1], W = 0.1, H = 1.1, D = deckAngle[3], Mat = "rail", Solid = true });
            foreach (double z in new[] { deckAngle[1] - deckAngle[3] / 2, deckAngle[1] + deckAngle[3] / 2 })
                boxes.Add(new ShipBox { X = 29.5, Y = railY, Z = z, W = 7, H = 1.1, D = 0.1, Mat = "rail", Solid = true });
            foreach (double z in new[] { deckMain[1] - deckMain[3] / 2 + 0.05, deckMain[1] + deckMain[3] / 2 - 0.05 })
                boxes.Add(new ShipBox { X = deckMain[0], Y = railY, Z = z, W = deckMain[2], H = 1.1, D = 0.1, Mat = "rail", Solid = true });
            // Đảo chỉ huy bên mạn phải: hai tầng, buồng lái kính, cột ra-đa cao, ống khói.
            double IX = -19.5;
            Block(boxes, IX, FD, 4, 7, 6, 40, "bridge", "steel");
            double top1 = FD + 6;
            RoofRails(boxes, IX, top1, 4, 7, 40, new List<double[]> { new[] { IX, -16.0 } });
            Block(boxes, IX - 0.5, top1, 4, 5, 3.6, 20, "bridge", "glass");
            double top2 = top1 + 3.6;
            boxes.Add(new ShipBox { X = IX - 0.5, Y = top2 + 0.15, Z = 4, W = 5.6, H = 0.3, D = 20.6, Mat = "deck", Solid = true, Part = "bridge" });
            RoofRails(boxes, IX - 0.5, top2 + 0.3, 4, 5.6, 20.6, new List<double[]> { new[] { IX - 0.5, -6.3 } });
            decor.Add(D("window", IX + 2.03, top1 + 2.2, 4, w: 0.06, h: 1, d: 19, mat: "glass"));
            decor.Add(D("window", IX - 0.5, top1 + 2.2, 14.03, w: 4.6, h: 1, d: 0.06, mat: "glass"));
            Block(boxes, IX - 0.5, top2 + 0.3, 11, 1.6, 6, 1.6, "radar", "steel");
            decor.Add(D("mast", IX - 0.5, top2 + 6.3, 11, h: 9, r: 0.35, part: "radar"));
            decor.Add(D("radar", IX - 0.5, top2 + 13, 11, w: 5.2, part: "radar"));
            decor.Add(D("dish", IX - 0.5, top2 + 9, 12, r: 1.5, rot: 0.3, part: "radar"));
            decor.Add(D("flag", IX - 0.5, top2 + 15.6, 11, h: 2));
            Block(boxes, IX, top1, 20, 4.6, 4.2, 5.4, "engine", "dark");
            decor.Add(D("funnel", IX, top1, 20, w: 5, d: 6, h: 5, rot: 0.04, part: "engine"));
            // Máy phóng hai đường ở mũi, đường băng chéo, máy bay đậu đuôi mạn phải, thang nâng máy bay.
            var cat = new ShipMount { Weapon = "jetGun", Pivot = new V3(8, FD + 0.1, 72), Rest = 0, Arc = 0.1, Barrels = 1, Barrel = 1 };
            boxes.Add(new ShipBox { X = 8, Y = FD + 0.05, Z = 72, W = 1.2, H = 0.1, D = 60, Mat = "accent", Solid = false, Part = "cat" });
            decor.Add(D("box", -6, FD + 0.03, 74, w: 1.2, h: 0.06, d: 56, mat: "accent"));
            foreach (var p in new[] { new[] { -14.0, -60 }, new[] { -14.0, -72 }, new[] { -14.0, -84 }, new[] { -6.0, -66 }, new[] { -6.0, -78 }, new[] { -14.0, 40 }, new[] { -14.0, 52 } })
                decor.Add(D("jet", p[0], FD, p[1], rot: -Math.PI * 0.62, r: 1));
            foreach (double z in new[] { -40.0, 30.0 }) decor.Add(D("box", -21, FD + 0.02, z, w: 6, h: 0.04, d: 14, mat: "steel"));
            for (int i = 0; i < 4; i++) decor.Add(D("wire", 14, FD + 0.04, -58 + i * 9.0, w: 26, rot: 0.15));
            // Phòng không trên các ụ chìa ra mép sàn bay.
            var aas = new List<ShipMount>
            {
                Aa(24.5, FD + 1, 96, Math.PI / 2, 1.7, 2, 2.8),
                Aa(-22.5, FD + 1, 92, -Math.PI / 2, 1.7, 2, 2.8),
                Aa(31.5, FD + 1, -20, Math.PI / 2, 1.7, 2, 2.8),
                Aa(-22.5, FD + 1, -36, -Math.PI / 2, 1.7, 2, 2.8),
                Aa(23, FD + 1, -98, Math.PI * 0.8, 1.7, 2, 2.8),
                Aa(-21, FD + 1, -98, -Math.PI * 0.8, 1.7, 2, 2.8),
            };
            AddAaBoxes(boxes, aas, 2.2, 1, 2.2, 0.5);
            Func<double, ShipMount> tp = s => Torp(s * 16.8, h.Deck - 2, -30, s * Math.PI / 2, 0.85, 2, 4);
            // Cầu thang: sàn bay → tầng 1 đảo (từ phía sau), tầng 1 → nóc buồng lái.
            Stairs(boxes, IX, FD, top1, -24, -15.4, 1.8);
            Stairs(boxes, IX - 0.5, top1, top2 + 0.3, -12.5, -5.7, 1.4);
            DeckDetail(h, decor);
            Propulsion(h, decor, 4);

            var parts = Sections(h, h.Deck + 4);
            parts.Add(new ShipPart { Id = "bridge", Name = "Đảo chỉ huy", Kind = "bridge", Hp = 680, At = new V3(IX, top1, 4), R = 7 });
            parts.Add(new ShipPart { Id = "engine", Name = "Buồng máy", Kind = "engine", Hp = 800, At = new V3(0, h.Deck - 2, -14), R = 9 });
            parts.Add(new ShipPart { Id = "radar", Name = "Ra-đa", Kind = "radar", Hp = 250, At = new V3(IX - 0.5, top2 + 12, 11), R = 3 });
            parts.Add(new ShipPart { Id = "cat", Name = "Máy phóng", Kind = "catapult", Hp = 540, At = cat.Pivot, R = 6, Mount = cat });
            for (int i = 0; i < aas.Count; i++) parts.Add(new ShipPart { Id = "aa" + (i + 1), Name = "Phòng không " + (i + 1), Kind = "aa", Hp = 170, At = aas[i].Pivot, R = 2.2, Mount = aas[i] });
            parts.Add(new ShipPart { Id = "tp1", Name = "Ống phóng ngư lôi trái", Kind = "torpedo", Hp = 260, At = tp(1).Pivot, R = 3, Mount = tp(1) });
            parts.Add(new ShipPart { Id = "tp2", Name = "Ống phóng ngư lôi phải", Kind = "torpedo", Hp = 260, At = tp(-1).Pivot, R = 3, Mount = tp(-1) });

            return new ShipClass
            {
                Id = "carrier",
                Name = "Tàu sân bay",
                Brief = "Dài 220 m. Phi công cất cánh tiêm kích bom từ sàn bay (súng 20 ly, ba quả bom 500 kg, bay sát tàu mẹ để nạp lại). Sáu ổ súng phòng không. Thuyền trưởng lái tàu, bắn ngư lôi.",
                Hp = 10500,
                Length = h.L,
                Beam = 66,
                Deck = FD,
                Draft = h.Draft,
                Speed = 15.5,
                Reverse = 4.5,
                Accel = 0.8,
                Turn = 0.045,
                Roles = new[]
                {
                    Role("captain", "Thuyền trưởng", "Lái tàu (W/S tốc độ, A/D bẻ lái), bắn ngư lôi hai mạn (chuột trái).", new V3(IX - 0.5, top2 + 0.3, 2), 0, new[] { "torpedo" }, true),
                    Role("pilot", "Phi công", "Đứng ở máy phóng, chuột trái cất cánh cả phi đội. Bay theo hướng chuột, W/S ga, chuột trái súng; 1–4 chọn bom, bom chùm, ngư lôi, rocket, chuột phải thả / bắn; F bỏ máy bay.", new V3(14, FD, 64), 0, new[] { "jetGun", "bomb" }),
                    Role("aa", "Phòng không", "Sáu ổ súng máy phòng không: bắn máy bay, tên lửa, lính trên boong địch.", new V3(18, FD, -30), Math.PI / 2, new[] { "aa" }),
                },
                Parts = parts,
                Boxes = boxes,
                Hull = h,
                Decor = decor,
            };
        }

        // ------------------------------------------------------------------ tàu ngầm

        private static ShipClass Submarine()
        {
            var h = new HullSpec { L = 96, B = 8.6, Deck = 1.8, Draft = 7.2, Sheer = 0.4, SternSheer = 0, BowStart = 30, SternStart = -26, Transom = 0.05, Round = true };
            var boxes = new List<ShipBox>();
            var decor = new List<ShipDecor>();
            HullSlices(h, boxes, slice: 3, walkWidth: 5.2);
            // Tháp chỉ huy (sail), kính tiềm vọng, cột ăn-ten, cánh lặn trên tháp, thang lên.
            Block(boxes, 0, h.Deck, 14, 3.2, 6, 12, "bridge", "hull");
            double top = h.Deck + 6;
            boxes.Add(new ShipBox { X = 0, Y = top + 0.15, Z = 14, W = 3.4, H = 0.3, D = 12.4, Mat = "deck", Solid = true, Part = "bridge" });
            Block(boxes, 0, top + 0.3, 18.5, 0.4, 3.4, 0.4, "scope", "dark");
            decor.Add(D("cyl", 0, top + 0.3, 17.2, r: 0.18, h: 4.2, mat: "dark", part: "scope"));
            decor.Add(D("cyl", 0.5, top + 0.3, 16, r: 0.12, h: 2.6, mat: "dark"));
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("fin", s * 3, top - 1.5, 15.5, w: 3, h: 0.25, d: 2.2, mat: "hull"));
            decor.Add(D("flag", 0.6, top + 2.9, 16, h: 1.2));
            Stairs(boxes, 0, h.Deck, top + 0.3, 1.4, 8.4, 1.1);
            // Pháo boong phía sau tháp (để vẽ), cánh lặn mũi, bánh lái, cánh đuôi chữ thập, chân vịt.
            decor.Add(D("gun", 0, h.Deck, -4, w: 1.8, d: 2.4, h: 1.2, n: 1, r: 4, rot: 0));
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("fin", s * 4.6, -1.2, 36, w: 2.6, h: 0.25, d: 2.2, mat: "hull"));
            foreach (double s in new[] { -1.0, 1.0 }) decor.Add(D("fin", s * 2.6, -2.3, -45, w: 3, h: 0.25, d: 2.6, mat: "hull"));
            decor.Add(D("fin", 0, -2.3, -45, w: 0.25, h: 6, d: 2.6, mat: "hull"));
            decor.Add(D("prop", 0, -2.3, -47.4, r: 1.6));
            // Cửa ống phóng ngư lôi ở mũi.
            foreach (var p in new[] { new[] { -1.1, -1.4 }, new[] { 1.1, -1.4 }, new[] { -1.1, -2.8 }, new[] { 1.1, -2.8 } })
                decor.Add(D("cyl", p[0], p[1], 46.4, r: 0.42, h: 0.2, mat: "dark", rot: 1));
            var bow = Torp(0, -1.8, h.L / 2 - 3, 0, 0.6, 2, 2);
            Func<double, double, ShipMount> gt = (z, rest) => new ShipMount { Weapon = "gtorpedo", Pivot = new V3(0, -1.8, z), Rest = rest, Arc = 0.4, Barrels = 1, Barrel = 2 };
            var g1 = gt(h.L / 2 - 6, 0);
            var g2 = gt(-h.L / 2 + 6, Math.PI);

            var parts = Sections(h, h.Deck);
            parts.Add(new ShipPart { Id = "bridge", Name = "Tháp chỉ huy", Kind = "bridge", Hp = 430, At = new V3(0, h.Deck + 3, 14), R = 4.5 });
            parts.Add(new ShipPart { Id = "engine", Name = "Buồng máy", Kind = "engine", Hp = 460, At = new V3(0, -1.5, -22), R = 5 });
            parts.Add(new ShipPart { Id = "scope", Name = "Kính tiềm vọng", Kind = "periscope", Hp = 150, At = new V3(0, top + 2.5, 18), R = 1.8 });
            parts.Add(new ShipPart { Id = "tb", Name = "Ống ngư lôi mũi", Kind = "torpedo", Hp = 300, At = bow.Pivot, R = 3, Mount = bow });
            parts.Add(new ShipPart { Id = "gt1", Name = "Ống dẫn đường mũi", Kind = "torpedo", Hp = 260, At = g1.Pivot, R = 2.6, Mount = g1 });
            parts.Add(new ShipPart { Id = "gt2", Name = "Ống dẫn đường đuôi", Kind = "torpedo", Hp = 260, At = g2.Pivot, R = 2.6, Mount = g2 });

            return new ShipClass
            {
                Id = "submarine",
                Name = "Tàu ngầm",
                Brief = "Lặn (C) để tàng hình, tránh pháo và tên lửa (chỉ ngư lôi, bom chìm, đạn nổ sát mới trúng); dưỡng khí có hạn. Hai sĩ quan ngư lôi dẫn đường lái ngư lôi bằng chuột; thuyền trưởng ngắm kính tiềm vọng bắn ngư lôi thẳng.",
                Hp = 5200,
                Length = h.L,
                Beam = h.B,
                Deck = h.Deck,
                Draft = h.Draft,
                Speed = 13.5,
                Reverse = 4,
                Accel = 1,
                Turn = 0.08,
                Roles = new[]
                {
                    Role("captain", "Thuyền trưởng", "Lái tàu, C lặn / nổi, ngắm kính tiềm vọng bắn hai ngư lôi mũi (chuột trái).", new V3(0, top + 0.3, 13.4), 0, new[] { "torpedo" }, true),
                    Role("torpedo", "Sĩ quan ngư lôi mũi", "Chuột trái phóng ngư lôi dẫn đường, rê chuột lái theo mục tiêu.", new V3(0, h.Deck, 30), 0, new[] { "gtorpedo" }),
                    Role("torpedo", "Sĩ quan ngư lôi đuôi", "Chuột trái phóng ngư lôi dẫn đường từ đuôi, rê chuột lái theo mục tiêu.", new V3(0, h.Deck, -18), Math.PI, new[] { "gtorpedo" }),
                },
                Parts = parts,
                Boxes = boxes,
                Hull = h,
                Decor = decor,
            };
        }

        // ------------------------------------------------------------------ cổng vào

        private static readonly Lazy<ShipClass> BattleshipCache = new Lazy<ShipClass>(Battleship);
        private static readonly Lazy<ShipClass> CarrierCache = new Lazy<ShipClass>(Carrier);
        private static readonly Lazy<ShipClass> CruiserCache = new Lazy<ShipClass>(Cruiser);
        private static readonly Lazy<ShipClass> SubmarineCache = new Lazy<ShipClass>(Submarine);
        private static readonly Lazy<ShipClass> DestroyerCache = new Lazy<ShipClass>(Destroyer);

        /// <summary>Tra lớp tàu theo mã; mã lạ thì thiết giáp hạm (TS: shipClass naval.ts 234-236).</summary>
        public static ShipClass Get(string id)
        {
            switch (id)
            {
                case "carrier": return CarrierCache.Value;
                case "cruiser": return CruiserCache.Value;
                case "submarine": return SubmarineCache.Value;
                case "destroyer": return DestroyerCache.Value;
                default: return BattleshipCache.Value;
            }
        }
    }
}
