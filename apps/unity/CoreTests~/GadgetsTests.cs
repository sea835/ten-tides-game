// Đối chiếu Core/Gadgets với (1) vector do scripts/unity/vectors/gadgets.ts sinh từ TS gốc (sai số 1e-9, số nguyên và
// chuỗi khớp tuyệt đối), (2) kịch bản đáp số tính tay từ đọc TS (ghi dòng), gồm luật không khớp với yêu cầu ban đầu
// (bờ bao cát không bắt lưới; syringe không hồi máu). System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Tests;
using TenTides.Core.Weapons;

namespace TenTides.Core.Gadgets.Tests
{
    public class GadgetsTests
    {
        private const double Tol = 1e-9;

        private static readonly Lazy<JsonElement> Doc = new Lazy<JsonElement>(() => Vectors.Load("gadgets.json").Clone());

        private static JsonElement V(string name) => Doc.Value.GetProperty(name);

        private static double D(JsonElement e, string key) => e.GetProperty(key).GetDouble();

        private static double D(JsonElement e) => e.GetDouble();

        private static string S(JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : e.GetString();

        private static V3 P3(JsonElement e) => new V3(D(e, "x"), D(e, "y"), D(e, "z"));

        private static V3 A3(JsonElement e) => new V3(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());

        private static void Near(double expected, double actual, string what) =>
            Assert.That(actual, Is.EqualTo(expected).Within(Tol), what);

        private static void NearV(V3 expected, V3 actual, string what)
        {
            Near(expected.X, actual.X, what + ".x");
            Near(expected.Y, actual.Y, what + ".y");
            Near(expected.Z, actual.Z, what + ".z");
        }

        // Hàm cao giống hệt bản TS (gadgets.ts dùng cùng biểu thức nên khớp từng bit).
        private static double HeightAt(double x, double z) => 0.5 + 0.04 * x - 0.03 * z + 0.002 * x * z + 0.0005 * x * x;

        private static BattleBox ReadBox(JsonElement b) => new BattleBox
        {
            X = D(b, "x"), Y = D(b, "y"), Z = D(b, "z"), W = D(b, "w"), H = D(b, "h"), D = D(b, "d"),
            Rot = D(b, "rot"), Pitch = D(b, "pitch"),
            Mat = Enum.Parse<BoxMat>(b.GetProperty("mat").GetString(), true),
            Solid = b.GetProperty("solid").GetBoolean(),
            Part = Enum.Parse<BoxPart>(b.GetProperty("part").GetString(), true),
        };

        private static BoxIndex IndexOf(IEnumerable<BattleBox> boxes) => Boxes.BuildIndex(boxes.ToList(), 16);

        private static double FloorAt(BoxIndex idx, double x, double yTop, double z) => Floor.Below(idx, HeightAt, x, yTop, z);

        private sealed class FlatTerrain : ISnapTerrain
        {
            public SnapCell Cell(int i, int j) => new SnapCell(0, 0);
            public bool Blocked(int i, int j) => false;
        }

        private static SnapPiece PieceOf(JsonElement p) => new SnapPiece
        {
            Kind = p.GetProperty("kind").GetString(),
            I = p.GetProperty("i").GetInt32(),
            J = p.GetProperty("j").GetInt32(),
            Level = p.GetProperty("level").GetInt32(),
            Side = p.GetProperty("side").GetInt32(),
            Dir = p.GetProperty("dir").GetInt32(),
        };

        private static void SamePiece(JsonElement want, SnapPiece got, string what)
        {
            Assert.That(got.Kind, Is.EqualTo(want.GetProperty("kind").GetString()), what + ".kind");
            Assert.That(got.I, Is.EqualTo(want.GetProperty("i").GetInt32()), what + ".i");
            Assert.That(got.J, Is.EqualTo(want.GetProperty("j").GetInt32()), what + ".j");
            Assert.That(got.Level, Is.EqualTo(want.GetProperty("level").GetInt32()), what + ".level");
            Assert.That(got.Side, Is.EqualTo(want.GetProperty("side").GetInt32()), what + ".side");
            Assert.That(got.Dir, Is.EqualTo(want.GetProperty("dir").GetInt32()), what + ".dir");
        }

        // ================================================================== vector

        [Test]
        public void Tables_MatchExportedSource()
        {
            var g = V("tables").GetProperty("gadgets");
            foreach (string id in GadgetCatalog.GadgetIdList)
            {
                var want = g.GetProperty(id);
                var got = GadgetCatalog.Get(id);
                Assert.That(got.Name, Is.EqualTo(want.GetProperty("name").GetString()), id + ".name");
                Assert.That(got.Icon, Is.EqualTo(want.GetProperty("icon").GetString()), id + ".icon");
                Assert.That(got.Info, Is.EqualTo(want.GetProperty("info").GetString()), id + ".info");
                Assert.That(got.Charges, Is.EqualTo(want.GetProperty("charges").GetInt32()), id + ".charges");
                Near(D(want, "cooldown"), got.Cooldown, id + ".cooldown");
            }
            foreach (var want in V("tables").GetProperty("classes").EnumerateArray())
            {
                string id = want.GetProperty("id").GetString();
                var got = ClassCatalog.Get(id);
                Assert.That(got, Is.Not.Null, id);
                Assert.That(got.Name, Is.EqualTo(want.GetProperty("name").GetString()), id + ".name");
                Assert.That(got.Icon, Is.EqualTo(want.GetProperty("icon").GetString()), id + ".icon");
                Assert.That(got.Info, Is.EqualTo(want.GetProperty("info").GetString()), id + ".info");
                Assert.That(got.Role, Is.EqualTo(want.GetProperty("role").GetString()), id + ".role");
                Assert.That(got.Sight, Is.EqualTo(want.GetProperty("sight").GetString()), id + ".sight");
                Assert.That(got.Outfit, Is.EqualTo(S(want.GetProperty("outfit"))), id + ".outfit");
                Assert.That(got.Guns, Is.EqualTo(want.GetProperty("guns").EnumerateArray().Select(e => e.GetString()).ToArray()), id + ".guns");
                Assert.That(got.Extras, Is.EqualTo(want.GetProperty("extras").EnumerateArray().Select(e => e.GetString()).ToArray()), id + ".extras");
                Assert.That(got.Gadgets, Is.EqualTo(want.GetProperty("gadgets").EnumerateArray().Select(e => e.GetString()).ToArray()), id + ".gadgets");
                var sf = want.GetProperty("sightFor");
                if (sf.ValueKind == JsonValueKind.Null) Assert.That(got.SightFor, Is.Null, id + ".sightFor");
                else
                    foreach (var kv in sf.EnumerateObject())
                        Assert.That(ClassCatalog.ClassSight(got, kv.Name), Is.EqualTo(kv.Value.GetString()), id + ".sightFor." + kv.Name);
            }
            foreach (var kv in V("tables").GetProperty("throwables").EnumerateObject())
            {
                var t = Throwables.All[kv.Name];
                Assert.That(t.Name, Is.EqualTo(kv.Value.GetProperty("name").GetString()), kv.Name + ".name");
                Assert.That(t.Price, Is.EqualTo(kv.Value.GetProperty("price").GetInt32()), kv.Name + ".price");
                Assert.That(t.Max, Is.EqualTo(kv.Value.GetProperty("max").GetInt32()), kv.Name + ".max");
            }
        }

        [Test]
        public void Constants_MatchExportedSource()
        {
            var c = V("tables").GetProperty("consts");
            Near(D(c.GetProperty("ADRENALINE"), "seconds"), GadgetConst.AdrenalineSeconds, "ADRENALINE.seconds");
            Near(D(c.GetProperty("ADRENALINE"), "speed"), GadgetConst.AdrenalineSpeed, "ADRENALINE.speed");
            Near(D(c.GetProperty("M203"), "velocity"), GadgetConst.M203Velocity, "M203.velocity");
            Near(D(c.GetProperty("M203"), "radius"), GadgetConst.M203Radius, "M203.radius");
            Near(D(c.GetProperty("M203"), "damage"), GadgetConst.M203Damage, "M203.damage");
            Near(D(c.GetProperty("M203"), "armor"), GadgetConst.M203Armor, "M203.armor");
            Near(D(c.GetProperty("SPOT"), "range"), GadgetConst.SpotRange, "SPOT.range");
            Near(D(c.GetProperty("SPOT"), "seconds"), GadgetConst.SpotSeconds, "SPOT.seconds");
            Near(D(c.GetProperty("SPOT"), "zoom"), GadgetConst.SpotZoom, "SPOT.zoom");
            Near(D(c.GetProperty("AMMO_BOX"), "radius"), GadgetConst.AmmoBoxRadius, "AMMO_BOX.radius");
            Near(D(c.GetProperty("AMMO_BOX"), "every"), GadgetConst.AmmoBoxEvery, "AMMO_BOX.every");
            Near(D(c.GetProperty("AMMO_BOX"), "life"), GadgetConst.AmmoBoxLife, "AMMO_BOX.life");
            Near(D(c.GetProperty("AMMO_BOX"), "xpEvery"), GadgetConst.AmmoBoxXpEvery, "AMMO_BOX.xpEvery");
            Near(D(c.GetProperty("SANDBAG"), "w"), GadgetConst.SandbagW, "SANDBAG.w");
            Near(D(c.GetProperty("SANDBAG"), "h"), GadgetConst.SandbagH, "SANDBAG.h");
            Near(D(c.GetProperty("SANDBAG"), "d"), GadgetConst.SandbagD, "SANDBAG.d");
            Near(D(c.GetProperty("SANDBAG"), "ahead"), GadgetConst.SandbagAhead, "SANDBAG.ahead");
            Assert.That(GadgetConst.SandbagMax, Is.EqualTo(c.GetProperty("SANDBAG").GetProperty("max").GetInt32()));
            Near(D(c.GetProperty("REPAIR"), "rate"), GadgetConst.RepairRate, "REPAIR.rate");
            Near(D(c.GetProperty("REPAIR"), "reach"), GadgetConst.RepairReach, "REPAIR.reach");
            Near(D(c.GetProperty("REPAIR"), "xpPer"), GadgetConst.RepairXpPer, "REPAIR.xpPer");
            Near(D(c.GetProperty("AT_MINE"), "trigger"), GadgetConst.AtMineTrigger, "AT_MINE.trigger");
            Near(D(c.GetProperty("AT_MINE"), "armor"), GadgetConst.AtMineArmor, "AT_MINE.armor");
            Near(D(c.GetProperty("AT_MINE"), "radius"), GadgetConst.AtMineRadius, "AT_MINE.radius");
            Near(D(c.GetProperty("AT_MINE"), "damage"), GadgetConst.AtMineDamage, "AT_MINE.damage");
            Near(D(c.GetProperty("AT_MINE"), "arm"), GadgetConst.AtMineArm, "AT_MINE.arm");
            Near(D(c.GetProperty("FRAG"), "fuse"), Throwables.FragFuse, "FRAG.fuse");
            Near(D(c.GetProperty("FRAG"), "radius"), Throwables.FragRadius, "FRAG.radius");
            Near(D(c.GetProperty("FRAG"), "damage"), Throwables.FragDamage, "FRAG.damage");
            Near(D(c.GetProperty("SMOKE"), "fuse"), Throwables.SmokeFuse, "SMOKE.fuse");
            Near(D(c.GetProperty("SMOKE"), "seconds"), Throwables.SmokeSeconds, "SMOKE.seconds");
            Near(D(c.GetProperty("SMOKE"), "radius"), Throwables.SmokeRadius, "SMOKE.radius");
            Near(D(c.GetProperty("SMOKE_SIGHT"), "radius"), Throwables.SmokeSightRadius, "SMOKE_SIGHT.radius");
            Near(D(c.GetProperty("SMOKE_SIGHT"), "lift"), Throwables.SmokeSightLift, "SMOKE_SIGHT.lift");
            Near(D(c.GetProperty("FLASH"), "fuse"), Throwables.FlashFuse, "FLASH.fuse");
            Near(D(c.GetProperty("FLASH"), "radius"), Throwables.FlashRadius, "FLASH.radius");
            Near(D(c.GetProperty("FLASH"), "seconds"), Throwables.FlashSecondsMax, "FLASH.seconds");
            Near(D(c.GetProperty("SMOKE_CLEAR"), "radius"), Throwables.SmokeClearRadius, "SMOKE_CLEAR.radius");
            Near(D(c.GetProperty("SMOKE_CLEAR"), "seconds"), Throwables.SmokeClearSeconds, "SMOKE_CLEAR.seconds");
            Near(D(c.GetProperty("MELEE"), "range"), Melee.Range, "MELEE.range");
            Near(D(c.GetProperty("MELEE"), "damage"), Melee.Damage, "MELEE.damage");
            Near(D(c.GetProperty("MELEE"), "backstab"), Melee.Backstab, "MELEE.backstab");
            Near(D(c.GetProperty("MELEE"), "cooldown"), Melee.Cooldown, "MELEE.cooldown");
            Near(D(c.GetProperty("MINE"), "trigger"), Mines.FootTrigger, "MINE.trigger");
            Near(D(c.GetProperty("MINE"), "arm"), Mines.MineArm, "MINE.arm");
            Near(D(c.GetProperty("MINE"), "radius"), Mines.MineRadius, "MINE.radius");
            Near(D(c.GetProperty("MINE"), "damage"), Mines.MineDamage, "MINE.damage");
            Near(D(c, "BULLET_GRAVITY"), BulletPhysics.BulletGravity, "BULLET_GRAVITY");
            Assert.That(ClassCatalog.SoldierClassIds.Length, Is.EqualTo(4));
        }

        [Test]
        public void ClassRules_MatchVectors()
        {
            foreach (var c in V("roles").EnumerateArray())
                Assert.That(ClassCatalog.ClassOfRole(c.GetProperty("role").GetString()), Is.EqualTo(c.GetProperty("out").GetString()), c.GetProperty("role").GetString());
            foreach (var c in V("classSight").EnumerateArray())
                Assert.That(ClassCatalog.ClassSight(ClassCatalog.Get(c.GetProperty("cls").GetString()), c.GetProperty("gun").GetString()), Is.EqualTo(c.GetProperty("out").GetString()), "sight " + c.GetProperty("gun").GetString());
            foreach (var c in V("launcherExtras").EnumerateArray())
            {
                string cls = c.GetProperty("cls").GetString();
                var got = ClassCatalog.LauncherExtras(ClassCatalog.Get(cls).Extras, c.GetProperty("aa").GetBoolean());
                Assert.That(got, Is.EqualTo(c.GetProperty("out").EnumerateArray().Select(e => e.GetString()).ToArray()), cls + " aa=" + c.GetProperty("aa"));
            }
            foreach (var c in V("gadgetIn").EnumerateArray())
                Assert.That(ClassCatalog.GadgetIn(c.GetProperty("cls").GetString(), c.GetProperty("slot").GetString()), Is.EqualTo(c.GetProperty("out").GetString()), c.GetProperty("cls").GetString() + "/" + c.GetProperty("slot").GetString());
        }

        [Test]
        public void Snap_MatchesVectors()
        {
            foreach (var c in V("dirFromYaw").EnumerateArray())
                Assert.That(Snap.DirFromYaw(D(c, "yaw")), Is.EqualTo(c.GetProperty("out").GetInt32()), "dirFromYaw " + D(c, "yaw"));
            foreach (var c in V("snapDirRot").EnumerateArray())
                Near(D(c, "out"), Snap.SnapDirRot(c.GetProperty("dir").GetInt32()), "snapDirRot");
            foreach (var c in V("snapPiece").EnumerateArray())
                SamePiece(c.GetProperty("out"), Snap.Piece(c.GetProperty("kind").GetString(), D(c, "dx"), D(c, "dz"), D(c, "level"), D(c, "rot")), "snapPiece");
            foreach (var c in V("snapOffset").EnumerateArray())
            {
                var (dx, dz, rot) = Snap.Offset(PieceOf(c.GetProperty("piece")));
                var o = c.GetProperty("out");
                Near(D(o, "dx"), dx, "snapOffset.dx");
                Near(D(o, "dz"), dz, "snapOffset.dz");
                Near(D(o, "rot"), rot, "snapOffset.rot");
            }
            foreach (var c in V("snapFromRecord").EnumerateArray())
                SamePiece(c.GetProperty("out"), Snap.FromRecord(c.GetProperty("kind").GetString(), D(c, "dx"), D(c, "dz"), D(c, "rot"), c.GetProperty("level").GetInt32()), "snapFromRecord");
            foreach (var c in V("snapY").EnumerateArray())
                Near(D(c, "out"), Snap.Y(D(c, "base"), c.GetProperty("level").GetInt32()), "snapY");
            foreach (var c in V("snapCell").EnumerateArray())
            {
                var cell = Snap.Cell(HeightAt, D(c, "cx"), D(c, "cz"), c.GetProperty("i").GetInt32(), c.GetProperty("j").GetInt32());
                Near(D(c.GetProperty("out"), "base"), cell.Base, "snapCell.base");
                Near(D(c.GetProperty("out"), "slope"), cell.Slope, "snapCell.slope");
            }
            foreach (var c in V("snapBase").EnumerateArray())
                Near(D(c, "out"), Snap.Base(HeightAt, D(c, "cx"), D(c, "cz"), PieceOf(c.GetProperty("piece"))), "snapBase");
            foreach (var c in V("snapReach").EnumerateArray())
                Assert.That(Snap.Reach(D(c, "buildRadius")), Is.EqualTo(c.GetProperty("out").GetInt32()));
        }

        [Test]
        public void SnapProblem_MatchesVectors()
        {
            var table = new Dictionary<(int, int), (double Base, double Slope, bool Blocked)>();
            foreach (var t in V("terrainCells").EnumerateArray())
                table[(t.GetProperty("i").GetInt32(), t.GetProperty("j").GetInt32())] = (D(t, "base"), D(t, "slope"), t.GetProperty("blocked").GetBoolean());
            var terrain = new TableTerrain(table);
            int n = 0;
            foreach (var c in V("snapProblem").EnumerateArray())
            {
                var pieces = c.GetProperty("pieces").EnumerateArray().Select(PieceOf).ToList();
                var p = PieceOf(c.GetProperty("p"));
                string got = Snap.Problem(pieces, p, terrain, c.GetProperty("reach").GetInt32());
                string want = S(c.GetProperty("out"));
                Assert.That(got, Is.EqualTo(want), $"snapProblem case {n} kind={p.Kind}");
                n++;
            }
        }

        private sealed class TableTerrain : ISnapTerrain
        {
            private readonly Dictionary<(int, int), (double Base, double Slope, bool Blocked)> _t;
            public TableTerrain(Dictionary<(int, int), (double Base, double Slope, bool Blocked)> t) => _t = t;
            public SnapCell Cell(int i, int j) => new SnapCell(_t[(i, j)].Base, _t[(i, j)].Slope);
            public bool Blocked(int i, int j) => _t[(i, j)].Blocked;
        }

        [Test]
        public void SnapTerrain_MatchesVectors()
        {
            foreach (var c in V("snapTerrainCells").EnumerateArray())
            {
                double cx = D(c, "cx"), cz = D(c, "cz");
                var obstacles = c.GetProperty("obstacles").EnumerateArray().Select(o => new Snap.Obstacle(D(o, "x"), D(o, "z"), D(o, "r"))).ToList();
                var structure = c.GetProperty("structure").EnumerateArray().Select(s => (s.GetProperty("i").GetInt32(), s.GetProperty("j").GetInt32())).ToList();
                bool StructureAt(double x, double z) => structure.Any(s => Math.Abs(cx + s.Item1 * 3 - x) < 1e-9 && Math.Abs(cz + s.Item2 * 3 - z) < 1e-9);
                var terrain = Snap.Terrain(HeightAt, StructureAt, cx, cz, obstacles, D(c, "waterline"));
                foreach (var q in c.GetProperty("queries").EnumerateArray())
                {
                    int i = q.GetProperty("i").GetInt32(), j = q.GetProperty("j").GetInt32();
                    var cell = terrain.Cell(i, j);
                    Near(D(q, "base"), cell.Base, $"terrain({i},{j}).base");
                    Near(D(q, "slope"), cell.Slope, $"terrain({i},{j}).slope");
                    Assert.That(terrain.Blocked(i, j), Is.EqualTo(q.GetProperty("blocked").GetBoolean()), $"terrain({i},{j}).blocked");
                }
            }
        }

        [Test]
        public void ClientThrow_MatchesVectors()
        {
            foreach (var c in V("clientThrow").EnumerateArray())
            {
                var (o, v) = Throwables.ClientThrow(P3(c.GetProperty("local")), P3(c.GetProperty("fwd")), c.GetProperty("underhand").GetBoolean());
                NearV(A3(c.GetProperty("out").GetProperty("eye")), o, "eye");
                NearV(A3(c.GetProperty("out").GetProperty("v")), v, "v");
            }
        }

        [Test]
        public void ThrowPlaceAndSpeed_MatchVectors()
        {
            foreach (var c in V("placeOk").EnumerateArray())
            {
                var p = P3(c.GetProperty("p"));
                var o = P3(c.GetProperty("o"));
                Assert.That(Throwables.PlaceOk(p.X, p.Y, p.Z, o), Is.EqualTo(c.GetProperty("out").GetBoolean()));
            }
            foreach (var c in V("clampSpeed").EnumerateArray())
            {
                var v = A3(c.GetProperty("v"));
                NearV(A3(c.GetProperty("out")), Throwables.ClampSpeed(v), "clamp");
            }
        }

        [Test]
        public void GrenadeFlight_MatchesServerStep()
        {
            foreach (var c in V("flight").EnumerateArray())
            {
                var boxes = c.GetProperty("boxes").EnumerateArray().Select(ReadBox).ToList();
                var idx = IndexOf(boxes);
                string kind = c.GetProperty("kind").GetString();
                var g = Throwables.Create(kind, A3(c.GetProperty("o")), A3(c.GetProperty("v")));
                double dt = D(c, "dt");
                int f = 0;
                foreach (var fr in c.GetProperty("frames").EnumerateArray())
                {
                    bool alive = Throwables.Tick(g, dt, (x, y, z, pad) => Boxes.InsideBox(idx, x, y, z, pad), HeightAt);
                    string w = $"flight {kind} frame {f}";
                    Near(D(fr, "x"), g.X, w + ".x");
                    Near(D(fr, "y"), g.Y, w + ".y");
                    Near(D(fr, "z"), g.Z, w + ".z");
                    Near(D(fr, "vx"), g.Vx, w + ".vx");
                    Near(D(fr, "vy"), g.Vy, w + ".vy");
                    Near(D(fr, "vz"), g.Vz, w + ".vz");
                    Near(D(fr, "fuse"), g.Fuse, w + ".fuse");
                    Assert.That(g.Bounced, Is.EqualTo(fr.GetProperty("bounced").GetInt32()), w + ".bounced");
                    Assert.That(alive, Is.EqualTo(g.Fuse > 0), w + ".alive");
                    f++;
                }
            }
        }

        [Test]
        public void FlashSeconds_MatchesVectors()
        {
            foreach (var c in V("flash").EnumerateArray())
            {
                var p = c.GetProperty("player");
                double got = Throwables.FlashSeconds(P3(c.GetProperty("blast")), D(p, "x"), D(c, "eyeY"), D(p, "z"), D(p, "rotY"), D(p, "aimPitch"));
                Near(D(c, "out"), got, "flash seconds");
            }
        }

        [Test]
        public void MineY_MatchesVectors()
        {
            foreach (var c in V("mineY").EnumerateArray())
            {
                var idx = IndexOf(c.GetProperty("boxes").EnumerateArray().Select(ReadBox));
                var p = P3(c.GetProperty("pos"));
                double? got = Mines.MineY(p.X, p.Y, p.Z, (x, y, z) => FloorAt(idx, x, y, z));
                var want = c.GetProperty("out");
                if (want.ValueKind == JsonValueKind.Null) Assert.That(got, Is.Null, "mineY null");
                else
                {
                    Assert.That(got.HasValue, Is.True, "mineY should be set");
                    Near(want.GetDouble(), got.Value, "mineY");
                }
            }
        }

        [Test]
        public void MeleeClientPick_MatchesVectors()
        {
            foreach (var c in V("meleePick").EnumerateArray())
            {
                double yaw = D(c, "yaw");
                double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
                var bodies = c.GetProperty("bodies").EnumerateArray().Select(b => new Melee.Body(b.GetProperty("id").GetString(), D(b, "x"), D(b, "y"), D(b, "z"), b.GetProperty("enemy").GetBoolean())).ToList();
                string got = Melee.ClientPick(bodies, P3(c.GetProperty("local")), fx, fz);
                Assert.That(got, Is.EqualTo(c.GetProperty("out").GetString()));
            }
        }

        [Test]
        public void M203Aim_MatchesVectors()
        {
            foreach (var c in V("m203Aim").EnumerateArray())
            {
                double? hit = c.GetProperty("hitT").ValueKind == JsonValueKind.Null ? (double?)null : D(c, "hitT");
                var (o, d) = Spot.M203Aim(P3(c.GetProperty("camera")), P3(c.GetProperty("dir")), hit, P3(c.GetProperty("local")), c.GetProperty("prone").GetBoolean(), c.GetProperty("crouching").GetBoolean());
                var want = c.GetProperty("out");
                NearV(A3(want.GetProperty("o")), o, "m203 o");
                NearV(A3(want.GetProperty("d")), d, "m203 d");
            }
        }

        [Test]
        public void Sandbag_MatchesVectors()
        {
            foreach (var c in V("sandbag").EnumerateArray())
            {
                var p = c.GetProperty("p");
                var idx = IndexOf(c.GetProperty("boxes").EnumerateArray().Select(ReadBox));
                var people = c.GetProperty("people").EnumerateArray().Select(q => new Sandbag.Body { Alive = q.GetProperty("alive").GetBoolean(), InVehicle = q.GetProperty("vehicle").GetString() != "", X = D(q, "x"), Y = D(q, "y"), Z = D(q, "z") }).ToList();
                var vehicles = c.GetProperty("vehicles").EnumerateArray().Select(v => (D(v, "x"), D(v, "z"))).ToList();
                var plan = Sandbag.Plan(D(p, "x"), D(p, "y"), D(p, "z"), D(p, "rotY"), idx, (x, y, z) => FloorAt(idx, x, y, z), people, vehicles);
                var want = c.GetProperty("out");
                if (want.ValueKind == JsonValueKind.Null) Assert.That(plan.Ok, Is.False, "sandbag should be rejected");
                else
                {
                    Assert.That(plan.Ok, Is.True, "sandbag should be placed");
                    Near(D(want, "x"), plan.X, "sandbag.x");
                    Near(D(want, "z"), plan.Z, "sandbag.z");
                    Near(D(want, "ground"), plan.Ground, "sandbag.ground");
                }
            }
        }

        // ================================================================== kịch bản tính tay

        /// <summary>Mỗi lớp có đúng khí tài của nó (classes.ts CLASSES, dòng 54–101); recon không có ô 2, lớp lạ không có gì.</summary>
        [Test]
        public void EachClassGetsItsGadgets()
        {
            Assert.That(ClassCatalog.Get("assault").Gadgets, Is.EqualTo(new[] { "syringe", "m203" }));
            Assert.That(ClassCatalog.Get("recon").Gadgets, Is.EqualTo(new[] { "binoculars" }));
            Assert.That(ClassCatalog.Get("support").Gadgets, Is.EqualTo(new[] { "ammobox", "sandbag" }));
            Assert.That(ClassCatalog.Get("engineer").Gadgets, Is.EqualTo(new[] { "repair", "atmine" }));
            Assert.That(ClassCatalog.GadgetIn("recon", "gadget2"), Is.EqualTo(""));
            Assert.That(ClassCatalog.GadgetIn("assault", "gadget3"), Is.EqualTo(""));
            Assert.That(ClassCatalog.GadgetIn("", "gadget1"), Is.EqualTo(""));
            Assert.That(ClassCatalog.GadgetIn("bogus", "gadget1"), Is.EqualTo(""));
            Assert.That(ClassCatalog.GadgetIn("support", "gadget2"), Is.EqualTo("sandbag"));
        }

        /// <summary>Số lượt và thời gian chờ đúng bảng (classes.ts GADGETS, dòng 26–34). Ống nhòm và mỏ lết không tính lượt.</summary>
        [Test]
        public void GadgetCharges_AreAsInSource()
        {
            Assert.That(GadgetCatalog.Get("syringe").Charges, Is.EqualTo(3));
            Assert.That(GadgetCatalog.Get("m203").Charges, Is.EqualTo(4));
            Assert.That(GadgetCatalog.Get("ammobox").Charges, Is.EqualTo(2));
            Assert.That(GadgetCatalog.Get("sandbag").Charges, Is.EqualTo(3));
            Assert.That(GadgetCatalog.Get("atmine").Charges, Is.EqualTo(3));
            Assert.That(GadgetCatalog.Get("binoculars").Charges, Is.EqualTo(0));
            Assert.That(GadgetCatalog.Get("repair").Charges, Is.EqualTo(0));
            Near(20, GadgetCatalog.Get("syringe").Cooldown, "syringe cooldown");
            Near(2.4, GadgetCatalog.Get("m203").Cooldown, "m203 cooldown");
        }

        /// <summary>Vai trò máy → lớp lính (classes.ts classOfRole, dòng 108–110).</summary>
        [Test]
        public void ClassOfRole_Mapping()
        {
            Assert.That(ClassCatalog.ClassOfRole("sniper"), Is.EqualTo("recon"));
            Assert.That(ClassCatalog.ClassOfRole("support"), Is.EqualTo("support"));
            Assert.That(ClassCatalog.ClassOfRole("antitank"), Is.EqualTo("engineer"));
            Assert.That(ClassCatalog.ClassOfRole("tanker"), Is.EqualTo("engineer"));
            Assert.That(ClassCatalog.ClassOfRole("rifle"), Is.EqualTo("assault"));
        }

        /// <summary>Khí tài chỉ có ở chế độ war và squad (gadgets.ts enabled, dòng 97); sinh tồn solo (mặc định "solo", protocol index.ts dòng 754) thì không.</summary>
        [Test]
        public void GadgetsOnlyInWarAndSquad()
        {
            Assert.That(GadgetGate.Enabled("war"), Is.True);
            Assert.That(GadgetGate.Enabled("squad"), Is.True);
            Assert.That(GadgetGate.Enabled("solo"), Is.False);
            Assert.That(GadgetGate.Enabled("naval"), Is.False);
        }

        // ---- bờ bao cát: không bắt lưới; ngay trước mặt 1,4 m; bị chặn bởi khối, người, xe, dốc

        private static (BoxIndex Idx, Func<double, double, double, double> Floor) Flat(double h, params BattleBox[] boxes)
        {
            var idx = IndexOf(boxes);
            return (idx, (x, y, z) => h);
        }

        /// <summary>
        /// Bờ bao cát KHÔNG bắt lưới: đặt ngay trước mặt đúng 1,4 m (server gadgets.ts placeSandbag, dòng 340–343), không
        /// làm tròn về ô 3 m như snap.ts. Lý do: snap.ts chỉ dùng cho công trình trại (sàn, vách, cầu thang, tháp).
        /// </summary>
        [Test]
        public void Sandbag_PlacedAheadNotSnappedToGrid()
        {
            var (idx, fl) = Flat(1.0);
            var plan = Sandbag.Plan(0, 1.0, 0, 0, idx, fl, new List<Sandbag.Body>(), new List<(double X, double Z)>());
            Assert.That(plan.Ok, Is.True);
            Near(0, plan.X, "x");
            Near(1.4, plan.Z, "z (1,4 m phía trước, không phải bội số 3)");
            Near(1.0, plan.Ground, "ground");
            Near(1.5, plan.Box.Y, "tâm khối = đáy + h/2 (h = 1)");
        }

        [Test]
        public void Sandbag_RejectedInsideABox()
        {
            var wall = new BattleBox { X = 0, Y = 1.5, Z = 1.4, W = 1, H = 1, D = 1, Rot = 0, Pitch = 0, Mat = BoxMat.Concrete, Solid = true, Part = BoxPart.Wall };
            var (idx, fl) = Flat(1.0, wall);
            var plan = Sandbag.Plan(0, 1.0, 0, 0, idx, fl, new List<Sandbag.Body>(), new List<(double X, double Z)>());
            Assert.That(plan.Ok, Is.False, "chỗ đặt nằm trong tường có sẵn: từ chối");
            var (idx2, fl2) = Flat(1.0, new BattleBox { X = 10, Y = 1.5, Z = 1.4, W = 1, H = 1, D = 1, Mat = BoxMat.Concrete, Solid = true, Part = BoxPart.Wall });
            Assert.That(Sandbag.Plan(0, 1.0, 0, 0, idx2, fl2, new List<Sandbag.Body>(), new List<(double X, double Z)>()).Ok, Is.True, "tường xa: nhận");
        }

        [Test]
        public void Sandbag_RejectedOnSteepDrop()
        {
            // Mặt đất cao 1,6 ở mép trước, 1,0 ở giữa và mép sau: chênh 0,6 > 0,45 nên không dựng (dòng 351).
            var idx = IndexOf(Array.Empty<BattleBox>());
            Func<double, double, double, double> fl = (x, y, z) => x > 0.5 ? 1.6 : 1.0;
            var plan = Sandbag.Plan(0, 1.0, 0, 0, idx, fl, new List<Sandbag.Body>(), new List<(double X, double Z)>());
            Assert.That(plan.Ok, Is.False);
        }

        [Test]
        public void Sandbag_RejectedWhenSomeoneStandsOnIt()
        {
            var (idx, fl) = Flat(1.0);
            var people = new List<Sandbag.Body> { new Sandbag.Body { Alive = true, InVehicle = false, X = 0.5, Y = 1.0, Z = 1.4 } };
            Assert.That(Sandbag.Plan(0, 1.0, 0, 0, idx, fl, people, new List<(double X, double Z)>()).Ok, Is.False, "người đứng ngay chỗ: từ chối");
            people[0] = new Sandbag.Body { Alive = true, InVehicle = false, X = 0.5, Y = 1.0 + 2.5, Z = 1.4 };
            Assert.That(Sandbag.Plan(0, 1.0, 0, 0, idx, fl, people, new List<(double X, double Z)>()).Ok, Is.True, "người cao hơn 1,8 m: nhận");
        }

        [Test]
        public void Sandbag_RejectedNearVehicle()
        {
            var (idx, fl) = Flat(1.0);
            Assert.That(Sandbag.Plan(0, 1.0, 0, 0, idx, fl, new List<Sandbag.Body>(), new List<(double X, double Z)> { (3.0, 4.0) }).Ok, Is.False, "xe cách 4,4 < 4,5 m");
            Assert.That(Sandbag.Plan(0, 1.0, 0, 0, idx, fl, new List<Sandbag.Body>(), new List<(double X, double Z)> { (3.0, 6.0) }).Ok, Is.True, "xe xa: nhận");
        }

        // ---- khí tài đếm lượt

        /// <summary>
        /// Syringe (classes.ts ADRENALINE dòng 136, gadgets.ts apply dòng 199–202): KHÔNG hồi máu. Chỉ bật Adrenaline 10 s,
        /// chạy nhanh ×1,25. Thời gian chờ server 18 s (20 × 0,9, gadgets.ts dòng 193), máy mình 20 s.
        /// </summary>
        [Test]
        public void Syringe_IsAdrenalineNotHealing()
        {
            Near(10, GadgetConst.AdrenalineSeconds, "Adrenaline 10 s");
            Near(1.25, GadgetConst.AdrenalineSpeed, "chạy nhanh ×1,25");
            Near(18000, GadgetGate.ServerReadyAt(0, GadgetCatalog.Get("syringe").Cooldown), "server: 18 s");
            Near(20000, GadgetGate.ClientReadyAt(0, GadgetCatalog.Get("syringe").Cooldown), "máy mình: 20 s");
            Assert.That(GadgetGate.CanTrigger(true, false, true, true, true, 17999, 18000), Is.False, "chưa hết chờ");
            Assert.That(GadgetGate.CanTrigger(true, false, true, true, true, 18000, 18000), Is.True, "đúng 18 s thì được");
            Assert.That(GadgetGate.CanTrigger(true, true, true, true, true, 20000, 0), Is.False, "đang trên xe: không dùng");
            Assert.That(GadgetGate.CanTrigger(true, false, true, true, false, 20000, 0), Is.False, "hết lượt: không dùng");
            Assert.That(GadgetGate.CanTrigger(true, false, true, false, true, 20000, 0), Is.False, "không cầm đúng khí tài: không dùng");
        }

        /// <summary>
        /// Nạp từ hộp tiếp đạn (gadgets.ts resupply, dòng 398–420) theo luật kho: trần đạn dự trữ theo loại súng
        /// (lựu 4 quả; súng lục 3 băng; súng máy 2 băng; còn lại 4 băng), mỗi lần thêm một băng hoặc một quả lựu,
        /// lựu đạn tới 2 quả, M203 và mìn chống tăng thêm một lượt.
        /// </summary>
        [Test]
        public void AmmoBoxRefill_MatchesKitRules()
        {
            var rifle = new WeaponDef { Id = "m416", Class = "ar", Ammo = "556", Mag = 30 };
            var lmg = new WeaponDef { Id = "m249", Class = "lmg", Ammo = "556", Mag = 100 };
            var pistol = new WeaponDef { Id = "p", Class = "pistol", Ammo = "9mm", Mag = 12 };
            var launcher = new WeaponDef { Id = "rpg7", Class = "launcher", Ammo = "rocket", Mag = 1 };

            var kit = new ResupplyKit();
            kit.Guns[0] = rifle;
            kit.Ammo["556"] = 60; // trần 120: +30 (một băng) → 90
            Assert.That(Resupply.Apply(kit), Is.True);
            Assert.That(kit.Ammo["556"], Is.EqualTo(90));

            kit.Guns[0] = null;
            kit.Guns[1] = lmg;
            kit.Ammo["556"] = 150; // trần lmg 200 (2 băng): +50 (không đủ một băng 100)
            Resupply.Apply(kit);
            Assert.That(kit.Ammo["556"], Is.EqualTo(200));

            var k2 = new ResupplyKit { Guns = { [2] = pistol }, Frag = 2 };
            k2.Ammo["9mm"] = 36; // trần súng lục 3 băng = 36: đầy; lựu đủ 2 quả: không nhận gì
            Assert.That(Resupply.Apply(k2), Is.False, "đầy đạn, đủ lựu, không có khí tài: không nhận");
            var k2b = new ResupplyKit { Guns = { [2] = pistol } };
            Assert.That(Resupply.Apply(k2b), Is.True, "kho trống vẫn nhận một quả lựu đạn (receive, dưới 2)");
            Assert.That(k2b.Frag, Is.EqualTo(1));

            var k3 = new ResupplyKit { Guns = { [0] = launcher } };
            k3.Ammo["rocket"] = 2; // trần lựu 4 quả, mỗi lần 1 quả
            Resupply.Apply(k3);
            Assert.That(k3.Ammo["rocket"], Is.EqualTo(3));

            var k4 = new ResupplyKit { Frag = 1, GadgetIds = new[] { "m203", "atmine" }, GadgetLeft = new[] { 2, 3 } };
            Assert.That(Resupply.Apply(k4), Is.True);
            Assert.That(k4.Frag, Is.EqualTo(2), "lựu đạn tới 2 quả");
            Assert.That(k4.GadgetLeft[0], Is.EqualTo(3), "M203 +1 lượt (trần 4)");
            Assert.That(k4.GadgetLeft[1], Is.EqualTo(3), "mìn chống tăng đã đủ 3 lượt: không thêm");
            Resupply.Apply(k4);
            Assert.That(k4.Frag, Is.EqualTo(2), "lần nạp sau: lựu đã đủ 2 quả nên không thêm");
            Assert.That(k4.GadgetLeft[0], Is.EqualTo(4), "M203 lên trần 4 lượt");
        }

        [Test]
        public void AmmoBoxTimer_LifeAndPulses()
        {
            var t = new AmmoBoxTimer();
            Assert.That(t.Step(0.5, true, out bool heal1, out bool res1), Is.True);
            Assert.That(heal1, Is.True, "nhịp hồi đầu tiên ngay");
            Assert.That(res1, Is.True, "nhịp nạp đầu tiên ngay");
            bool res5 = false;
            for (int i = 2; i <= 5; i++)
            {
                t.Step(0.5, true, out _, out bool r);
                if (i == 5) res5 = r;
            }
            Assert.That(res5, Is.True, "nạp lại sau đúng 2 s");
            var lone = new AmmoBoxTimer();
            int alive = 0;
            for (int i = 0; i < 300; i++) if (lone.Step(1, false, out _, out _)) alive++;
            Assert.That(alive, Is.EqualTo(119), "120 s thì tick thứ 120 gỡ hộp (gadgets.ts dòng 482: life ≤ 0): 119 khung còn sống");
        }

        [Test]
        public void BoxHeal_RulesAndAmount()
        {
            Assert.That(BoxHeal.Eligible(true, false, true, 50, 3, 0, 5000), Is.True);
            Assert.That(BoxHeal.Eligible(true, false, true, 50, 3, 0, 1000), Is.False, "vừa giao tranh 1 s: chưa hồi");
            Assert.That(BoxHeal.Eligible(true, false, true, 70, 3, 0, 5000), Is.False, "đủ 70 máu: thôi");
            Assert.That(BoxHeal.Eligible(true, false, true, 50, 4.5, 0, 5000), Is.False, "xa hơn 4 m");
            Assert.That(BoxHeal.Eligible(true, false, false, 50, 3, 0, 5000), Is.False, "khác phe");
            Near(55, BoxHeal.Heal(50), "+10 máu/giây × 0,5 s = +5");
            Near(70, BoxHeal.Heal(68), "dừng ở trần 70");
        }

        [Test]
        public void Repair_TickThrottleAndXp()
        {
            var r1 = Repair.Step(100, 300, -1, 1000, 0);
            Assert.That(r1.Accepted, Is.True);
            Near(17.5, r1.Amount, "mới sửa: 70 × 0,25 s (lần đầu coi như 250 ms trước)");
            Assert.That(r1.Hp, Is.EqualTo(118), "làm tròn 117,5 → 118 (Math.round)");
            var r2 = Repair.Step(r1.Hp, 300, 1000, 1100, r1.Acc);
            Assert.That(r2.Accepted, Is.False, "100 ms sau lần trước: bị bỏ (dòng 442)");
            var r3 = Repair.Step(r1.Hp, 300, 1000, 1120, r1.Acc);
            Assert.That(r3.Accepted, Is.True);
            Near(8.4, r3.Amount, "120 ms: 70 × 0,12 s");
            // Cách lần trước 2 s: dt bị kẹp 0,5 s → 70 × 0,5 = 35. Tích luỹ 240 + 35 = 275 → 1 XP, còn 25.
            var r4 = Repair.Step(100, 300, 0, 2000, 240);
            Near(35, r4.Amount, "dt kẹp 0,5 s");
            Assert.That(r4.Xp, Is.EqualTo(1), "275 ≥ 250: 1 XP");
            Near(25, r4.Acc, "còn 25 chờ lần sau"); 
        }

        [Test]
        public void Repair_ReachIsFromHullEdge()
        {
            // Xe ở gốc, quay 0: nửa ngang 2 m, nửa dọc 4 m. Người cách mép thân 1,5 m (3,5 m từ tâm): trong tầm 2,2 m.
            Near(1.5, Repair.Distance(3.5, 0, 0, 0, 0, 2, 4), "cách mép 1,5 m");
            Assert.That(Repair.InReach(1.5, 0), Is.True);
            Assert.That(Repair.InReach(2.5, 0), Is.False, "cách mép 2,5 m > 2,2 m");
            Assert.That(Repair.InReach(1.0, 3.5), Is.False, "lệch độ cao hơn 3 m");
        }

        [Test]
        public void VehicleSpotRules()
        {
            Assert.That(Spot.VehicleTargetOk(0, false, false, "red", "blue"), Is.False, "xe hỏng hẳn");
            Assert.That(Spot.VehicleTargetOk(500, false, false, "", "blue"), Is.False, "xe chưa của ai không có người lái: không phải xe địch");
            Assert.That(Spot.VehicleTargetOk(500, false, false, "red", "blue"), Is.True, "xe phe kia không người lái: đánh dấu được");
            Assert.That(Spot.VehicleTargetOk(500, false, false, "blue", "blue"), Is.False, "xe phe mình: không");
            Assert.That(Spot.VehicleTargetOk(500, true, true, "blue", "blue"), Is.True, "có người lái là địch: được, bất kể phe xe");
            Assert.That(Spot.Hostile("", ""), Is.True, "không có phe thì coi là địch");
        }

        [Test]
        public void Binoculars_RangeAndLineOfSight()
        {
            var eye = new V3(0, 1.55, 0);
            Assert.That(Spot.CanSee(eye, new V3(0, 1.55, 100), GadgetConst.SpotRange, (o, d, r) => false), Is.True);
            Assert.That(Spot.CanSee(eye, new V3(0, 1.55, 100), GadgetConst.SpotRange, (o, d, r) => true), Is.False, "có vật chắn");
            Assert.That(Spot.CanSee(eye, new V3(0, 1.55, 421), GadgetConst.SpotRange, (o, d, r) => false), Is.False, "xa hơn 420 m");
            Assert.That(Spot.CanSee(eye, new V3(0, 1.55, 0.3), GadgetConst.SpotRange, (o, d, r) => true), Is.True, "sát mắt (dưới 0,5 m): luôn thấy");
            // Tia dừng cách mục tiêu 0,6 m (quãng = len − 0,6).
            double reach = -1;
            Spot.CanSee(eye, new V3(0, 1.55, 10), GadgetConst.SpotRange, (o, d, r) => { reach = r; return false; });
            Near(9.4, reach, "quãng tia = 10 − 0,6");
            Near(1.55 - 1.55, Spot.Eye(0, 0, 0, false, false).Y - 1.55, "mắt đứng 1,55 m");
            Near(0.35, Spot.Eye(0, 0, 0, true, false).Y, "mắt nằm 0,35 m");
        }

        [Test]
        public void M203Launch_Rules()
        {
            var dir = Spot.M203LaunchDir(new V3(0, 1, 3), new V3(0, 3, 4), 0, 0, 0);
            Assert.That(dir.HasValue, Is.True);
            NearV(new V3(0, 0.6, 0.8), dir.Value, "hướng chuẩn hoá");
            Assert.That(Spot.M203LaunchDir(new V3(0, 1, 5), new V3(0, 1, 1), 0, 0, 0).HasValue, Is.False, "đầu nòng xa 5 m > 4 m");
            Assert.That(Spot.M203LaunchDir(new V3(0, 4.5, 1), new V3(0, 1, 1), 0, 0, 0).HasValue, Is.False, "đầu nòng cao quá 3 m");
            Assert.That(Spot.M203LaunchDir(new V3(0, 1, 1), new V3(0, 0, 0), 0, 0, 0).HasValue, Is.False, "hướng bằng 0");
        }

        [Test]
        public void Throw_ClientVelocitiesAreAsInSource()
        {
            // Shooter.tsx dòng 654–655: ném cao tay: mắt +1,5 m, nhanh 17, lên 3,5; ném thấp: +1,0, nhanh 8, lên 2.
            var (o1, v1) = Throwables.ClientThrow(new V3(0, 0, 0), new V3(0, 0, 1), false);
            NearV(new V3(0, 1.5, 0.5), o1, "eye cao tay");
            NearV(new V3(0, 3.5, 17), v1, "v cao tay");
            var (o2, v2) = Throwables.ClientThrow(new V3(0, 0, 0), new V3(0, 0, 1), true);
            NearV(new V3(0, 1.0, 0.5), o2, "eye thấp tay");
            NearV(new V3(0, 2, 8), v2, "v thấp tay");
        }

        [Test]
        public void Throw_SpeedCapAndRange()
        {
            NearV(new V3(0, 0, 24), Throwables.ClampSpeed(new V3(0, 0, 30)), "30 m/s bị kẹp 24");
            NearV(new V3(0, 0, 10), Throwables.ClampSpeed(new V3(0, 0, 10)), "10 m/s giữ nguyên");
            Assert.That(Throwables.PlaceOk(0, 0, 0, new V3(3.5, 1.4, 0)), Is.False, "ngang 3,5 m > 3 m");
            Assert.That(Throwables.PlaceOk(0, 0, 0, new V3(0, 3.0, 0)), Is.False, "lệch độ cao 1,6 m > 1,5 m");
            Assert.That(Throwables.PlaceOk(0, 0, 0, new V3(2.0, 1.4, 0)), Is.True);
        }

        [Test]
        public void Grenade_FuseTimes()
        {
            Near(3.5, Throwables.Create("frag", new V3(0, 0, 0), new V3(0, 0, 0)).Fuse, "lựu đạn 3,5 s");
            Near(2, Throwables.Create("smoke", new V3(0, 0, 0), new V3(0, 0, 0)).Fuse, "khói 2 s");
            Near(1.6, Throwables.Create("flash", new V3(0, 0, 0), new V3(0, 0, 0)).Fuse, "choáng 1,6 s");
            // Dùng nền cao (không khối) bằng nền tuyệt đối 1000 để quả ném không chạm đất trong 7 khung 0,5 s.
            var g = Throwables.Create("frag", new V3(0, 1000, 0), new V3(0, 0, 0));
            for (int i = 1; i <= 6; i++)
                Assert.That(Throwables.Tick(g, 0.5, (x, y, z, p) => false, (x, z) => 0), Is.True, $"còn sống sau {i * 0.5} s");
            Assert.That(Throwables.Tick(g, 0.5, (x, y, z, p) => false, (x, z) => 0), Is.False, "nổ đúng 3,5 s");
        }

        [Test]
        public void Flash_LoaScalesWithDistanceAndFacing()
        {
            // Cách 10 m ngang tầm bom (mắt 0), nhìn thẳng về phía bom (rotY 0, ngẩng 0): near = (1 − 10/28)^0,6 ≈ 0,76711, facing 1 → 5 × near ≈ 3,836.
            double facing = Throwables.FlashSeconds(new V3(0, 0, 0), 0, 0, -10, 0, 0);
            Assert.That(facing, Is.EqualTo(3.836).Within(2e-3), "nhìn thẳng vào");
            // Quay lưng (rotY π): facing = 0,2 → 0,767.
            double back = Throwables.FlashSeconds(new V3(0, 0, 0), 0, 0, -10, Math.PI, 0);
            Assert.That(back, Is.EqualTo(0.767).Within(2e-3), "quay lưng");
            Assert.That(Throwables.FlashSeconds(new V3(0, 0, 0), 0, 0, -29, 0, 0), Is.EqualTo(0), "xa hơn 28 m");
        }

        [Test]
        public void Melee_BackstabDoublesDamage()
        {
            var idx = IndexOf(Array.Empty<BattleBox>());
            var me = new V3(0, 0, 0);
            // Đâm về phía +z (yaw π: hướng nhìn (−sin π, −cos π) = (0, 1)). Người bị đâm quay mặt về phía +z (rotY 0): đâm từ sau lưng.
            Assert.That(Melee.ServerDamage(me, Math.PI, new V3(0, 0, 2), 0, idx), Is.EqualTo(100), "từ sau lưng: 50 × 2");
            // Quay mặt về phía đâm (rotY π): trúng thường.
            Assert.That(Melee.ServerDamage(me, Math.PI, new V3(0, 0, 2), Math.PI, idx), Is.EqualTo(50), "trúng mặt: 50");
            Assert.That(Melee.ServerDamage(me, Math.PI, new V3(0, 0, 3.0), 0, idx), Is.Null, "xa hơn 2,8 m: bỏ");
            Assert.That(Melee.ServerDamage(me, Math.PI, new V3(2, 0, 0), 0, idx), Is.Null, "ngang (không ở phía trước): bỏ");
            Assert.That(Melee.ServerDamage(me, Math.PI, new V3(0, 2.0, 2), 0, idx), Is.Null, "lệch độ cao 2 m: bỏ");
        }

        [Test]
        public void Melee_ServerCooldown()
        {
            Assert.That(Melee.CooldownPassed(594, 0), Is.False, "0,7 × 0,85 = 595 ms");
            Assert.That(Melee.CooldownPassed(595, 0), Is.True);
        }

        [Test]
        public void AtMine_TriggersOnlyForVehicles()
        {
            // Mìn chống tăng của Kỹ Thuật (tickMines dòng 1935–1956): người đi bộ không kích, xe địch cán qua thì nổ.
            Assert.That(Mines.FootTriggers(true, false, 0, 0, 0, 0.1, 0, 0), Is.False, "AT: người đi bộ đứng ngay trên: không nổ");
            Assert.That(Mines.VehicleTriggers(true, 0, 0, true, true, "red1", "red", "blue1", "blue", 2.0, 0), Is.True, "AT: xe địch cán qua cách 2 m: nổ");
            Assert.That(Mines.VehicleTriggers(true, 0, 0, true, true, "red1", "blue", "blue1", "blue", 2.0, 0), Is.False, "AT: xe phe mình không nổ (đúng dòng 1944)");
            Assert.That(Mines.VehicleTriggers(true, 0, 0, true, false, "red1", "red", "blue1", "blue", 2.0, 0), Is.False, "xe đỗ không kích");
            Assert.That(Mines.VehicleTriggers(true, 0, 0, true, true, "blue1", "red", "blue1", "blue", 2.0, 0), Is.False, "xe của chính chủ mìn");
            Assert.That(Mines.VehicleTriggers(true, 0, 0, true, true, "red1", "red", "blue1", "blue", 2.7, 0), Is.False, "xe cách 2,7 m > 2,6 m");
        }

        [Test]
        public void RegularMine_TriggersOnFootAndVehicles()
        {
            Assert.That(Mines.FootTriggers(false, false, 0, 0, 0, 1.0, 0, 0), Is.True, "người địch cách 1 m (ngang < 1,2)");
            Assert.That(Mines.FootTriggers(false, true, 0, 0, 0, 1.0, 0, 0), Is.False, "chủ mìn đi qua: không nổ");
            Assert.That(Mines.FootTriggers(false, false, 0, 0, 0, 1.0, 1.5, 0), Is.False, "lệch cao 1,5 m: không nổ");
            Assert.That(Mines.VehicleTriggers(false, 0, 0, true, true, "red1", "red", "blue1", "blue", 2.0, 0), Is.True, "mìn thường: xe địch 2 m nổ");
            Assert.That(Mines.VehicleTriggers(false, 0, 0, true, true, "red1", "blue", "blue1", "blue", 2.0, 0), Is.True, "mìn thường: xe phe mình vẫn nổ");
        }

        [Test]
        public void Mine_ArmingAndAirPlacement()
        {
            double arm = Mines.MineArm;
            // armIn 2 s: trừ dần khi > 0 (tickMines dòng 1935–1937); sau 2 s thì sẵn sàng.
            Assert.That(Mines.Armed(ref arm, 0.5), Is.False, "còn 1,5 s");
            Assert.That(Mines.Armed(ref arm, 1.0), Is.False, "còn 0,5 s");
            Assert.That(Mines.Armed(ref arm, 0.5), Is.False, "vừa về 0");
            Assert.That(Mines.Armed(ref arm, 0.1), Is.True, "đã sẵn sàng");
            // Nền HeightAt tại (0,0) là 0,5 m: đứng 2 m trên không thì không cài; chạm đất (0,55 m) thì cài tại mặt sàn 0,5.
            var idx = IndexOf(Array.Empty<BattleBox>());
            Assert.That(Mines.MineY(0, 2.0, 0, (x, y, z) => FloorAt(idx, x, y, z)), Is.Null, "lơ lửng: không cài");
            Near(0.5, Mines.MineY(0, 0.55, 0, (x, y, z) => FloorAt(idx, x, y, z)).Value, "chạm đất: cài ở mặt sàn 0,5");
        }

        [Test]
        public void Snap_PieceRules()
        {
            var fl = Snap.Piece("floor", 4.4, -4.6, 0, 0);
            Assert.That(fl.I, Is.EqualTo(1));
            Assert.That(fl.J, Is.EqualTo(-2));
            var w = Snap.Piece("wall", 1.0, 0.2, 0, 0);
            Assert.That((w.I, w.J, w.Side), Is.EqualTo((1, 0, 1)), "vách lấy cạnh gần nhất (cạnh tây của ô (0,0))");
            Near(3.25, Snap.Y(0, 1), "tầng 1 cao 0,25 + 3");
            Assert.That(Snap.Reach(9), Is.EqualTo(3));
        }

        [Test]
        public void Snap_ProblemRules()
        {
            var flat = new FlatTerrain();
            var fire = Snap.Problem(new List<SnapPiece>(), Snap.Piece("floor", 0, 0, 0, 0), flat, 3);
            Assert.That(fire, Is.EqualTo("Sát đống lửa quá, cháy nhà mất."), "sàn tầng trệt đè ô lửa trại");
            Assert.That(Snap.Problem(new List<SnapPiece>(), Snap.Piece("floor", 12, 0, 0, 0), flat, 3), Is.EqualTo("Quá xa lửa trại."), "ngoài bán kính 3 ô");
            Assert.That(Snap.Problem(new List<SnapPiece>(), Snap.Piece("floor", 3, 0, 1, 0), flat, 3), Is.EqualTo("Không có gì đỡ: cần tháp canh, hai vách bên dưới, hay sàn kề bên."), "sàn tầng 1 không có gì đỡ");
            var tower = new List<SnapPiece> { Snap.Piece("tower", 3, 0, 0, 0) };
            Assert.That(Snap.Problem(tower, Snap.Piece("floor", 3, 0, 1, 0), flat, 3), Is.EqualTo("Đã có sàn ở đây."), "nóc tháp là mặt sàn tầng 1 của ô đó");
            Assert.That(Snap.Problem(tower, Snap.Piece("floor", 6, 0, 1, 0), flat, 3), Is.Null, "ô kề bên chìa ra từ nóc tháp đã đỡ chắc");
            Assert.That(Snap.Problem(new List<SnapPiece>(), Snap.Piece("wall", 3, 0, 1, 0), flat, 3), Is.EqualTo("Vách phải dựng trên sàn."), "vách tầng 1 chưa có sàn");
            Assert.That(Snap.Problem(new List<SnapPiece>(), Snap.Piece("floor", 3, 0, 0, 0), flat, 3), Is.Null, "sàn tầng trệt trên đất phẳng");
        }

        [Test]
        public void Snap_BlockedGroundStopsFloor()
        {
            var blocked = new BlockedTerrain();
            Assert.That(Snap.Problem(new List<SnapPiece>(), Snap.Piece("floor", 3, 0, 0, 0), blocked, 3), Is.EqualTo("Vướng cây, nhà hay nước. Dọn chỗ đã."));
        }

        /// <summary>Thông điệp gửi đi đều qua MessageValidator (trả null là hợp lệ), và server từ chối đúng dạng sai.</summary>
        [Test]
        public void SentMessages_PassValidator()
        {
            Assert.That(Protocol.MessageValidator.Validate(GadgetGate.Message("m203", new[] { 1.0, 1.5, 2.0 }, new[] { 0.0, 0.2, 1.0 })), Is.Null);
            Assert.That(Protocol.MessageValidator.Validate(GadgetGate.Message("repair", target: "v12")), Is.Null);
            Assert.That(Protocol.MessageValidator.Validate(GadgetGate.Message("syringe")), Is.Null);
            Assert.That(Protocol.MessageValidator.Validate(GadgetGate.Message("nonsense")), Is.Not.Null, "kiểu khí tài lạ bị từ chối");
            Assert.That(Protocol.MessageValidator.Validate(Throwables.Message("frag", new V3(1, 2, 3), new V3(0, 3.5, 17))), Is.Null);
            Assert.That(Protocol.MessageValidator.Validate(Throwables.Message("mine", new V3(0, 0, 0), new V3(0, 0, 0))), Is.Not.Null, "mìn không ném qua battleThrow");
            Assert.That(Protocol.MessageValidator.Validate(Melee.Message(1.25, "")), Is.Null);
            Assert.That(Protocol.MessageValidator.Validate(Melee.Message(1.25, "p9")), Is.Null);
            var m = Melee.Message(0.5, "");
            Assert.That(m.target, Is.Null, "không có mục tiêu thì bỏ trường target");
        }

        private sealed class BlockedTerrain : ISnapTerrain
        {
            public SnapCell Cell(int i, int j) => new SnapCell(0, 0);
            public bool Blocked(int i, int j) => true;
        }
    }
}
