// Đối chiếu Core/Fire với (1) vector do scripts/unity/vectors/fire.ts sinh từ đoạn Shooter.tsx gốc (sai số 1e-9),
// (2) đáp số tính tay từ đọc TS (ghi rõ dòng), (3) kịch bản: giữ cò, ngắm, giật, toả, server từ chối, sát thương.
// System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Tests;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire.Tests
{
    public class FireTests
    {
        private const double Tol = 1e-9;

        // ------------------------------------------------------------------ nạp dữ liệu

        private static string TablesDir([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "Assets", "Data", "Tables"));

        private static readonly Lazy<Dictionary<string, WeaponDef>> Weapons = new Lazy<Dictionary<string, WeaponDef>>(LoadWeapons);

        private static Dictionary<string, WeaponDef> LoadWeapons()
        {
            var map = new Dictionary<string, WeaponDef>();
            using (JsonDocument w = JsonDocument.Parse(File.ReadAllText(Path.Combine(TablesDir(), "weapons.json"))))
                foreach (string arr in new[] { "weapons", "streakWeapons" })
                    foreach (JsonElement e in w.RootElement.GetProperty(arr).EnumerateArray())
                    {
                        WeaponDef d = ParseWeapon(e);
                        map[d.Id] = d;
                    }
            return map;
        }

        private static WeaponDef Weapon(string id) => Weapons.Value[id];

        private static WeaponDef ParseWeapon(JsonElement e)
        {
            var d = new WeaponDef
            {
                Id = S(e, "id"),
                Name = S(e, "name"),
                Class = S(e, "class"),
                Ammo = S(e, "ammo"),
                Mag = I(e, "mag"),
                ExtMag = Has(e, "extMag") ? I(e, "extMag") : 0,
                Rpm = N(e, "rpm"),
                Damage = N(e, "damage"),
                Pellets = I(e, "pellets"),
                Range = N(e, "range"),
                HipSpread = N(e, "hipSpread"),
                AdsSpread = N(e, "adsSpread"),
                Recoil = N(e, "recoil"),
                RecoilSide = N(e, "recoilSide"),
                Auto = B(e, "auto"),
                Reload = N(e, "reload"),
                Zoom = N(e, "zoom"),
                Velocity = N(e, "velocity"),
                Speed = N(e, "speed"),
                Price = I(e, "price"),
                Headshot = N(e, "headshot"),
                Rare = Has(e, "rare") && B(e, "rare"),
                Shell = Has(e, "shell") ? N(e, "shell") : 0,
                Pump = Has(e, "pump") && B(e, "pump"),
                Ads = Has(e, "ads") ? (double?)N(e, "ads") : null,
            };
            if (Has(e, "explosive"))
            {
                JsonElement x = e.GetProperty("explosive");
                d.Explosive = new ExplosiveSpec { Radius = N(x, "radius"), Damage = N(x, "damage"), Armor = N(x, "armor") };
            }
            if (Has(e, "boost"))
            {
                JsonElement x = e.GetProperty("boost");
                d.Boost = new Boost(N(x, "vmax"), N(x, "accel"));
            }
            return d;
        }

        private static string S(JsonElement e, string k) => e.GetProperty(k).GetString();
        private static double N(JsonElement e, string k) => e.GetProperty(k).GetDouble();
        private static int I(JsonElement e, string k) => e.GetProperty(k).GetInt32();
        private static bool B(JsonElement e, string k) => e.GetProperty(k).GetBoolean();
        private static bool Has(JsonElement e, string k) => e.TryGetProperty(k, out _);
        private static double? OptN(JsonElement e, string k) => Has(e, k) && e.GetProperty(k).ValueKind != JsonValueKind.Null ? N(e, k) : (double?)null;
        private static V3 P(JsonElement e) => new V3(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());

        private static JsonElement Vec => _vec ??= Vectors.Load("fire.json");
        private static JsonElement? _vec;

        private static void Near(double expected, double actual, string where) =>
            Assert.That(actual, Is.EqualTo(expected).Within(Tol), where);

        private static void NearV(V3 expected, V3 actual, string where, double tol = Tol)
        {
            Assert.That(actual.X, Is.EqualTo(expected.X).Within(tol), where + ".x");
            Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(tol), where + ".y");
            Assert.That(actual.Z, Is.EqualTo(expected.Z).Within(tol), where + ".z");
        }

        /// <summary>Dãy số ngẫu nhiên theo thứ tự gọi; kiểm đã dùng đúng số lượng (lệch thứ tự là lỗi).</summary>
        private sealed class Draws
        {
            private readonly double[] _d;
            private int _i;
            public Draws(IEnumerable<double> d) => _d = d.ToArray();
            public Func<double> Rand => () =>
            {
                if (_i >= _d.Length) throw new InvalidOperationException("gọi rand nhiều hơn số đã cho");
                return _d[_i++];
            };
            public void AssertAllUsed() => Assert.That(_i, Is.EqualTo(_d.Length), "số lần gọi rand");
        }

        /// <summary>Thế giới rỗng: không tường, không người (cho kịch bản không cần vật lý).</summary>
        private sealed class EmptyWorld : IShotWorld
        {
            public ShotCast? Cast(V3 o, V3 d, double max) => null;
            public BoxIndex Boxes => null;
        }

        /// <summary>Thế giới có một bức tường phẳng vuông góc trục Z tại z = Wz (không có khối, không xuyên).</summary>
        private sealed class WallWorld : IShotWorld
        {
            private readonly double _wz;
            public WallWorld(double wz) => _wz = wz;
            public ShotCast? Cast(V3 o, V3 d, double max)
            {
                if (d.Z <= 0 || o.Z >= _wz) return null;
                double t = (_wz - o.Z) / d.Z;
                return t <= max ? new ShotCast(t, new V3(0, 0, -1), -1) : (ShotCast?)null;
            }
            public BoxIndex Boxes => null;
        }

        private static ShotTarget Standing(string id, double x, double z, string team = "") => new ShotTarget
        {
            Id = id,
            Alive = true,
            Team = team,
            Pose = new BodyPose { X = x, Y = 0, Z = z, RotY = 0, Crouch = false, Prone = false, Lean = 0 },
        };

        private static FireStance StanceOf(JsonElement e) => new FireStance
        {
            AdsT = N(e, "adsT"),
            Aiming = B(e, "aiming"),
            Moving = B(e, "moving"),
            Speed = N(e, "speed"),
            Airborne = B(e, "airborne"),
            Prone = B(e, "prone"),
            Crouching = B(e, "crouching"),
        };

        // ================================================================== 1. vector (fire.json)

        [Test]
        public void Vectors_Spread_MatchShooterBlock()
        {
            foreach (JsonElement c in Vec.GetProperty("spread").EnumerateArray())
            {
                WeaponDef def = Weapon(S(c, "weapon"));
                FireStance st = StanceOf(c.GetProperty("stance"));
                double got = FireRules.SpreadFor(def, st, N(c, "attSpread"), I(c, "shot"), N(c, "bloom"));
                Near(N(c, "out"), got, "spread " + def.Id);
            }
        }

        [Test]
        public void Vectors_AdsStep_MatchShooter()
        {
            foreach (JsonElement c in Vec.GetProperty("ads").EnumerateArray())
            {
                WeaponDef def = Weapon(S(c, "weapon"));
                Near(N(c, "out"), FireRules.AdsStep(def, N(c, "adsT"), B(c, "wantAim"), N(c, "dt")), "ads " + def.Id);
            }
        }

        [Test]
        public void Vectors_BloomDecayAndShot_MatchShooter()
        {
            foreach (JsonElement c in Vec.GetProperty("bloomDecay").EnumerateArray())
                Near(N(c, "out"), FireRules.BloomDecay(N(c, "bloom"), N(c, "dt")), "bloomDecay");
            foreach (JsonElement c in Vec.GetProperty("bloomShot").EnumerateArray())
                Near(N(c, "out"), FireRules.BloomAfterShot(N(c, "bloom"), Weapon(S(c, "weapon"))), "bloomShot " + S(c, "weapon"));
        }

        [Test]
        public void Vectors_PelletRay_MatchShooterLoop()
        {
            foreach (JsonElement c in Vec.GetProperty("pellet").EnumerateArray())
            {
                WeaponDef def = Weapon(S(c, "weapon"));
                var draws = new Draws(c.GetProperty("draws").EnumerateArray().Select(x => x.GetDouble()));
                V3 d = FireRules.PelletRay(P(c.GetProperty("aim")), P(c.GetProperty("muzzle")), P(c.GetProperty("right")), N(c, "spread"), def.Pellets, N(c, "lift"), draws.Rand);
                draws.AssertAllUsed();
                NearV(P(c.GetProperty("out")), d, "pellet " + def.Id);
            }
        }

        [Test]
        public void Vectors_RecoilFrame_MatchShooterUpdateRecoil()
        {
            foreach (JsonElement c in Vec.GetProperty("recoilFrame").EnumerateArray())
            {
                string id = S(c, "weapon");
                WeaponDef def = id == "" ? null : Weapon(id);
                RecoilState r = RecoilFrom(c.GetProperty("recoil"));
                var look = new LookState { Pitch = N(c.GetProperty("look"), "pitch"), Yaw = N(c.GetProperty("look"), "yaw") };
                FireRecoil.UpdateFrame(r, look, N(c, "dt"), N(c, "now"), N(c, "lastShot"), def != null ? def.Rpm : 0, p => p);
                JsonElement o = c.GetProperty("out");
                AssertRecoil(o.GetProperty("recoil"), r, "recoilFrame " + id);
                Near(N(o.GetProperty("look"), "pitch"), look.Pitch, "look.pitch");
                Near(N(o.GetProperty("look"), "yaw"), look.Yaw, "look.yaw");
            }
        }

        [Test]
        public void Vectors_ShotKick_MatchShooterFireRecoil()
        {
            foreach (JsonElement c in Vec.GetProperty("shotKick").EnumerateArray())
            {
                WeaponDef def = Weapon(S(c, "weapon"));
                JsonElement st = c.GetProperty("stance");
                var stance = new FireStance
                {
                    Aiming = B(st, "aiming"),
                    Crouching = B(st, "crouching"),
                    Prone = B(st, "prone"),
                    Moving = B(st, "moving"),
                    Airborne = B(st, "airborne"),
                    Scoped = B(st, "scoped"),
                    Zoom = N(st, "zoom"),
                };
                JsonElement eff = c.GetProperty("eff");
                var attStats = new AttachmentStats { RecoilV = N(eff, "recoilV"), RecoilH = N(eff, "recoilH"), ProneRecoil = N(eff, "proneRecoil") };
                var s = new FireState { Bloom = N(c, "bloom") };
                CopyRecoil(c.GetProperty("recoil"), s.Recoil);
                var draws = new Draws(c.GetProperty("draws").EnumerateArray().Select(x => x.GetDouble()));
                ShotKick k = FireRecoil.ApplyShot(s, def, attStats, stance, draws.Rand);
                draws.AssertAllUsed();
                JsonElement o = c.GetProperty("out");
                Near(N(o, "up"), k.Up, "kick up");
                Near(N(o, "side"), k.Side, "kick side");
                Near(N(o, "bloom"), s.Bloom, "bloom");
                AssertRecoil(o.GetProperty("recoil"), s.Recoil, "shotKick " + def.Id);
            }
        }

        [Test]
        public void Vectors_Muzzle_MatchShooterOrigin()
        {
            foreach (JsonElement c in Vec.GetProperty("muzzle").EnumerateArray())
            {
                V3 cam = P(c.GetProperty("camPos"));
                V3 fwd = P(c.GetProperty("fwd"));
                V3 right = P(c.GetProperty("right"));
                JsonElement st = c.GetProperty("stance");
                V3 got = B(c, "first")
                    ? FireOrigin.FirstPersonMuzzle(cam, fwd, right)
                    : FireOrigin.ThirdPersonMuzzle(P(c.GetProperty("localPosition")), fwd, right, B(st, "prone"), B(st, "crouching"), N(st, "lean"));
                NearV(P(c.GetProperty("out")), got, "muzzle");
            }
        }

        [Test]
        public void Vectors_Lift_MatchWeaponDrop()
        {
            foreach (JsonElement c in Vec.GetProperty("lift").EnumerateArray())
                Near(N(c, "out"), FireRules.LiftFor(Weapon(S(c, "weapon")), N(c, "zero")), "lift " + S(c, "weapon"));
        }

        [Test]
        public void Vectors_RayBody_MatchSquad()
        {
            foreach (JsonElement c in Vec.GetProperty("rayBody").EnumerateArray())
            {
                BodyPose pose = PoseOf(c.GetProperty("pose"));
                PersonRayHit? got = HitBody.RayBody(P(c.GetProperty("o")), P(c.GetProperty("d")), pose);
                JsonElement o = c.GetProperty("out");
                if (o.ValueKind == JsonValueKind.Null)
                {
                    Assert.That(got.HasValue, Is.False, "rayBody phải trượt");
                    continue;
                }
                Assert.That(got.HasValue, Is.True, "rayBody phải trúng");
                Near(N(o, "t"), got.Value.T, "rayBody t");
                Assert.That(got.Value.Part == HitPart.Head, Is.EqualTo(B(o, "head")), "rayBody head");
            }
        }

        [Test]
        public void Vectors_CheckBodyPoint_MatchSquad()
        {
            foreach (JsonElement c in Vec.GetProperty("checkBody").EnumerateArray())
            {
                BodyPose pose = PoseOf(c.GetProperty("pose"));
                double slack = c.GetProperty("slack").ValueKind == JsonValueKind.Null ? 1.6 : N(c, "slack");
                PointCheck? got = HitBody.CheckBodyPoint(P(c.GetProperty("p")), pose, B(c, "claimHead"), slack);
                JsonElement o = c.GetProperty("out");
                if (o.ValueKind == JsonValueKind.Null)
                {
                    Assert.That(got.HasValue, Is.False, "checkBodyPoint phải null");
                    continue;
                }
                Assert.That(got.HasValue, Is.True, "checkBodyPoint phải có điểm");
                Assert.That(got.Value.Head, Is.EqualTo(B(o, "head")), "checkBodyPoint head");
            }
        }

        [Test]
        public void Vectors_LeanShift_MatchSquad()
        {
            foreach (JsonElement c in Vec.GetProperty("leanShift").EnumerateArray())
                NearV(P(c.GetProperty("out")), HitBody.LeanShift(N(c, "rotY"), N(c, "lean"), B(c, "crouch"), N(c, "h")), "leanShift");
        }

        [Test]
        public void Vectors_ProneParts_MatchSquad()
        {
            foreach (JsonElement c in Vec.GetProperty("proneParts").EnumerateArray())
            {
                (V3 head, V3 a, V3 cc) = HitBody.ProneParts(PoseOf(c.GetProperty("pose")));
                JsonElement o = c.GetProperty("out");
                NearV(P(o.GetProperty("head")), head, "prone head");
                NearV(P(o.GetProperty("a")), a, "prone a");
                NearV(P(o.GetProperty("c")), cc, "prone c");
            }
        }

        [Test]
        public void Vectors_Falloff_MatchBattleItems()
        {
            foreach (JsonElement c in Vec.GetProperty("falloff").EnumerateArray())
                Near(N(c, "out"), WeaponRules.Falloff(Weapon(S(c, "weapon")), N(c, "distance")), "falloff");
        }

        // ================================================================== 2. đáp số tính tay

        [Test]
        public void Hand_AdsFullyAimed_FirstShot_IsOneFifthOfAdsSpread()
        {
            // Shooter.tsx 613–625, 624: adsK = 1 → spread = adsSpread; phát đầu (shot 0), một viên: × (1 − 0,8).
            WeaponDef m416 = Weapon("m416");
            var st = new FireStance { AdsT = 1 };
            double s = FireRules.SpreadFor(m416, st, 1, 0, 0);
            Assert.That(s, Is.EqualTo(m416.AdsSpread * 0.2).Within(1e-12));
            // Phát thứ hai (shot 1) không còn ưu đãi: vẫn bằng adsSpread.
            Assert.That(FireRules.SpreadFor(m416, st, 1, 1, 0), Is.EqualTo(m416.AdsSpread).Within(1e-12));
        }

        [Test]
        public void Hand_HipSpread_StandingStill_IsHipPlusBloom()
        {
            // adsK = 0 (adsT = 0), đứng yên, không phụ kiện: spread = hipSpread + bloom (dòng 614, 625).
            WeaponDef m416 = Weapon("m416");
            Near(m416.HipSpread + 0.005, FireRules.SpreadFor(m416, new FireStance(), 1, 1, 0.005), "hip + bloom");
        }

        [Test]
        public void Hand_CrouchAndProne_ScaleByFactorsFromSource()
        {
            // Dòng 617–619: ngồi xổm × 0,65; nằm yên × 0,5; nằm và đang chạy × 1.
            WeaponDef akm = Weapon("akm");
            double stand = FireRules.SpreadFor(akm, new FireStance(), 1, 1, 0);
            Near(stand * 0.65, FireRules.SpreadFor(akm, new FireStance { Crouching = true }, 1, 1, 0), "crouch");
            Near(stand * 0.5, FireRules.SpreadFor(akm, new FireStance { Prone = true }, 1, 1, 0), "prone still");
            // Nằm sấp mà đang đi: không giảm (× 1), nhưng vẫn × 1,5 của đi lại (dòng 615, 618).
            Near(stand * 1.5, FireRules.SpreadFor(akm, new FireStance { Prone = true, Moving = true }, 1, 1, 0), "prone moving");
        }

        [Test]
        public void Hand_MovingAndAirborne_Multipliers()
        {
            // Dòng 615–616: chạy 1,5 (1,9 khi > 6,5 m/s), ngắm 1,6, nhảy 3.
            WeaponDef akm = Weapon("akm");
            double stand = FireRules.SpreadFor(akm, new FireStance(), 1, 1, 0);
            Near(stand * 1.5, FireRules.SpreadFor(akm, new FireStance { Moving = true, Speed = 4 }, 1, 1, 0), "walk");
            Near(stand * 1.9, FireRules.SpreadFor(akm, new FireStance { Moving = true, Speed = 7 }, 1, 1, 0), "sprint");
            Near(stand * 3, FireRules.SpreadFor(akm, new FireStance { Airborne = true }, 1, 1, 0), "air");
        }

        [Test]
        public void Hand_Bloom_GrowsByQuarterRecoil_AndCapsAtHipSpread()
        {
            // Dòng 1073: min(hipSpread, bloom + recoil × 0,25).
            WeaponDef m416 = Weapon("m416");
            Near(m416.Recoil * 0.25, FireRules.BloomAfterShot(0, m416), "một phát");
            double b = 0;
            for (int i = 0; i < 50; i++) b = FireRules.BloomAfterShot(b, m416);
            Near(m416.HipSpread, b, "trần bằng hipSpread");
        }

        [Test]
        public void Hand_Pellet_NoRandomFactorForShotgun()
        {
            // Shotgun (pellets > 1): không gọi hệ số ngẫu nhiên. draws = [a, r].
            // a = 0 → cos = 1, sin = 0; r = sqrt(0,25) × 0,1 = 0,05. d = (0,0,1) + right·0,05 = (0,05,0,1)… chuẩn hoá.
            var draws = new Draws(new[] { 0.0, 0.25 });
            V3 d = FireRules.PelletRay(new V3(0, 0, 10), new V3(0, 0, 0), new V3(1, 0, 0), 0.1, 9, 0, draws.Rand);
            draws.AssertAllUsed();
            double len = Math.Sqrt(0.05 * 0.05 + 1);
            NearV(new V3(0.05 / len, 0, 1 / len), d, "pellet hand");
        }

        [Test]
        public void Hand_Pellet_SingleShotGetsRandomFactor()
        {
            // Súng một viên: thêm hệ số 0,5 + r × 0,5 (dòng 878). r0 = 1 → hệ số 1; spread = 0,1 × 1.
            var draws = new Draws(new[] { 1.0, 0.0, 0.0 });
            V3 d = FireRules.PelletRay(new V3(0, 0, 10), new V3(0, 0, 0), new V3(1, 0, 0), 0.1, 1, 0, draws.Rand);
            draws.AssertAllUsed();
            // a = 0 → chỉ lệch ngang; r = sqrt(0) × spread = 0 → hướng không đổi.
            NearV(new V3(0, 0, 1), d, "single hand");
        }

        [Test]
        public void Hand_Pellet_LiftRaisesAimByDropOverRange()
        {
            // Dòng 883: d.y += lift × sqrt(1 − d.y²), rồi chuẩn hoá.
            var draws = new Draws(new[] { 0.0, 0.0, 0.0 });
            V3 d = FireRules.PelletRay(new V3(0, 0, 1), new V3(0, 0, 0), new V3(1, 0, 0), 0, 1, 0.01, draws.Rand);
            double len = Math.Sqrt(1 + 0.01 * 0.01);
            NearV(new V3(0, 0.01 / len, 1 / len), d, "lift hand");
        }

        [Test]
        public void Hand_Recoil_KickIsCappedAtOnePointFour()
        {
            // Dòng 1070: kick = min(1,4, kick + punch.body). AR body = 0,6: sau 3 phát 1,4 (đã chạm trần) → còn 1,4.
            var s = new FireState();
            var att = new AttachmentStats { RecoilV = 1, RecoilH = 1, ProneRecoil = 1 };
            var st = new FireStance();
            var ar = Weapon("m416");
            var draws = new Draws(Enumerable.Repeat(0.5, 4 * 40).ToArray());
            // Lần đầu: vẫn cần đủ số ngẫu nhiên, nên gọi từng phát với bộ bốn số.
            FireRecoil.ApplyShot(s, ar, att, st, draws.Rand);
            Near(FireConst.Punch["ar"].Body, s.Recoil.Kick, "kick sau phát 1");
            for (int i = 0; i < 5; i++) FireRecoil.ApplyShot(s, ar, att, st, draws.Rand);
            Near(FireConst.KickMax, s.Recoil.Kick, "kick trần");
        }

        [Test]
        public void Hand_Recoil_RecoveryClearsPitchAfterIdle()
        {
            // Dòng 789–800: sau khi im đủ lâu thì tâm ngắm trôi về (tốc độ 7/s), shot về 0.
            // Góc nhìn = góc gốc + phần giật đã dồn (look.pitch + r.pitch giữ nguyên khi giật; xem updateRecoil dòng 784–800).
            var r = new RecoilState { Pitch = 0.1, Yaw = 0.05, Shot = 4 };
            var look = new LookState { Pitch = -0.1, Yaw = 0.05 };
            double now = 1000;
            for (int i = 0; i < 240; i++) FireRecoil.UpdateFrame(r, look, 1.0 / 60, now + i * 1000.0 / 60, 0, 700, p => p);
            Assert.That(r.Pitch, Is.LessThan(1e-6));
            Assert.That(r.Yaw, Is.LessThan(1e-6));
            Near(0, look.Pitch, "góc nhìn về chỗ cũ (dọc)");
            Near(0, look.Yaw, "góc nhìn về chỗ cũ (ngang)");
            Assert.That(r.Shot, Is.EqualTo(0));
        }

        [Test]
        public void Hand_Interval_IsSixtyThousandOverRpm()
        {
            // Dòng 720: 60000 / rpm. AR 700 rpm → 85,714 ms.
            Near(60000.0 / 700, FireRules.IntervalMs(700), "interval");
        }

        [Test]
        public void Hand_Swap_DurationsByClass()
        {
            // Dòng 553: dao/ném/mìn 0,35; súng lục 0,4; bắn tỉa, súng máy 0,75; còn lại 0,55.
            Assert.That(FireConst.SwapDuration("", null), Is.EqualTo(0.35));
            Assert.That(FireConst.SwapDuration("frag", null), Is.EqualTo(0.35));
            Assert.That(FireConst.SwapDuration("pistol", Weapon("p92")), Is.EqualTo(0.4));
            Assert.That(FireConst.SwapDuration("primary1", Weapon("kar98k")), Is.EqualTo(0.75));
            Assert.That(FireConst.SwapDuration("primary1", Weapon("m249")), Is.EqualTo(0.75));
            Assert.That(FireConst.SwapDuration("primary1", Weapon("m416")), Is.EqualTo(0.55));
        }

        [Test]
        public void Hand_Damage_ArmorBodyAbsorbsThirtyPercent_DurabilityFromRoundedBlock()
        {
            // BattleRoom.damage dòng 1510–1516: giáp cấp 1 chặn 0,3; độ bền trừ round(30 × 1,5) = 45.
            var v = new VictimKit { Hp = 100, Armor = 1, ArmorHp = 200 };
            DamageResult r = Damage.Apply(v, 100, DamagePart.Body);
            Near(70, r.Amount, "sau giáp");
            Assert.That(v.ArmorHp, Is.EqualTo(155));
            Assert.That(v.Hp, Is.EqualTo(30));
            Assert.That(r.Armor, Is.True);
            Assert.That(r.Killed, Is.False);
        }

        [Test]
        public void Hand_Damage_HelmetAbsorbsOnlyHeadshots()
        {
            // Mũ cấp 2 chặn 0,4 với đầu; thân không được mũ. Đầu 86: chặn 34,4 → còn 51,6; độ bền 150 − round(51,6) = 98.
            var v = new VictimKit { Hp = 100, Helmet = 2, HelmetHp = 150 };
            DamageResult head = Damage.Apply(v, 86, DamagePart.Head);
            Near(51.6, head.Amount, "đầu sau mũ");
            Assert.That(v.HelmetHp, Is.EqualTo(98));
            Assert.That(v.Hp, Is.EqualTo(100 - 52));
            var body = new VictimKit { Hp = 100, Helmet = 2, HelmetHp = 150 };
            Near(40, Damage.Apply(body, 40, DamagePart.Body).Amount, "thân không qua mũ");
        }

        [Test]
        public void Hand_Damage_JuggernautSoakDividesByThree()
        {
            // streaks.ts JUGGERNAUT.soak = 3: 90 → 30, trước khi giáp.
            var v = new VictimKit { Hp = 100, Juggernaut = true };
            Near(30, Damage.Apply(v, 90, DamagePart.Body).Amount, "soak");
            Assert.That(v.Hp, Is.EqualTo(70));
        }

        [Test]
        public void Hand_Damage_ZoneIgnoresArmorAndSoak()
        {
            // Dòng 1502: vùng độc không bị giáp / Juggernaut đỡ.
            var v = new VictimKit { Hp = 100, Juggernaut = true, Armor = 3, ArmorHp = 250 };
            Near(12, Damage.Apply(v, 12, DamagePart.Zone).Amount, "zone");
            Assert.That(v.Hp, Is.EqualTo(88));
        }

        [Test]
        public void Hand_Damage_HpLossAtLeastOneAndHitMessageKinds()
        {
            // Dòng 1530: mất máu ít nhất 1; dòng 1420: kind = kill / head / body; head chỉ khi hạ gục bằng đầu.
            var v = new VictimKit { Hp = 1 };
            DamageResult r = Damage.Apply(v, 0.2, DamagePart.Body);
            Assert.That(v.Hp, Is.EqualTo(0));
            Assert.That(r.Killed, Is.True);
            HitMsg kill = Damage.HitFor(r, true);
            Assert.That(kill.Kind, Is.EqualTo("kill"));
            Assert.That(kill.Head, Is.True);
            Assert.That(Damage.HitFor(new DamageResult { Amount = 40.4 }, true).Kind, Is.EqualTo("head"));
            Assert.That(Damage.HitFor(new DamageResult { Amount = 40.4 }, true).Amount, Is.EqualTo(40));
        }

        // ================================================================== 3. kịch bản

        [Test]
        public void Scenario_HoldTriggerOnAr_OneSecond_ShotCountIsRpmOver60WithinOne()
        {
            // AKM (AR, 600 rpm): giữ cò 1 s ở 60 fps phải ra 600/60 = 10 phát, sai ±1.
            WeaponDef def = Weapon("akm");
            int shots = RunHoldTrigger(def, 1000, out _);
            Assert.That(Math.Abs(shots - def.Rpm / 60), Is.LessThanOrEqualTo(1.0), "số phát " + shots);
        }

        [Test]
        public void Scenario_HoldTrigger_FrameQuantizesCadence_AtSixtyFps()
        {
            // Shooter.tsx dòng 731: nextShotAt = max(nextShotAt, now) + interval. Khi phát bắn trễ tới khung kế tiếp,
            // mốc mới tính từ `now`, nên chu kỳ thực làm tròn lên bội số khung hình: M416 (85,7 ms) ở 60 fps (16,7 ms)
            // ra 100 ms, tức 600 rpm thay vì 700. Ghi nhận như hành vi của bản TS; không phải lỗi của port.
            WeaponDef def = Weapon("m416");
            int shots = RunHoldTrigger(def, 1000, out _);
            Assert.That(shots, Is.EqualTo(10));
        }

        [Test]
        public void Scenario_SemiAuto_OneShotPerPress_AndBufferedPressFiresAtCadence()
        {
            // SKS (bán tự động, 330 rpm → 181,8 ms). Bấm tại 0 ms bắn; bấm lại lúc 50 ms được giữ 180 ms, bắn lúc 190 ms.
            WeaponDef def = Weapon("sks");
            var s = ReadyState("sks", 30);
            var f = Frame("sks", def, 30);
            s.Input.Pressed = true;
            s.Input.PressedAt = 0;
            Assert.That(Step(s, f, 0, out _), Is.EqualTo(FireAction.Fired));
            s.Input.Pressed = true;
            s.Input.PressedAt = 50;
            Assert.That(Step(s, f, 50, out _), Is.EqualTo(FireAction.None));
            Assert.That(s.Input.PressedAt, Is.EqualTo(50), "giữ cú bấm lại");
            Assert.That(Step(s, f, 190, out _), Is.EqualTo(FireAction.Fired), "bắn lúc tới nhịp");
            Assert.That(Step(s, f, 260, out _), Is.EqualTo(FireAction.None), "hết hạn giữ 180 ms");
        }

        [Test]
        public void Scenario_ServerGate_AllowsLagBurstButKeepsAverageRate()
        {
            // BattleRoom.fire: từ chối khi now − lastShotAt < 60000/rpm − LAG_FIRE_BURST; mốc ghi là giờ lý thuyết.
            WeaponDef def = Weapon("m416");
            double interval = 60000 / def.Rpm;
            var p = new ServerShooter { Mag = 100 };
            var bursts = new Dictionary<string, MinigunBurst>();
            V3 o = new V3(0, 1.5, 0);
            // Gói nghẽn tới dồn cục: được vài phát cùng lúc, hết phần lề thì bị chặn.
            int burst = 0;
            while (burst < 20 && ServerGate.Check(p, true, "m416", "m416", def, 10000, o, "a", bursts) == FireReject.None)
            {
                ServerGate.Commit(p, def, 10000);
                burst++;
            }
            Assert.That(burst, Is.EqualTo(1 + (int)(ServerGate.LagFireBurstMs / interval)));
            Assert.That(ServerGate.Check(p, true, "m416", "m416", def, 10000, o, "a", bursts), Is.EqualTo(FireReject.TooFast));
            // Client bắn đúng theo lịch thì server nhận hết.
            p.LastShotAt = 0;
            for (int i = 0; i < 20; i++)
            {
                double t = 20000 + i * interval;
                Assert.That(ServerGate.Check(p, true, "m416", "m416", def, t, o, "a", bursts), Is.EqualTo(FireReject.None), "phát " + i);
                ServerGate.Commit(p, def, t);
            }
        }

        [Test]
        public void Scenario_ServerGate_RejectsWhenReloadingExceptShellWeapons_AndOriginFar()
        {
            WeaponDef ar = Weapon("m416");
            var bursts = new Dictionary<string, MinigunBurst>();
            var p = new ServerShooter { Mag = 10, Reloading = true };
            Assert.That(ServerGate.Check(p, true, "m416", "m416", ar, 1e6, new V3(0, 1.5, 0), "a", bursts), Is.EqualTo(FireReject.Reloading));
            // S1897 nạp từng viên: bắn là dừng nạp, được phép.
            WeaponDef s1897 = Weapon("s1897");
            var p2 = new ServerShooter { Mag = 3, Reloading = true };
            Assert.That(ServerGate.Check(p2, true, "s1897", "s1897", s1897, 1e6, new V3(0, 1.5, 0), "a", bursts), Is.EqualTo(FireReject.None));
            // Đầu nòng cách người bắn quá 4 m ngang hoặc quá 3 m trên đầu thì từ chối.
            var p3 = new ServerShooter { Mag = 10, X = 0, Y = 0, Z = 0 };
            Assert.That(ServerGate.Check(p3, true, "m416", "m416", ar, 1e6, new V3(4.5, 1.5, 0), "a", bursts), Is.EqualTo(FireReject.OriginTooFar));
            Assert.That(ServerGate.Check(p3, true, "m416", "m416", ar, 1e6, new V3(0, 3.5, 0), "a", bursts), Is.EqualTo(FireReject.OriginTooFar));
            Assert.That(ServerGate.Check(p3, true, "m416", "m416", ar, 1e6, new V3(0, -1.5, 0), "a", bursts), Is.EqualTo(FireReject.OriginTooFar));
            Assert.That(ServerGate.Check(p3, true, "m416", "m416", ar, 1e6, new V3(3.9, 2.9, 0), "a", bursts), Is.EqualTo(FireReject.None));
        }

        [Test]
        public void Scenario_ServerGate_MinigunNeedsJuggernaut()
        {
            WeaponDef mg = Weapon("minigun");
            var bursts = new Dictionary<string, MinigunBurst>();
            var p = new ServerShooter { Mag = 200, Juggernaut = false };
            Assert.That(ServerGate.Check(p, true, "minigun", "minigun", mg, 1e5, new V3(0, 1.5, 0), "a", bursts), Is.EqualTo(FireReject.MinigunNotAllowed));
            p.Juggernaut = true;
            Assert.That(ServerGate.Check(p, true, "minigun", "minigun", mg, 1e5, new V3(0, 1.5, 0), "a", bursts), Is.EqualTo(FireReject.None));
        }

        [Test]
        public void Scenario_HeadshotMultiplier_AppliesToServerDamage()
        {
            // M416: sát thương đầu = damage × headshot (= 86). Trúng đầu ở 20 m (trong tầm 120 m) không giảm.
            WeaponDef def = Weapon("m416");
            Near(86, WeaponRules.HitAmount(def, 20, true, 1), "head amount");
            Near(def.Damage, WeaponRules.HitAmount(def, 20, false, 1), "body amount");

            // Qua máy chủ thật (ServerHits.Resolve): người đứng ở 20 m, tia ngang qua đầu.
            var target = Standing("enemy", 0, 20);
            var f = ServerHits.Resolve(
                def,
                new V3(0, 1.62, 0),
                new List<V3> { new V3(0, 0, 1) },
                new List<FireHit> { new FireHit { Target = "enemy", Part = HitPart.Head, D = 20 - 0.15, Ray = 0 } },
                OpenStops(1, def),
                "me", "", true,
                id => id == "enemy" ? target : null,
                id => null);
            Assert.That(f.Dealt.Count, Is.EqualTo(1));
            Near(86, f.Dealt[0].Amount, "server head amount");
            Assert.That(f.Dealt[0].Head, Is.True);
        }

        [Test]
        public void Scenario_ArmorAbsorbsServerDamage_ThenHpLoss()
        {
            // Trúng thân khi có giáp cấp 2 (chặn 0,4): 40 → 24, hp mất round(24) = 24.
            var v = new VictimKit { Hp = 100, Armor = 2, ArmorHp = 220 };
            DamageResult r = Damage.Apply(v, 40, DamagePart.Body);
            Near(24, r.Amount, "sau giáp");
            Assert.That(v.Hp, Is.EqualTo(76));
            Assert.That(v.ArmorHp, Is.EqualTo(220 - 24));
            HurtMsg hurt = Damage.HurtFor(r);
            Assert.That(hurt.Amount, Is.EqualTo(24));
            Assert.That(hurt.Armor, Is.True);
        }

        [Test]
        public void Scenario_ServerRejectsClaimThroughWall_AndAcceptsBeforeWall()
        {
            // Tường găm ở 5 m: điểm claim sau tường (20 m) bị loại; điểm trước tường (4 m) được chấp nhận.
            WeaponDef def = Weapon("m416");
            var target = Standing("enemy", 0, 20);
            var stops = OpenStops(1, def);
            stops[0].Wall = 5;
            var behind = ServerHits.Resolve(def, new V3(0, 1.62, 0), new List<V3> { new V3(0, 0, 1) },
                new List<FireHit> { new FireHit { Target = "enemy", Part = HitPart.Head, D = 19.85, Ray = 0 } },
                stops, "me", "", true, id => target, id => null);
            Assert.That(behind.Dealt.Count, Is.EqualTo(0), "điểm sau tường bị loại");

            var near = Standing("enemy", 0, 4);
            var ok = ServerHits.Resolve(def, new V3(0, 1.62, 0), new List<V3> { new V3(0, 0, 1) },
                new List<FireHit> { new FireHit { Target = "enemy", Part = HitPart.Head, D = 3.85, Ray = 0 } },
                stops, "me", "", true, id => near, id => null);
            Assert.That(ok.Dealt.Count, Is.EqualTo(1), "điểm trước tường được nhận");
        }

        [Test]
        public void Scenario_FriendlyFireHits_SelfAndDeadAreSkipped()
        {
            WeaponDef def = Weapon("m416");
            var mate = Standing("mate", 0, 10, "red");
            var dead = Standing("dead", 0, 10, "blue");
            dead.Alive = false;
            var hits = new List<FireHit>
            {
                new FireHit { Target = "mate", Part = HitPart.Body, D = 9.7, Ray = 0 },
                new FireHit { Target = "dead", Part = HitPart.Body, D = 9.7, Ray = 0 },
                new FireHit { Target = "me", Part = HitPart.Body, D = 9.7, Ray = 0 },
            };
            var f = ServerHits.Resolve(def, new V3(0, 1.4, 0), new List<V3> { new V3(0, 0, 1) }, hits, OpenStops(1, def), "me", "red", true,
                id => id == "mate" ? mate : id == "dead" ? dead : null, id => null);
            // Đồng đội trúng như địch (bắn nhầm); người chết và chính mình thì bỏ.
            Assert.That(f.Dealt.Count, Is.EqualTo(1));
        }

        [Test]
        public void Scenario_OnePerRay_AndRangeGate()
        {
            // Mỗi tia chỉ một điểm trúng (hitRay); điểm quá tầm (maxRangeOf) bị bỏ.
            WeaponDef def = Weapon("m416");
            var a = Standing("a", 0, 10);
            var b = Standing("b", 0, 10.2);
            var hits = new List<FireHit>
            {
                new FireHit { Target = "a", Part = HitPart.Body, D = 9.7, Ray = 0 },
                new FireHit { Target = "b", Part = HitPart.Body, D = 9.9, Ray = 0 },
                new FireHit { Target = "a", Part = HitPart.Body, D = 9.7, Ray = 5 },
            };
            var f = ServerHits.Resolve(def, new V3(0, 1.4, 0), new List<V3> { new V3(0, 0, 1) }, hits, OpenStops(1, def), "me", "", true,
                id => id == "a" ? a : id == "b" ? b : null, id => null);
            Assert.That(f.Dealt.Count, Is.EqualTo(1));
            Assert.That(f.Dealt[0].Target, Is.EqualTo("a"));

            var far = ServerHits.Resolve(def, new V3(0, 1.4, 0), new List<V3> { new V3(0, 0, 1) },
                new List<FireHit> { new FireHit { Target = "a", Part = HitPart.Body, D = WeaponRules.MaxRangeOf(def) + 1, Ray = 0 } },
                OpenStops(1, def), "me", "", true, id => a, id => null);
            Assert.That(far.Dealt.Count, Is.EqualTo(0));
        }

        [Test]
        public void Scenario_Shotgun_SumsPelletsPerTarget_AndOnlyFirstPelletCountsPerRay()
        {
            // Shotgun 9 viên: các viên trúng cùng người cộng dồn; cờ đầu nếu có viên trúng đầu.
            WeaponDef s686 = Weapon("s686");
            Assert.That(s686.Pellets, Is.EqualTo(9));
            var target = Standing("enemy", 0, 8);
            var rays = new List<V3>();
            var hits = new List<FireHit>();
            for (int i = 0; i < 9; i++)
            {
                rays.Add(new V3(0, 0, 1));
                hits.Add(new FireHit { Target = "enemy", Part = i == 3 ? HitPart.Head : HitPart.Body, D = 7.8, Ray = i });
            }
            var f = ServerHits.Resolve(s686, new V3(0, 1.4, 0), rays, hits, OpenStops(9, s686), "me", "", true, id => target, id => null);
            Assert.That(f.Dealt.Count, Is.EqualTo(1));
            // 8 viên trúng thân + 1 viên trúng đầu (viên thứ tư).
            Near(8 * WeaponRules.HitAmount(s686, 7.8, false, 1) + WeaponRules.HitAmount(s686, 7.8, true, 1), f.Dealt[0].Amount, "tổng 9 viên");
            Assert.That(f.Dealt[0].Head, Is.True);
        }

        [Test]
        public void Scenario_BloomDecaysBackToZero()
        {
            // Dòng 610: bloom giảm 0,03/s khi không bắn; sau 10 phát đã chạm trần hipSpread rồi tự hồi về 0 trong khoảng 1 s.
            WeaponDef m416 = Weapon("m416");
            var s = new FireState();
            for (int i = 0; i < 10; i++) s.Bloom = FireRules.BloomAfterShot(s.Bloom, m416);
            Near(m416.HipSpread, s.Bloom, "trần");
            double before = s.Bloom;
            for (int i = 0; i < 30; i++) s.Bloom = FireRules.BloomDecay(s.Bloom, 1.0 / 60);
            Assert.That(s.Bloom, Is.LessThan(before));
            for (int i = 0; i < 60; i++) s.Bloom = FireRules.BloomDecay(s.Bloom, 1.0 / 60);
            Near(0, s.Bloom, "hồi về 0");
        }

        [Test]
        public void Scenario_AdsSpreadBelowHipSpread_AndCrouchBelowStand()
        {
            WeaponDef m416 = Weapon("m416");
            double hip = RunSpreadAfter(m416, aim: false, seconds: 0.5);
            double ads = RunSpreadAfter(m416, aim: true, seconds: 0.5);
            Assert.That(ads, Is.LessThan(hip), "ngắm chụm hơn bắn hông");

            double stand = FireRules.SpreadFor(m416, new FireStance { AdsT = 0 }, 1, 1, 0);
            double crouch = FireRules.SpreadFor(m416, new FireStance { AdsT = 0, Crouching = true }, 1, 1, 0);
            Assert.That(crouch, Is.LessThan(stand), "ngồi xổm chụm hơn đứng");
        }

        [Test]
        public void Scenario_SprintBlocksFireAndKeepsPress_ThenFiresAfterStop()
        {
            // Dòng 670: đang chạy nước rút thì giữ nguyên lệnh bấm; ngừng chạy là bắn.
            WeaponDef def = Weapon("m416");
            var s = ReadyState("m416", 30);
            var f = Frame("m416", def, 30);
            f.Stance.Sprinting = true;
            s.Input.Pressed = true;
            s.Input.PressedAt = 0;
            Assert.That(Step(s, f, 1000, out _), Is.EqualTo(FireAction.None));
            Assert.That(s.Input.Pressed, Is.True, "lệnh bấm còn nguyên");
            f.Stance.Sprinting = false;
            s.Input.Held = true;
            Assert.That(Step(s, f, 1016, out _), Is.EqualTo(FireAction.Fired));
        }

        [Test]
        public void Scenario_GrenadePressDoesNotFireGunAfterServerSwitchesBack()
        {
            // Cầm lựu đạn, bấm rút chốt rồi thả: ném quả cuối, server đổi lại primary1 (cùng súng, không nhịp rút) → không được nổ đạn.
            WeaponDef m416 = Weapon("m416");
            var s = ReadyState("m416", 30);
            var gun = Frame("m416", m416, 30);
            var frag = Frame("", null, 0);
            frag.Kind = SlotKind.Throwable;
            frag.Slot = "frag";
            s.Input.Pressed = true;
            s.Input.PressedAt = 1000;
            Assert.That(Step(s, frag, 1000, out _), Is.EqualTo(FireAction.NotGun));
            Assert.That(s.Input.Pressed, Is.False, "cầm lựu đạn thì lệnh bấm bị bỏ");
            Assert.That(Step(s, gun, 1100, out _), Is.EqualTo(FireAction.None));
        }

        [Test]
        public void Scenario_SwapDelay_EatsPressBeforeReady()
        {
            // Dòng 678: chưa rút xong súng thì lệnh bấm bị tiêu (như TS, không giữ lại).
            var s = new FireState();
            WeaponDef kar = Weapon("kar98k");
            var f = Frame("kar98k", kar, 30);
            f.Now = 0;
            s.Input.Pressed = true;
            // Đổi sang bắn tỉa: ReadyAt = 750 ms.
            Assert.That(FireTrigger.Frame(s, f, () => false, out _), Is.EqualTo(FireAction.None));
            Assert.That(s.Gun.ReadyAt, Is.EqualTo(750).Within(1e-9));
            Assert.That(s.Input.Pressed, Is.False, "lệnh bấm đã bị tiêu");
        }

        [Test]
        public void Scenario_ReloadInterruptedByShellWeapon_FiresNow()
        {
            // Dòng 699–703: S1897 nạp từng viên, bấm cò giữa lúc nạp thì dừng nạp và bắn ngay.
            WeaponDef s1897 = Weapon("s1897");
            var s = ReadyState("s1897", 2);
            var f = Frame("s1897", s1897, 2);
            var eff = new AttachmentStats { Mag = 5, Reload = s1897.Reload };
            Assert.That(FireTrigger.TryReload(s, "primary1", s1897, eff, 2, 10, 0), Is.True);
            Near(3 * s1897.Shell + s1897.Reload, s.Gun.ReloadDur, "thời gian nạp từng viên (3 viên)");
            f.KitReloading = true;
            f.Now = 300;
            s.Input.Pressed = true;
            s.Input.PressedAt = 300;
            FireAction a = FireTrigger.Frame(s, f, () => false, out bool broke);
            Assert.That(a, Is.EqualTo(FireAction.Fired));
            Assert.That(broke, Is.True);
            Assert.That(s.Gun.ReloadUntil, Is.EqualTo(0));
        }

        [Test]
        public void Scenario_ReloadQueuesFireUntilDone()
        {
            // Dòng 704–707: súng thường đang nạp thì bấm chỉ xếp hàng; xong nạp thì bắn đúng một phát.
            WeaponDef m416 = Weapon("m416");
            var s = ReadyState("m416", 0);
            var f = Frame("m416", m416, 0);
            var eff = new AttachmentStats { Mag = 30, Reload = m416.Reload };
            Assert.That(FireTrigger.TryReload(s, "primary1", m416, eff, 0, 60, 0), Is.True);
            double until = s.Gun.ReloadUntil;
            f.KitReloading = true;
            f.ServerMag = 0;
            f.Now = 100;
            s.Input.Pressed = true;
            Assert.That(FireTrigger.Frame(s, f, () => false, out _), Is.EqualTo(FireAction.None));
            Assert.That(s.Input.FireAfterReload, Is.True, "xếp hàng");
            f.KitReloading = false;
            f.ServerMag = 30;
            f.Now = until + 10;
            s.Gun.ReloadUntil = 0;
            Assert.That(FireTrigger.Frame(s, f, () => false, out _), Is.EqualTo(FireAction.Fired));
            Assert.That(s.Input.FireAfterReload, Is.False);
        }

        [Test]
        public void Scenario_EmptyMagPressTriggersDryFireAndReload()
        {
            // Dòng 709–712: hết băng bấm thì tiếng tạch và nạp lại.
            WeaponDef def = Weapon("m416");
            var s = ReadyState("m416", 0);
            var f = Frame("m416", def, 0);
            s.Input.Pressed = true;
            bool reloaded = false;
            FireAction a = FireTrigger.Frame(s, f, () => { reloaded = true; return true; }, out _);
            Assert.That(a, Is.EqualTo(FireAction.DryFire));
            Assert.That(reloaded, Is.True);
        }

        [Test]
        public void Scenario_MinigunSpinUp_ThenRampsToFullRpm()
        {
            // streaks.ts streakRpm: quay nòng 450 ms (trả 0), rồi minigunRpm: 45% → 100% trong 700 ms.
            WeaponDef mg = Weapon("minigun");
            var spin = new MinigunSpin();
            // Gọi đều mỗi 10 ms (như khung hình): nòng không dừng nên không quay lại từ đầu.
            Assert.That(FireRules.StreakRpm(mg, 1000, spin), Is.EqualTo(0));
            for (double t = 1010; t < 1450; t += 10) Assert.That(FireRules.StreakRpm(mg, t, spin), Is.EqualTo(0), "đang quay nòng tại " + t);
            Near(mg.Rpm * 0.45, FireRules.StreakRpm(mg, 1450, spin), "bắt đầu bắn");
            FireRules.NoteStreakShot(mg, 1450, spin);
            for (double t = 1460; t < 2150; t += 10) FireRules.StreakRpm(mg, t, spin);
            Near(mg.Rpm, FireRules.StreakRpm(mg, 2150, spin), "đủ vòng sau 700 ms");
        }

        [Test]
        public void Scenario_RaiseWindowAfterSprint_PenalizesFirstShot()
        {
            // Dòng 581, 819–822: vừa ngừng chạy trong 220 ms thì phát bắn đầu toả × 1,35 + 0,004 và giật thêm.
            WeaponDef def = Weapon("m416");
            var s = new FireState { Spread = 0.02 };
            s.Gun.RaiseUntil = 1000 + 220;
            var req = ShotReq(def, 1100);
            ShotResult r = FireShot.Fire(s, req, new Draws(Enumerable.Repeat(0.5, 20).ToArray()).Rand);
            Near(0.02 * 1.35 + 0.004, r.Spread, "toả phát đầu");
            // Dòng 820: pendPitch cộng thêm recoil × 0,5 trước khi giật của phát được cộng vào.
            Near(def.Recoil * 0.5 + r.Kick.Up, s.Recoil.PendPitch, "giật thêm trước phát");
        }

        [Test]
        public void Scenario_ClientTraceStopsAtWall_AndHitsBehindSomeoneOpen()
        {
            // Tường ở 10 m: người phía sau không bị dò trúng; không tường thì trúng đầu ở ~29,85 m (y 1,6 < 1,62).
            WeaponDef def = Weapon("m416");
            var enemy = Standing("enemy", 0, 30);
            var walled = FireTrace.TraceRay(def, new V3(0, 1.6, 0), new V3(0, 0, 1), 0, new WallWorld(10), new List<ShotTarget> { enemy });
            Assert.That(walled.Hits.Count, Is.EqualTo(0));
            Assert.That(walled.S, Is.EqualTo(10).Within(0.05), "dừng ở tường");

            var open = FireTrace.TraceRay(def, new V3(0, 1.6, 0), new V3(0, 0, 1), 0, new EmptyWorld(), new List<ShotTarget> { enemy });
            Assert.That(open.Hits.Count, Is.EqualTo(1));
            Assert.That(open.Hits[0].Part, Is.EqualTo(HitPart.Head));
            // Đạn rơi nhẹ: d lệch khỏi 29,851 một chút (≈ 0,002 m ở 30 m với sơ tốc 880 m/s).
            Assert.That(open.Hits[0].D, Is.EqualTo(29.852).Within(0.01));
        }

        [Test]
        public void Scenario_FireMessage_HasOneRayPerPelletAndHitsFromTrace()
        {
            // Gói tin: số tia = số viên của súng; các tia là hướng đã chuẩn hoá; điểm trúng gắn đúng số tia.
            WeaponDef s686 = Weapon("s686");
            var s = new FireState();
            var req = ShotReq(s686, 1000);
            req.Enemies = new List<ShotTarget> { Standing("enemy", 0, 6) };
            req.World = new EmptyWorld();
            req.CamPos = new V3(0, 1.6, 0);
            req.Fwd = new V3(0, 0, 1);
            var draws = new Draws(Enumerable.Range(0, 200).Select(i => (i * 0.37) % 1.0).ToArray());
            ShotResult r = FireShot.Fire(s, req, draws.Rand);
            Assert.That(r.Message.Rays.Count, Is.EqualTo(9));
            foreach (var ray in r.Message.Rays)
                Assert.That(Math.Sqrt(ray.X * ray.X + ray.Y * ray.Y + ray.Z * ray.Z), Is.EqualTo(1).Within(1e-9));
            Assert.That(r.Message.Hits.All(h => h.Ray >= 0 && h.Ray < 9), Is.True);
            Assert.That(r.Message.Hits.Count, Is.GreaterThan(0), "có viên trúng");
        }

        [Test]
        public void Scenario_ClientPredictsServerAcceptsItsOwnHits()
        {
            // Máy mình gửi đúng điểm trúng mà nó dò ra, server (ServerHits) phải nhận và tính cùng sát thương.
            WeaponDef def = Weapon("m416");
            var enemy = Standing("enemy", 0, 30);
            var trace = FireTrace.TraceRay(def, new V3(0, 1.6, 0), new V3(0, 0, 1), 0, new EmptyWorld(), new List<ShotTarget> { enemy });
            Assert.That(trace.Hits.Count, Is.EqualTo(1));
            var server = ServerHits.Resolve(def, new V3(0, 1.6, 0), new List<V3> { new V3(0, 0, 1) }, trace.Hits, OpenStops(1, def), "me", "", true,
                id => enemy, id => null);
            Assert.That(server.Dealt.Count, Is.EqualTo(1));
            Assert.That(server.Dealt[0].Head, Is.True, "trúng đầu theo cả hai bên");
            Assert.That(server.Dealt[0].Amount, Is.EqualTo(WeaponRules.HitAmount(def, trace.Hits[0].D, true, 1)).Within(1e-9));
        }

        [Test]
        public void Scenario_MarkKindIsHeadIfAnyHeadHit()
        {
            var hits = new List<FireHit> { new FireHit { Part = HitPart.Body }, new FireHit { Part = HitPart.Head } };
            Assert.That(ServerHits.MarkKind(hits), Is.EqualTo("head"));
            Assert.That(ServerHits.MarkKind(new List<FireHit> { new FireHit { Part = HitPart.Body } }), Is.EqualTo("body"));
        }

        // ================================================================== 4. xuyên vách / nảy (WallScan)

        private static BoxIndex BoxesIndex(params BattleBox[] boxes) => Boxes.BuildIndex(boxes);

        private static BattleBox Wall(BoxMat mat, double z, double thick, double w = 6, double h = 3) => new BattleBox
        {
            X = 0, Y = 1.5, Z = z, W = w, H = h, D = thick, Rot = 0, Pitch = 0, Mat = mat, Solid = true,
        };

        private static RayStops Scan(WeaponDef def, BoxIndex index, V3 o, V3 d) =>
            WallScan.ScanRay(def, index, o, d, (a, cd, len) => double.PositiveInfinity, (a, cd, len) => double.PositiveInfinity);

        [Test]
        public void Wall_ConcreteStopsBullet_AtItsFace()
        {
            // Bê tông không xuyên được: tường ở z = 5, mặt gần ở z = 4,95 (dày 0,1 m). Không viên nảy vì bê tông nảy được nhưng góc vuông.
            WeaponDef m416 = Weapon("m416");
            RayStops st = Scan(m416, BoxesIndex(Wall(BoxMat.Concrete, 5, 0.1)), new V3(0, 1.5, 0), new V3(0, 0, 1));
            Assert.That(st.Wall, Is.EqualTo(4.95).Within(0.01));
            Assert.That(st.Pens.Count, Is.EqualTo(0));
        }

        [Test]
        public void Wall_WoodIsPenetratedAtFullStrength_ForRifle()
        {
            // Gỗ, súng trường (Rifle): vách 0,1 m tốn 0,1 × 0,6 = 0,06 m gỗ tương đương trên sức xuyên 0,6 → còn √0,9, không chặn tia.
            WeaponDef m416 = Weapon("m416");
            RayStops st = Scan(m416, BoxesIndex(Wall(BoxMat.Wood, 5, 0.1)), new V3(0, 1.5, 0), new V3(0, 0, 1));
            Assert.That(st.Wall, Is.EqualTo(WeaponRules.MaxRangeOf(m416)), "không dừng ở vách gỗ");
            Assert.That(st.Pens.Count, Is.EqualTo(1));
            // Đường đạn chúc xuống chút ít (trọng lực) nên quãng trong vách dài hơn độ dày cỡ 1e-8: dung sai 1e-6.
            Assert.That(st.Pens[0].Mult, Is.EqualTo(Math.Sqrt(0.9)).Within(1e-6), "gỗ × √0,9 cho súng trường");
            Assert.That(st.Pens[0].S, Is.EqualTo(4.95).Within(0.01));
        }

        [Test]
        public void Wall_PlasterWeakensRifleRound_ToEightyPercent()
        {
            // Vữa, súng trường: vách 0,2 m tốn 0,2 trên sức xuyên 0,6 → còn √(2/3) ≈ 0,816. Tính trong Server.
            WeaponDef m416 = Weapon("m416");
            BoxIndex idx = BoxesIndex(Wall(BoxMat.Plaster, 5, 0.2));
            RayStops st = Scan(m416, idx, new V3(0, 1.5, 0), new V3(0, 0, 1));
            Assert.That(st.Pens.Count, Is.EqualTo(1));
            Assert.That(st.Pens[0].Mult, Is.EqualTo(Math.Sqrt(2.0 / 3)).Within(1e-6), "vữa × 0,816 (dung sai: đường đạn chúc xuống)");

            // Người đứng sau vách vữa ở 7 m: 41 × 0,816 (không giảm cự ly, trong tầm 120 m).
            var target = Standing("enemy", 0, 7);
            var f = ServerHits.Resolve(m416, new V3(0, 1.4, 0), new List<V3> { new V3(0, 0, 1) },
                new List<FireHit> { new FireHit { Target = "enemy", Part = HitPart.Body, D = 6.9, Ray = 0 } },
                new List<RayStops> { st }, "me", "", true, id => target, id => null);
            Assert.That(f.Dealt.Count, Is.EqualTo(1));
            Assert.That(f.Dealt[0].Amount, Is.EqualTo(41 * Math.Sqrt(2.0 / 3)).Within(1e-5), "sát thương sau vữa");
        }

        [Test]
        public void Wall_ThickerThanRiflePenetrationDepth_StopsBullet()
        {
            // Gỗ dày 1,1 m tốn 0,66 > sức xuyên Rifle 0,6: không xuyên, dừng ở mặt gần.
            WeaponDef m416 = Weapon("m416");
            RayStops st = Scan(m416, BoxesIndex(Wall(BoxMat.Wood, 5, 1.1)), new V3(0, 1.5, 0), new V3(0, 0, 1));
            Assert.That(st.Wall, Is.EqualTo(4.45).Within(0.01), "mặt gần của vách 1,1 m tại z = 5 là 4,45");
            Assert.That(st.Pens.Count, Is.EqualTo(0));
        }

        [Test]
        public void Wall_SecondLayerStopsAfterOnePenetration()
        {
            // Hai lớp gỗ: maxPens = 1 → xuyên lớp đầu, lớp thứ hai dừng đạn (ở ~7,95 m).
            WeaponDef m416 = Weapon("m416");
            BoxIndex idx = BoxesIndex(Wall(BoxMat.Wood, 5, 0.1), Wall(BoxMat.Wood, 8, 0.1));
            RayStops st = Scan(m416, idx, new V3(0, 1.5, 0), new V3(0, 0, 1));
            Assert.That(st.Pens.Count, Is.EqualTo(1));
            Assert.That(st.Wall, Is.EqualTo(7.95).Within(0.01));
        }

        [Test]
        public void Wall_ThinMetalSheetIsPenetrableButThickMetalIsNot()
        {
            // Tôn mỏng (≤ 0,12 m) tốn cố định 0,2 trên sức xuyên 0,6: súng trường còn √(2/3). Kim loại dày thì không xuyên.
            WeaponDef m416 = Weapon("m416");
            RayStops sheet = Scan(m416, BoxesIndex(Wall(BoxMat.Metal, 5, 0.05)), new V3(0, 1.5, 0), new V3(0, 0, 1));
            Assert.That(sheet.Pens.Count, Is.EqualTo(1));
            Near(Math.Sqrt(2.0 / 3), sheet.Pens[0].Mult, "tôn × 0,816");
            RayStops thick = Scan(m416, BoxesIndex(Wall(BoxMat.Metal, 5, 0.3)), new V3(0, 1.5, 0), new V3(0, 0, 1));
            Assert.That(thick.Pens.Count, Is.EqualTo(0));
            Assert.That(thick.Wall, Is.EqualTo(4.85).Within(0.01), "mặt gần của tôn 0,3 m tại z = 5 là 4,85");
        }

        [Test]
        public void Ballistics_PenetrationTableMatchesTs()
        {
            // ballistics.ts (SERVER-RULES-1209): còn √(1 − tốn / sức xuyên); gỗ 0,6/m, vữa 1/m, gạch 2,6/m, tôn cố định 0,2.
            var wood = Wall(BoxMat.Wood, 0, 0.1);
            var plaster = Wall(BoxMat.Plaster, 0, 0.1);
            var brick = Wall(BoxMat.Brick, 0, 0.25);
            var sheet = Wall(BoxMat.Metal, 0, 0.05);
            Near(Math.Sqrt(1 - 0.06 / 0.6), Ballistics.Penetration(wood, Caliber.Rifle, 0.1), "gỗ rifle");
            Near(Math.Sqrt(1 - 0.06 / 0.3), Ballistics.Penetration(wood, Caliber.Light, 0.1), "gỗ light");
            Near(Math.Sqrt(1 - 0.1 / 0.6), Ballistics.Penetration(plaster, Caliber.Rifle, 0.1), "vữa rifle");
            Near(Math.Sqrt(1 - 0.2 / 0.6), Ballistics.Penetration(sheet, Caliber.Rifle, 0.05), "tôn rifle");
            Near(Math.Sqrt(1 - 0.65 / 0.75), Ballistics.Penetration(brick, Caliber.Heavy, 0.25), "gạch 7.62");
            Near(0, Ballistics.Penetration(brick, Caliber.Rifle, 0.25), "gạch chặn 5.56");
            Near(0, Ballistics.Penetration(plaster, Caliber.Pellet, 0.2), "vữa 0,2 m không cho viên chì");
            Near(0, Ballistics.Penetration(wood, Caliber.Rifle, 1.1), "dày quá không xuyên");
        }

        [Test]
        public void Ricochet_GrazingMetalBounces_SteepDoesNot()
        {
            // Kim loại: sượt dưới 15° thì nảy (mult 0,5); góc dốc hơn thì găm (không nảy).
            var metal = new BattleBox { X = 0, Y = 1.5, Z = 5, W = 6, H = 3, D = 1, Rot = 0, Pitch = 0, Mat = BoxMat.Metal, Solid = true };
            BoxIndex idx = BoxesIndex(metal);
            double a = 10 * Math.PI / 180;
            // Mặt trước của khối kim loại ở z = 4,5 (pháp tuyến -z); tia đi vào theo +z.
            // |d·n| = sin(góc sượt): góc 10° cần d = (cos a, 0, sin a).
            V3 d = new V3(Math.Cos(a), 0, Math.Sin(a));
            V3 p = new V3(0, 1.5, 4.5);
            RicochetResult? grazing = Ballistics.Ricochet(idx, 0, p, FireRules.Norm(d));
            Assert.That(grazing.HasValue, Is.True, "10° nảy được");
            Near(0.5, grazing.Value.Mult, "sát thương viên nảy");
            V3 steep = FireRules.Norm(new V3(Math.Cos(40 * Math.PI / 180), 0, Math.Sin(40 * Math.PI / 180)));
            Assert.That(Ballistics.Ricochet(idx, 0, p, steep).HasValue, Is.False, "40° găm");
        }

        // ================================================================== trợ giúp

        private static BodyPose PoseOf(JsonElement e) => new BodyPose
        {
            X = N(e, "x"),
            Y = N(e, "y"),
            Z = N(e, "z"),
            RotY = N(e, "rotY"),
            Crouch = B(e, "crouch"),
            Prone = B(e, "prone"),
            Lean = OptN(e, "lean") ?? 0,
        };

        private static RecoilState RecoilFrom(JsonElement e)
        {
            var r = new RecoilState();
            CopyRecoil(e, r);
            return r;
        }

        private static void CopyRecoil(JsonElement e, RecoilState r)
        {
            r.Pitch = N(e, "pitch");
            r.Yaw = N(e, "yaw");
            r.PendPitch = N(e, "pendPitch");
            r.PendYaw = N(e, "pendYaw");
            r.PunchPitch = N(e, "punchPitch");
            r.PunchYaw = N(e, "punchYaw");
            r.PunchRoll = N(e, "punchRoll");
            r.VPitch = N(e, "vPitch");
            r.VYaw = N(e, "vYaw");
            r.VRoll = N(e, "vRoll");
            r.Kick = N(e, "kick");
            r.Shot = I(e, "shot");
            r.Fired = I(e, "fired");
            r.Power = N(e, "power");
        }

        private static void AssertRecoil(JsonElement e, RecoilState r, string where)
        {
            Near(N(e, "pitch"), r.Pitch, where + ".pitch");
            Near(N(e, "yaw"), r.Yaw, where + ".yaw");
            Near(N(e, "pendPitch"), r.PendPitch, where + ".pendPitch");
            Near(N(e, "pendYaw"), r.PendYaw, where + ".pendYaw");
            Near(N(e, "punchPitch"), r.PunchPitch, where + ".punchPitch");
            Near(N(e, "punchYaw"), r.PunchYaw, where + ".punchYaw");
            Near(N(e, "punchRoll"), r.PunchRoll, where + ".punchRoll");
            Near(N(e, "vPitch"), r.VPitch, where + ".vPitch");
            Near(N(e, "vYaw"), r.VYaw, where + ".vYaw");
            Near(N(e, "vRoll"), r.VRoll, where + ".vRoll");
            Near(N(e, "kick"), r.Kick, where + ".kick");
            Assert.That(r.Shot, Is.EqualTo(I(e, "shot")), where + ".shot");
            Assert.That(r.Fired, Is.EqualTo(I(e, "fired")), where + ".fired");
            Near(N(e, "power"), r.Power, where + ".power");
        }

        /// <summary>Bảng nước đi của thế giới trống cho `n` tia: không tường (Wall = maxRange), không viên nảy.</summary>
        private static List<RayStops> OpenStops(int n, WeaponDef def)
        {
            var list = new List<RayStops>();
            for (int i = 0; i < n; i++) list.Add(new RayStops { Wall = WeaponRules.MaxRangeOf(def) });
            return list;
        }

        /// <summary>Trạng thái đã sẵn sàng bắn súng `id` (không còn rút súng, băng `mag`).</summary>
        private static FireState ReadyState(string id, int mag)
        {
            var s = new FireState();
            s.Gun.Slot = "primary1";
            s.Gun.Weapon = id;
            s.Gun.Mag = mag;
            s.Gun.ReadyAt = 0;
            s.Gun.LastShot = -1e9;
            s.Gun.NextShotAt = 0;
            return s;
        }

        private static FrameInput Frame(string id, WeaponDef def, int serverMag) => new FrameInput
        {
            Now = 0,
            Dt = 1.0 / 60,
            Kind = SlotKind.Gun,
            Slot = "primary1",
            WeaponId = id,
            Sight = "",
            Def = def,
            ServerMag = serverMag,
            Stance = new FireStance(),
            AttSpread = 1,
        };

        /// <summary>Một khung cò tại `now`, không nạp (tryReload luôn false).</summary>
        private static FireAction Step(FireState s, FrameInput f, double now, out bool broke)
        {
            f.Now = now;
            return FireTrigger.Frame(s, f, () => false, out broke);
        }

        private static ShotRequest ShotReq(WeaponDef def, double now) => new ShotRequest
        {
            Def = def,
            Eff = new AttachmentStats { RecoilV = 1, RecoilH = 1, ProneRecoil = 1, Spread = 1 },
            Stance = new FireStance(),
            CamPos = new V3(0, 1.6, 0),
            Fwd = new V3(0, 0, 1),
            LocalPos = new V3(0, 0, 0),
            Now = now,
            World = new EmptyWorld(),
            Enemies = new List<ShotTarget>(),
        };

        /// <summary>Giữ cò `ms` mili giây với khung 60 fps (16,67 ms), bắn theo lịch; trả số phát.</summary>
        private static int RunHoldTrigger(WeaponDef def, double ms, out double endBloom)
        {
            var s = ReadyState(def.Id, 30);
            var f = Frame(def.Id, def, 30);
            s.Input.Held = true;
            int shots = 0;
            double t0 = 1000;
            double dt = 1.0 / 60;
            var rand = new Draws(Enumerable.Range(0, 100000).Select(i => (i * 0.61803) % 1.0)).Rand;
            for (double now = t0; now < t0 + ms; now += dt * 1000)
            {
                f.Now = now;
                FireAction a = FireTrigger.Frame(s, f, () => false, out _);
                if (a == FireAction.Fired)
                {
                    shots++;
                    var req = ShotReq(def, now);
                    FireShot.Fire(s, req, rand);
                }
                FireRecoil.UpdateFrame(s.Recoil, new LookState(), dt, now, s.Gun.LastShot, def.Rpm, p => p);
            }
            endBloom = s.Bloom;
            return shots;
        }

        private static double RunSpreadAfter(WeaponDef def, bool aim, double seconds)
        {
            var s = ReadyState(def.Id, 30);
            var f = Frame(def.Id, def, 30);
            f.AimIntent = aim;
            double dt = 1.0 / 60;
            for (double now = 1000; now < 1000 + seconds * 1000; now += dt * 1000)
            {
                f.Now = now;
                FireTrigger.Frame(s, f, () => false, out _);
            }
            return s.Spread;
        }
    }
}
