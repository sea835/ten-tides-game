// Đối chiếu đoán sát thương phía client (ServerHits.Resolve + Damage.Apply theo bộ phận) với vector do
// scripts/unity/vectors/shotDamage.ts sinh từ luật TS 09/12 (wounds.ts, BattleRoom.shootRays / damage), và vài ca tính tay.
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
    public class ShotDamageTests
    {
        private const double Tol = 1e-9;

        private static JsonElement Root => _root ??= Vectors.Load("shotDamage.json");
        private static JsonElement? _root;

        private static double N(JsonElement e, string k) => e.GetProperty(k).GetDouble();
        private static bool B(JsonElement e, string k) => e.GetProperty(k).GetBoolean();
        private static string S(JsonElement e, string k) => e.GetProperty(k).GetString();
        private static V3 P(JsonElement e) => new V3(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());

        private static WeaponDef WeaponOf(JsonElement w) => new WeaponDef
        {
            Id = S(w, "id"),
            Class = S(w, "class"),
            Ammo = S(w, "ammo"),
            Damage = N(w, "damage"),
            Pellets = w.GetProperty("pellets").GetInt32(),
            Range = N(w, "range"),
            Velocity = N(w, "velocity"),
            Headshot = N(w, "headshot"),
        };

        private static HitZone ZoneOf(string z) => (HitZone)Enum.Parse(typeof(HitZone), z, true);

        private static List<RayStops> StopsOf(JsonElement arr)
        {
            var list = new List<RayStops>();
            foreach (JsonElement s in arr.EnumerateArray())
            {
                var st = new RayStops { Wall = N(s, "wall") };
                foreach (JsonElement p in s.GetProperty("pens").EnumerateArray())
                    st.Pens.Add(new PenStop { S = N(p, "s"), Mult = N(p, "mult") });
                JsonElement r = s.GetProperty("rico");
                if (r.ValueKind != JsonValueKind.Null)
                    st.Rico = new RicoStop { S = N(r, "s"), P = P(r.GetProperty("p")), D = P(r.GetProperty("d")), Len = N(r, "len"), Mult = N(r, "mult") };
                list.Add(st);
            }
            return list;
        }

        [Test]
        public void Vectors_ResolveAndApply_MatchServerRules()
        {
            int cases = 0, dealt = 0;
            var zonesSeen = new HashSet<HitZone>();
            foreach (JsonElement c in Root.GetProperty("cases").EnumerateArray())
            {
                cases++;
                WeaponDef def = WeaponOf(c.GetProperty("weapon"));
                V3 o = P(c.GetProperty("o"));
                var rays = c.GetProperty("rays").EnumerateArray().Select(P).ToList();
                var hits = c.GetProperty("hits").EnumerateArray().Select(h => new FireHit
                {
                    Target = S(h, "target"),
                    Part = S(h, "part") == "head" ? HitPart.Head : HitPart.Body,
                    D = N(h, "d"),
                    Ray = h.GetProperty("ray").GetInt32(),
                }).ToList();
                var players = new Dictionary<string, ShotTarget>();
                foreach (JsonElement p in c.GetProperty("players").EnumerateArray())
                {
                    JsonElement pe = p.GetProperty("pose");
                    players[S(p, "id")] = new ShotTarget
                    {
                        Id = S(p, "id"),
                        Team = S(p, "team"),
                        Alive = B(p, "alive"),
                        Pose = new BodyPose
                        {
                            X = N(pe, "x"), Y = N(pe, "y"), Z = N(pe, "z"), RotY = N(pe, "rotY"),
                            Crouch = B(pe, "crouch"), Prone = B(pe, "prone"), Lean = N(pe, "lean"),
                        },
                    };
                }
                bool tuned = B(c, "tuned");
                ServerShotOutcome got = ServerHits.Resolve(def, o, rays, hits, StopsOf(c.GetProperty("stops")), "me", S(c, "team"), tuned,
                    id => players.TryGetValue(id, out ShotTarget t) ? t : null,
                    id => tuned && players.TryGetValue(id, out ShotTarget t) ? t.Pose : null);

                JsonElement exp = c.GetProperty("expect");
                string where = $"case {cases - 1} ({def.Id})";
                var expDealt = exp.GetProperty("dealt").EnumerateArray().ToList();
                Assert.That(got.Dealt.Count, Is.EqualTo(expDealt.Count), where + " số người bị đòn");
                var after = exp.GetProperty("after").EnumerateArray().ToList();
                JsonElement kits = exp.GetProperty("kits");
                for (int i = 0; i < expDealt.Count; i++)
                {
                    DealtDamage g = got.Dealt[i];
                    JsonElement e = expDealt[i];
                    Assert.That(g.Target, Is.EqualTo(S(e, "target")), where);
                    Assert.That(g.Amount, Is.EqualTo(N(e, "amount")).Within(Tol), where + " amount");
                    Assert.That(g.Head, Is.EqualTo(B(e, "head")), where + " head");
                    Assert.That(g.D, Is.EqualTo(N(e, "d")).Within(Tol), where + " d");
                    Assert.That(g.Zone, Is.EqualTo(ZoneOf(S(e, "zone"))), where + " zone");
                    zonesSeen.Add(g.Zone);
                    dealt++;

                    JsonElement k0 = kits.GetProperty(g.Target);
                    var v = new VictimKit
                    {
                        Hp = N(k0, "hp"), Juggernaut = B(k0, "jugg"),
                        Helmet = k0.GetProperty("helmet").GetInt32(), HelmetHp = k0.GetProperty("helmetHp").GetInt32(),
                        Armor = k0.GetProperty("armor").GetInt32(), ArmorHp = k0.GetProperty("armorHp").GetInt32(),
                    };
                    DamageResult r = Damage.Apply(v, g.Amount, g.Zone);
                    JsonElement a = after[i];
                    JsonElement er = a.GetProperty("result");
                    JsonElement k1 = a.GetProperty("kit");
                    Assert.That(r.Amount, Is.EqualTo(N(er, "amount")).Within(Tol), where + " sau giáp");
                    Assert.That(r.Armor, Is.EqualTo(B(er, "armor")), where + " giáp đỡ");
                    Assert.That(r.Killed, Is.EqualTo(B(er, "killed")), where + " hạ");
                    Assert.That(v.Hp, Is.EqualTo(N(k1, "hp")), where + " hp");
                    Assert.That(v.Helmet, Is.EqualTo(k1.GetProperty("helmet").GetInt32()), where + " mũ");
                    Assert.That(v.HelmetHp, Is.EqualTo(k1.GetProperty("helmetHp").GetInt32()), where + " bền mũ");
                    Assert.That(v.Armor, Is.EqualTo(k1.GetProperty("armor").GetInt32()), where + " giáp");
                    Assert.That(v.ArmorHp, Is.EqualTo(k1.GetProperty("armorHp").GetInt32()), where + " bền giáp");
                    HitMsg hm = Damage.HitFor(r, g.Head);
                    Assert.That(hm.Kind, Is.EqualTo(S(a, "hitKind")), where + " kind");
                    Assert.That(hm.Amount, Is.EqualTo(N(a, "hitAmount")), where + " số hiện");
                }

                var hitRay = exp.GetProperty("hitRay").EnumerateArray().ToList();
                foreach (JsonElement hr in hitRay)
                    Assert.That(got.HitRay[hr[0].GetInt32()], Is.EqualTo(hr[1].GetDouble()).Within(Tol), where + " hitRay");
                var ends = exp.GetProperty("ends").EnumerateArray().Select(P).ToList();
                Assert.That(got.Ends.Count, Is.EqualTo(ends.Count), where + " ends");
                for (int i = 0; i < ends.Count; i++)
                {
                    Assert.That(got.Ends[i].X, Is.EqualTo(ends[i].X).Within(Tol), where + " end.x");
                    Assert.That(got.Ends[i].Y, Is.EqualTo(ends[i].Y).Within(Tol), where + " end.y");
                    Assert.That(got.Ends[i].Z, Is.EqualTo(ends[i].Z).Within(Tol), where + " end.z");
                }
            }
            Assert.That(cases, Is.GreaterThanOrEqualTo(400));
            Assert.That(dealt, Is.GreaterThan(200));
            Assert.That(zonesSeen.Count, Is.EqualTo(6), "vector phải có đủ 6 bộ phận");
        }

        [Test]
        public void Hand_LegShot_NoVest_ChestShot_Vest()
        {
            // M416 ngực 40 → giáp cấp 2 chặn 0,4 còn 24; chân 40 × 0,7 = 28, áo giáp không đỡ.
            var leg = new VictimKit { Hp = 100, Armor = 2, ArmorHp = 220 };
            DamageResult rl = Damage.Apply(leg, 28, HitZone.Leg);
            Assert.That(rl.Armor, Is.False);
            Assert.That(leg.Hp, Is.EqualTo(72));
            Assert.That(leg.ArmorHp, Is.EqualTo(220));
            var chest = new VictimKit { Hp = 100, Armor = 2, ArmorHp = 220 };
            DamageResult rc = Damage.Apply(chest, 40, HitZone.Chest);
            Assert.That(rc.Armor, Is.True);
            Assert.That(rc.Amount, Is.EqualTo(24).Within(Tol));
            // Cổ không giáp, mũ không đỡ cổ.
            var neck = new VictimKit { Hp = 100, Helmet = 3, HelmetHp = 230, Armor = 3, ArmorHp = 250 };
            Assert.That(Damage.Apply(neck, 50, HitZone.Neck).Armor, Is.False);
            Assert.That(neck.HelmetHp, Is.EqualTo(230));
        }

        [Test]
        public void DealtZone_TieKeepsFirstInserted_HeadOverridesAll()
        {
            var d = new DealtDamage();
            d.AddZone(HitZone.Arm, 10);
            d.AddZone(HitZone.Leg, 10);
            Assert.That(d.Zone, Is.EqualTo(HitZone.Arm), "hoà thì bộ phận trúng trước");
            d.AddZone(HitZone.Leg, 0.5);
            Assert.That(d.Zone, Is.EqualTo(HitZone.Leg));
            d.Head = true;
            Assert.That(d.Zone, Is.EqualTo(HitZone.Head));
            Assert.That(new DealtDamage().Zone, Is.EqualTo(HitZone.Chest), "chưa có viên nào thì ngực");
        }

        [Test]
        public void HitAmount_ZoneOverload_EqualsShotDamage()
        {
            var def = new WeaponDef { Id = "x", Ammo = "556", Pellets = 1, Damage = 40, Range = 120, Velocity = 880, Headshot = 2.15 };
            foreach (HitZone z in Enum.GetValues(typeof(HitZone)))
                foreach (double s in new[] { 10.0, 150, 300 })
                    Assert.That(WeaponRules.HitAmount(def, s, z, 0.8), Is.EqualTo(Wounds.ShotDamage(def, s, z, 0.8)).Within(Tol));
            // Bản đầu / thân cũ: thân = ngực.
            Assert.That(WeaponRules.HitAmount(def, 300, false, 1), Is.EqualTo(Wounds.ShotDamage(def, 300, HitZone.Chest)).Within(Tol));
        }
    }
}
