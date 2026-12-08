// Đối chiếu Core/Naval với (1) vector do scripts/unity/vectors/naval.ts sinh từ packages/content và apps/server (sai số
// 1e-9 cho mọi so sánh, kể cả lượt lái và đường bay nhiều nhịp), (2) kịch bản: tốc độ tối đa, bán kính quay, người trên boong
// đi theo tàu, cháy làm chìm tàu sau đúng ngưỡng máu. System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.MapGen;
using TenTides.Core.Tests;

namespace TenTides.Core.Naval.Tests
{
    public class NavalTests
    {
        private const double Tol = 1e-9;
        private const double Dt = 1.0 / 30.0;

        // ------------------------------------------------------------------ nạp dữ liệu và so sánh

        private static readonly Lazy<JsonElement> Vec = new Lazy<JsonElement>(() => Vectors.Load("naval.json"));
        private static JsonElement V(string name) => Vec.Value.GetProperty(name);

        private static readonly ITerrain Sea = new WarTerrain(NavalMap.Height);

        /// <summary>Số trong JSON: "NaN", "Inf", "-Inf" là chuỗi, còn lại là số.</summary>
        private static double D(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.String)
            {
                switch (e.GetString())
                {
                    case "NaN": return double.NaN;
                    case "Inf": return double.PositiveInfinity;
                    case "-Inf": return double.NegativeInfinity;
                    default: throw new FormatException(e.GetString());
                }
            }
            return e.GetDouble();
        }

        private static V3 P(JsonElement e) => new V3(D(e[0]), D(e[1]), D(e[2]));
        private static ShipPose Pose(JsonElement e) => new ShipPose(D(e[0]), D(e[1]), D(e[2]), D(e[3]));
        private static ShipClass Cls(JsonElement e, string key = "cls") => NavalShips.Get(e.GetProperty(key).GetString());
        private static string S(JsonElement e, string k) => e.GetProperty(k).GetString();
        private static double N(JsonElement e, string k) => D(e.GetProperty(k));

        /// <summary>So một số: NaN với NaN, ±∞ đúng dấu, còn lại trong sai số tol.</summary>
        private static void Near(double expected, double actual, double tol, string where)
        {
            if (double.IsNaN(expected))
            {
                Assert.That(double.IsNaN(actual), Is.True, $"{where}: mong NaN, được {actual}");
                return;
            }
            if (double.IsInfinity(expected))
            {
                Assert.That(actual, Is.EqualTo(expected), where);
                return;
            }
            Assert.That(actual, Is.EqualTo(expected).Within(tol), where);
        }

        private static void NearV(V3 expected, V3 actual, double tol, string where)
        {
            Near(expected.X, actual.X, tol, where + ".x");
            Near(expected.Y, actual.Y, tol, where + ".y");
            Near(expected.Z, actual.Z, tol, where + ".z");
        }

        private static void NearArr(JsonElement e, double[] actual, double tol, string where)
        {
            var arr = e.EnumerateArray().ToList();
            Assert.That(actual.Length, Is.EqualTo(arr.Count), where + " độ dài");
            for (int i = 0; i < arr.Count; i++) Near(D(arr[i]), actual[i], tol, $"{where}[{i}]");
        }

        /// <summary>Đếm số lần gọi RNG và trả giá trị theo hàng đợi (như Math.random() của server đã cắt trong vector).</summary>
        private sealed class Draws
        {
            private readonly double[] _values;
            public int Used;
            public Draws(IEnumerable<double> values) { _values = values.ToArray(); }
            public double Next()
            {
                if (Used >= _values.Length) throw new InvalidOperationException($"hết số ngẫu nhiên ({_values.Length})");
                return _values[Used++];
            }
            public Func<double> Func => Next;
        }

        private static double[] Doubles(JsonElement e) => e.EnumerateArray().Select(D).ToArray();

        // ================================================================== 1. vector

        [Test]
        public void ShipBuildersMatchTypeScript()
        {
            foreach (var kv in V("ships").EnumerateObject())
            {
                var e = kv.Value;
                var c = NavalShips.Get(kv.Name);
                Assert.That(c.Id, Is.EqualTo(S(e, "id")));
                Assert.That(c.Name, Is.EqualTo(S(e, "name")));
                Assert.That(c.Brief, Is.EqualTo(S(e, "brief")));
                foreach (var k in new[] { "hp", "length", "beam", "deck", "draft", "speed", "reverse", "accel", "turn" })
                    Near(N(e, k), Get(c, k), Tol, $"{kv.Name}.{k}");
                var h = e.GetProperty("hull");
                var hc = c.Hull;
                Near(N(h, "L"), hc.L, Tol, "hull.L");
                Near(N(h, "B"), hc.B, Tol, "hull.B");
                Near(N(h, "deck"), hc.Deck, Tol, "hull.deck");
                Near(N(h, "draft"), hc.Draft, Tol, "hull.draft");
                Near(N(h, "sheer"), hc.Sheer, Tol, "hull.sheer");
                Near(N(h, "sternSheer"), hc.SternSheer, Tol, "hull.sternSheer");
                Near(N(h, "bowStart"), hc.BowStart, Tol, "hull.bowStart");
                Near(N(h, "sternStart"), hc.SternStart, Tol, "hull.sternStart");
                Near(N(h, "transom"), hc.Transom, Tol, "hull.transom");
                Assert.That(hc.Round, Is.EqualTo(h.GetProperty("round").GetBoolean()));

                var roles = e.GetProperty("roles").EnumerateArray().ToList();
                Assert.That(c.Roles.Length, Is.EqualTo(roles.Count));
                for (int i = 0; i < roles.Count; i++)
                {
                    var r = roles[i];
                    var rc = c.Roles[i];
                    Assert.That(rc.Role, Is.EqualTo(S(r, "role")));
                    Assert.That(rc.Name, Is.EqualTo(S(r, "name")));
                    Assert.That(rc.Brief, Is.EqualTo(S(r, "brief")));
                    NearV(P(r.GetProperty("station")), rc.Station, Tol, $"{kv.Name}.role{i}.station");
                    Near(N(r, "face"), rc.Face, Tol, $"{kv.Name}.role{i}.face");
                    Assert.That(rc.Weapons, Is.EqualTo(r.GetProperty("weapons").EnumerateArray().Select(x => x.GetString()).ToArray()));
                    Assert.That(rc.Helm, Is.EqualTo(r.GetProperty("helm").GetBoolean()));
                }

                var parts = e.GetProperty("parts").EnumerateArray().ToList();
                Assert.That(c.Parts.Count, Is.EqualTo(parts.Count), $"{kv.Name} số bộ phận");
                for (int i = 0; i < parts.Count; i++)
                {
                    var pe = parts[i];
                    var pc = c.Parts[i];
                    Assert.That(pc.Id, Is.EqualTo(S(pe, "id")));
                    Assert.That(pc.Name, Is.EqualTo(S(pe, "name")));
                    Assert.That(pc.Kind, Is.EqualTo(S(pe, "kind")));
                    Near(N(pe, "hp"), pc.Hp, Tol, $"{pc.Id}.hp");
                    NearV(P(pe.GetProperty("at")), pc.At, Tol, $"{pc.Id}.at");
                    Near(N(pe, "r"), pc.R, Tol, $"{pc.Id}.r");
                    var me = pe.GetProperty("mount");
                    if (me.ValueKind == JsonValueKind.Null)
                    {
                        Assert.That(pc.Mount, Is.Null, $"{pc.Id} không có ụ");
                        continue;
                    }
                    Assert.That(pc.Mount, Is.Not.Null, $"{pc.Id} thiếu ụ");
                    Assert.That(pc.Mount.Weapon, Is.EqualTo(S(me, "weapon")));
                    NearV(P(me.GetProperty("pivot")), pc.Mount.Pivot, Tol, $"{pc.Id}.pivot");
                    Near(N(me, "rest"), pc.Mount.Rest, Tol, $"{pc.Id}.rest");
                    Near(N(me, "arc"), pc.Mount.Arc, Tol, $"{pc.Id}.arc");
                    Assert.That(pc.Mount.Barrels, Is.EqualTo(me.GetProperty("barrels").GetInt32()));
                    Near(N(me, "barrel"), pc.Mount.Barrel, Tol, $"{pc.Id}.barrel");
                }

                var boxes = e.GetProperty("boxes").EnumerateArray().ToList();
                Assert.That(c.Boxes.Count, Is.EqualTo(boxes.Count), $"{kv.Name} số khối");
                for (int i = 0; i < boxes.Count; i++)
                {
                    var b = boxes[i].EnumerateArray().ToList();
                    var bc = c.Boxes[i];
                    string w = $"{kv.Name}.box{i}";
                    Near(D(b[0]), bc.X, Tol, w + ".x");
                    Near(D(b[1]), bc.Y, Tol, w + ".y");
                    Near(D(b[2]), bc.Z, Tol, w + ".z");
                    Near(D(b[3]), bc.W, Tol, w + ".w");
                    Near(D(b[4]), bc.H, Tol, w + ".h");
                    Near(D(b[5]), bc.D, Tol, w + ".d");
                    Assert.That(bc.Mat, Is.EqualTo(b[6].GetString()), w + ".mat");
                    Assert.That(bc.Solid, Is.EqualTo(b[7].GetInt32() == 1), w + ".solid");
                    Assert.That(bc.Part, Is.EqualTo(b[8].ValueKind == JsonValueKind.Null ? null : b[8].GetString()), w + ".part");
                    Assert.That(bc.Hidden, Is.EqualTo(b[9].GetInt32() == 1), w + ".hidden");
                    if (b[10].ValueKind == JsonValueKind.Null) Assert.That(bc.Pitch, Is.Null, w + ".pitch");
                    else Near(D(b[10]), bc.Pitch ?? double.NaN, Tol, w + ".pitch");
                }

                var decor = e.GetProperty("decor").EnumerateArray().ToList();
                Assert.That(c.Decor.Count, Is.EqualTo(decor.Count), $"{kv.Name} số chi tiết");
                for (int i = 0; i < decor.Count; i++)
                {
                    var dd = decor[i].EnumerateArray().ToList();
                    var dc = c.Decor[i];
                    string w = $"{kv.Name}.decor{i}";
                    Assert.That(dc.Kind, Is.EqualTo(dd[0].GetString()), w + ".kind");
                    Near(D(dd[1]), dc.X, Tol, w + ".x");
                    Near(D(dd[2]), dc.Y, Tol, w + ".y");
                    Near(D(dd[3]), dc.Z, Tol, w + ".z");
                    NearOpt(dd[4], dc.W, w + ".w");
                    NearOpt(dd[5], dc.H, w + ".h");
                    NearOpt(dd[6], dc.D, w + ".d");
                    NearOpt(dd[7], dc.R, w + ".r");
                    NearOpt(dd[8], dc.Rot, w + ".rot");
                    NearOpt(dd[9], dc.N, w + ".n");
                    Assert.That(dc.Mat, Is.EqualTo(dd[10].ValueKind == JsonValueKind.Null ? null : dd[10].GetString()), w + ".mat");
                    Assert.That(dc.Part, Is.EqualTo(dd[11].ValueKind == JsonValueKind.Null ? null : dd[11].GetString()), w + ".part");
                }
            }
        }

        private static double Get(ShipClass c, string k) => k switch
        {
            "hp" => c.Hp, "length" => c.Length, "beam" => c.Beam, "deck" => c.Deck, "draft" => c.Draft,
            "speed" => c.Speed, "reverse" => c.Reverse, "accel" => c.Accel, "turn" => c.Turn,
            _ => throw new ArgumentException(k),
        };

        private static void NearOpt(JsonElement e, double? actual, string where)
        {
            if (e.ValueKind == JsonValueKind.Null) Assert.That(actual, Is.Null, where);
            else Near(D(e), actual ?? double.NaN, Tol, where);
        }

        [Test]
        public void HalfBeamAndDeckHeightMatch()
        {
            foreach (var hb in V("halfBeam").EnumerateArray())
            {
                var c = Cls(hb, "cls");
                foreach (var pt in hb.GetProperty("pts").EnumerateArray())
                {
                    double z = D(pt[0]);
                    Near(D(pt[1]), NavalShips.HalfBeamAt(c.Hull, z), Tol, $"{c.Id} halfBeam z={z}");
                    Near(D(pt[2]), NavalShips.DeckAt(c.Hull, z), Tol, $"{c.Id} deckAt z={z}");
                }
            }
        }

        [Test]
        public void PoseTransformsMatch()
        {
            foreach (var c in V("pose").EnumerateArray())
            {
                var pose = Pose(c.GetProperty("pose"));
                var cls = c.GetProperty("cls").GetString();
                var local = P(c.GetProperty("local"));
                var world = NavalGeometry.ShipToWorld(pose, local.X, local.Y, local.Z);
                NearV(P(c.GetProperty("world")), world, Tol, "shipToWorld");
                NearV(P(c.GetProperty("back")), NavalGeometry.WorldToShip(pose, world.X, world.Y, world.Z), Tol, "worldToShip");
                NearV(local, NavalGeometry.WorldToShip(pose, world.X, world.Y, world.Z), Tol, "round-trip " + cls);
            }
        }

        [Test]
        public void MountArcMatches()
        {
            foreach (var c in V("mount").EnumerateArray())
            {
                var cls = Cls(c);
                var pose = Pose(c.GetProperty("pose"));
                var part = cls.Parts.Find(p => p.Id == S(c, "part"));
                Assert.That(part?.Mount, Is.Not.Null, S(c, "part"));
                double yaw = N(c, "yaw");
                double slack = N(c, "slack");
                Assert.That(NavalGeometry.MountCovers(pose, part.Mount, yaw, slack), Is.EqualTo(c.GetProperty("covers").GetBoolean()), $"{S(c, "part")} covers");
                Near(N(c, "clamp"), NavalGeometry.ClampMountYaw(pose, part.Mount, yaw), Tol, $"{S(c, "part")} clamp");
            }
        }

        [Test]
        public void ShellElevationAndTimeMatch()
        {
            foreach (var c in V("shell").EnumerateArray())
            {
                double v = N(c, "v"), d = N(c, "d"), dy = N(c, "dy");
                double elev = NavalGeometry.ShellElevation(v, d, dy);
                Near(D(c.GetProperty("elev")), elev, Tol, "elev");
                if (!double.IsNaN(elev)) Near(D(c.GetProperty("time")), NavalGeometry.ShellTime(v, elev, d), Tol, "time");
            }
        }

        [Test]
        public void RayHitsMatch()
        {
            int hits = 0;
            foreach (var c in V("ray").EnumerateArray())
            {
                var cls = Cls(c);
                var pose = Pose(c.GetProperty("pose"));
                var hit = NavalGeometry.RayShip(cls, pose, P(c.GetProperty("o")), P(c.GetProperty("d")), N(c, "max"));
                var e = c.GetProperty("hit");
                if (e.ValueKind == JsonValueKind.Null)
                {
                    Assert.That(hit.HasValue, Is.False, "tia không được trúng");
                    continue;
                }
                hits++;
                Assert.That(hit.HasValue, Is.True, "tia phải trúng");
                Near(D(e.GetProperty("t")), hit.Value.T, Tol, "t");
                Assert.That(hit.Value.Part, Is.EqualTo(S(e, "part")));
            }
            Assert.That(hits, Is.GreaterThan(10), "vector phải có nhiều ca trúng");
        }

        [Test]
        public void InsideAndPartAndDeckMatch()
        {
            foreach (var c in V("inside").EnumerateArray())
            {
                var cls = Cls(c);
                var p = P(c.GetProperty("p"));
                Assert.That(NavalGeometry.InsideShip(cls, p.X, p.Y, p.Z, N(c, "pad")), Is.EqualTo(c.GetProperty("inside").GetBoolean()));
            }
            foreach (var c in V("partAt").EnumerateArray())
            {
                var cls = Cls(c);
                var p = P(c.GetProperty("p"));
                var hint = c.GetProperty("hint");
                string h = hint.ValueKind == JsonValueKind.Null ? null : hint.GetString();
                Assert.That(NavalGeometry.PartAt(cls, p.X, p.Y, p.Z, h), Is.EqualTo(S(c, "part")));
            }
            foreach (var c in V("deckBelow").EnumerateArray())
            {
                var cls = Cls(c);
                var p = P(c.GetProperty("p"));
                Near(D(c.GetProperty("floor")), NavalGeometry.DeckBelow(cls, p.X, p.Y, p.Z), Tol, "deckBelow");
            }
        }

        [Test]
        public void FirePointsMatch()
        {
            foreach (var c in V("firePoint").EnumerateArray())
            {
                var cls = Cls(c);
                NearV(P(c.GetProperty("at")), NavalGeometry.FirePointOf(cls, S(c, "part")), Tol, $"{cls.Id}.{S(c, "part")}");
            }
        }

        [Test]
        public void AaAimAndBallisticMatch()
        {
            foreach (var c in V("aaAim").EnumerateArray())
            {
                var targets = c.GetProperty("targets").EnumerateArray().Select(t => P(t)).ToList();
                var at = NavalGeometry.AaAimPoint(P(c.GetProperty("eye")), N(c, "yaw"), N(c, "pitch"), targets);
                NearV(P(c.GetProperty("at")), at, Tol, "aaAim");
            }
            foreach (var c in V("aaEye").EnumerateArray())
                NearV(P(c.GetProperty("eye")), NavalGeometry.AaEye(Cls(c)), Tol, "aaEye " + S(c, "cls"));
            foreach (var c in V("ballistic").EnumerateArray())
                NearV(P(c.GetProperty("at")), NavalGeometry.BallisticAt(P(c.GetProperty("o")), P(c.GetProperty("v")), N(c, "t")), Tol, "ballistic");
        }

        [Test]
        public void ArmorTableMatches()
        {
            foreach (var c in V("armor").EnumerateArray())
                Near(N(c, "armor"), NavalCombat.ArmorOf(S(c, "cls"), S(c, "weapon")), Tol, $"{S(c, "cls")}/{S(c, "weapon")}");
        }

        [Test]
        public void SeaHeightAndPalmScatterMatch()
        {
            foreach (var c in V("height").EnumerateArray())
                Near(N(c, "h"), NavalMap.Height(N(c, "x"), N(c, "z")), Tol, $"height({N(c, "x")},{N(c, "z")})");
            foreach (var c in V("palms").EnumerateArray())
            {
                uint seed = (uint)c.GetProperty("seed").GetInt32();
                var palms = NavalMap.Palms(seed);
                var expect = c.GetProperty("palms").EnumerateArray().ToList();
                Assert.That(palms.Count, Is.EqualTo(expect.Count), $"seed {seed}: số cây");
                for (int i = 0; i < expect.Count; i++)
                {
                    var e = expect[i];
                    var p = palms[i];
                    Near(D(e[0]), p.X, Tol, $"seed {seed} palm{i}.x");
                    Near(D(e[1]), p.Z, Tol, $"seed {seed} palm{i}.z");
                    Near(D(e[2]), p.Height, Tol, $"seed {seed} palm{i}.height");
                    Near(D(e[3]), p.Lean, Tol, $"seed {seed} palm{i}.lean");
                }
            }
        }

        [Test]
        public void GroundingMatches()
        {
            foreach (var c in V("aground").EnumerateArray())
            {
                var cls = Cls(c);
                bool got = NavalMotion.ShipAground(cls, Sea, NavalConst.Half, N(c, "x"), N(c, "z"), N(c, "rot"));
                Assert.That(got, Is.EqualTo(c.GetProperty("aground").GetBoolean()), $"{cls.Id} ({N(c, "x")}, {N(c, "z")})");
            }
        }

        [Test]
        public void SteerTowardMatches()
        {
            foreach (var c in V("steer").EnumerateArray())
                Near(N(c, "out"), NavalMotion.SteerToward(N(c, "cur"), N(c, "want"), N(c, "rate"), N(c, "dt")), Tol, "steerToward");
        }

        /// <summary>Kịch bản lái của vector (trùng với label trong naval.ts).</summary>
        private static (double throttle, double rudder) Script(string label, int t)
        {
            switch (label)
            {
                case "full ahead, rudder hard right after 10 s": return (1, t > 300 ? 1 : 0);
                case "ahead 60 %, weave": return (0.6, Math.Sin(t / 40.0));
                case "reverse then ahead": return t < 200 ? (-0.7, -0.3) : (0.9, 0.2);
                case "stop": return (0, 0);
                case "ahead, turn circle": return (1, 1);
                case "dead slow, rudder left": return (0.2, -1);
                default: throw new ArgumentException(label);
            }
        }

        [Test]
        public void ShipRunsMatchOverManyTicks()
        {
            foreach (var run in V("runs").EnumerateArray())
            {
                var cls = Cls(run);
                var start = run.GetProperty("start").EnumerateArray().Select(D).ToArray();
                double drive = N(run, "drive"), steer = N(run, "steer");
                string label = S(run, "label");
                var m = new ShipMotion(new ShipPose(start[0], 0, start[1], start[2]), 0);
                var trace = run.GetProperty("trace").EnumerateArray().ToList();
                int next = 0;
                for (int t = 0; t < run.GetProperty("ticks").GetInt32(); t++)
                {
                    var (th, rd) = Script(label, t);
                    m = NavalMotion.ShipStep(cls, m, th, rd, Dt, drive, steer, (x, z, r) => NavalMotion.ShipAground(cls, Sea, NavalConst.Half, x, z, r));
                    if ((t + 1) % 30 == 0)
                    {
                        var e = trace[next++];
                        Assert.That(D(e[0]), Is.EqualTo(t + 1), "mốc nhịp");
                        Near(D(e[1]), m.Pose.X, Tol, $"{label} tick {t + 1} x");
                        Near(D(e[2]), m.Pose.Z, Tol, $"{label} tick {t + 1} z");
                        Near(D(e[3]), m.Pose.RotY, Tol, $"{label} tick {t + 1} rot");
                        Near(D(e[4]), m.Speed, Tol, $"{label} tick {t + 1} speed");
                    }
                }
                var f = run.GetProperty("final");
                Near(D(f[0]), m.Pose.X, Tol, label + " final x");
                Near(D(f[2]), m.Pose.Z, Tol, label + " final z");
                Near(D(f[3]), m.Pose.RotY, Tol, label + " final rot");
                Near(D(f[4]), m.Speed, Tol, label + " final speed");
            }
        }

        [Test]
        public void MissileRunsMatch()
        {
            foreach (var run in V("missile").EnumerateArray())
            {
                int k = run.GetProperty("k").GetInt32();
                var init = Doubles(run.GetProperty("init"));
                var u = new UnitPose(init[0], init[1], init[2], init[3], init[4], 0, 68);
                int next = 0;
                var trace = run.GetProperty("trace").EnumerateArray().ToList();
                for (int t = 0; t < run.GetProperty("ticks").GetInt32(); t++)
                {
                    u = NavalMotion.NavalMissileStep(u, Math.Sin(t / 25.0 + k), 0.4 * Math.Cos(t / 30.0 + k), Dt);
                    if ((t + 1) % 20 == 0)
                    {
                        var e = trace[next++];
                        Near(D(e[1]), u.X, Tol, $"missile k={k} t={t + 1} x");
                        Near(D(e[2]), u.Y, Tol, $"missile k={k} t={t + 1} y");
                        Near(D(e[3]), u.Z, Tol, $"missile k={k} t={t + 1} z");
                        Near(D(e[4]), u.Yaw, Tol, $"missile k={k} t={t + 1} yaw");
                        Near(D(e[5]), u.Pitch, Tol, $"missile k={k} t={t + 1} pitch");
                        Near(D(e[6]), u.Roll, Tol, $"missile k={k} t={t + 1} roll");
                        Near(D(e[7]), u.Speed, Tol, $"missile k={k} t={t + 1} speed");
                    }
                }
            }
        }

        [Test]
        public void TorpedoRunsMatch()
        {
            foreach (var run in V("torpedo").EnumerateArray())
            {
                int k = run.GetProperty("k").GetInt32();
                bool guided = run.GetProperty("guided").GetBoolean();
                var init = Doubles(run.GetProperty("init"));
                // Generator dùng sơ tốc 25 cho mọi ngư lôi (cả dẫn đường).
                var u = new UnitPose(init[0], NavalConst.TorpedoDepth, init[1], init[2], 0, 0, NavalWeapons.Of("torpedo").Speed);
                int next = 0;
                var trace = run.GetProperty("trace").EnumerateArray().ToList();
                for (int t = 0; t < run.GetProperty("ticks").GetInt32(); t++)
                {
                    u = NavalMotion.TorpedoStep(u, Math.Sin(t / 20.0 + k), guided, Dt);
                    if ((t + 1) % 20 == 0)
                    {
                        var e = trace[next++];
                        Near(D(e[1]), u.X, Tol, $"torp k={k} t={t + 1} x");
                        Near(D(e[2]), u.Y, Tol, $"torp k={k} t={t + 1} y");
                        Near(D(e[3]), u.Z, Tol, $"torp k={k} t={t + 1} z");
                        Near(D(e[4]), u.Yaw, Tol, $"torp k={k} t={t + 1} yaw");
                        Near(D(e[5]), u.Speed, Tol, $"torp k={k} t={t + 1} speed");
                    }
                }
            }
        }

        [Test]
        public void JetRunsMatch()
        {
            foreach (var run in V("jet").EnumerateArray())
            {
                int k = run.GetProperty("k").GetInt32();
                var init = Doubles(run.GetProperty("init"));
                var u = new UnitPose(init[0], init[1], init[2], init[3], init[4], 0, NavalConst.JetCruise, 0, 0);
                int next = 0;
                var trace = run.GetProperty("trace").EnumerateArray().ToList();
                for (int t = 0; t < run.GetProperty("ticks").GetInt32(); t++)
                {
                    double th = k == 4 ? -0.8 : Math.Sin(t / 50.0 + k);
                    u = NavalMotion.JetStep(u, Math.Sin(t / 35.0 + k) * 2, 0.3 * Math.Cos(t / 45.0 + k), th, Dt);
                    if ((t + 1) % 40 == 0)
                    {
                        var e = trace[next++];
                        Near(D(e[1]), u.X, Tol, $"jet k={k} t={t + 1} x");
                        Near(D(e[2]), u.Y, Tol, $"jet k={k} t={t + 1} y");
                        Near(D(e[3]), u.Z, Tol, $"jet k={k} t={t + 1} z");
                        Near(D(e[4]), u.Yaw, Tol, $"jet k={k} t={t + 1} yaw");
                        Near(D(e[5]), u.Pitch, Tol, $"jet k={k} t={t + 1} pitch");
                        Near(D(e[6]), u.Roll, Tol, $"jet k={k} t={t + 1} roll");
                        Near(D(e[7]), u.Speed, Tol, $"jet k={k} t={t + 1} speed");
                        Near(D(e[8]), u.YawRate, Tol, $"jet k={k} t={t + 1} yawRate");
                        Near(D(e[9]), u.PitchRate, Tol, $"jet k={k} t={t + 1} pitchRate");
                    }
                }
            }
        }

        // ------------------------------------------------------------------ trúng đạn, chìm, đâm, boong

        private static ShipSim SimOf(string team, string cls, JsonElement pose, double speed = 0)
        {
            var c = NavalShips.Get(cls);
            return new ShipSim { Team = team, Cls = c, X = D(pose[0]), Y = D(pose[1]), Z = D(pose[2]), RotY = D(pose[3]), Speed = speed, Hp = c.Hp };
        }

        [Test]
        public void HitMatchesServerHitShip()
        {
            foreach (var c in V("hit").EnumerateArray())
            {
                var cls = NavalShips.Get(S(c, "cls"));
                var sp = c.GetProperty("pose");
                var s = new ShipSim { Team = "red", Cls = cls, X = D(sp[0]), Y = D(sp[1]), Z = D(sp[2]), RotY = D(sp[3]), Hp = N(c.GetProperty("before"), "hp") };
                foreach (var pr in c.GetProperty("before").GetProperty("parts").EnumerateArray()) s.PartsHp[pr[0].GetString()] = D(pr[1]);
                foreach (var fr in c.GetProperty("before").GetProperty("fires").EnumerateArray()) s.SetFire(fr[0].GetString(), D(fr[1]));
                var draws = new Draws(Doubles(c.GetProperty("rnd")));
                string phase = S(c, "phase");
                var at = P(c.GetProperty("at"));
                var res = NavalSim.Hit(s, S(c, "partId"), N(c, "dmg"), S(c, "weapon"), N(c, "fireChance"), draws.Func, phase == "battle", at);
                string tag = $"{cls.Id}/{S(c, "partId")}/{S(c, "weapon")}";
                Assert.That(draws.Used, Is.EqualTo(c.GetProperty("draws").GetInt32()), tag + " số lần RNG");
                var after = c.GetProperty("after");
                Near(N(after, "hp"), s.Hp, Tol, tag + " hp");
                foreach (var pr in after.GetProperty("partHp").EnumerateArray()) Near(D(pr[1]), s.PartHp(pr[0].GetString()), Tol, tag + " partHp " + pr[0]);
                foreach (var fr in after.GetProperty("fireOf").EnumerateArray()) Near(D(fr[1]), s.FireOf(fr[0].GetString()), Tol, tag + " fire " + fr[0]);
                Assert.That(res.Sunk, Is.EqualTo(after.GetProperty("sunk").GetBoolean()), tag + " sunk");
            }
        }

        [Test]
        public void SinkKillsCrewLikeServer()
        {
            foreach (var c in V("sink").EnumerateArray())
            {
                var s = SimOf("blue", S(c, "cls"), c.GetProperty("pose"));
                var players = c.GetProperty("players").EnumerateArray().Select(p => new DeckPlayer
                {
                    Id = S(p, "id"), Team = "blue", Alive = p.GetProperty("alive").GetBoolean(), Seated = p.GetProperty("seat").GetBoolean(),
                    Swimming = p.GetProperty("swimming").GetBoolean(), X = D(p.GetProperty("x")), Y = D(p.GetProperty("y")), Z = D(p.GetProperty("z")),
                }).ToList();
                var killed = NavalSim.Sink(s, players).Select(p => p.Id).ToArray();
                Assert.That(killed, Is.EqualTo(c.GetProperty("killed").EnumerateArray().Select(x => x.GetString()).ToArray()), "danh sách gục");
                Assert.That(s.Sunk, Is.EqualTo(c.GetProperty("sunk").GetBoolean()));
            }
        }

        [Test]
        public void CollideMatchesServer()
        {
            foreach (var c in V("collide").EnumerateArray())
            {
                var ia = c.GetProperty("init").GetProperty("a");
                var ib = c.GetProperty("init").GetProperty("b");
                var a = new ShipSim { Team = "blue", Cls = NavalShips.Get(S(c, "ca")), X = D(ia[0]), Y = D(ia[1]), Z = D(ia[2]), RotY = D(ia[3]), Speed = D(ia[4]), Hp = D(ia[5]) };
                var b = new ShipSim { Team = "red", Cls = NavalShips.Get(S(c, "cb")), X = D(ib[0]), Y = D(ib[1]), Z = D(ib[2]), RotY = D(ib[3]), Speed = D(ib[4]), Hp = D(ib[5]) };
                var draws = new Draws(Doubles(c.GetProperty("rnd")));
                NavalSim.Collide(a, b, Dt, c.GetProperty("battle").GetBoolean(), draws.Func);
                Assert.That(draws.Used, Is.EqualTo(c.GetProperty("draws").GetInt32()), "số lần RNG");
                var oa = c.GetProperty("out").GetProperty("a");
                var ob = c.GetProperty("out").GetProperty("b");
                Check(a, oa, "a");
                Check(b, ob, "b");
            }
            static void Check(ShipSim s, JsonElement e, string tag)
            {
                Near(D(e[0]), s.X, Tol, tag + " x");
                Near(D(e[1]), s.Y, Tol, tag + " y");
                Near(D(e[2]), s.Z, Tol, tag + " z");
                Near(D(e[3]), s.RotY, Tol, tag + " rot");
                Near(D(e[4]), s.Speed, Tol, tag + " speed");
                Near(D(e[5]), s.Hp, Tol, tag + " hp");
            }
        }

        [Test]
        public void DeckCarryMatchesServerCarry()
        {
            foreach (var c in V("carry").EnumerateArray())
            {
                var pa = c.GetProperty("prev").GetProperty("blue");
                var pb = c.GetProperty("prev").GetProperty("red");
                var na = c.GetProperty("now").GetProperty("blue");
                var nb = c.GetProperty("now").GetProperty("red");
                var ships = new List<ShipSim>
                {
                    new ShipSim { Team = "blue", Cls = NavalShips.Get(S(c, "ca")), X = D(na[0]), Y = D(na[1]), Z = D(na[2]), RotY = D(na[3]) },
                    new ShipSim { Team = "red", Cls = NavalShips.Get(S(c, "cb")), X = D(nb[0]), Y = D(nb[1]), Z = D(nb[2]), RotY = D(nb[3]) },
                };
                var prev = new ShipPose?[]
                {
                    new ShipPose(N(pa, "x"), N(pa, "y"), N(pa, "z"), N(pa, "rotY")),
                    new ShipPose(N(pb, "x"), N(pb, "y"), N(pb, "z"), N(pb, "rotY")),
                };
                var outs = c.GetProperty("out").EnumerateArray().ToList();
                int i = 0;
                foreach (var pl in c.GetProperty("players").EnumerateArray())
                {
                    var p = new V3(D(pl[0]), D(pl[1]), D(pl[2]));
                    double rot = D(pl[3]);
                    var r = NavalDeck.CarryOnDeck(ships, prev, p, rot);
                    var o = outs[i++];
                    if (r.HasValue)
                    {
                        NearV(new V3(D(o[0]), D(o[1]), D(o[2])), r.Value.pos, Tol, "carry pos");
                        Near(D(o[3]), r.Value.rotY, Tol, "carry rot");
                    }
                    else
                    {
                        NearV(p, new V3(D(o[0]), D(o[1]), D(o[2])), 0, "người không trên tàu giữ nguyên");
                    }
                }
            }
        }

        [Test]
        public void DeckLookupsMatchServer()
        {
            foreach (var c in V("deckOf").EnumerateArray())
            {
                var ships = new List<ShipSim>
                {
                    SimOf("blue", S(c, "ca"), c.GetProperty("pose")),
                    SimOf("red", S(c, "cb"), c.GetProperty("bpose")),
                };
                var p = P(c.GetProperty("p"));
                var deck = c.GetProperty("deck");
                var d = NavalDeck.DeckOf(ships, p);
                if (deck.ValueKind == JsonValueKind.Null) Assert.That(d.HasValue, Is.False, "không có boong");
                else
                {
                    Assert.That(d.HasValue, Is.True, "phải có boong");
                    Assert.That(ships[d.Value.ship].Team, Is.EqualTo(S(deck, "ship")));
                    NearV(P(deck.GetProperty("local")), d.Value.local, Tol, "local");
                }
                var cor = c.GetProperty("correct");
                var rs = NavalDeck.CorrectOf(ships, p);
                NearV(new V3(N(cor, "x"), N(cor, "y"), N(cor, "z")), rs.Pos, Tol, "correct pos");
                var cd = cor.GetProperty("deck");
                if (cd.ValueKind == JsonValueKind.Null) Assert.That(rs.DeckShip, Is.EqualTo(-1));
                else
                {
                    Assert.That(ships[rs.DeckShip].Team, Is.EqualTo(S(cd, "ship")));
                    NearV(new V3(D(cd.GetProperty("x")), D(cd.GetProperty("y")), D(cd.GetProperty("z"))), rs.Local, Tol, "correct local");
                }
                Near(N(c, "speed"), NavalDeck.CarrySpeed(ships, p), Tol, "carrySpeed");
            }
        }

        [Test]
        public void DeckMoveMatchesServer()
        {
            foreach (var c in V("deckMove").EnumerateArray())
            {
                var s = SimOf("blue", S(c, "ca"), c.GetProperty("pose"));
                s.Sunk = c.GetProperty("sunk").GetBoolean();
                var local = P(c.GetProperty("local"));
                var world = NavalDeck.DeckMove(s, local);
                Assert.That(world.HasValue, Is.EqualTo(c.GetProperty("changed").GetBoolean()), "có đổi không");
                if (world.HasValue) NearV(P(c.GetProperty("world")), world.Value, Tol, "deckMove");
            }
        }

        [Test]
        public void SubmarineDiveAndAirMatchServer()
        {
            foreach (var c in V("dive").EnumerateArray())
            {
                var s = SimOf("blue", "submarine", c.GetProperty("pose"), D(c.GetProperty("speed")));
                s.Dive = c.GetProperty("dive0").GetBoolean();
                s.Depth = N(c, "depth");
                s.Y = N(c, "y0");
                s.AirReal = N(c, "airReal");
                s.AirShown = N(c, "airShown");
                s.SetFire("engine", 40); // generator đặt lửa động cơ 40 trước nhịp
                bool sweep = NavalSim.DiveStep(s, Sea, Dt);
                var o = c.GetProperty("out");
                Near(N(o, "y"), s.Y, Tol, "y");
                Near(N(o, "airReal"), s.AirReal, Tol, "airReal");
                Near(N(o, "airShown"), s.AirShown, Tol, "airShown");
                Assert.That(s.Dive, Is.EqualTo(o.GetProperty("dive").GetBoolean()), "dive");
                Assert.That(sweep, Is.EqualTo(o.GetProperty("sweep").GetBoolean()), "cuốn người xuống nước");
                Assert.That(s.FireOrder.ToArray(), Is.EqualTo(o.GetProperty("fires").EnumerateArray().Select(x => x.GetString()).ToArray()), "lửa còn lại");
            }
        }

        [Test]
        public void BurnMatchesServerTick()
        {
            foreach (var c in V("burn").EnumerateArray())
            {
                var cls = NavalShips.Get(S(c, "cls"));
                var s = new ShipSim { Team = "blue", Cls = cls, Hp = N(c, "hp"), BurnAcc = N(c, "burnAcc") };
                foreach (var fr in c.GetProperty("before").GetProperty("fires").EnumerateArray()) s.SetFire(fr[0].GetString(), D(fr[1]));
                foreach (var pr in c.GetProperty("before").GetProperty("parts").EnumerateArray()) s.PartsHp[pr[0].GetString()] = D(pr[1]);
                var draws = new Draws(Doubles(c.GetProperty("rnd")));
                bool sank = NavalSim.BurnStep(s, N(c, "dt"), draws.Func);
                var o = c.GetProperty("out");
                Assert.That(draws.Used, Is.EqualTo(c.GetProperty("draws").GetInt32()), "số lần RNG");
                Near(N(o, "hp"), s.Hp, Tol, "hp");
                Near(N(o, "burnAcc"), s.BurnAcc, Tol, "burnAcc");
                Assert.That(sank, Is.EqualTo(o.GetProperty("sankCalled").GetBoolean()), "gọi chìm");
                foreach (var pr in o.GetProperty("partHp").EnumerateArray()) Near(D(pr[1]), s.PartHp(pr[0].GetString()), Tol, "partHp " + pr[0]);
                foreach (var fr in o.GetProperty("fireOf").EnumerateArray()) Near(D(fr[1]), s.FireOf(fr[0].GetString()), Tol, "fire " + fr[0]);
            }
        }

        [Test]
        public void ShellStepMatchesServer()
        {
            int hits = 0;
            foreach (var c in V("shells").EnumerateArray())
            {
                var cls = NavalShips.Get(S(c, "cls"));
                var sp = c.GetProperty("ship");
                var target = new ShipSim { Team = "red", Cls = cls, X = D(sp[0]), Y = D(sp[1]), Z = D(sp[2]), RotY = D(sp[3]), Hp = cls.Hp };
                var sh = c.GetProperty("shell");
                string weapon = S(sh, "weapon");
                var shell = new NavalSim.Shell
                {
                    Pos = P(sh.GetProperty("pos")), V = P(sh.GetProperty("v")), Life = N(sh, "life"), Age = N(sh, "age"),
                    Owner = "o1", Team = "blue", From = "blue", Weapon = weapon,
                };
                var draws = new Draws(Doubles(c.GetProperty("rnd")));
                var res = NavalSim.ShellStep(shell, new List<ShipSim> { target }, Sea, Dt);
                var imp = c.GetProperty("impact");
                if (res.Outcome == NavalSim.ShellOutcome.Ship)
                {
                    hits++;
                    // Trúng tàu: server gọi hitShip với sát thương, cháy, nổ của vũ khí (scale 1).
                    var w = NavalWeapons.Of(weapon);
                    NavalSim.Hit(target, res.Part, w.Damage, weapon, w.Fire, draws.Func, true, res.At);
                    Assert.That(draws.Used, Is.EqualTo(c.GetProperty("draws").GetInt32()), "RNG tàu trúng");
                    Near(N(c, "hp"), target.Hp, Tol, "hp sau khi trúng");
                    Assert.That(imp.ValueKind, Is.Not.EqualTo(JsonValueKind.Null), "phải có điểm trúng");
                    Near(D(imp[1]), res.At.X, Tol, "điểm trúng x");
                    Near(D(imp[3]), res.At.Z, Tol, "điểm trúng z");
                    Assert.That(c.GetProperty("flying").ValueKind, Is.EqualTo(JsonValueKind.Null));
                }
                else if (res.Outcome == NavalSim.ShellOutcome.Water)
                {
                    Assert.That(c.GetProperty("flying").ValueKind, Is.EqualTo(JsonValueKind.Null), "rơi thì không bay tiếp");
                    Assert.That(imp.ValueKind, Is.Not.EqualTo(JsonValueKind.Null), "phải có điểm rơi");
                    Near(D(imp[1]), res.At.X, Tol, "điểm rơi x");
                    Near(D(imp[3]), res.At.Z, Tol, "điểm rơi z");
                    Near(N(c, "hp"), target.Hp, Tol, "tàu không bị trúng");
                }
                else
                {
                    var fl = c.GetProperty("flying");
                    Assert.That(fl.ValueKind, Is.Not.EqualTo(JsonValueKind.Null), "phải còn bay");
                    NearV(P(fl.GetProperty("pos")), res.Next.Pos, Tol, "pos");
                    NearV(P(fl.GetProperty("v")), res.Next.V, Tol, "v");
                    Near(N(fl, "life"), res.Next.Life, Tol, "life");
                }
            }
            Assert.That(hits, Is.GreaterThan(5), "vector phải có nhiều đạn trúng");
        }

        [Test]
        public void FlakStepMatchesServer()
        {
            foreach (var c in V("flak").EnumerateArray())
            {
                var cls = NavalShips.Get(S(c, "cls"));
                var sp = c.GetProperty("ship");
                var target = new ShipSim { Team = "red", Cls = cls, X = D(sp[0]), Y = D(sp[1]), Z = D(sp[2]), RotY = D(sp[3]), Hp = cls.Hp };
                var fe = c.GetProperty("flak");
                bool jet = fe.GetProperty("jet").GetBoolean();
                var flak = new NavalSim.Flak { Pos = P(fe.GetProperty("pos")), V = P(fe.GetProperty("v")), Life = N(fe, "life"), Owner = "b1", Team = "blue", From = "blue", Jet = jet };
                var air = new List<NavalSim.AirTarget>();
                foreach (var u in c.GetProperty("units").EnumerateArray())
                    air.Add(new NavalSim.AirTarget { Id = S(u, "id"), Team = S(u, "team"), Kind = S(u, "kind"), Pos = new V3(N(u, "x"), N(u, "y"), N(u, "z")), Hp = N(u, "hp0") });
                var people = c.GetProperty("people").EnumerateArray().Select(p => new DeckPlayer
                {
                    Id = S(p, "id"), Team = S(p, "team"), X = N(p, "x"), Y = N(p, "y"), Z = N(p, "z"), Crouching = p.GetProperty("crouching").GetBoolean(),
                }).ToList();
                var draws = new Draws(Doubles(c.GetProperty("rnd")));
                var ships = new List<ShipSim> { target };
                var res = NavalSim.FlakStep(flak, Dt, air, people, ships, draws.Func);
                var o = c.GetProperty("out");
                string outcome = S(c, "outcome");
                // TS (tickFlak) xoá đạn khi chạm thân tàu dù có trầy hay không; vector ghi "gone" khi máu tàu không đổi.
                string got = res.Outcome == NavalSim.FlakOutcome.Ship && res.Damage == 0 ? "gone" : res.Outcome.ToString().ToLowerInvariant();
                Assert.That(got, Is.EqualTo(outcome), "kết quả đạn phòng không");
                if (res.Outcome == NavalSim.FlakOutcome.Ship && res.Damage > 0)
                {
                    // Trầy xước: server gọi hitShip với SMALL_ARMS_SHIP, vũ khí và xác suất cháy của đạn.
                    var wpn = jet ? NavalWeapons.Of("jetGun") : NavalWeapons.Of("aa");
                    NavalSim.Hit(target, res.Part, res.Damage, wpn.Id, wpn.Fire, draws.Func, true, res.To);
                }
                Assert.That(draws.Used, Is.EqualTo(c.GetProperty("draws").GetInt32()), "số lần RNG");
                Near(N(o, "hp"), target.Hp, Tol, "hp tàu");
                var unitHp = o.GetProperty("unitHp").EnumerateArray().ToList();
                var alive = o.GetProperty("unitAlive").EnumerateArray().ToList();
                for (int i = 0; i < air.Count; i++)
                {
                    Assert.That(alive[i].GetBoolean(), Is.EqualTo(air[i].Hp > 0), $"unit {i} sống");
                    if (alive[i].GetBoolean()) Near(D(unitHp[i]), air[i].Hp, Tol, $"unit {i} hp");
                }
                if (res.Outcome == NavalSim.FlakOutcome.Player)
                {
                    var dmg = o.GetProperty("damage").EnumerateArray().First();
                    Assert.That(people[res.Index].Id, Is.EqualTo(dmg[0].GetString()));
                    Near(D(dmg[1]), res.Damage, Tol, "sát thương người");
                }
                if (res.Outcome == NavalSim.FlakOutcome.Flying)
                {
                    Assert.That(o.GetProperty("flying").GetInt32(), Is.EqualTo(1));
                    NearV(P(o.GetProperty("pos")), res.Next.Pos, Tol, "pos bay tiếp");
                    NearV(P(o.GetProperty("v")), res.Next.V, Tol, "v bay tiếp");
                }
            }
        }

        [Test]
        public void DepthChargeMatchesServer()
        {
            foreach (var c in V("charges").EnumerateArray())
            {
                var cls = NavalShips.Get(S(c, "cls"));
                var sp = c.GetProperty("ship");
                var s = new ShipSim { Team = "red", Cls = cls, X = D(sp[0]), Y = D(sp[1]), Z = D(sp[2]), RotY = D(sp[3]), Hp = D(sp[4]) };
                var ch = c.GetProperty("charge");
                // Server trừ y của bom trước khi nổ (tickCharges: c.y -= 6·dt).
                double cy = D(ch[1]) - 6 * Dt;
                var draws = new Draws(Doubles(c.GetProperty("rnd")));
                foreach (var h in NavalSim.DepthBlast(D(ch[0]), cy, D(ch[2]), "blue", new List<ShipSim> { s }))
                    NavalSim.Hit(s, h.part, h.dmg, "depth", 0, draws.Func, true, new V3(D(ch[0]), 0, D(ch[2])));
                Assert.That(draws.Used, Is.EqualTo(c.GetProperty("draws").GetInt32()), "số lần RNG");
                Near(N(c, "hp"), s.Hp, Tol, "hp sau bom chìm");
            }
        }

        [Test]
        public void UnitHitShipMatchesServer()
        {
            foreach (var c in V("unitHit").EnumerateArray())
            {
                var s = SimOf("red", S(c, "cls"), c.GetProperty("pose"));
                var u = c.GetProperty("unit");
                var pos = new V3(N(u, "x"), N(u, "y"), N(u, "z"));
                var hit = NavalSim.UnitShipHit(S(u, "kind"), "blue", pos, new List<ShipSim> { s });
                var team = hit.HasValue ? s.Team : null;
                Assert.That(team, Is.EqualTo(c.GetProperty("hitTeam").ValueKind == JsonValueKind.Null ? null : c.GetProperty("hitTeam").GetString()));
                if (hit.HasValue) Assert.That(hit.Value.part, Is.EqualTo(S(c, "part")));
                Near(N(c, "ground"), Sea.HeightAt(pos.X, pos.Z), Tol, "ground");
            }
        }

        [Test]
        public void ConstantsMatchTypeScript()
        {
            var k = V("constants");
            Near(N(k, "AA_VS_MISSILE"), NavalConst.AaVsMissile, Tol, "AA_VS_MISSILE");
            Near(N(k, "AA_MISSILE_LUCKY"), NavalConst.AaMissileLucky, Tol, "AA_MISSILE_LUCKY");
            Near(N(k, "SMALL_ARMS_SHIP"), NavalConst.SmallArmsShip, Tol, "SMALL_ARMS_SHIP");
            Near(N(k, "SONAR"), NavalConst.Sonar, Tol, "SONAR");
            Near(N(k, "TORPEDO_DEPTH"), NavalConst.TorpedoDepth, Tol, "TORPEDO_DEPTH");
            var f = k.GetProperty("FIRE");
            Near(N(f, "grow"), NavalConst.FireGrow, Tol, "FIRE.grow");
            Near(N(f, "burn"), NavalConst.FireBurn, Tol, "FIRE.burn");
            Near(N(f, "partBurn"), NavalConst.FirePartBurn, Tol, "FIRE.partBurn");
            Near(N(f, "spread"), NavalConst.FireSpread, Tol, "FIRE.spread");
            Near(N(f, "max"), NavalConst.FireMax, Tol, "FIRE.max");
            var sub = k.GetProperty("SUB");
            Near(N(sub, "depth"), NavalConst.SubDepth, Tol, "SUB.depth");
            Near(N(sub, "shallow"), NavalConst.SubShallow, Tol, "SUB.shallow");
            Near(N(sub, "rate"), NavalConst.SubRate, Tol, "SUB.rate");
            Near(N(sub, "air"), NavalConst.SubAir, Tol, "SUB.air");
            Near(N(sub, "recharge"), NavalConst.SubRecharge, Tol, "SUB.recharge");
        }

        // ================================================================== 2. kịch bản

        private static ShipMotion Cruise(ShipClass cls, double throttle, double seconds, double rudder = 0)
        {
            var m = new ShipMotion(new ShipPose(-800, 0, -800, 0), 0);
            int n = (int)Math.Round(seconds / Dt);
            for (int t = 0; t < n; t++) m = NavalMotion.ShipStep(cls, m, throttle, rudder, Dt);
            return m;
        }

        [Test]
        public void TopSpeedIsCappedAtClassSpeedAndReverseSpeed()
        {
            foreach (var cls in new[] { NavalShips.Get("battleship"), NavalShips.Get("destroyer"), NavalShips.Get("submarine") })
            {
                var m = new ShipMotion(new ShipPose(-800, 0, -800, 0), 0);
                double top = double.MinValue;
                for (int t = 0; t < 60 * 30; t++)
                {
                    m = NavalMotion.ShipStep(cls, m, 1, 0, Dt);
                    top = Math.Max(top, m.Speed);
                }
                Assert.That(top, Is.LessThanOrEqualTo(cls.Speed + 1e-9), cls.Id + " vượt tốc độ tối đa");
                Assert.That(m.Speed, Is.EqualTo(cls.Speed).Within(1e-6), cls.Id + " không đạt tốc độ tối đa sau 60 s");

                var r = new ShipMotion(new ShipPose(-800, 0, -800, 0), 0);
                double back = 0;
                for (int t = 0; t < 60 * 30; t++)
                {
                    r = NavalMotion.ShipStep(cls, r, -1, 0, Dt);
                    back = Math.Min(back, r.Speed);
                }
                Assert.That(back, Is.GreaterThanOrEqualTo(-cls.Reverse - 1e-9), cls.Id + " lùi quá nhanh");
                Assert.That(r.Speed, Is.EqualTo(-cls.Reverse).Within(1e-6), cls.Id + " không đạt tốc độ lùi tối đa");
            }
        }

        [Test]
        public void TurningRadiusIsSpeedOverTurnRate()
        {
            // Đủ trớn (grip = 1): quay với tốc độ góc đúng `turn`, bán kính v/turn (battleship: 14,5 / 0,05 = 290 m).
            var cls = NavalShips.Get("battleship");
            var m = Cruise(cls, 1, 60);
            Assert.That(m.Speed, Is.EqualTo(cls.Speed).Within(1e-6));
            double x0 = m.Pose.X, z0 = m.Pose.Z;
            double maxDist = 0;
            // Quay một vòng tròn đầy: đo tốc độ góc và đường kính.
            double turned = 0;
            int ticks = 0;
            while (turned < 2 * Math.PI && ticks < 60 * 30 * 2)
            {
                double before = m.Pose.RotY;
                m = NavalMotion.ShipStep(cls, m, 1, 1, Dt);
                turned += Math.Abs(NavalGeometry.Wrap(m.Pose.RotY - before));
                double dx = m.Pose.X - x0, dz = m.Pose.Z - z0;
                maxDist = Math.Max(maxDist, Math.Sqrt(dx * dx + dz * dz));
                ticks++;
            }
            double omega = turned / (ticks * Dt);
            Assert.That(omega, Is.EqualTo(cls.Turn).Within(0.002), "tốc độ quay");
            double radius = cls.Speed / cls.Turn;
            // Đường kính vòng quay ≈ 2R (đo được chỗ xa nhất từ điểm bắt đầu quay).
            Assert.That(maxDist, Is.EqualTo(2 * radius).Within(2 * radius * 0.03), "đường kính vòng quay");
        }

        [Test]
        public void PlayerOnDeckMovesWithTheShip()
        {
            var cls = NavalShips.Get("cruiser");
            var pose = new ShipPose(100, 0, -50, 0.4);
            var ship = new ShipSim { Team = "blue", Cls = cls, X = pose.X, Y = 0, Z = pose.Z, RotY = pose.RotY, Speed = 9 };
            var local = new V3(3, cls.Deck, 10);
            var feet = NavalGeometry.ShipToWorld(pose, local.X, local.Y, local.Z);
            var prev = new ShipPose?[] { pose };
            var ships = new List<ShipSim> { ship };
            var before = NavalGeometry.ShipToWorld(pose, local.X, local.Y, local.Z);
            // Tàu đi một nhịp thật (shipStep), người đứng yên trên boong.
            var next = NavalMotion.ShipStep(cls, new ShipMotion(pose, ship.Speed), 1, 0.5, Dt);
            ship.X = next.Pose.X; ship.Y = next.Pose.Y; ship.Z = next.Pose.Z; ship.RotY = next.Pose.RotY; ship.Speed = next.Speed;
            var carried = NavalDeck.CarryOnDeck(ships, prev, feet, 0);
            Assert.That(carried.HasValue, Is.True, "người phải được mang theo");
            // Vị trí mới = chỗ cũ của người trong toạ độ riêng của tàu, đặt lên khung mới.
            var expect = NavalGeometry.ShipToWorld(next.Pose, local.X, local.Y, local.Z);
            NearV(expect, carried.Value.pos, Tol, "vị trí người");
            Assert.That(carried.Value.rotY, Is.EqualTo(next.Pose.RotY - pose.RotY).Within(Tol), "người quay theo tàu");
            // Người đứng cùng chỗ trên boong nên dời đúng bằng dời của chỗ đó (không trượt khỏi boong).
            var dl = NavalGeometry.WorldToShip(next.Pose, carried.Value.pos.X, carried.Value.pos.Y, carried.Value.pos.Z);
            NearV(local, dl, Tol, "toạ độ riêng không đổi");
            Assert.That(before.Y, Is.EqualTo(feet.Y));
        }

        [Test]
        public void FloodingSinksAfterFireDrainsHullHp()
        {
            // Lửa cháy hết cỡ (100) ở một bộ phận: đốt máu thân tàu 3,4 máu/giây (FIRE.burn). Tàu chìm khi phần máu bị
            // đốt tích luỹ tới mức máu hiện có; không lan (rnd luôn 1 nên không lan sang bộ phận khác).
            var cls = NavalShips.Get("destroyer");
            var s = new ShipSim { Team = "red", Cls = cls, Hp = 50 };
            s.SetFire("engine", 100);
            var never = new Draws(Enumerable.Repeat(1.0, 100000));
            double t = 0;
            bool sank = false;
            while (!sank && t < 60)
            {
                sank = NavalSim.BurnStep(s, Dt, never.Func);
                t += Dt;
            }
            Assert.That(sank, Is.True, "tàu phải chìm vì cháy");
            // 50 máu / 3,4 máu·s⁻¹ ≈ 14,7 s; chìm đúng nhịp khi tổng đã đốt đủ.
            Assert.That(t, Is.InRange(14.0, 15.5), "thời điểm chìm");
            Assert.That(s.Hp, Is.EqualTo(0));
        }

        [Test]
        public void SunkShipStaysSunkAndDoesNotTakeHits()
        {
            var cls = NavalShips.Get("battleship");
            var s = new ShipSim { Team = "red", Cls = cls, Hp = 10, Sunk = false };
            var draws = new Draws(new[] { 0.5, 0.5, 0.5 });
            var r = NavalSim.Hit(s, "mid", 5000, "bbGun", 0.3, draws.Func, true, new V3(0, 3, 0));
            Assert.That(r.Sunk, Is.True);
            Assert.That(s.Hp, Is.EqualTo(0));
            s.Sunk = true;
            var before = s.Hp;
            NavalSim.Hit(s, "mid", 5000, "bbGun", 0.3, draws.Func, true, new V3(0, 3, 0));
            Assert.That(s.Hp, Is.EqualTo(before), "tàu đã chìm không mất thêm máu");
        }
    }
}
