// Đối chiếu Core/Audio/GunSound*.cs với vector do scripts/unity/vectors/gunSound.ts cắt nguyên văn từ guns.ts
// (CoreTests~/Vectors/gunSound.json), cộng các phần thêm so với web (crossfade gần/xa, lực cản cho tiếng đạn bay, lịch nạp
// đạn theo hoạt ảnh) kiểm bằng đáp số tính tay và so với bản gốc Acoustics.* (không cấp phát ↔ có cấp phát).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Audio;
using TenTides.Core.Combat;

namespace TenTides.Core.Tests
{
    public class GunSoundTests
    {
        private const double Tol = 1e-9;
        private static JsonElement _root;

        [OneTimeSetUp]
        public void Load()
        {
            _root = Vectors.Load("gunSound.json");
        }

        private static double[] Nums(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();

        private static Acoustic Env(string s) => (Acoustic)Enum.Parse(typeof(Acoustic), s, true);

        private static void Arr(double[] expected, double[] actual, string what)
        {
            Assert.AreEqual(expected.Length, actual.Length, what);
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], actual[i], Tol, what + "[" + i + "]");
        }

        private static void BlastEq(JsonElement b, GunBlast c, string what)
        {
            Assert.AreEqual(b.GetProperty("crack").GetDouble(), c.Crack, Tol, what + ".crack");
            Assert.AreEqual(b.GetProperty("nwave").GetDouble(), c.NWave, Tol, what + ".nwave");
            Assert.AreEqual(b.GetProperty("click").GetDouble(), c.Click, Tol, what + ".click");
            Assert.AreEqual(b.GetProperty("drive").GetDouble(), c.Drive, Tol, what + ".drive");
            Arr(Nums(b.GetProperty("body")), c.Body, what + ".body");
            Arr(Nums(b.GetProperty("blast")), c.Puff, what + ".blast");
            Arr(Nums(b.GetProperty("bark")), c.Bark, what + ".bark");
            Arr(Nums(b.GetProperty("bark2")), c.Bark2, what + ".bark2");
            Assert.AreEqual(b.GetProperty("dry").GetDouble(), c.Dry, Tol, what + ".dry");
            Arr(Nums(b.GetProperty("tail")), c.Tail, what + ".tail");
        }

        // ------------------------------------------------------------ bảng

        [Test]
        public void Consts_And_Profiles_MatchTs()
        {
            JsonElement c = _root.GetProperty("consts");
            Assert.AreEqual(c.GetProperty("gunLoudness").GetDouble(), GunSound.GunLoudness);
            Assert.AreEqual(c.GetProperty("distantSample").GetDouble(), GunSound.DistantSample);
            int n = 0;
            foreach (JsonProperty p in _root.GetProperty("profiles").EnumerateObject())
            {
                GunProfile g = GunSound.ProfileOf(p.Name);
                Assert.AreEqual(p.Name, GunSound.Classes[GunSound.ClassIndex(p.Name)]);
                Assert.AreEqual(p.Value.GetProperty("vol").GetDouble(), g.Vol, Tol, p.Name);
                Assert.AreEqual(p.Value.GetProperty("range").GetDouble(), g.Range, Tol, p.Name);
                Assert.AreEqual(p.Value.GetProperty("rev").GetDouble(), g.Rev, Tol, p.Name);
                Assert.AreEqual(p.Value.GetProperty("tailVol").GetDouble(), g.TailVol, Tol, p.Name);
                BlastEq(p.Value.GetProperty("blast"), g.Blast, p.Name);
                n++;
            }
            Assert.AreEqual(GunSound.Classes.Length, n);
        }

        [Test]
        public void BlastFor_And_Hash_EveryWeapon_MatchTs()
        {
            int n = 0;
            foreach (JsonElement w in _root.GetProperty("weapons").EnumerateArray())
            {
                string id = w.GetProperty("id").GetString();
                string ammo = w.GetProperty("ammo").ValueKind == JsonValueKind.Null ? null : w.GetProperty("ammo").GetString();
                Assert.AreEqual(w.GetProperty("hash").GetDouble(), GunSound.Hash(id), Tol, id);
                BlastEq(w.GetProperty("blast"), GunSound.BlastFor(w.GetProperty("cls").GetString(), ammo, w.GetProperty("damage").GetDouble()), id);
                n++;
            }
            Assert.GreaterOrEqual(n, 15);
            foreach (JsonElement h in _root.GetProperty("hashExtra").EnumerateArray())
                Assert.AreEqual(h.GetProperty("h").GetDouble(), GunSound.Hash(h.GetProperty("s").GetString()), Tol, h.GetProperty("s").GetString());
        }

        [Test]
        public void GunSample_Table_MatchTs()
        {
            int n = 0;
            foreach (JsonProperty p in _root.GetProperty("gunSample").EnumerateObject())
            {
                Assert.IsTrue(GunSound.WebSampleOf(p.Name, out string group, out int[] ids), p.Name);
                JsonElement[] v = p.Value.EnumerateArray().ToArray();
                Assert.AreEqual(v[0].GetString(), group, p.Name);
                if (v.Length > 1) CollectionAssert.AreEqual(v[1].EnumerateArray().Select(x => x.GetInt32()).ToArray(), ids, p.Name);
                else Assert.IsNull(ids, p.Name);
                n++;
            }
            Assert.AreEqual(15, n);
            Assert.IsFalse(GunSound.WebSampleOf("rpg7", out _, out _));
        }

        [Test]
        public void Spatial_MatchTs()
        {
            foreach (JsonElement c in _root.GetProperty("spatial").EnumerateArray())
            {
                double[] at = Nums(c.GetProperty("at"));
                double range = c.GetProperty("range").GetDouble();
                double d = GunSound.SpatialDistance(at[0], at[1], at[2]);
                double g = GunSound.SpatialGain(d, range);
                JsonElement o = c.GetProperty("out");
                if (o.ValueKind == JsonValueKind.Null) { Assert.AreEqual(0, g); continue; }
                Assert.AreEqual(o.GetProperty("d").GetDouble(), d, Tol);
                Assert.AreEqual(o.GetProperty("gain").GetDouble(), g, Tol);
            }
        }

        // ------------------------------------------------------------ mức từng lớp của một phát

        [Test]
        public void Mix_MatchTs()
        {
            int checkedCount = 0, silent = 0;
            foreach (JsonElement c in _root.GetProperty("mix").EnumerateArray())
            {
                double[] at = Nums(c.GetProperty("at"));
                double[] r = Nums(c.GetProperty("draws"));
                bool local = c.GetProperty("local").GetBoolean();
                var input = new GunShotInput
                {
                    WeaponId = c.GetProperty("id").GetString(),
                    Cls = c.GetProperty("cls").GetString(),
                    Damage = c.GetProperty("damage").GetDouble(),
                    Local = local,
                    Suppressed = c.GetProperty("suppressed").GetBoolean(),
                    Burst = c.GetProperty("burst").GetBoolean(),
                    D = local ? 0 : GunSound.SpatialDistance(at[0], at[1], at[2]),
                    Env = Env(c.GetProperty("env").GetString()),
                    RRate = r[0], RLoud = r[1], RRec = r[2],
                };
                GunShotMix m = GunSound.Mix(input);
                string what = input.WeaponId + " #" + checkedCount;
                JsonElement o = c.GetProperty("out");
                if (o.ValueKind == JsonValueKind.Null)
                {
                    Assert.IsFalse(m.Audible, what);
                    silent++;
                    continue;
                }
                Assert.IsTrue(m.Audible, what);
                void Eq(string key, double actual) => Assert.AreEqual(o.GetProperty(key).GetDouble(), actual, Tol, what + "." + key);
                Eq("gain", m.Gain);
                Eq("d", input.D);
                Eq("heavy", m.Heavy);
                Eq("rate", m.Rate);
                Eq("loud", m.Loud);
                Eq("direct", m.Direct);
                Eq("dryLevel", m.DryLevel);
                Eq("tailLevel", m.TailLevel);
                Eq("reverb", m.Reverb);
                Eq("recRate", m.RecRate);
                Eq("recLevel", m.RecLevel);
                Eq("near", m.Near);
                Eq("thump", m.Thump);
                Eq("tailCut", m.TailCut);
                Eq("tailBufLevel", m.TailBufLevel);
                Eq("roomLevel", m.RoomLevel);
                Eq("slapCut", m.SlapCut);
                Eq("slapScale", m.SlapScale);
                Eq("hillLevel", m.HillLevel);
                Assert.AreEqual(o.GetProperty("slapMax").GetInt32(), m.SlapMax, what);
                Assert.AreEqual(o.GetProperty("hill").GetBoolean(), m.HillEcho, what);
                Assert.AreEqual(o.GetProperty("recDistant").GetBoolean(), m.RecDistant, what);
                checkedCount++;
            }
            Assert.Greater(checkedCount, 150);
            Assert.Greater(silent, 0, "có ca ngoài tầm nghe");
        }

        [Test]
        public void Mix_Shape_HandChecks()
        {
            // Súng mình: phần khô đủ, đuôi liên thanh × 0,6, thump đầy (near 1).
            var local = new GunShotInput { WeaponId = "m416", Cls = "ar", Damage = 41, Local = true, Env = Acoustic.Open, RRate = 0.5, RLoud = 0.5, RRec = 0.5 };
            GunShotMix a = GunSound.Mix(local);
            local.Burst = true;
            GunShotMix b = GunSound.Mix(local);
            Assert.AreEqual(a.TailLevel * 0.6, b.TailLevel, 1e-12);
            Assert.AreEqual(1, a.Near);
            Assert.AreEqual(a.DryLevel * 0.65 * 0.5, a.Thump, 1e-12);
            // Thump mất hẳn ở 40 m.
            var far = new GunShotInput { WeaponId = "akm", Cls = "ar", Damage = 47, D = 40, Env = Acoustic.Open, RRate = 0.5, RLoud = 0.5, RRec = 0.5 };
            Assert.AreEqual(0, GunSound.Mix(far).Thump);
            // Dội đồi: chỉ súng lớn, xa > 110 m, không phải đỉnh đồi / trong nhà.
            far.Cls = "sniper"; far.D = 150;
            Assert.IsTrue(GunSound.Mix(far).HillEcho);
            far.Env = Acoustic.Hilltop;
            Assert.IsFalse(GunSound.Mix(far).HillEcho);
            far.Env = Acoustic.Open; far.Cls = "ar";
            Assert.IsFalse(GunSound.Mix(far).HillEcho);
            // Cao độ riêng từng khẩu theo hash: khác nhau dù cùng nhóm và cùng số ngẫu nhiên.
            var m416 = new GunShotInput { WeaponId = "m416", Cls = "ar", Damage = 40, Local = true, RRate = 0.5, RLoud = 0.5, RRec = 0.5 };
            var scar = m416; scar.WeaponId = "scar";
            Assert.AreNotEqual(GunSound.Mix(m416).RecRate, GunSound.Mix(scar).RecRate);
        }

        [Test]
        public void Crossfade_NearFar_IsEqualPowerBetween100And220()
        {
            Assert.AreEqual(0, GunSound.Crossfade(50, out double n0, out double f0));
            Assert.AreEqual(1, n0); Assert.AreEqual(0, f0);
            Assert.AreEqual(1, GunSound.Crossfade(300, out double n1, out double f1));
            Assert.AreEqual(0, n1); Assert.AreEqual(1, f1);
            for (double d = 100; d <= 220; d += 7.5)
            {
                GunSound.Crossfade(d, out double n, out double f);
                Assert.AreEqual(1, n * n + f * f, 1e-9, "công suất đều ở " + d);
            }
            GunSound.Crossfade(160, out double nm, out double fm);
            Assert.AreEqual(nm, fm, 1e-12, "giữa khoảng hai bên bằng nhau");
            Assert.AreEqual(0.7, GunSound.TailRecFactor(0), 1e-12);
            Assert.AreEqual(0.4, GunSound.TailRecFactor(1), 1e-12);
        }

        // ------------------------------------------------------------ tiếng dội vách không cấp phát = Acoustics.EchoTaps

        [Test]
        public void EchoTapsInto_EqualsAcousticsEchoTaps()
        {
            var rnd = new Random(1210);
            var delay = new double[4];
            var gain = new double[4];
            var pan = new double[4];
            for (int k = 0; k < 300; k++)
            {
                var walls = new double[Acoustics.ProbeDirs];
                for (int i = 0; i < walls.Length; i++) walls[i] = rnd.NextDouble() < 0.3 ? double.PositiveInfinity : rnd.NextDouble() * 40;
                double yaw = rnd.NextDouble() * Math.PI * 4 - Math.PI * 2;
                double strength = k % 11 == 0 ? 0 : rnd.NextDouble();
                int max = 1 + k % 4;
                List<EchoTap> want = Acoustics.EchoTaps(walls, yaw, strength, max);
                int n = GunSound.EchoTapsInto(walls, yaw, strength, max, delay, gain, pan);
                Assert.AreEqual(want.Count, n, "ca " + k);
                for (int i = 0; i < n; i++)
                {
                    Assert.AreEqual(want[i].Delay, delay[i], 1e-12);
                    Assert.AreEqual(want[i].Gain, gain[i], 1e-12);
                    Assert.AreEqual(want[i].Pan, pan[i], 1e-12);
                }
            }
            // Vách cách 10 m: dội sau đúng 2·10/343 s.
            var one = new[] { 10.0, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity };
            Assert.AreEqual(1, GunSound.EchoTapsInto(one, 0, 0.55, 3, delay, gain, pan));
            Assert.AreEqual(20.0 / 343, delay[0], 1e-12);
        }

        // ------------------------------------------------------------ đạn bay ngang tai

        [Test]
        public void Whiz_Levels_MatchTs()
        {
            int n = 0;
            foreach (JsonElement c in _root.GetProperty("whiz").EnumerateArray())
            {
                double[] at = Nums(c.GetProperty("at"));
                double miss = c.GetProperty("miss").GetDouble();
                double g = GunSound.SpatialGain(GunSound.SpatialDistance(at[0], at[1], at[2]), GunSoundFlyby.Range, GunSoundFlyby.Ref);
                var p = new FlybyPlan();
                bool ok = GunSoundFlyby.Levels(miss, g, c.GetProperty("supersonic").GetBoolean(), c.GetProperty("velocity").GetDouble(), ref p);
                JsonElement o = c.GetProperty("out");
                if (o.ValueKind == JsonValueKind.Null) { Assert.IsFalse(ok); continue; }
                Assert.IsTrue(ok);
                Assert.AreEqual(o.GetProperty("gain").GetDouble(), g, Tol);
                Assert.AreEqual(o.GetProperty("level").GetDouble(), p.Level, Tol);
                Assert.AreEqual(o.GetProperty("near").GetDouble(), p.Near, Tol);
                Assert.AreEqual(o.GetProperty("crackNear").GetDouble(), p.CrackNear, Tol);
                Assert.AreEqual(o.GetProperty("snap").GetBoolean(), p.Snap);
                Assert.AreEqual(o.GetProperty("whizzes").GetBoolean(), p.Whizzes);
                Assert.AreEqual(o.GetProperty("mach").GetDouble(), p.Mach, Tol);
                // TS chỉ dùng whizz trong nhánh if (whizzes); ngoài nhánh C# ghi 0.
                Assert.AreEqual(p.Whizzes ? o.GetProperty("whizz").GetDouble() : 0, p.WhizzLevel, Tol);
                n++;
            }
            Assert.Greater(n, 30);
        }

        [Test]
        public void FlybyTiming_NoDrag_EqualsAcoustics_And_DragMakesSubsonicLate()
        {
            var rnd = new Random(77);
            var p = new FlybyPlan();
            for (int k = 0; k < 400; k++)
            {
                double along = rnd.NextDouble() * 400;
                double miss = rnd.NextDouble() * 15;
                bool passes = rnd.NextDouble() < 0.8;
                double shooter = along + rnd.NextDouble() * 50;
                double v = new[] { 280.0, 340, 360, 380, 715, 900 }[k % 6];
                bool supp = k % 9 == 0;
                FlybyResult want = Acoustics.FlybyTiming(along, miss, passes, shooter, v, supp);
                GunSoundFlyby.Timing(along, miss, passes, shooter, v, supp, false, ref p);
                Assert.AreEqual(want.Zone, p.Zone, "ca " + k);
                Assert.AreEqual(want.Supersonic, p.Supersonic, "ca " + k);
                Assert.AreEqual(want.CrackDelay, p.CrackDelay, 1e-12, "ca " + k);
                Assert.AreEqual(want.ReportDelay, p.ReportDelay, 1e-12, "ca " + k);
            }
            // Đạn 9 mm (360 m/s) qua 60 m lực cản đã xuống dưới tốc độ âm thanh: không còn nứt, chỉ rít khi sát.
            GunSoundFlyby.Timing(60, 6, true, 61, 360, false, true, ref p);
            Assert.Less(p.SpeedAt, Acoustics.SpeedOfSound);
            Assert.IsFalse(p.Supersonic);
            Assert.AreEqual(FlybyZone.None, p.Zone);
            GunSoundFlyby.Timing(60, 2, true, 61, 360, false, true, ref p);
            Assert.AreEqual(FlybyZone.Whiz, p.Zone);
            // Đạn 5,56 (900 m/s) qua 300 m vẫn siêu thanh; thời gian bay dài hơn khi không cản.
            GunSoundFlyby.Timing(300, 6, true, 301, 900, false, true, ref p);
            Assert.IsTrue(p.Supersonic);
            Assert.AreEqual(FlybyZone.Crack, p.Zone);
            Assert.AreEqual(Math.Min(BulletPhysics.BulletTime(900, 300) + 6 / 343.0, p.ReportDelay - 0.02), p.CrackDelay, 1e-12);
            Assert.Greater(BulletPhysics.BulletTime(900, 300), 300 / 900.0);
        }

        // ------------------------------------------------------------ lịch tiếng thao tác súng

        [Test]
        public void Foley_Reload_PhasesFollowViewModel()
        {
            var buf = new GunFoleyEvent[GunSoundFoley.MaxEvents];
            int n = GunSoundFoley.Reload("ar", 2.4, 0, false, 0, 0, buf);
            Assert.AreEqual(3, n);
            Assert.AreEqual(GunFoleyKind.MagOut, buf[0].Kind); Assert.AreEqual(2.4 * 0.12, buf[0].T, 1e-12);
            Assert.AreEqual(GunFoleyKind.MagIn, buf[1].Kind); Assert.That(buf[1].T / 2.4, Is.InRange(0.62, 0.76));
            Assert.AreEqual(GunFoleyKind.Charge, buf[2].Kind); Assert.That(buf[2].T / 2.4, Is.InRange(0.76, 0.90));

            n = GunSoundFoley.Reload("pistol", 1.6, 0, false, 0, 0, buf);
            Assert.AreEqual(GunFoleyKind.SlideRelease, buf[n - 1].Kind);
            n = GunSoundFoley.Reload("lmg", 5, 0, false, 0, 0, buf);
            Assert.AreEqual(4, n);
            Assert.AreEqual(GunFoleyKind.CoverOpen, buf[0].Kind);
            Assert.AreEqual(GunFoleyKind.CoverClose, buf[3].Kind);
            // Súng bắn tỉa: mở khoá, 4 viên, đóng khoá.
            n = GunSoundFoley.Reload("sniper", 3, 0, false, 0, 0, buf);
            Assert.AreEqual(6, n);
            Assert.AreEqual(GunFoleyKind.BoltOpen, buf[0].Kind);
            Assert.AreEqual(GunFoleyKind.BoltClose, buf[5].Kind);
            // Nạp từng viên (S1897): mỗi viên một nhịp def.reload + i·shell + 0,45·shell.
            n = GunSoundFoley.Reload("shotgun", 0.6 + 5 * 0.5, 5, false, 0.6, 0.5, buf);
            Assert.AreEqual(6, n);
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(GunFoleyKind.ShellInsert, buf[i + 1].Kind);
                Assert.AreEqual(0.6 + i * 0.5 + 0.225, buf[i + 1].T, 1e-12);
            }
            // Hộp đạn kép lật băng: mốc web 0,1 / 0,45 / 0,78.
            n = GunSoundFoley.Reload("ar", 1, 0, true, 0, 0, buf);
            Assert.AreEqual(3, n);
            Assert.AreEqual(0.45, buf[1].T, 1e-12);
            // Mảng nhỏ: không tràn.
            Assert.AreEqual(2, GunSoundFoley.Reload("shotgun", 8, 8, false, 0.5, 0.6, new GunFoleyEvent[2]));
            // Thời lượng lạ: kẹp 0,5–8 s như web.
            GunSoundFoley.Reload("ar", double.NaN, 0, false, 0, 0, buf);
            Assert.AreEqual(2 * 0.12, buf[0].T, 1e-12);
        }

        [Test]
        public void Foley_AfterShot_BoltForSnipers_PumpForPump()
        {
            Assert.IsTrue(GunSoundFoley.AfterShot("sniper", false, out GunFoleyEvent e));
            Assert.AreEqual(GunFoleyKind.BoltCycle, e.Kind);
            Assert.AreEqual(0.45, e.T, 1e-12);
            Assert.IsTrue(GunSoundFoley.AfterShot("shotgun", true, out e));
            Assert.AreEqual(GunFoleyKind.Pump, e.Kind);
            Assert.AreEqual(0.22, e.T, 1e-12);
            Assert.IsFalse(GunSoundFoley.AfterShot("shotgun", false, out _));
            Assert.IsFalse(GunSoundFoley.AfterShot("ar", false, out _));
            Assert.IsFalse(GunSoundFoley.AfterShot("dmr", false, out _));
        }
    }
}
