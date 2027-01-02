using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;

namespace TenTides.Core.Tests
{
    /// <summary>
    /// Đối chiếu Core/Combat với vector do scripts/unity/vectors/combat.ts sinh ra (CoreTests~/Vectors/combat.json).
    /// Số so sánh với sai số 1e-9, chỉ số / bool / chuỗi so sánh đúng từng giá trị.
    /// </summary>
    public class CombatTests
    {
        private const double Tol = 1e-9;

        private static JsonElement _root;
        private static List<JsonElement> _cases;
        private static BoxIndex _map;
        private static BoxIndex _mapDead;
        private static BoxIndex _deck;

        [OneTimeSetUp]
        public void Load()
        {
            _root = Vectors.Load("combat.json");
            _cases = _root.GetProperty("cases").EnumerateArray().ToList();

            var boxes = _root.GetProperty("boxes").EnumerateArray().Select(ParseBox).ToList();
            _map = Boxes.BuildIndex(boxes);
            _mapDead = Boxes.BuildIndex(boxes);
            _mapDead.Dead = new bool[boxes.Count];
            foreach (var e in _root.GetProperty("dead").EnumerateArray()) _mapDead.Dead[e.GetInt32()] = true;
            _deck = Boxes.BuildIndex(_root.GetProperty("deck").EnumerateArray().Select(ParseBox).ToList());
        }

        // ------------------------------------------------------------ các nhóm kiểm tra

        [Test]
        public void Constants()
        {
            var k = _root.GetProperty("constants");
            var pt = k.GetProperty("penThick");
            Assert.That(Ballistics.PenThick(Caliber.Heavy), Is.EqualTo(Num(pt.GetProperty("heavy"))).Within(Tol));
            Assert.That(Ballistics.PenThick(Caliber.Rifle), Is.EqualTo(Num(pt.GetProperty("rifle"))).Within(Tol));
            Assert.That(Ballistics.PenThick(Caliber.Light), Is.EqualTo(Num(pt.GetProperty("light"))).Within(Tol));
            Assert.That(Ballistics.PenThick(Caliber.Pellet), Is.EqualTo(Num(pt.GetProperty("pellet"))).Within(Tol));
            Assert.That(Ballistics.SheetMetal, Is.EqualTo(Num(k.GetProperty("sheetMetal"))).Within(Tol));
            Assert.That(Boxes.PenMax, Is.EqualTo(Num(k.GetProperty("penMax"))).Within(Tol));
            Assert.That(Boxes.PenDamage, Is.EqualTo(Num(k.GetProperty("penDamage"))).Within(Tol));
            var r = k.GetProperty("ricochet");
            Assert.That(Ballistics.RicochetMetalDeg, Is.EqualTo(Num(r.GetProperty("metal"))).Within(Tol));
            Assert.That(Ballistics.RicochetHardDeg, Is.EqualTo(Num(r.GetProperty("hard"))).Within(Tol));
            Assert.That(Ballistics.RicochetRange, Is.EqualTo(Num(r.GetProperty("range"))).Within(Tol));
            Assert.That(Ballistics.RicochetDamage, Is.EqualTo(Num(r.GetProperty("damage"))).Within(Tol));
            Assert.That(BulletPhysics.BulletGravity, Is.EqualTo(Num(k.GetProperty("bulletGravity"))).Within(Tol));
            var h = k.GetProperty("hitbox");
            Assert.That(Hitbox.HeadR, Is.EqualTo(Num(h.GetProperty("headR"))).Within(Tol));
            Assert.That(Hitbox.HeadYStand, Is.EqualTo(Num(h.GetProperty("headY").GetProperty("stand"))).Within(Tol));
            Assert.That(Hitbox.HeadYCrouch, Is.EqualTo(Num(h.GetProperty("headY").GetProperty("crouch"))).Within(Tol));
            Assert.That(Hitbox.BodyR, Is.EqualTo(Num(h.GetProperty("bodyR"))).Within(Tol));
            Assert.That(Hitbox.BodyTopStand, Is.EqualTo(Num(h.GetProperty("bodyTop").GetProperty("stand"))).Within(Tol));
            Assert.That(Hitbox.BodyTopCrouch, Is.EqualTo(Num(h.GetProperty("bodyTop").GetProperty("crouch"))).Within(Tol));
            Assert.That(Hitbox.SlackXZ, Is.EqualTo(Num(h.GetProperty("slackXZ"))).Within(Tol));
            Assert.That(Hitbox.SlackDown, Is.EqualTo(Num(h.GetProperty("slackDown"))).Within(Tol));
            Assert.That(Hitbox.SlackUp, Is.EqualTo(Num(h.GetProperty("slackUp"))).Within(Tol));
            Assert.That(Hitbox.WallSlack, Is.EqualTo(Num(h.GetProperty("wallSlack"))).Within(Tol));
            // Luật 09/12 (SERVER-RULES-1209): lực cản, hệ số bộ phận, ranh giới bộ phận, mốc năng lượng.
            var dg = k.GetProperty("bulletDrag");
            Assert.That(BulletPhysics.DragSlow, Is.EqualTo(Num(dg.GetProperty("slow"))).Within(Tol));
            Assert.That(BulletPhysics.DragSlowK, Is.EqualTo(Num(dg.GetProperty("slowK"))).Within(Tol));
            Assert.That(BulletPhysics.DragFast, Is.EqualTo(Num(dg.GetProperty("fast"))).Within(Tol));
            Assert.That(BulletPhysics.DragFastK, Is.EqualTo(Num(dg.GetProperty("fastK"))).Within(Tol));
            Assert.That(Wounds.EnergyFull, Is.EqualTo(Num(k.GetProperty("energyFull"))).Within(Tol));
            var zm = k.GetProperty("zoneMult");
            foreach (Caliber cal in Enum.GetValues(typeof(Caliber)))
            {
                var row = zm.GetProperty(cal.ToString().ToLowerInvariant());
                foreach (HitZone z in new[] { HitZone.Neck, HitZone.Chest, HitZone.Stomach, HitZone.Arm, HitZone.Leg })
                    Assert.That(Wounds.TableMult(cal, z), Is.EqualTo(Num(row.GetProperty(z.ToString().ToLowerInvariant()))).Within(Tol), $"{cal} {z}");
            }
            var zg = k.GetProperty("zoneGeometry");
            Assert.That(Wounds.NeckY, Is.EqualTo(Num(zg.GetProperty("neck"))).Within(Tol));
            Assert.That(Wounds.ChestY, Is.EqualTo(Num(zg.GetProperty("chest"))).Within(Tol));
            Assert.That(Wounds.StomachY, Is.EqualTo(Num(zg.GetProperty("stomach"))).Within(Tol));
            Assert.That(Wounds.ArmSide, Is.EqualTo(Num(zg.GetProperty("arm"))).Within(Tol));
            Assert.That(Wounds.ArmLow, Is.EqualTo(Num(zg.GetProperty("armLow"))).Within(Tol));
            Assert.That(Wounds.ProneChest, Is.EqualTo(Num(zg.GetProperty("proneChest"))).Within(Tol));
            Assert.That(Wounds.ProneStomach, Is.EqualTo(Num(zg.GetProperty("proneStomach"))).Within(Tol));
            Assert.That(Wounds.ProneNeck, Is.EqualTo(Num(zg.GetProperty("proneNeck"))).Within(Tol));
        }

        [Test]
        public void DragGroup() => RunGroup("bulletDragOf", "bulletSpeed", "bulletTime", "bulletEnergy");

        [Test]
        public void WoundsGroup() => RunGroup("hitZone", "woundState", "zoneMult", "zoneArmor", "energyFactor", "damageAt", "shotDamage");

        [Test]
        public void RayFamilyGroup() => RunGroup("raycastBoxes", "raycastBoxesHit", "bulletThrough", "boxSpan");

        [Test]
        public void RicochetGroup() => RunGroup("boxNormalAt", "ricochet", "ricochetLimit");

        [Test]
        public void BoxQueriesGroup() => RunGroup("boxAt", "insideBox", "pointInBox", "boxesNear", "deckTop");

        [Test]
        public void PenetrationGroup() =>
            RunGroup("penetration", "penetrableBy", "penetrable", "penCost", "bulletPasses", "boxDurability", "bulletWallFactor", "caliberOf");

        [Test]
        public void BulletPhysicsGroup() =>
            RunGroup("bulletAt", "bulletDrop", "bulletSteps", "flightTime", "flightDistance", "projectileAt", "weaponDrop", "hitboxHeight", "hitPart");

        /// <summary>Súng bắn tỉa: tay, chân đúng 90 máu trong tầm hiệu quả; súng khác giữ bảng theo cỡ đạn.</summary>
        [Test]
        public void SniperLimbsAre90()
        {
            var kar = new WeaponDef { Id = "kar98k", Class = "sniper", Ammo = "762", Damage = 140, Headshot = 300.0 / 140, Range = 400, Velocity = 760 };
            Assert.That(Wounds.ShotDamage(kar, 100, HitZone.Leg), Is.EqualTo(90).Within(1e-9));
            Assert.That(Wounds.ShotDamage(kar, 100, HitZone.Arm), Is.EqualTo(90).Within(1e-9));
            Assert.That(Wounds.ShotDamage(kar, 100, HitZone.Chest), Is.GreaterThanOrEqualTo(100));
            var akm = new WeaponDef { Id = "akm", Class = "ar", Ammo = "762", Damage = 49, Headshot = 2, Range = 110, Velocity = 715 };
            Assert.That(Wounds.ZoneMult(akm, HitZone.Leg), Is.EqualTo(0.8).Within(1e-9)); // đạn nặng: chân 0,8 như bảng cũ
        }

        /// <summary>Mọi case trong file đều thuộc một nhóm trên, không case nào bị bỏ sót.</summary>
        [Test]
        public void EveryCaseIsCovered()
        {
            var known = new HashSet<string>
            {
                "raycastBoxes", "raycastBoxesHit", "bulletThrough", "boxSpan", "boxNormalAt", "ricochet", "ricochetLimit",
                "boxAt", "insideBox", "pointInBox", "boxesNear", "deckTop", "penetration", "penetrableBy", "penetrable",
                "bulletPasses", "boxDurability", "bulletWallFactor", "caliberOf", "bulletAt", "bulletDrop", "bulletSteps",
                "flightTime", "flightDistance", "projectileAt", "weaponDrop", "hitboxHeight", "hitPart",
                "bulletDragOf", "bulletSpeed", "bulletTime", "bulletEnergy", "penCost",
                "hitZone", "zoneMult", "zoneArmor", "energyFactor", "damageAt", "shotDamage", "woundState",
            };
            var unknown = _cases.Select(c => c.GetProperty("fn").GetString()).Where(f => !known.Contains(f)).Distinct().ToList();
            Assert.That(unknown, Is.Empty);
            Assert.That(_cases.Count, Is.GreaterThan(300));
        }

        // ------------------------------------------------------------ chạy từng case

        private static void RunGroup(params string[] fns)
        {
            var failures = new List<string>();
            int n = 0;
            for (int idx = 0; idx < _cases.Count; idx++)
            {
                var c = _cases[idx];
                string fn = c.GetProperty("fn").GetString();
                if (!fns.Contains(fn)) continue;
                n++;
                string err;
                try
                {
                    err = Check(fn, c);
                }
                catch (Exception e)
                {
                    err = "exception " + e.GetType().Name + ": " + e.Message;
                }
                if (err != null) failures.Add($"#{idx} {fn}: {err}");
            }
            Assert.That(n, Is.GreaterThan(0), "không có case nào cho nhóm này");
            Assert.That(failures, Is.Empty, $"{failures.Count}/{n} case lệch:\n" + string.Join("\n", failures.Take(25)));
            TestContext.WriteLine($"{n} case khớp: {string.Join(", ", fns)}");
        }

        /// <summary>Trả null nếu khớp, ngược lại mô tả chỗ lệch.</summary>
        private static string Check(string fn, JsonElement c)
        {
            var exp = c.GetProperty("expect");
            switch (fn)
            {
                case "raycastBoxes":
                    return NumErr(Boxes.RaycastBoxes(IdxOf(c), Vec(c, "o"), Vec(c, "d"), Num(c, "max"), Bool(c, "bullet")), exp);
                case "raycastBoxesHit":
                {
                    var r = Boxes.RaycastBoxesHit(IdxOf(c), Vec(c, "o"), Vec(c, "d"), Num(c, "max"), Bool(c, "bullet"), Int(c, "skip", -1));
                    return NumErr(r.T, exp.GetProperty("t")) ?? IntErr(r.I, exp.GetProperty("i"));
                }
                case "bulletThrough":
                {
                    var r = Boxes.BulletThrough(IdxOf(c), Vec(c, "o"), Vec(c, "d"), Num(c, "max"), Int(c, "maxPens", 1), Cal(c, "cal"));
                    return NumErr(r.T, exp.GetProperty("t")) ?? IntErr(r.I, exp.GetProperty("i")) ?? NumErr(r.Mult, exp.GetProperty("mult")) ?? PensErr(r.Pens, exp.GetProperty("pens"));
                }
                case "boxSpan":
                {
                    var (tin, tout) = Boxes.BoxSpan(IdxOf(c), Int(c, "i"), Vec(c, "o"), Vec(c, "d"));
                    return NumErr(tin, exp[0]) ?? NumErr(tout, exp[1]);
                }
                case "boxNormalAt":
                    return VecErr(Ballistics.BoxNormalAt(IdxOf(c), Int(c, "i"), Vec(c, "p")), exp);
                case "ricochet":
                {
                    var r = Ballistics.Ricochet(IdxOf(c), Int(c, "i"), Vec(c, "p"), Vec(c, "d"));
                    if (exp.ValueKind == JsonValueKind.Null) return r.HasValue ? "mong đợi null nhưng có nảy" : null;
                    if (!r.HasValue) return "mong đợi nảy nhưng trả null";
                    return VecErr(r.Value.D, exp.GetProperty("d")) ?? VecErr(r.Value.N, exp.GetProperty("n")) ?? NumErr(r.Value.Mult, exp.GetProperty("mult"));
                }
                case "ricochetLimit":
                    return NumErr(Ballistics.RicochetLimit(Mat(c, "mat")), exp);
                case "boxAt":
                    return IntErr(Boxes.BoxAt(IdxOf(c), Num(c.GetProperty("p")[0]), Num(c.GetProperty("p")[1]), Num(c.GetProperty("p")[2]), Num(c, "pad")), exp);
                case "insideBox":
                    return BoolErr(Boxes.InsideBox(IdxOf(c), Num(c.GetProperty("p")[0]), Num(c.GetProperty("p")[1]), Num(c.GetProperty("p")[2]), Num(c, "pad")), exp);
                case "pointInBox":
                    return BoolErr(Boxes.PointInBox(ParseBox(c.GetProperty("box")), Num(c.GetProperty("p")[0]), Num(c.GetProperty("p")[1]), Num(c.GetProperty("p")[2]), Num(c, "pad")), exp);
                case "boxesNear":
                    return IntListErr(Boxes.BoxesNear(IdxOf(c), Num(c, "x"), Num(c, "z"), Num(c, "r")), exp);
                case "deckTop":
                    return NumErr(Boxes.DeckTop(IdxOf(c), Num(c, "x"), Num(c, "z")), exp);
                case "penetration":
                    return NumErr(Ballistics.Penetration(ParseBox(c.GetProperty("box")), Cal(c, "cal"), Num(c, "thick")), exp);
                case "penetrableBy":
                    return BoolErr(Ballistics.PenetrableBy(ParseBox(c.GetProperty("box")), Cal(c, "cal")), exp);
                case "penetrable":
                    return BoolErr(Boxes.Penetrable(ParseBox(c.GetProperty("box"))), exp);
                case "bulletPasses":
                    return BoolErr(Boxes.BulletPasses(ParseBox(c.GetProperty("box"))), exp);
                case "boxDurability":
                    return IntErr(Boxes.BoxDurability(ParseBox(c.GetProperty("box"))), exp);
                case "bulletWallFactor":
                    return NumErr(Boxes.BulletWallFactor(ParseBox(c.GetProperty("box"))), exp);
                case "caliberOf":
                {
                    string got = Ballistics.CaliberOf(c.GetProperty("ammo").GetString(), Int(c, "pellets")).ToString().ToLowerInvariant();
                    return got == exp.GetString() ? null : $"got {got} want {exp.GetString()}";
                }
                case "bulletAt":
                    return VecErr(BulletPhysics.BulletAt(Vec(c, "o"), Vec(c, "d"), Num(c, "v"), Num(c, "s")), exp);
                case "bulletDrop":
                    return NumErr(BulletPhysics.BulletDrop(Num(c, "v"), Num(c, "s")), exp);
                case "bulletSteps":
                {
                    var got = BulletPhysics.BulletSteps(Num(c, "v"), Num(c, "max"));
                    var want = exp.EnumerateArray().Select(e => Num(e)).ToList();
                    if (got.Count != want.Count) return $"số mốc {got.Count} / {want.Count}";
                    for (int k = 0; k < want.Count; k++)
                        if (Math.Abs(got[k] - want[k]) > Tol) return $"mốc {k}: got {got[k]:R} want {want[k]:R}";
                    return null;
                }
                case "flightTime":
                    return NumErr(BulletPhysics.FlightTime(Num(c, "v"), Num(c, "s"), BoostOf(c)), exp);
                case "flightDistance":
                    return NumErr(BulletPhysics.FlightDistance(Num(c, "v"), Num(c, "t"), BoostOf(c)), exp);
                case "projectileAt":
                    return VecErr(BulletPhysics.ProjectileAt(Vec(c, "o"), Vec(c, "d"), Num(c, "v"), Num(c, "s"), BoostOf(c)), exp);
                case "weaponDrop":
                    return NumErr(BulletPhysics.WeaponDrop(Num(c, "velocity"), Num(c, "s"), BoostOf(c)), exp);
                case "hitboxHeight":
                    return NumErr(BulletPhysics.HitboxHeight(Bool(c, "crouch")), exp);
                case "hitPart":
                {
                    string got = BulletPhysics.HitPartOf(Bool(c, "claimHead"), Num(c, "py"), Num(c, "targetY"), Bool(c, "crouch")).ToString().ToLowerInvariant();
                    return got == exp.GetString() ? null : $"got {got} want {exp.GetString()}";
                }
                case "bulletDragOf":
                    return NumErr(BulletPhysics.BulletDragOf(Num(c, "v")), exp);
                case "bulletSpeed":
                    return NumErr(BulletPhysics.BulletSpeed(Num(c, "v"), Num(c, "s")), exp);
                case "bulletTime":
                    return NumErr(BulletPhysics.BulletTime(Num(c, "v"), Num(c, "s")), exp);
                case "bulletEnergy":
                    return NumErr(BulletPhysics.BulletEnergy(Num(c, "v"), Num(c, "s")), exp);
                case "penCost":
                    return NumErr(Ballistics.PenCost(ParseBox(c.GetProperty("box")), Num(c, "thick")), exp);
                case "hitZone":
                {
                    var pe = c.GetProperty("pose");
                    var pose = new BodyPose
                    {
                        X = Num(pe, "x"), Y = Num(pe, "y"), Z = Num(pe, "z"), RotY = Num(pe, "rotY"),
                        Crouch = Bool(pe, "crouch"), Prone = Bool(pe, "prone"), Lean = Num(pe, "lean"),
                    };
                    string got = Wounds.HitZoneOf(Vec(c, "p"), pose, Bool(c, "head")).ToString().ToLowerInvariant();
                    if (got != exp.GetString()) return $"got {got} want {exp.GetString()}";
                    int side = Wounds.HitSideOf(Vec(c, "p"), pose, Wounds.HitZoneOf(Vec(c, "p"), pose, Bool(c, "head")));
                    return side == c.GetProperty("side").GetInt32() ? null : $"side got {side} want {c.GetProperty("side").GetInt32()}";
                }
                case "woundState":
                {
                    // Bảng số chép tay trong WoundState phải khớp WOUND.
                    foreach (var n in c.GetProperty("wound").EnumerateObject())
                    {
                        var field = typeof(WoundState).GetField(char.ToUpperInvariant(n.Name[0]) + n.Name.Substring(1));
                        if (field == null || Convert.ToDouble(field.GetValue(null)) != n.Value.GetDouble()) return $"WoundState lệch WOUND.{n.Name}";
                    }
                    int bits = 0;
                    foreach (var row in exp.EnumerateArray())
                    {
                        var want = row.EnumerateArray().Select(v => v.GetDouble()).ToArray();
                        var have = new[]
                        {
                            WoundState.WoundSpeed(bits), WoundState.WoundSway(bits), WoundState.WoundReload(bits),
                            WoundState.CanSprint(bits) ? 1 : 0, WoundState.CanJump(bits) ? 1 : 0,
                            WoundState.CanTwoHand(bits) ? 1 : 0, WoundState.CanClimb(bits) ? 1 : 0, WoundState.BleedLevel(bits),
                        };
                        if (!have.SequenceEqual(want)) return $"bits {bits}: got {string.Join(",", have)} want {string.Join(",", want)}";
                        bits++;
                    }
                    return bits == 4096 ? null : $"chỉ có {bits} dòng";
                }
                case "zoneMult":
                    return NumErr(Wounds.ZoneMult(WeaponOf(c), ZoneOf(c)), exp);
                case "zoneArmor":
                {
                    string got = Wounds.ArmorOf(ZoneOf(c)) switch { ZoneArmor.Helmet => "helmet", ZoneArmor.Vest => "vest", _ => "none" };
                    return got == exp.GetString() ? null : $"got {got} want {exp.GetString()}";
                }
                case "energyFactor":
                    return NumErr(Wounds.EnergyFactor(Num(c, "v"), Num(c, "s")), exp);
                case "damageAt":
                    return NumErr(Wounds.DamageAt(WeaponOf(c), Num(c, "s")), exp);
                case "shotDamage":
                    return NumErr(Wounds.ShotDamage(WeaponOf(c), Num(c, "s"), ZoneOf(c), Num(c, "through")), exp);
                default:
                    return "fn không rõ: " + fn;
            }
        }

        // ------------------------------------------------------------ so sánh

        private static string NumErr(double got, JsonElement exp)
        {
            double want = Num(exp);
            if (double.IsInfinity(want) || double.IsInfinity(got)) return got == want ? null : $"got {got} want {want}";
            return Math.Abs(got - want) <= Tol ? null : $"got {got:R} want {want:R}";
        }

        private static string IntErr(int got, JsonElement exp) =>
            got == exp.GetInt32() ? null : $"got {got} want {exp.GetInt32()}";

        private static string BoolErr(bool got, JsonElement exp) =>
            got == exp.GetBoolean() ? null : $"got {got} want {exp.GetBoolean()}";

        private static string VecErr(V3 got, JsonElement exp) =>
            NumErr(got.X, exp[0]) ?? NumErr(got.Y, exp[1]) ?? NumErr(got.Z, exp[2]);

        private static string IntListErr(List<int> got, JsonElement exp)
        {
            var want = exp.EnumerateArray().Select(e => e.GetInt32()).ToList();
            if (got.Count != want.Count) return $"số khối {got.Count} / {want.Count}";
            for (int k = 0; k < want.Count; k++)
                if (got[k] != want[k]) return $"thứ tự lệch ở {k}: got {got[k]} want {want[k]}";
            return null;
        }

        private static string PensErr(List<PenHit> got, JsonElement exp)
        {
            var want = exp.EnumerateArray().ToList();
            if (got.Count != want.Count) return $"số lần xuyên {got.Count} / {want.Count}";
            for (int k = 0; k < want.Count; k++)
            {
                string err = IntErr(got[k].I, want[k].GetProperty("i")) ?? NumErr(got[k].T, want[k].GetProperty("t")) ?? NumErr(got[k].Mult, want[k].GetProperty("mult"));
                if (err != null) return $"xuyên {k}: {err}";
            }
            return null;
        }

        // ------------------------------------------------------------ đọc JSON

        private static double Num(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.String) return e.GetDouble();
            switch (e.GetString())
            {
                case "Infinity": return double.PositiveInfinity;
                case "-Infinity": return double.NegativeInfinity;
                default: throw new FormatException("số không hợp lệ: " + e.GetString());
            }
        }

        private static double Num(JsonElement c, string name) => Num(c.GetProperty(name));

        private static int Int(JsonElement c, string name) => c.GetProperty(name).GetInt32();

        private static int Int(JsonElement c, string name, int fallback) =>
            c.TryGetProperty(name, out var e) ? e.GetInt32() : fallback;

        private static bool Bool(JsonElement c, string name) =>
            c.TryGetProperty(name, out var e) && e.GetBoolean();

        private static V3 Vec(JsonElement c, string name)
        {
            var e = c.GetProperty(name);
            return new V3(Num(e[0]), Num(e[1]), Num(e[2]));
        }

        private static Caliber Cal(JsonElement c, string name) =>
            (Caliber)Enum.Parse(typeof(Caliber), c.GetProperty(name).GetString(), true);

        private static BoxMat Mat(JsonElement c, string name) =>
            (BoxMat)Enum.Parse(typeof(BoxMat), c.GetProperty(name).GetString(), true);

        private static HitZone ZoneOf(JsonElement c) =>
            (HitZone)Enum.Parse(typeof(HitZone), c.GetProperty("zone").GetString(), true);

        /// <summary>Súng tối thiểu cho các hàm wounds (id, đạn, số viên, hệ số đầu, sát thương, tầm, sơ tốc).</summary>
        private static WeaponDef WeaponOf(JsonElement c)
        {
            var w = c.GetProperty("weapon");
            return new WeaponDef
            {
                Id = w.GetProperty("id").GetString(),
                Class = w.GetProperty("class").GetString(),
                Ammo = w.GetProperty("ammo").GetString(),
                Pellets = Int(w, "pellets"),
                Headshot = Num(w, "headshot"),
                Damage = Num(w, "damage"),
                Range = Num(w, "range"),
                Velocity = Num(w, "velocity"),
            };
        }

        private static Boost? BoostOf(JsonElement c)
        {
            if (!c.TryGetProperty("boost", out var b) || b.ValueKind == JsonValueKind.Null) return null;
            return new Boost(Num(b.GetProperty("vmax")), Num(b.GetProperty("accel")));
        }

        private static BoxIndex IdxOf(JsonElement c)
        {
            string name = c.TryGetProperty("idx", out var e) ? e.GetString() : "map";
            switch (name)
            {
                case "map": return _map;
                case "mapDead": return _mapDead;
                case "deck": return _deck;
                default: throw new FormatException("idx không rõ: " + name);
            }
        }

        private static BattleBox ParseBox(JsonElement e)
        {
            var b = new BattleBox
            {
                X = Num(e.GetProperty("x")),
                Y = Num(e.GetProperty("y")),
                Z = Num(e.GetProperty("z")),
                W = Num(e.GetProperty("w")),
                H = Num(e.GetProperty("h")),
                D = Num(e.GetProperty("d")),
                Rot = Num(e.GetProperty("rot")),
                Pitch = Num(e.GetProperty("pitch")),
                Mat = (BoxMat)Enum.Parse(typeof(BoxMat), e.GetProperty("mat").GetString(), true),
                Solid = e.GetProperty("solid").GetBoolean(),
            };
            if (e.TryGetProperty("part", out var p)) b.Part = (BoxPart)Enum.Parse(typeof(BoxPart), p.GetString(), true);
            if (e.TryGetProperty("deck", out var dk)) b.Deck = dk.GetBoolean();
            return b;
        }
    }
}
