// Đối chiếu Core/Weapons với vector do scripts/unity/vectors/weapons.ts sinh từ hàm TS gốc (sai số 1e-9), và kiểm tra
// mọi súng trong Tables/weapons.json nạp được vào WeaponDef. System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;

namespace TenTides.Core.Tests
{
    public class WeaponsTests
    {
        private const double Tol = 1e-9;

        /// <summary>Thư mục Assets/Data/Tables, tính từ đường dẫn file nguồn (để chạy được cả khi --artifacts-path đổi bin).</summary>
        private static string TablesDir([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "Assets", "Data", "Tables"));

        private static void Near(double expected, double actual, string where) =>
            Assert.That(actual, Is.EqualTo(expected).Within(Tol), where);

        private static string S(JsonElement e, string k) => e.GetProperty(k).GetString();
        private static double N(JsonElement e, string k) => e.GetProperty(k).GetDouble();
        private static int I(JsonElement e, string k) => e.GetProperty(k).GetInt32();
        private static bool B(JsonElement e, string k) => e.GetProperty(k).GetBoolean();
        private static bool Has(JsonElement e, string k) => e.TryGetProperty(k, out _);
        private static double? OptN(JsonElement e, string k) => Has(e, k) ? N(e, k) : (double?)null;
        private static double[] Arr(JsonElement e) => Array.ConvertAll(e.EnumerateArray().ToArray(), x => x.GetDouble());
        private static List<string> Strs(JsonElement e)
        {
            var l = new List<string>();
            foreach (JsonElement x in e.EnumerateArray()) l.Add(x.GetString());
            return l;
        }
        private static V3 V(JsonElement e)
        {
            double[] a = Arr(e);
            return new V3(a[0], a[1], a[2]);
        }

        /// <summary>Nạp một khẩu từ JSON weapons.json (bên gọi tự điền, như Unity sẽ làm).</summary>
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
                Shell = OptN(e, "shell") ?? 0,
                Pump = Has(e, "pump") && B(e, "pump"),
                Ads = OptN(e, "ads"),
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

        private static AttachmentDef ParseAttachment(JsonElement e) => new AttachmentDef
        {
            Id = S(e, "id"),
            Name = S(e, "name"),
            Slot = S(e, "slot"),
            Price = I(e, "price"),
            RecoilV = OptN(e, "recoilV"),
            RecoilH = OptN(e, "recoilH"),
            Spread = OptN(e, "spread"),
            MagBonus = OptN(e, "magBonus"),
            Reload = OptN(e, "reload"),
            Suppressed = Has(e, "suppressed") && B(e, "suppressed"),
            Flashless = Has(e, "flashless") && B(e, "flashless"),
            ProneRecoil = OptN(e, "proneRecoil"),
            DualMag = Has(e, "dualMag") && B(e, "dualMag"),
        };

        private static SightDef ParseSight(JsonElement e) => new SightDef
        {
            Id = S(e, "id"),
            Name = S(e, "name"),
            Zoom = N(e, "zoom"),
            Scope = B(e, "scope"),
            Price = I(e, "price"),
            Reticle = S(e, "reticle"),
        };

        /// <summary>Danh mục đầy đủ từ ba bảng Unity (weapons, attachments, sights) và thứ tự id từ vector.</summary>
        private static WeaponCatalog LoadCatalog(JsonElement vec)
        {
            var c = new WeaponCatalog();
            string dir = TablesDir();
            using (JsonDocument w = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "weapons.json"))))
            {
                foreach (string arr in new[] { "weapons", "streakWeapons" })
                    foreach (JsonElement e in w.RootElement.GetProperty(arr).EnumerateArray())
                    {
                        WeaponDef d = ParseWeapon(e);
                        c.Weapons[d.Id] = d;
                    }
            }
            using (JsonDocument a = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "attachments.json"))))
                foreach (JsonProperty p in a.RootElement.EnumerateObject())
                    c.Attachments[p.Name] = ParseAttachment(p.Value);
            using (JsonDocument s = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "sights.json"))))
                foreach (JsonProperty p in s.RootElement.EnumerateObject())
                    c.Sights[p.Name] = ParseSight(p.Value);
            c.GunsmithWeaponIds = Strs(vec.GetProperty("gunsmithIds")).ToArray();
            return c;
        }

        /// <summary>Sao chép mọi trường (để đổi băng / extMag trên bản sao, không đụng bảng gốc).</summary>
        private static WeaponDef Clone(WeaponDef d)
        {
            var c = new WeaponDef();
            foreach (FieldInfo f in typeof(WeaponDef).GetFields()) f.SetValue(c, f.GetValue(d));
            return c;
        }

        // ---------------------------------------------------------------- nạp bảng

        [Test]
        public void EveryWeaponIdInTablesJsonLoads()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            var expected = Strs(vec.GetProperty("weapons"));
            var loaded = new List<string>();
            using (JsonDocument w = JsonDocument.Parse(File.ReadAllText(Path.Combine(TablesDir(), "weapons.json"))))
            {
                foreach (string arr in new[] { "weapons", "streakWeapons" })
                    foreach (JsonElement e in w.RootElement.GetProperty(arr).EnumerateArray())
                    {
                        WeaponDef d = ParseWeapon(e);
                        Assert.That(d.Id, Is.Not.Null.And.Not.Empty);
                        Assert.That(d.Mag, Is.GreaterThan(0), d.Id);
                        Assert.That(d.Velocity, Is.GreaterThan(0), d.Id);
                        // Mọi lớp súng phải tính được thời gian ngắm (ném lỗi nếu lớp lạ).
                        Assert.That(WeaponRules.AdsTime(d), Is.GreaterThan(0), d.Id);
                        loaded.Add(d.Id);
                    }
            }
            // weapons.json: 16 súng thường + 2 súng chi viện (streakWeapons); vector liệt kê đủ cả 18.
            Assert.That(loaded.Count, Is.EqualTo(expected.Count), "số súng trong weapons.json");
            foreach (string id in expected) Assert.That(loaded, Does.Contain(id), id);
            Assert.That(loaded, Does.Contain("minigun"));
            Assert.That(loaded, Does.Contain("tow"));
        }

        [Test]
        public void CatalogOrdersMatchTs()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            CollectionAssert.AreEqual(Strs(vec.GetProperty("attachmentIds")), WeaponCatalog.DefaultAttachmentOrder);
            CollectionAssert.AreEqual(Strs(vec.GetProperty("sightIds")), WeaponCatalog.DefaultSightOrder);
        }

        // ---------------------------------------------------------------- vector

        [Test]
        public void AdsTime()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("adsTime").EnumerateArray())
                Near(N(t, "out"), WeaponRules.AdsTime(c.Weapons[S(t, "weapon")]), "adsTime " + S(t, "weapon"));
        }

        [Test]
        public void MaxRange()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("maxRange").EnumerateArray())
                Near(N(t, "out"), WeaponRules.MaxRangeOf(c.Weapons[S(t, "weapon")]), "maxRange " + S(t, "weapon"));
        }

        [Test]
        public void Falloff()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("falloff").EnumerateArray())
                Near(N(t, "out"), WeaponRules.Falloff(c.Weapons[S(t, "weapon")], N(t, "distance")), "falloff " + S(t, "weapon"));
        }

        [Test]
        public void BulletStepsMatch()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            foreach (JsonElement t in vec.GetProperty("bulletSteps").EnumerateArray())
            {
                double[] want = Arr(t.GetProperty("out"));
                double[] got = BulletPhysics.BulletSteps(N(t, "velocity"), N(t, "max")).ToArray();
                Assert.That(got.Length, Is.EqualTo(want.Length), "số mốc");
                for (int i = 0; i < want.Length; i++) Near(want[i], got[i], $"bulletSteps[{i}]");
            }
        }

        [Test]
        public void BulletAtAndDrop()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            foreach (JsonElement t in vec.GetProperty("bulletAt").EnumerateArray())
            {
                V3 got = BulletPhysics.BulletAt(V(t.GetProperty("o")), V(t.GetProperty("d")), N(t, "velocity"), N(t, "s"));
                double[] want = Arr(t.GetProperty("out"));
                Near(want[0], got.X, "bulletAt.x");
                Near(want[1], got.Y, "bulletAt.y");
                Near(want[2], got.Z, "bulletAt.z");
            }
            foreach (JsonElement t in vec.GetProperty("bulletDrop").EnumerateArray())
                Near(N(t, "out"), BulletPhysics.BulletDrop(N(t, "velocity"), N(t, "s")), "bulletDrop");
        }

        [Test]
        public void FlightAndProjectile()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("flight").EnumerateArray())
            {
                WeaponDef d = c.Weapons[S(t, "weapon")];
                double s = N(t, "s");
                double time = BulletPhysics.FlightTime(d.Velocity, s, d.Boost);
                Near(N(t, "flightTime"), time, "flightTime " + d.Id);
                Near(N(t, "flightDistance"), BulletPhysics.FlightDistance(d.Velocity, time, d.Boost), "flightDistance " + d.Id);
                Near(N(t, "weaponDrop"), BulletPhysics.WeaponDrop(d.Velocity, s, d.Boost), "weaponDrop " + d.Id);
                V3 p = BulletPhysics.ProjectileAt(V(t.GetProperty("o")), V(t.GetProperty("d")), d.Velocity, s, d.Boost);
                double[] want = Arr(t.GetProperty("point"));
                Near(want[0], p.X, "point.x " + d.Id);
                Near(want[1], p.Y, "point.y " + d.Id);
                Near(want[2], p.Z, "point.z " + d.Id);
            }
        }

        [Test]
        public void ZeroRangeMatchesTs()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("zeroRange").EnumerateArray())
            {
                Fitting.ZeroRangeResult got = Fitting.ZeroRange(c.Weapons[S(t, "weapon")], S(t, "sight"), c);
                JsonElement want = t.GetProperty("out");
                Near(N(want, "base"), got.Base, $"zeroRange {S(t, "weapon")} '{S(t, "sight")}' base");
                Near(N(want, "max"), got.Max, $"zeroRange {S(t, "weapon")} '{S(t, "sight")}' max");
            }
        }

        [Test]
        public void HitPartAndHitboxHeight()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            foreach (JsonElement t in vec.GetProperty("hitPart").EnumerateArray())
            {
                HitPart got = BulletPhysics.HitPartOf(S(t, "claim") == "head", N(t, "py"), N(t, "targetY"), B(t, "crouch"));
                Assert.That(got == HitPart.Head ? "head" : "body", Is.EqualTo(S(t, "out")), "hitPart " + N(t, "py"));
            }
            foreach (JsonElement t in vec.GetProperty("hitboxHeight").EnumerateArray())
                Near(N(t, "out"), BulletPhysics.HitboxHeight(B(t, "crouch")), "hitboxHeight");
        }

        [Test]
        public void FitAttachmentsSightsZoomSlots()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("fit").EnumerateArray())
            {
                WeaponDef d = c.Weapons[S(t, "weapon")];
                foreach (JsonProperty a in t.GetProperty("attachments").EnumerateObject())
                    Assert.That(Fitting.AttachmentFits(a.Name, d, c), Is.EqualTo(a.Value.GetBoolean()), $"{d.Id} lắp {a.Name}");
                foreach (JsonProperty s in t.GetProperty("sights").EnumerateObject())
                    Assert.That(Fitting.SightFits(s.Name, d, c), Is.EqualTo(s.Value.GetBoolean()), $"{d.Id} ngắm {s.Name}");
                foreach (JsonProperty z in t.GetProperty("zoom").EnumerateObject())
                    Near(z.Value.GetDouble(), Fitting.ZoomOf(d, z.Name, c), $"zoom {d.Id} '{z.Name}'");
                CollectionAssert.AreEqual(Strs(t.GetProperty("slots")), Fitting.SlotsFor(d), d.Id);
            }
        }

        private static void CheckStats(JsonElement want, AttachmentStats got, string where)
        {
            Assert.That(got.Mag, Is.EqualTo(want.GetProperty("mag").GetInt32()), where + " mag");
            Near(N(want, "reload"), got.Reload, where + " reload");
            Near(N(want, "recoilV"), got.RecoilV, where + " recoilV");
            Near(N(want, "recoilH"), got.RecoilH, where + " recoilH");
            Near(N(want, "spread"), got.Spread, where + " spread");
            Near(N(want, "proneRecoil"), got.ProneRecoil, where + " proneRecoil");
            Assert.That(got.Suppressed, Is.EqualTo(B(want, "suppressed")), where + " suppressed");
            Assert.That(got.Flashless, Is.EqualTo(B(want, "flashless")), where + " flashless");
            Assert.That(got.DualMag, Is.EqualTo(B(want, "dualMag")), where + " dualMag");
            var ids = new List<string>();
            foreach (AttachmentDef a in got.Atts) ids.Add(a.Id);
            CollectionAssert.AreEqual(Strs(want.GetProperty("atts")), ids, where + " atts");
        }

        [Test]
        public void WithAttachments()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("withAttachments").EnumerateArray())
            {
                string list = S(t, "list");
                AttachmentStats got = Fitting.WithAttachments(c.Weapons[S(t, "weapon")], list, c);
                CheckStats(t.GetProperty("out"), got, $"{S(t, "weapon")} [{list}]");
            }
        }

        [Test]
        public void WithAttachmentsRoundsMagLikeJsMath()
        {
            // Súng không có extMag: round(mag × (1 + magBonus)) kiểu Math.round của JS (nửa lên).
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("withAttachmentsNoExtMag").EnumerateArray())
            {
                WeaponDef d = Clone(c.Weapons[S(t, "weapon")]);
                d.Mag = I(t, "mag");
                d.ExtMag = 0;
                AttachmentStats got = Fitting.WithAttachments(d, S(t, "list"), c);
                JsonElement want = t.GetProperty("out");
                Assert.That(got.Mag, Is.EqualTo(I(want, "mag")), $"mag {d.Mag} [{S(t, "list")}]");
                Near(N(want, "reload"), got.Reload, "reload");
                Assert.That(got.DualMag, Is.EqualTo(B(want, "dualMag")));
                var ids = new List<string>();
                foreach (AttachmentDef a in got.Atts) ids.Add(a.Id);
                CollectionAssert.AreEqual(Strs(want.GetProperty("atts")), ids);
            }
        }

        [Test]
        public void ReloadTimeAndStepFollowKitRules()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("reloadTime").EnumerateArray())
                Near(N(t, "out"), Reload.ReloadTime(c.Weapons[S(t, "weapon")], S(t, "atts"), c, B(t, "flipped")), "reloadTime " + S(t, "weapon"));

            foreach (JsonElement t in vec.GetProperty("reloadStep").EnumerateArray())
            {
                WeaponDef d = c.Weapons[S(t, "weapon")];
                string atts = S(t, "atts");
                int mag = I(t, "mag");
                int reserve = I(t, "reserve");
                bool flipped = B(t, "flipped");
                Assert.That(Reload.MagSize(d, atts, c), Is.EqualTo(I(t, "capacity")), d.Id + " capacity");
                int step = 0;
                foreach (JsonElement s in t.GetProperty("steps").EnumerateArray())
                {
                    ReloadStepResult r = Reload.ReloadStep(d, atts, c, mag, reserve, flipped);
                    string where = $"{d.Id} bước {step}";
                    Near(N(s, "delay"), r.Delay, where + " delay");
                    Assert.That(r.Mag, Is.EqualTo(I(s, "mag")), where + " mag");
                    Assert.That(r.Reserve, Is.EqualTo(I(s, "reserve")), where + " reserve");
                    Near(N(s, "timeAfter"), Reload.ReloadTime(d, atts, c, r.DualFlipped), where + " timeAfter");
                    mag = r.Mag;
                    reserve = r.Reserve;
                    flipped = r.DualFlipped;
                    step++;
                }
            }
        }

        [Test]
        public void AddAmmoCapsAt999()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            foreach (JsonElement t in vec.GetProperty("addAmmo").EnumerateArray())
                Assert.That(Reload.AddAmmo(I(t, "current"), I(t, "n")), Is.EqualTo(I(t, "out")));
        }

        [Test]
        public void MinigunRpmRamps()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            foreach (JsonElement t in vec.GetProperty("minigunRpm").EnumerateArray())
                Near(N(t, "out"), WeaponRules.MinigunRpm(N(t, "rpm"), N(t, "ms")), $"minigun ms={N(t, "ms")}");
        }

        [Test]
        public void BarrelHeatSequences()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            int checks = 0;
            foreach (JsonElement seq in vec.GetProperty("heat").EnumerateArray())
            {
                var h = new BarrelHeat();
                foreach (JsonElement op in seq.GetProperty("ops").EnumerateArray())
                {
                    double at = N(op, "at");
                    if (S(op, "t") == "shot")
                    {
                        h.Shot(at, I(op, "n"), B(op, "heavy"));
                    }
                    else
                    {
                        JsonElement want = op.GetProperty("out");
                        Near(N(want, "shimmer"), h.ShimmerLevel(at), $"shimmer @{at}");
                        Near(N(want, "smoke"), h.SmokeRateAt(at), $"smoke @{at}");
                        checks++;
                    }
                }
            }
            Assert.That(checks, Is.GreaterThan(0));
        }

        [Test]
        public void SpringToMatchesTs()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            foreach (JsonElement t in vec.GetProperty("springTo").EnumerateArray())
            {
                var sp = new Spring1 { X = N(t.GetProperty("sp"), "x"), V = N(t.GetProperty("sp"), "v") };
                ViewInertia.SpringTo(sp, N(t, "target"), N(t, "dt"), N(t, "w"), N(t, "zeta"));
                Near(N(t.GetProperty("out"), "x"), sp.X, "springTo.x");
                Near(N(t.GetProperty("out"), "v"), sp.V, "springTo.v");
            }
        }

        [Test]
        public void ViewInertiaSequences()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            foreach (JsonElement seq in vec.GetProperty("inertia").EnumerateArray())
            {
                Inertia s = ViewInertia.NewInertia();
                int i = 0;
                foreach (JsonElement op in seq.GetProperty("ops").EnumerateArray())
                {
                    string kind = S(op, "op");
                    if (kind == "reset") ViewInertia.ResetInertia(s, N(op, "yaw"), N(op, "pitch"));
                    else if (kind == "land")
                    {
                        var draws = new Queue<double>(new[] { N(op, "rnd") });
                        ViewInertia.LandKick(s, N(op, "power"), () => draws.Dequeue());
                        Assert.That(draws.Count, Is.EqualTo(0), "landKick phải gọi rand đúng một lần");
                    }
                    else
                        ViewInertia.UpdateInertia(s, N(op, "dt"), N(op, "yaw"), N(op, "pitch"), N(op, "vx"), N(op, "vy"), N(op, "vz"), N(op, "aim"), B(op, "airborne"));

                    JsonElement want = op.GetProperty("out");
                    string where = $"inertia bước {i} ({kind})";
                    Near(N(want, "x"), s.X, where + " x");
                    Near(N(want, "y"), s.Y, where + " y");
                    Near(N(want, "z"), s.Z, where + " z");
                    Near(N(want, "rx"), s.Rx, where + " rx");
                    Near(N(want, "ry"), s.Ry, where + " ry");
                    Near(N(want, "rz"), s.Rz, where + " rz");
                    i++;
                }
            }
        }

        [Test]
        public void RecoilBursts()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement rs in vec.GetProperty("recoilScale").EnumerateArray())
                Near(N(rs, "out"), Recoil.RecoilScale, "RECOIL_SCALE");
            foreach (JsonElement t in vec.GetProperty("recoil").EnumerateArray())
            {
                JsonElement st = t.GetProperty("stance");
                var stance = new RecoilStance
                {
                    Aiming = B(st, "aiming"),
                    Crouching = B(st, "crouching"),
                    Prone = B(st, "prone"),
                    Moving = B(st, "moving"),
                    Airborne = B(st, "airborne"),
                };
                // Hai số ngẫu nhiên: giật dọc lấy trước, giật ngang sau (đúng thứ tự Math.random của TS).
                double[] draws = Arr(t.GetProperty("draws"));
                var queue = new Queue<double>(draws);
                RecoilKick got = Recoil.RecoilFor(c.Weapons[S(t, "weapon")], I(t, "shot"), stance, () => queue.Dequeue());
                Assert.That(queue.Count, Is.EqualTo(0), "RecoilFor phải dùng đúng hai số ngẫu nhiên");
                string where = $"{S(t, "weapon")} phát {I(t, "shot")}";
                Near(N(t.GetProperty("out"), "up"), got.Up, where + " up");
                Near(N(t.GetProperty("out"), "side"), got.Side, where + " side");
            }
        }

        [Test]
        public void LoadoutOptionsValidateAndAttachmentsString()
        {
            JsonElement vec = Vectors.Load("weapons.json");
            WeaponCatalog c = LoadCatalog(vec);
            foreach (JsonElement t in vec.GetProperty("loadoutOptions").EnumerateArray())
            {
                string weapon = S(t, "weapon");
                foreach (JsonProperty slot in t.GetProperty("out").EnumerateObject())
                    CollectionAssert.AreEqual(Strs(slot.Value), Loadout.Options(weapon, slot.Name, c), $"{weapon} ô {slot.Name}");
            }
            foreach (JsonElement t in vec.GetProperty("validateLoadout").EnumerateArray())
            {
                var raw = new Dictionary<string, string>();
                foreach (JsonProperty p in t.GetProperty("raw").EnumerateObject()) raw[p.Name] = p.Value.GetString();
                JsonElement want = t.GetProperty("out");
                bool ok = Loadout.Validate(S(t, "weapon"), raw, c, out Dictionary<string, string> loadout, out string reason);
                Assert.That(ok, Is.EqualTo(B(want, "ok")), $"validate {S(t, "weapon")}");
                if (ok)
                {
                    foreach (JsonProperty p in want.GetProperty("loadout").EnumerateObject())
                        Assert.That(loadout[p.Name], Is.EqualTo(p.Value.GetString()), $"ô {p.Name}");
                }
                else
                {
                    Assert.That(reason, Is.EqualTo(S(want, "reason")));
                }
            }
            foreach (JsonElement t in vec.GetProperty("loadoutAtts").EnumerateArray())
            {
                var l = new Dictionary<string, string>();
                foreach (JsonProperty p in t.GetProperty("loadout").EnumerateObject()) l[p.Name] = p.Value.GetString();
                Assert.That(Loadout.AttachmentsString(l), Is.EqualTo(S(t, "out")));
            }
        }

        // ---------------------------------------------------------------- kiểm tra tay (không cần vector)

        [Test]
        public void HitAmountHandChecked()
        {
            // p92: 32 sát thương, tầm 45 m, trúng đầu ×2,2. Trong tầm: 70,4. Gấp đôi tầm: giảm còn một nửa → 16 (thân).
            WeaponCatalog c = LoadCatalog(Vectors.Load("weapons.json"));
            WeaponDef p92 = c.Weapons["p92"];
            Near(70.4, WeaponRules.HitAmount(p92, 40, true, 1), "trúng đầu trong tầm");
            Near(16, WeaponRules.HitAmount(p92, 90, false, 1), "thân ở gấp đôi tầm");
            Near(0, WeaponRules.HitAmount(p92, 40, false, 0), "đạn bị vách chặn hết");
        }

        [Test]
        public void ArmorAbsorbHandChecked()
        {
            // Mũ cấp 1 (chặn 30%, bền 80), trúng đầu 50: chặn 15, còn 35; độ bền mất round(22,5) = 23 (làm tròn nửa lên), còn 57.
            ArmorStep s = ArmorRules.Absorb(50, 0.3, 80);
            Near(35, s.Amount, "sát thương còn lại");
            Assert.That(s.Durability, Is.EqualTo(57), "độ bền còn lại");
            Assert.That(ArmorRules.HpLoss(s.Amount), Is.EqualTo(35), "HP mất");
            // Vỡ hẳn: độ bền không xuống dưới 0.
            Assert.That(ArmorRules.Absorb(200, 0.55, 20).Durability, Is.EqualTo(0));
            // Sát thương nhỏ vẫn mất ít nhất 1 HP.
            Assert.That(ArmorRules.HpLoss(0.2), Is.EqualTo(1));
        }

        [Test]
        public void MeleeAndGrenadeConstantsAsInBattleItems()
        {
            Near(2.4, WeaponRules.Melee.Range, "dao: tầm");
            Near(50, WeaponRules.Melee.Damage, "dao: sát thương");
            Near(2, WeaponRules.Melee.Backstab, "dao: đâm sau lưng");
            Near(3.5, WeaponRules.Frag.Fuse, "lựu đạn: cầu chì");
            Near(150, WeaponRules.Mine.Damage, "mìn: sát thương");
            Near(9.81, BulletPhysics.BulletGravity, "trọng lực đạn");
            Near(0.5, WeaponRules.DualMagReload, "DUAL_MAG_RELOAD");
        }
    }
}
