// Mô phỏng hải chiến từng nhịp (TS: apps/server/src/battle/naval.ts): tàu lái / lặn / cháy (tickShip), trúng đạn và chìm
// (hitShip, sink), đâm nhau (collideShips), đạn pháo (tickShells), đạn phòng không (tickFlak), bom chìm (tickCharges),
// va chạm máy bay / ngư lôi / tên lửa với tàu (tickUnits). Không có Colyseus, không có Math.random: RNG được truyền vào
// (Func<double>), thứ tự gọi giữ như TS để chuỗi số ngẫu nhiên khớp khi chạy cùng hạt. Phần XP, tin nhắn, người bị
// thương, hiệu ứng hình chỉ nằm ở server / client và không port ở đây.
using System;
using System.Collections.Generic;
using System.Linq;
using TenTides.Core.MapGen;

namespace TenTides.Core.Naval
{
    /// <summary>Trạng thái một tàu trong mô phỏng (TS: ShipState + các Map riêng của Naval). Giá trị thực, không làm tròn.</summary>
    public sealed class ShipSim
    {
        public string Team;
        public ShipClass Cls;
        public double X, Y, Z, RotY, Speed;
        public double Hp, MaxHp;
        public bool Sunk, Dive;
        /// <summary>Độ sâu lặn muốn có (tàu ngầm).</summary>
        public double Depth = SubDepth;
        /// <summary>Dưỡng khí thực (0–100) và phần hiển thị (làm tròn, dùng để quyết định lặn tiếp hay không).</summary>
        public double AirReal = 100;
        public double AirShown = 100;
        public double Decoy;
        /// <summary>Máu thân tàu bị lửa đốt (phần lẻ giữ lại tới nhịp sau), theo team trong TS.</summary>
        public double BurnAcc;
        /// <summary>Máu từng bộ phận (phần trăm, mặc định 100).</summary>
        public readonly Dictionary<string, double> PartsHp = new Dictionary<string, double>();
        /// <summary>Cường độ đám cháy từng bộ phận; giữ thứ tự chèn như Map của JS (duyệt lửa theo thứ tự này).</summary>
        public readonly List<string> FireOrder = new List<string>();
        public readonly Dictionary<string, double> FireLevel = new Dictionary<string, double>();
        /// <summary>Vị trí điều khiển đang có người (chỉ số 0…), cho việc lái tàu và cuốn người xuống biển.</summary>
        public readonly HashSet<int> Crew = new HashSet<int>();

        public const double SubDepth = -9;

        public ShipPose Pose => new ShipPose(X, Y, Z, RotY);

        public double PartHp(string id) => PartsHp.TryGetValue(id, out var v) ? v : 100;

        public void SetPart(string id, double pct) => PartsHp[id] = Math.Max(0, Math.Min(100, pct));

        public bool PartOk(string id) => PartHp(id) > 0;

        public double FireOf(string id) => FireLevel.TryGetValue(id, out var v) ? v : 0;

        public bool HasFire(string id) => FireLevel.ContainsKey(id);

        /// <summary>Đặt cường độ lửa; ≤ 0 là tắt (TS: setFire naval.ts server 573-583).</summary>
        public void SetFire(string id, double v)
        {
            if (v <= 0)
            {
                FireLevel.Remove(id);
                FireOrder.Remove(id);
                return;
            }
            if (!FireLevel.ContainsKey(id)) FireOrder.Add(id);
            FireLevel[id] = Math.Min(100, v);
        }
    }

    /// <summary>Người chơi / máy trên biển, chỉ các trường mô phỏng cần (TS: PlayerState rút gọn).</summary>
    public sealed class DeckPlayer
    {
        public string Id, Team;
        public double X, Y, Z, RotY;
        public bool Alive = true, Swimming, Seated, Prone, Crouching;
    }

    /// <summary>Kết quả một lần trúng tàu (TS: hitShip server 1073-1113).</summary>
    public sealed class HitResult
    {
        /// <summary>Sát thương sau giáp, đã làm tròn (vào máu thân tàu).</summary>
        public double Dealt;
        public bool PartDestroyed;
        public bool Ignited;
        public bool Sunk;
    }

    public static class NavalSim
    {
        // ------------------------------------------------------------------ lái, lặn, cháy (tickShip)

        /// <summary>
        /// Một nhịp di chuyển của tàu (TS: tickShip server 1214-1261): máy hỏng còn 40% lực đẩy, cầu chỉ huy hỏng bẻ lái yếu;
        /// tàu chìm thì chìm dần và nghiêng (TS 1224-1228). Gọi trước khi xử lý lặn và cháy.
        /// </summary>
        public static void MoveShip(ShipSim s, double throttle, double rudder, double dt, bool battle, ITerrain terrain, double mapHalf)
        {
            var cls = s.Cls;
            if (s.Sunk)
            {
                s.Y = Math.Max(-cls.Deck - cls.Draft - 14, s.Y - dt * 0.8);
                s.Speed *= 1 - dt * 0.5;
                return;
            }
            double drive = s.PartOk("engine") ? 1 : 0.4;
            double steer = s.PartOk("bridge") ? 1 : 0.55;
            double th = battle ? throttle : 0;
            double rd = battle ? rudder : 0;
            var next = NavalMotion.ShipStep(cls, new ShipMotion(s.Pose, s.Speed), th, rd, dt, drive, steer,
                (x, z, r) => NavalMotion.ShipAground(cls, terrain, mapHalf, x, z, r));
            s.X = next.Pose.X;
            s.Z = next.Pose.Z;
            s.RotY = next.Pose.RotY;
            s.Speed = next.Speed;
        }

        /// <summary>
        /// Tàu ngầm lặn / nổi và dưỡng khí (TS: tickShip server 1239-1257). Trả về true nếu cần cuốn người trên boong xuống
        /// nước (y < −0,8) — lúc đó TS gọi sweepDeck; và dập hết lửa khi y < −3 (xử lý ở đây).
        /// </summary>
        public static bool DiveStep(ShipSim s, ITerrain terrain, double dt)
        {
            if (s.Cls.Id != "submarine") return false;
            if (s.AirShown <= 0) s.Dive = false;
            // Không lặn sâu quá đáy biển (sát đảo, bãi cạn).
            double floor = terrain.HeightAt(s.X, s.Z) + s.Cls.Draft + 3;
            double want = s.Dive ? Math.Min(NavalConst.SubShallow, Math.Max(s.Depth, floor)) : 0;
            s.Y += Math.Max(-NavalConst.SubRate * dt, Math.Min(NavalConst.SubRate * dt, want - s.Y));
            // Dưỡng khí tính số thực riêng; trạng thái (AirShown) là số đã làm tròn.
            double cur = s.AirReal;
            double air = s.Y < -4 ? cur - (100 / NavalConst.SubAir) * dt : cur + (100 / NavalConst.SubAir) * NavalConst.SubRecharge * dt;
            double a = Math.Max(0, Math.Min(100, air));
            s.AirReal = a;
            s.AirShown = JsMath.Round(a);
            if (s.Y < -3)
                foreach (var pid in s.FireOrder.ToList()) s.SetFire(pid, 0);
            return s.Y < -0.8;
        }

        /// <summary>
        /// Lửa trên tàu một nhịp (TS: tickShip server 1265-1313): đám cháy lớn dần, ăn máu bộ phận, lan sang bộ phận gần nhất
        /// (khi lửa > 70 và còn chỗ, xác suất FIRE.spread·dt), rồi lửa đốt máu thân tàu qua burnAcc. Trả về true nếu tàu
        /// hết máu vì cháy (gọi sink).
        /// </summary>
        public static bool BurnStep(ShipSim s, double dt, Func<double> rnd)
        {
            if (s.FireOrder.Count == 0) return false;
            var cls = s.Cls;
            double burn = 0;
            foreach (var pid in s.FireOrder.ToList())
            {
                double grown = Math.Min(100, s.FireOf(pid) + NavalConst.FireGrow * dt);
                burn += grown / 100;
                s.SetFire(pid, grown);
                var part = cls.Parts.Find(q => q.Id == pid);
                if (part != null && part.Kind != "section")
                {
                    double before = s.PartHp(pid);
                    if (before > 0) s.SetPart(pid, before - (NavalConst.FirePartBurn * grown * dt) / 100);
                }
                // Lửa lớn lan sang bộ phận gần nhất chưa cháy.
                if (grown > 70 && s.FireOrder.Count < NavalConst.FireMax && rnd() < NavalConst.FireSpread * dt)
                {
                    double[] pa = part != null ? new[] { part.At.X, part.At.Y, part.At.Z } : null;
                    var near = cls.Parts
                        .Where(q => q.Id != pid && !s.HasFire(q.Id))
                        .OrderBy(q => pa == null ? 0 : JsMath.Hypot(q.At.X - pa[0], q.At.Y - pa[1], q.At.Z - pa[2]))
                        .FirstOrDefault();
                    if (near != null) s.SetFire(near.Id, 25);
                }
            }
            double loss = burn * NavalConst.FireBurn * dt;
            s.BurnAcc += loss;
            double acc = s.BurnAcc;
            if (acc >= 1)
            {
                s.BurnAcc = acc - Math.Floor(acc);
                s.Hp = Math.Max(0, s.Hp - Math.Floor(acc));
                if (s.Hp <= 0) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ trúng đạn, chìm

        /// <summary>
        /// Trúng tàu ở `at` (thế giới): giáp nhân sát thương, trừ máu thân tàu (làm tròn), trừ máu bộ phận (bộ phận đặt tên,
        /// không có thì bộ phận gần `at`), có thể gây cháy (rnd luôn được gọi một lần, như Math.random() < fireChance của TS).
        /// Hết máu thì res.Sunk: người gọi gọi Sink. Hiệu ứng nổ lan (blast) và XP do server làm. TS: hitShip server 1073-1113.
        /// </summary>
        public static HitResult Hit(ShipSim s, string partId, double dmg, string weapon, double fireChance, Func<double> rnd, bool battle, V3 at)
        {
            var res = new HitResult();
            if (s.Sunk || !battle) return res;
            var cls = s.Cls;
            dmg *= NavalCombat.ArmorOf(cls.Id, weapon);
            s.Hp = Math.Max(0, s.Hp - JsMath.Round(dmg));
            res.Dealt = JsMath.Round(dmg);
            var part = cls.Parts.Find(p => p.Id == partId);
            if (part != null && part.Kind != "section")
            {
                double before = s.PartHp(part.Id);
                double after = Math.Max(0, before - (dmg / part.Hp) * 100);
                s.SetPart(part.Id, after);
                res.PartDestroyed = before > 0 && after == 0;
            }
            if (rnd() < fireChance)
            {
                var l = NavalGeometry.WorldToShip(s.Pose, at.X, at.Y, at.Z);
                string pid = part != null ? part.Id : NavalGeometry.PartAt(cls, l.X, l.Y, l.Z);
                double cur = s.FireOf(pid);
                if (cur < 30)
                {
                    s.SetFire(pid, 30);
                    res.Ignited = true;
                }
            }
            if (s.Hp <= 0) res.Sunk = true;
            return res;
        }

        /// <summary>
        /// Chìm (TS: sink server 1115-1136): tàu hết máu, máu 0; trả về các người trên tàu bị gục (hay có vị trí điều
        /// khiển, hay đứng trong vùng boong, không đang bơi). Không đổi người chơi.
        /// </summary>
        public static List<DeckPlayer> Sink(ShipSim s, IEnumerable<DeckPlayer> players)
        {
            var killed = new List<DeckPlayer>();
            if (s.Sunk) return killed;
            s.Sunk = true;
            s.Hp = 0;
            var cls = s.Cls;
            foreach (var p in players)
            {
                if (!p.Alive || p.Team != s.Team) continue;
                var l = NavalGeometry.WorldToShip(s.Pose, p.X, p.Y, p.Z);
                if (p.Seated || (Math.Abs(l.X) < cls.Beam / 2 + 2 && Math.Abs(l.Z) < cls.Length / 2 + 2 && !p.Swimming)) killed.Add(p);
            }
            return killed;
        }

        // ------------------------------------------------------------------ đâm nhau

        /// <summary>
        /// Hai tàu chồng lên nhau: đẩy ra, đâm nhau mất máu theo tốc độ (TS: collideShips server 1349-1378). Tàu ngầm lặn sâu hơn
        /// đáy tàu kia thì luồn qua. Trả về true nếu có va chạm xử lý; cập nhật a, b tại chỗ.
        /// </summary>
        public static bool Collide(ShipSim a, ShipSim b, double dt, bool battle, Func<double> rnd)
        {
            if (a == null || b == null || a.Sunk || b.Sunk) return false;
            var ca = a.Cls;
            var cb = b.Cls;
            if ((ca.Id == "submarine" && a.Y + ca.Deck < -cb.Draft - 1) || (cb.Id == "submarine" && b.Y + cb.Deck < -ca.Draft - 1)) return false;
            double d = JsMath.Hypot(a.X - b.X, a.Z - b.Z);
            double reach = (ca.Length + cb.Length) * 0.32;
            if (d >= reach || d < 1e-3) return false;
            double push = (reach - d) * 0.5;
            double nx = (b.X - a.X) / d;
            double nz = (b.Z - a.Z) / d;
            a.X -= nx * push;
            a.Z -= nz * push;
            b.X += nx * push;
            b.Z += nz * push;
            double rel = Math.Abs(a.Speed) + Math.Abs(b.Speed);
            if (rel > 3 && battle)
            {
                double dmg = rel * 30 * dt;
                // Trúng đầu tàu: nếu hết máu thì người gọi phải gọi Sink (TS hitShip làm việc đó).
                Hit(a, "bow", dmg, "torpedo", 0, rnd, battle, new V3(a.X, 2, a.Z));
                Hit(b, "bow", dmg, "torpedo", 0, rnd, battle, new V3(b.X, 2, b.Z));
            }
            a.Speed *= 1 - dt * 2;
            b.Speed *= 1 - dt * 2;
            return true;
        }

        // ------------------------------------------------------------------ đạn pháo, bom, đạn phòng không

        /// <summary>Đạn đang bay (TS: Shell server 83-97).</summary>
        public sealed class Shell
        {
            public V3 Pos, V;
            public double Life, Age;
            public string Owner, Team, From, Weapon;
            public double Scale = 1;
            public double G = 9.81;
        }

        public enum ShellOutcome { Flying, Ship, Water }

        public sealed class ShellResult
        {
            public ShellOutcome Outcome;
            /// <summary>Đạn còn bay: trạng thái kế tiếp. Trúng tàu: tàu và bộ phận. Rơi: điểm chạm nước / đảo.</summary>
            public Shell Next;
            public V3 At;
            public int ShipIndex = -1;
            public string Part;
            /// <summary>Rơi trên đảo (ground > 0.5): TS gọi room.explode, ở đây đánh dấu.</summary>
            public bool Explodes;
            /// <summary>Tàu ngầm đang lặn gần chỗ rơi: (chỉ số tàu, sát thương) — TS: hitShip(s, "mid", …).</summary>
            public List<(int ship, double dmg)> SubHits = new List<(int, double)>();
        }

        /// <summary>
        /// Một nhịp đạn pháo / bom (TS: tickShells server 1464-1499): theo đường đạn, dò tia trúng tàu (bỏ qua tàu mình lúc
        /// mới rời nòng, tàu ngầm lặn không bắt được), rồi rơi xuống nước / đảo. Trúng tàu: người gọi Hit với sát thương
        /// w.Damage·scale, cháy w.Fire, nổ w.Splash (TS impact).
        /// </summary>
        public static ShellResult ShellStep(Shell sh, IList<ShipSim> ships, ITerrain terrain, double dt)
        {
            sh.Age += dt;
            sh.Life -= dt;
            var from = sh.Pos;
            double g = sh.G;
            var to = NavalGeometry.BallisticAt(sh.Pos, sh.V, dt, g);
            var nv = new V3(sh.V.X, sh.V.Y - g * dt, sh.V.Z);
            var seg = new V3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
            double len = JsMath.Hypot(seg.X, seg.Y, seg.Z);
            var dir = new V3(seg.X / len, seg.Y / len, seg.Z / len);
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship.Sunk || (ship.Team == sh.From && sh.Age < 1.5)) continue;
                if (Submerged(ship)) continue;
                var hit = NavalGeometry.RayShip(ship.Cls, ship.Pose, from, dir, len);
                if (!hit.HasValue) continue;
                var h = hit.Value;
                var at = new V3(from.X + dir.X * h.T, from.Y + dir.Y * h.T, from.Z + dir.Z * h.T);
                return new ShellResult { Outcome = ShellOutcome.Ship, At = at, ShipIndex = i, Part = h.Part };
            }
            double ground = terrain.HeightAt(to.X, to.Z);
            if (to.Y <= Math.Max(0, ground) || sh.Life <= 0)
            {
                // Rơi xuống nước / đảo: tìm điểm chạm mặt nước dọc đoạn.
                double t = from.Y > 0 && to.Y < 0 ? from.Y / (from.Y - to.Y) : 1;
                var at = new V3(from.X + seg.X * t, Math.Max(0, ground), from.Z + seg.Z * t);
                var res = new ShellResult { Outcome = ShellOutcome.Water, At = at, Explodes = ground > 0.5 };
                // Trượt: tàu ngầm lặn gần đó chịu sức ép (TS: impact, server 1155-1171).
                var w = NavalWeapons.Of(sh.Weapon);
                for (int i = 0; i < ships.Count; i++)
                {
                    var s = ships[i];
                    if (s.Team == sh.Team || !Submerged(s) || s.Sunk) continue;
                    double d = JsMath.Hypot(at.X - s.X, at.Z - s.Z);
                    double reach = s.Cls.Length / 2 + w.Splash;
                    if (d < reach) res.SubHits.Add((i, w.Damage * 0.4 * (1 - d / reach)));
                }
                return res;
            }
            var next = new Shell { Pos = to, V = nv, Life = sh.Life, Age = sh.Age, Owner = sh.Owner, Team = sh.Team, From = sh.From, Weapon = sh.Weapon, Scale = sh.Scale, G = sh.G };
            return new ShellResult { Outcome = ShellOutcome.Flying, Next = next };
        }

        /// <summary>Tàu ngầm đang lặn sâu (TS: submerged server 1049-1051).</summary>
        public static bool Submerged(ShipSim s) => s.Cls.Id == "submarine" && s.Y < -4;

        /// <summary>Đạn phòng không / pháo máy bay (TS: Flak server 99-108).</summary>
        public sealed class Flak
        {
            public V3 Pos, V;
            public double Life;
            public string Owner, Team, From;
            public bool Jet;
        }

        /// <summary>Mục tiêu bay địch cho đạn phòng không: tên lửa hay máy bay (TS: units trong tickFlak).</summary>
        public sealed class AirTarget
        {
            public string Id, Team, Kind;
            public V3 Pos;
            public double Hp;
        }

        public enum FlakOutcome { Flying, Unit, Player, Ship, Gone }

        public sealed class FlakResult
        {
            public FlakOutcome Outcome;
            public Flak Next;
            /// <summary>Chỉ số mục tiêu (bay / người / tàu) trúng; tàu có bộ phận.</summary>
            public int Index = -1;
            public string Part;
            /// <summary>Máu tên lửa / máy bay bị trừ (đã đổi) hay sát thương người (đã nhân 2,4).</summary>
            public double Damage;
            /// <summary>Điểm đạn tới (dùng làm điểm trúng khi gọi Hit cho tàu).</summary>
            public V3 To;
        }

        /// <summary>
        /// Một nhịp đạn phòng không (TS: tickFlak server 1507-1559). Thứ tự dò: tên lửa / máy bay địch (ngòi nổ cận đích),
        /// người, thân tàu địch (trầy xước 3 máu, 50%). `targets` được cập nhật máu tại chỗ. rnd gọi đúng chỗ TS gọi Math.random.
        /// </summary>
        public static FlakResult FlakStep(Flak f, double dt, IList<AirTarget> air, IList<DeckPlayer> people, IList<ShipSim> ships, Func<double> rnd)
        {
            f.Life -= dt;
            var from = f.Pos;
            var to = new V3(from.X + f.V.X * dt, from.Y + f.V.Y * dt, from.Z + f.V.Z * dt);
            double jetDmg = NavalWeapons.Of("jetGun").Damage;
            double aaDmg = NavalWeapons.Of("aa").Damage;
            for (int i = 0; i < air.Count; i++)
            {
                var u = air[i];
                if (u.Team == f.Team || (u.Kind != "missile" && u.Kind != "plane")) continue;
                double r = u.Kind == "plane" ? 5 : 3;
                if (NavalGeometry.SegPointDist(from, to, u.Pos) > r) continue;
                double dmg = (f.Jet ? jetDmg : aaDmg) * (u.Kind == "missile" ? NavalConst.AaVsMissile : 1);
                u.Hp -= dmg;
                // Tên lửa: thỉnh thoảng một mảnh trúng đầu nổ, tên lửa nổ tung ngay.
                if (u.Kind == "missile" && rnd() < NavalConst.AaMissileLucky) u.Hp = 0;
                // Người gọi: u.Hp <= 0 thì tên lửa / máy bay rơi (downUnit).
                return new FlakResult { Outcome = FlakOutcome.Unit, Index = i, Damage = dmg, Next = null };
            }
            for (int i = 0; i < people.Count; i++)
            {
                var p = people[i];
                if (!p.Alive || p.Team == f.Team) continue;
                double cy = p.Y + (p.Prone ? 0.3 : p.Crouching ? 0.8 : 1.1);
                if (NavalGeometry.SegPointDist(from, to, new V3(p.X, cy, p.Z)) > 0.55) continue;
                return new FlakResult { Outcome = FlakOutcome.Player, Index = i, Damage = (f.Jet ? jetDmg : aaDmg) * 2.4 };
            }
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship.Team == f.Team || ship.Sunk || Submerged(ship)) continue;
                var seg = new V3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
                double len = JsMath.Hypot(seg.X, seg.Y, seg.Z);
                var hit = NavalGeometry.RayShip(ship.Cls, ship.Pose, from, new V3(seg.X / len, seg.Y / len, seg.Z / len), len);
                if (!hit.HasValue) continue;
                // Trầy xước: nửa số lần mới trúng (TS: Math.random() < 0.5).
                bool scratch = rnd() < 0.5;
                return new FlakResult { Outcome = FlakOutcome.Ship, Index = i, Part = hit.Value.Part, Damage = scratch ? NavalConst.SmallArmsShip : 0, To = to };
            }
            if (to.Y < 0 || f.Life <= 0) return new FlakResult { Outcome = FlakOutcome.Gone };
            f.Pos = to;
            f.V = new V3(f.V.X, f.V.Y - 9.81 * dt * 0.5, f.V.Z);
            return new FlakResult { Outcome = FlakOutcome.Flying, Next = f };
        }

        /// <summary>
        /// Bom chìm nổ (TS: tickCharges server 1561-1585): sát thương theo khoảng cách hộp tàu; tàu ngầm chịu đủ, tàu nổi chỉ
        /// chịu 35% dưới đáy. Trả về (chỉ số tàu, sát thương, bộ phận) cho từng tàu trong tầm.
        /// </summary>
        public static List<(int ship, double dmg, string part)> DepthBlast(double cx, double cy, double cz, string teamOwner, IList<ShipSim> ships)
        {
            var list = new List<(int, double, string)>();
            var w = NavalWeapons.Of("depth");
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship.Team == teamOwner || ship.Sunk) continue;
                var cls = ship.Cls;
                var l = NavalGeometry.WorldToShip(ship.Pose, cx, cy, cz);
                double dx = Math.Max(0, Math.Abs(l.X) - cls.Beam / 2);
                double dz = Math.Max(0, Math.Abs(l.Z) - cls.Length / 2);
                double dy = Math.Max(0, Math.Abs(l.Y + cls.Draft / 2) - cls.Draft / 2);
                double d = JsMath.Hypot(dx, dy, dz);
                if (d < w.Splash)
                    list.Add((i, w.Damage * (1 - d / w.Splash) * (cls.Id == "submarine" ? 1 : 0.35), NavalGeometry.PartAt(cls, l.X, l.Y, l.Z)));
            }
            return list;
        }

        /// <summary>
        /// Máy bay / tên lửa / ngư lôi chạm thân tàu (TS: tickUnits server 1600-1612): khối tàu nới ra 0,4 m (tên lửa 1 m);
        /// trả về (chỉ số tàu, bộ phận) hoặc null. Bỏ qua tàu cùng phe (máy bay bỏ qua cả tàu mẹ theo TS).
        /// </summary>
        public static (int ship, string part)? UnitShipHit(string kind, string team, V3 pos, IList<ShipSim> ships)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                if (ship.Sunk) continue;
                if (ship.Team == team && kind != "plane") continue;
                if (kind == "plane" && ship.Team == team) continue;
                var cls = ship.Cls;
                var l = NavalGeometry.WorldToShip(ship.Pose, pos.X, pos.Y, pos.Z);
                if (Math.Abs(l.X) > cls.Beam + 4 || Math.Abs(l.Z) > cls.Length / 2 + 6) continue;
                if (!NavalGeometry.InsideShip(cls, l.X, l.Y, l.Z, kind == "missile" ? 1 : 0.4)) continue;
                return (i, NavalGeometry.PartAt(cls, l.X, l.Y, l.Z));
            }
            return null;
        }
    }
}
