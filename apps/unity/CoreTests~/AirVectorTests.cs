// Đối chiếu Core/Air với vector do scripts/unity/vectors/air.ts sinh từ packages/content (aircraft.ts, streaks.ts)
// và server (apps/server/src/battle/air.ts, streaks.ts) trong Vectors/air.json. Giữ nguyên AirTests.cs (37 ca tính tay).
// Phần không cắt được (Heli.tsx, AirDefense.tsx, HeliHud.tsx, heliPilot.ts) kiểm tay ở cuối tệp, ghi dòng TS.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Tests;
using TenTides.Core.Vehicles;

namespace TenTides.Core.Air.Tests
{
    public class AirVectorTests
    {
        private const double Tol = 1e-9;
        private const double Dt = 1.0 / 30.0;

        private static readonly Lazy<JsonElement> Vec = new Lazy<JsonElement>(() => Vectors.Load("air.json"));
        private static JsonElement V(string name) => Vec.Value.GetProperty(name);

        private static double Num(JsonElement e, string k) => e.GetProperty(k).GetDouble();
        private static double? OptNum(JsonElement e, string k) => e.TryGetProperty(k, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : (double?)null;
        private static int Int(JsonElement e, string k) => e.GetProperty(k).GetInt32();
        private static bool Bool(JsonElement e, string k) => e.GetProperty(k).GetBoolean();
        private static string Str(JsonElement e, string k) => e.GetProperty(k).GetString();
        private static double[] Arr(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();
        private static V3 Pt(JsonElement e) => new V3(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());
        private static V3 PtObj(JsonElement e) => new V3(Num(e, "x"), Num(e, "y"), Num(e, "z"));

        private static HeliPose PoseOf(JsonElement e) =>
            new HeliPose(Num(e, "x"), Num(e, "y"), Num(e, "z"), Num(e, "rotY"), Num(e, "tilt"), Num(e, "roll"));

        private static readonly ITerrain Frontier = WarMaps.TerrainOf("frontier");
        private static readonly ITerrain SeaTerrain = new WarTerrain((x, z) => -2.5 + 0.05 * x);

        private static List<BattleBox> ParseBoxes() =>
            V("boxes").EnumerateArray().Select(e => new BattleBox
            {
                X = Num(e, "x"),
                Y = Num(e, "y"),
                Z = Num(e, "z"),
                W = Num(e, "w"),
                H = Num(e, "h"),
                D = Num(e, "d"),
                Rot = Num(e, "rot"),
                Pitch = Num(e, "pitch"),
                Mat = (BoxMat)Enum.Parse(typeof(BoxMat), Str(e, "mat"), true),
                Solid = Bool(e, "solid"),
                Part = (BoxPart)Enum.Parse(typeof(BoxPart), Str(e, "part"), true),
                Deck = Bool(e, "deck"),
            }).ToList();

        private static VehicleMap MapFor(string kind)
        {
            switch (kind)
            {
                case "land": return new VehicleMap(Frontier, Boxes.BuildIndex(new List<BattleBox>()), 240);
                case "landBoxes":
                case "landTrees":
                    return new VehicleMap(Frontier, Boxes.BuildIndex(ParseBoxes()), 240);
                case "sea": return new VehicleMap(SeaTerrain, Boxes.BuildIndex(new List<BattleBox>()), 240);
                default: throw new InvalidOperationException("Loại bản đồ lạ: " + kind);
            }
        }

        // ================================================================== 1. hằng số AirSpec

        [Test]
        public void VectorConstantsMatchAirSpec()
        {
            var c = V("constants");
            var h = c.GetProperty("heli");
            Assert.AreEqual(Num(h, "hp"), HeliSpec.Hp, Tol);
            double[] half = Arr(h.GetProperty("half"));
            Assert.AreEqual(half.Length, HeliSpec.Half.Length);
            for (int i = 0; i < half.Length; i++) Assert.AreEqual(half[i], HeliSpec.Half[i], Tol);
            Assert.AreEqual(Num(h, "enter"), HeliSpec.Enter, Tol);
            Assert.AreEqual(Num(h, "bulletFactor"), HeliSpec.BulletFactor, Tol);
            Assert.AreEqual(Num(h, "blastFactor"), HeliSpec.BlastFactor, Tol);
            Assert.AreEqual(Num(h, "maxSpeed"), HeliSpec.MaxSpeed, Tol);
            Assert.AreEqual(Num(h, "climb"), HeliSpec.Climb, Tol);
            Assert.AreEqual(Num(h, "sink"), HeliSpec.Sink, Tol);
            Assert.AreEqual(Num(h, "vAccel"), HeliSpec.VAccel, Tol);
            Assert.AreEqual(Num(h, "tiltMax"), HeliSpec.TiltMax, Tol);
            Assert.AreEqual(Num(h, "rollMax"), HeliSpec.RollMax, Tol);
            Assert.AreEqual(Num(h, "tiltRate"), HeliSpec.TiltRate, Tol);
            Assert.AreEqual(Num(h, "thrust"), HeliSpec.Thrust, Tol);
            Assert.AreEqual(Num(h, "yawRate"), HeliSpec.YawRate, Tol);
            Assert.AreEqual(Num(h, "ceiling"), HeliSpec.Ceiling, Tol);
            Assert.AreEqual(Num(h, "rotor"), HeliSpec.Rotor, Tol);
            Assert.AreEqual(Num(h, "rotorLow"), HeliSpec.RotorLow, Tol);
            Assert.AreEqual(Num(h, "rotorHigh"), HeliSpec.RotorHigh, Tol);
            Assert.AreEqual(Num(h, "bodyHw"), HeliSpec.BodyHw, Tol);
            Assert.AreEqual(Num(h, "bodyHl"), HeliSpec.BodyHl, Tol);
            Assert.AreEqual(Num(h, "bodyTop"), HeliSpec.BodyTop, Tol);
            Assert.AreEqual(Num(h, "groundEffect"), HeliSpec.GroundEffect, Tol);
            Assert.AreEqual(Num(h, "safeSink"), HeliSpec.SafeSink, Tol);
            Assert.AreEqual(Num(h, "crashSpeed"), HeliSpec.CrashSpeed, Tol);
            Assert.AreEqual(Int(h, "rockets"), HeliSpec.Rockets);
            Assert.AreEqual(Num(h, "rocketGap"), HeliSpec.RocketGap, Tol);
            Assert.AreEqual(Int(h, "flares"), HeliSpec.Flares);
            Assert.AreEqual(Num(h, "flareCooldown"), HeliSpec.FlareCooldown, Tol);
            Assert.AreEqual(Num(h, "safeRadius"), HeliSpec.SafeRadius, Tol);
            Assert.AreEqual(Num(h, "rearmRadius"), HeliSpec.RearmRadius, Tol);
            Assert.AreEqual(Num(h, "rearmEvery"), HeliSpec.RearmEvery, Tol);
            Assert.AreEqual(Num(h, "drown"), HeliSpec.Drown, Tol);

            var hy = c.GetProperty("hydra");
            Assert.AreEqual(Num(hy, "velocity"), HydraSpec.Velocity, Tol);
            Assert.AreEqual(Num(hy, "hipSpread"), HydraSpec.HipSpread, Tol);
            Assert.AreEqual(Num(hy, "range"), HydraSpec.Range, Tol);
            Assert.AreEqual(Num(hy, "explosiveRadius"), HydraSpec.ExplosiveRadius, Tol);
            Assert.AreEqual(Num(hy, "explosiveDamage"), HydraSpec.ExplosiveDamage, Tol);
            Assert.AreEqual(Num(hy, "explosiveArmor"), HydraSpec.ExplosiveArmor, Tol);
            Assert.AreEqual(Num(hy, "boostVmax"), HydraSpec.BoostVmax, Tol);
            Assert.AreEqual(Num(hy, "boostAccel"), HydraSpec.BoostAccel, Tol);
            Assert.AreEqual(Str(hy, "id"), HydraSpec.Id);

            JsonElement[] pods = c.GetProperty("pods").EnumerateArray().ToArray();
            Assert.AreEqual(pods.Length, HeliPods.Pods.Length);
            for (int i = 0; i < pods.Length; i++)
            {
                double[] p = Arr(pods[i]);
                for (int j = 0; j < 3; j++) Assert.AreEqual(p[j], HeliPods.Pods[i][j], Tol);
            }
            Assert.AreEqual(Num(c, "droop"), HeliPods.Droop, Tol);

            var rc = c.GetProperty("rocketCone");
            Assert.AreEqual(Num(rc, "yaw"), RocketCone.Yaw, Tol);
            Assert.AreEqual(Num(rc, "up"), RocketCone.Up, Tol);
            Assert.AreEqual(Num(rc, "down"), RocketCone.Down, Tol);

            var dr = c.GetProperty("door");
            Assert.AreEqual(Num(dr, "arc"), DoorSpec.Arc, Tol);
            Assert.AreEqual(Num(dr, "pitchUp"), DoorSpec.PitchUp, Tol);
            Assert.AreEqual(Num(dr, "pitchDown"), DoorSpec.PitchDown, Tol);

            var ig = c.GetProperty("iglaLock");
            Assert.AreEqual(Num(ig, "time"), IglaLock.Time, Tol);
            Assert.AreEqual(Num(ig, "range"), IglaLock.Range, Tol);
            Assert.AreEqual(Num(ig, "cone"), IglaLock.Cone, Tol);
            Assert.AreEqual(Num(ig, "gap"), IglaLock.Gap, Tol);
            Assert.AreEqual(Num(ig, "minAlt"), IglaLock.MinAlt, Tol);
            Assert.AreEqual(Num(ig, "slack"), IglaLock.Slack, Tol);

            var ms = c.GetProperty("missile");
            Assert.AreEqual(Num(ms, "speed"), MissileSpec.Speed, Tol);
            Assert.AreEqual(Num(ms, "vmax"), MissileSpec.Vmax, Tol);
            Assert.AreEqual(Num(ms, "accel"), MissileSpec.Accel, Tol);
            Assert.AreEqual(Num(ms, "turn"), MissileSpec.Turn, Tol);
            Assert.AreEqual(Num(ms, "life"), MissileSpec.Life, Tol);
            Assert.AreEqual(Num(ms, "fuse"), MissileSpec.Fuse, Tol);
            Assert.AreEqual(Num(ms, "arm"), MissileSpec.Arm, Tol);
            Assert.AreEqual(Num(ms, "armor"), MissileSpec.Armor, Tol);
            Assert.AreEqual(Num(ms, "radius"), MissileSpec.Radius, Tol);
            Assert.AreEqual(Num(ms, "damage"), MissileSpec.Damage, Tol);
            Assert.AreEqual(Num(ms, "send"), MissileSpec.Send, Tol);

            var fl = c.GetProperty("flares");
            Assert.AreEqual(Num(fl, "burn"), FlareSpec.Burn, Tol);
            Assert.AreEqual(Num(fl, "range"), FlareSpec.Range, Tol);
            Assert.AreEqual(Num(fl, "chance"), FlareSpec.Chance, Tol);

            var uav = c.GetProperty("uav");
            Assert.AreEqual(Num(uav, "seconds"), UavSpec.Seconds, Tol);
            Assert.AreEqual(Num(uav, "height"), UavSpec.Height, Tol);
            Assert.AreEqual(Num(uav, "orbit"), UavSpec.Orbit, Tol);

            var tow = c.GetProperty("tow");
            Assert.AreEqual(Num(tow, "speed"), TowSpec.Speed, Tol);
            Assert.AreEqual(Num(tow, "turn"), TowSpec.Turn, Tol);
            Assert.AreEqual(Num(tow, "life"), TowSpec.Life, Tol);
            Assert.AreEqual(Num(tow, "lead"), TowSpec.Lead, Tol);
            Assert.AreEqual(Num(tow, "wire"), TowSpec.Wire, Tol);
        }

        // ================================================================== 2. HeliFlight: obb, ground, probe, fits, crashDamage, moveOk

        [Test]
        public void VectorObbOverlap()
        {
            int idx = 0;
            foreach (JsonElement c in V("obb").EnumerateArray())
            {
                bool got = HeliFlight.ObbOverlap(
                    Num(c, "ax"), Num(c, "az"), Num(c, "ar"), Num(c, "ahu"), Num(c, "ahv"),
                    Num(c, "bx"), Num(c, "bz"), Num(c, "br"), Num(c, "bhu"), Num(c, "bhv"));
                Assert.AreEqual(Bool(c, "out"), got, $"obb #{idx++}");
            }
        }

        [Test]
        public void VectorHeliGround()
        {
            var maps = new Dictionary<string, VehicleMap>
            {
                ["land"] = MapFor("land"),
                ["landBoxes"] = MapFor("landBoxes"),
                ["sea"] = MapFor("sea"),
            };
            int idx = 0;
            foreach (JsonElement c in V("ground").EnumerateArray())
            {
                double got = HeliFlight.Ground(maps[Str(c, "map")], Num(c, "x"), Num(c, "z"));
                Assert.AreEqual(Num(c, "out"), got, Tol, $"ground #{idx++}");
            }
        }

        [Test]
        public void VectorHeliProbe()
        {
            var maps = new Dictionary<string, VehicleMap>
            {
                ["land"] = MapFor("land"),
                ["landBoxes"] = MapFor("landBoxes"),
            };
            int idx = 0;
            foreach (JsonElement c in V("probe").EnumerateArray())
            {
                HeliProbe got = HeliFlight.Probe(maps[Str(c, "map")], Num(c, "x"), Num(c, "y"), Num(c, "z"), Num(c, "rotY"));
                Assert.AreEqual(Num(c, "floor"), got.Floor, Tol, $"probe #{idx} floor");
                Assert.AreEqual(Bool(c, "hit"), got.Hit, $"probe #{idx} hit");
                idx++;
            }
        }

        [Test]
        public void VectorHeliFits()
        {
            var land = MapFor("land");
            var landBoxes = MapFor("landBoxes");
            var treeList = V("trees").EnumerateArray().ToArray();
            var trees = treeList.Select(t => (Num(t, "x"), Num(t, "z"))).ToArray();
            var treeDead = treeList.Select(t => Bool(t, "dead")).ToArray();

            int idx = 0;
            foreach (JsonElement c in V("fits").EnumerateArray())
            {
                string mk = Str(c, "map");
                bool got = mk == "landTrees"
                    ? HeliFlight.Fits(landBoxes, Num(c, "x"), Num(c, "z"), Num(c, "rotY"), trees, treeDead)
                    : HeliFlight.Fits(mk == "landBoxes" ? landBoxes : land, Num(c, "x"), Num(c, "z"), Num(c, "rotY"));
                Assert.AreEqual(Bool(c, "out"), got, $"fits #{idx++} ({mk})");
            }
        }

        [Test]
        public void VectorCrashDamage()
        {
            foreach (JsonElement c in V("crashDamage").EnumerateArray())
            {
                double impact = Num(c, "impact");
                Assert.AreEqual(Num(c, "out"), HeliFlight.CrashDamage(impact), Tol, $"impact={impact}");
            }
        }

        [Test]
        public void VectorHeliStepRunsTickByTick()
        {
            var maps = new Dictionary<string, VehicleMap>
            {
                ["land"] = MapFor("land"),
                ["landBoxes"] = MapFor("landBoxes"),
                ["sea"] = MapFor("sea"),
            };
            double maxErr = 0;
            int totalTicks = 0;
            foreach (JsonElement run in V("heliStep").EnumerateArray())
            {
                string name = Str(run, "name");
                VehicleMap map = maps[Str(run, "map")];
                JsonElement st = run.GetProperty("start");
                var pose = PoseOf(st);
                var motion = new HeliMotion(Num(st, "vx"), Num(st, "vy"), Num(st, "vz"));
                JsonElement[] ctl = run.GetProperty("ticks").EnumerateArray().ToArray();
                JsonElement[] outs = run.GetProperty("out").EnumerateArray().ToArray();
                for (int i = 0; i < ctl.Length; i++)
                {
                    double[] u = Arr(ctl[i]);
                    HeliStepResult r = HeliFlight.Step(map, pose, motion, new HeliInput(u[0], u[1], u[2], u[3]), Dt);
                    double[] w = Arr(outs[i]);
                    string where = $"{name} tick {i}";
                    Assert.AreEqual(w[0], r.Pose.X, Tol, where + " x");
                    Assert.AreEqual(w[1], r.Pose.Y, Tol, where + " y");
                    Assert.AreEqual(w[2], r.Pose.Z, Tol, where + " z");
                    Assert.AreEqual(w[3], r.Pose.RotY, Tol, where + " rotY");
                    Assert.AreEqual(w[4], r.Pose.Tilt, Tol, where + " tilt");
                    Assert.AreEqual(w[5], r.Pose.Roll, Tol, where + " roll");
                    Assert.AreEqual(w[6], r.Motion.Vx, Tol, where + " vx");
                    Assert.AreEqual(w[7], r.Motion.Vy, Tol, where + " vy");
                    Assert.AreEqual(w[8], r.Motion.Vz, Tol, where + " vz");
                    Assert.AreEqual(w[9] > 0.5, r.Grounded, where + " grounded");
                    Assert.AreEqual(w[10], r.Impact, Tol, where + " impact");
                    maxErr = Math.Max(maxErr, Math.Abs(w[0] - r.Pose.X));
                    pose = r.Pose;
                    motion = r.Motion;
                    totalTicks++;
                }
            }
            TestContext.WriteLine($"heliStep nhiều chuỗi: {totalTicks} tick, lệch x lớn nhất {maxErr:E2}");
        }

        [Test]
        public void VectorHeliMoveOk()
        {
            VehicleMap map = MapFor("landBoxes");
            int idx = 0;
            foreach (JsonElement c in V("moveOk").EnumerateArray())
            {
                JsonElement to = c.GetProperty("to");
                bool got = HeliFlight.MoveOk(map, PtObj(c.GetProperty("from")), PtObj(to), Num(to, "rotY"), Num(c, "elapsed"));
                Assert.AreEqual(Bool(c, "out"), got, $"moveOk #{idx++}");
            }
        }

        // ================================================================== 3. HeliWeapons & server Air.rocket

        [Test]
        public void VectorRocketLead()
        {
            foreach (JsonElement c in V("rocketLead").EnumerateArray())
            {
                V3 got = HeliWeapons.RocketLead(Pt(c.GetProperty("o")), Pt(c.GetProperty("p")));
                AssertV3(Pt(c.GetProperty("out")), got, "rocketLead");
            }
        }

        [Test]
        public void VectorClampRocketAim()
        {
            foreach (JsonElement c in V("clampRocketAim").EnumerateArray())
            {
                var got = HeliWeapons.ClampRocketAim(Num(c, "rotY"), Num(c, "yaw"), Num(c, "pitch"));
                JsonElement want = c.GetProperty("out");
                Assert.AreEqual(Num(want, "yaw"), got.Yaw, Tol, "yaw");
                Assert.AreEqual(Num(want, "pitch"), got.Pitch, Tol, "pitch");
            }
        }

        [Test]
        public void VectorRocketMuzzleAndAim()
        {
            foreach (JsonElement c in V("rocketMuzzle").EnumerateArray())
            {
                HeliPose pose = PoseOf(c.GetProperty("pose"));
                int k = Int(c, "k");
                var m = HeliWeapons.Muzzle(pose, k);
                AssertV3(Pt(c.GetProperty("mo")), m.O, "muzzle o");
                AssertV3(Pt(c.GetProperty("md")), m.D, "muzzle d");
                var a = HeliWeapons.Aim(pose, k, Num(c, "yaw"), Num(c, "pitch"));
                AssertV3(Pt(c.GetProperty("ao")), a.O, "aim o");
                AssertV3(Pt(c.GetProperty("ad")), a.D, "aim d");
            }
        }

        [Test]
        public void VectorDoorGun()
        {
            foreach (JsonElement c in V("door").EnumerateArray())
            {
                int seat = Int(c, "seat");
                double rotY = Num(c, "rotY"), yaw = Num(c, "yaw"), slack = Num(c, "slack");
                Assert.AreEqual(Num(c, "center"), HeliWeapons.DoorCenter(seat, rotY), Tol);
                Assert.AreEqual(Num(c, "clamp"), HeliWeapons.ClampDoor(seat, rotY, yaw), Tol);
                Assert.AreEqual(Bool(c, "inside"), HeliWeapons.InDoorArc(seat, rotY, yaw, slack));
            }
        }

        [Test]
        public void VectorServerRocketCadenceAndSpread()
        {
            JsonElement sr = V("serverRocket");
            JsonElement st = sr.GetProperty("start");
            var sim = new AirSim(MapFor("land"));
            var v = new AirVehicle("h1")
            {
                Team = "red",
                Driver = "p1",
                X = Num(st, "x"),
                Y = Num(st, "y"),
                Z = Num(st, "z"),
                RotY = Num(st, "rotY"),
                Tilt = Num(st, "tilt"),
                Roll = Num(st, "roll"),
                Rockets = Int(st, "rockets"),
                Flares = HeliSpec.Flares,
            };
            sim.Vehicles.Add(v);
            int idx = 0;
            foreach (JsonElement call in sr.GetProperty("calls").EnumerateArray())
            {
                sim.Events.Clear();
                sim.Fighting = Bool(call, "fighting");
                double[] rands = Arr(call.GetProperty("rand"));
                int ri = 0;
                sim.Rand = () => rands[ri++];
                sim.Rocket(Str(call, "pid"), "h1", v, Num(call, "yaw"), Num(call, "pitch"), Num(call, "now"));
                Assert.AreEqual(rands.Length, ri, $"rocket #{idx} rand count");
                Assert.AreEqual(Int(call, "rocketsAfter"), v.Rockets, $"rocket #{idx} rocketsAfter");
                AssertEventsMatch(call.GetProperty("events"), sim.Events, $"rocket #{idx}");
                idx++;
            }
        }

        // ================================================================== 4. MissileMath

        [Test]
        public void VectorLockHelpers()
        {
            int idx = 0;
            foreach (JsonElement c in V("lock").EnumerateArray())
            {
                LockState prev = null;
                if (c.GetProperty("prev").ValueKind != JsonValueKind.Null)
                {
                    JsonElement p = c.GetProperty("prev");
                    prev = new LockState(Str(p, "vid"), Num(p, "held"), Num(p, "at"));
                }
                LockState got = MissileMath.AdvanceLock(prev, Str(c, "vid"), Num(c, "now"));
                JsonElement want = c.GetProperty("next");
                Assert.AreEqual(Str(want, "vid"), got.Vid, $"lock #{idx} vid");
                Assert.AreEqual(Num(want, "held"), got.Held, Tol, $"lock #{idx} held");
                Assert.AreEqual(Num(want, "at"), got.At, Tol, $"lock #{idx} at");
                Assert.AreEqual(Bool(c, "ready"), MissileMath.LockReady(got, Num(c, "checkAt")), $"lock #{idx} ready");
                idx++;
            }
        }

        [Test]
        public void VectorTurnToward()
        {
            int idx = 0;
            foreach (JsonElement c in V("turnToward").EnumerateArray())
            {
                V3 got = MissileMath.TurnToward(Pt(c.GetProperty("d")), Pt(c.GetProperty("want")), Num(c, "maxAngle"));
                AssertV3(Pt(c.GetProperty("out")), got, $"turnToward #{idx++}");
            }
        }

        [Test]
        public void VectorFlareDecoys()
        {
            foreach (JsonElement c in V("flareDecoys").EnumerateArray())
                Assert.AreEqual(Bool(c, "out"), MissileMath.FlareDecoys(Num(c, "dist"), Num(c, "roll")));
        }

        [Test]
        public void VectorMissileStepRuns()
        {
            int runIdx = 0;
            foreach (JsonElement run in V("missileStep").EnumerateArray())
            {
                JsonElement st = run.GetProperty("start");
                var m = new MissileState
                {
                    X = Num(st, "x"),
                    Y = Num(st, "y"),
                    Z = Num(st, "z"),
                    Dx = Num(st, "dx"),
                    Dy = Num(st, "dy"),
                    Dz = Num(st, "dz"),
                    Speed = Num(st, "speed"),
                    Age = Num(st, "age"),
                    Target = Str(st, "target"),
                };
                int stepIdx = 0;
                foreach (JsonElement s in run.GetProperty("steps").EnumerateArray())
                {
                    JsonElement aimEl = s.GetProperty("aim");
                    bool hasAim = aimEl.ValueKind != JsonValueKind.Null;
                    V3 aim = hasAim ? PtObj(aimEl) : default(V3);
                    double len = MissileMath.Step(m, hasAim, aim, Dt);
                    string where = $"missileRun #{runIdx} step {stepIdx++}";
                    Assert.AreEqual(Num(s, "len"), len, Tol, where + " len");
                    Assert.AreEqual(Num(s, "x"), m.X, Tol, where + " x");
                    Assert.AreEqual(Num(s, "y"), m.Y, Tol, where + " y");
                    Assert.AreEqual(Num(s, "z"), m.Z, Tol, where + " z");
                    Assert.AreEqual(Num(s, "dx"), m.Dx, Tol, where + " dx");
                    Assert.AreEqual(Num(s, "dy"), m.Dy, Tol, where + " dy");
                    Assert.AreEqual(Num(s, "dz"), m.Dz, Tol, where + " dz");
                    Assert.AreEqual(Num(s, "speed"), m.Speed, Tol, where + " speed");
                    Assert.AreEqual(Num(s, "age"), m.Age, Tol, where + " age");
                }
                runIdx++;
            }
        }

        // ================================================================== 5. AirSim (server air.ts)

        [Test]
        public void VectorAirSimScenarios()
        {
            foreach (JsonElement run in V("airSim").EnumerateArray())
            {
                string name = Str(run, "name");
                var sim = new AirSim(MapFor(Str(run, "map"))) { Solo = Bool(run, "solo"), Fighting = true };
                foreach (JsonElement iv in run.GetProperty("initVehicles").EnumerateArray())
                {
                    sim.Vehicles.Add(new AirVehicle(Str(iv, "id"), Num(iv, "hp"))
                    {
                        Team = Str(iv, "team"),
                        Kind = Str(iv, "kind"),
                        Driver = Str(iv, "driver"),
                        X = Num(iv, "x"),
                        Y = Num(iv, "y"),
                        Z = Num(iv, "z"),
                        RotY = Num(iv, "rotY"),
                        Tilt = Num(iv, "tilt"),
                        Roll = Num(iv, "roll"),
                        Rockets = Int(iv, "rockets"),
                        Flares = Int(iv, "flares"),
                        Alert = Int(iv, "alert"),
                        Moving = Bool(iv, "moving"),
                    });
                }
                foreach (JsonElement ip in run.GetProperty("initPlayers").EnumerateArray())
                {
                    JsonElement kit = ip.GetProperty("kit");
                    string activeSlot = Str(kit, "active");
                    string activeItem = kit.TryGetProperty(activeSlot, out var itemEl) ? itemEl.GetString() : "";
                    sim.Players.Add(new AirPlayer(Str(ip, "id"))
                    {
                        Alive = Bool(ip, "alive"),
                        Vehicle = Str(ip, "vehicle"),
                        X = Num(ip, "x"),
                        Y = Num(ip, "y"),
                        Z = Num(ip, "z"),
                        Team = Str(ip, "team"),
                        ActiveItem = activeItem ?? "",
                    });
                }

                JsonElement[] traces = run.GetProperty("trace").EnumerateArray().ToArray();
                int ti = 0;
                foreach (JsonElement cmd in run.GetProperty("cmds").EnumerateArray())
                {
                    string op = Str(cmd, "op");
                    if (op == "arm")
                    {
                        sim.Arm(sim.Vehicle(Str(cmd, "vid")));
                        continue;
                    }
                    if (op == "setPilot") { sim.Vehicle(Str(cmd, "vid")).Driver = Str(cmd, "driver"); continue; }
                    if (op == "setActive") { sim.Player(Str(cmd, "pid")).ActiveItem = Str(cmd, "item"); continue; }
                    if (op == "setPlayerPos")
                    {
                        var pl = sim.Player(Str(cmd, "pid"));
                        pl.X = Num(cmd, "x"); pl.Y = Num(cmd, "y"); pl.Z = Num(cmd, "z");
                        continue;
                    }
                    if (op == "setHeliFlares") { sim.Vehicle(Str(cmd, "vid")).Flares = Int(cmd, "flares"); continue; }
                    if (op == "setHeliAmmo")
                    {
                        var hv = sim.Vehicle(Str(cmd, "vid"));
                        hv.Rockets = Int(cmd, "rockets");
                        hv.Flares = Int(cmd, "flares");
                        continue;
                    }

                    JsonElement tr = traces[ti];
                    double[] rands = Arr(tr.GetProperty("rand"));
                    int ri = 0;
                    sim.Rand = () => rands[ri++];
                    sim.Events.Clear();

                    bool? moveRet = null;
                    if (op == "lock") sim.Lock(Str(cmd, "pid"), Str(cmd, "vid"), Num(cmd, "now"));
                    else if (op == "fireMissile") sim.FireMissile(Str(cmd, "pid"), Pt(cmd.GetProperty("o")), Pt(cmd.GetProperty("dir")), Num(cmd, "now"));
                    else if (op == "flare") sim.Flare(Str(cmd, "pid"), Num(cmd, "now"));
                    else if (op == "move")
                    {
                        JsonElement m = cmd.GetProperty("msg");
                        var msg = new AirMoveMsg
                        {
                            X = Num(m, "x"),
                            Y = Num(m, "y"),
                            Z = Num(m, "z"),
                            RotY = Num(m, "rotY"),
                            Tilt = OptNum(m, "tilt"),
                            Roll = OptNum(m, "roll"),
                            Impact = OptNum(m, "impact"),
                            Moving = Bool(m, "moving"),
                        };
                        moveRet = sim.Move(Str(cmd, "pid"), Str(cmd, "vid"), sim.Vehicle(Str(cmd, "vid")), msg, Num(cmd, "now"));
                    }
                    else if (op == "rocket")
                    {
                        sim.Rocket(Str(cmd, "pid"), Str(cmd, "vid"), sim.Vehicle(Str(cmd, "vid")), Num(cmd, "yaw"), Num(cmd, "pitch"), Num(cmd, "now"));
                    }
                    else if (op == "tick") sim.Tick(Num(cmd, "dt"), Num(cmd, "now"));
                    else throw new InvalidOperationException("op lạ: " + op);

                    string where = $"{name} step {ti} ({op})";
                    Assert.AreEqual(rands.Length, ri, where + " rand count");
                    if (moveRet.HasValue) Assert.AreEqual(Bool(tr, "ret"), moveRet.Value, where + " ret");

                    AssertEventsMatch(tr.GetProperty("events"), sim.Events, where);

                    foreach (JsonElement wv in tr.GetProperty("vehicles").EnumerateArray())
                    {
                        AirVehicle gv = sim.Vehicle(Str(wv, "id"));
                        Assert.IsNotNull(gv, where);
                        Assert.AreEqual(Num(wv, "x"), gv.X, Tol, where + " " + gv.Id + " x");
                        Assert.AreEqual(Num(wv, "y"), gv.Y, Tol, where + " " + gv.Id + " y");
                        Assert.AreEqual(Num(wv, "z"), gv.Z, Tol, where + " " + gv.Id + " z");
                        Assert.AreEqual(Num(wv, "rotY"), gv.RotY, Tol, where + " " + gv.Id + " rotY");
                        Assert.AreEqual(Num(wv, "tilt"), gv.Tilt, Tol, where + " " + gv.Id + " tilt");
                        Assert.AreEqual(Num(wv, "roll"), gv.Roll, Tol, where + " " + gv.Id + " roll");
                        Assert.AreEqual(Num(wv, "hp"), gv.Hp, Tol, where + " " + gv.Id + " hp");
                        Assert.AreEqual(Int(wv, "rockets"), gv.Rockets, where + " " + gv.Id + " rockets");
                        Assert.AreEqual(Int(wv, "flares"), gv.Flares, where + " " + gv.Id + " flares");
                        Assert.AreEqual(Int(wv, "alert"), gv.Alert, where + " " + gv.Id + " alert");
                        Assert.AreEqual(Bool(wv, "moving"), gv.Moving, where + " " + gv.Id + " moving");
                    }

                    Assert.AreEqual(Int(tr, "missiles"), sim.Missiles.Count, where + " missiles");
                    var wantLocks = tr.GetProperty("locks").EnumerateArray().ToArray();
                    Assert.AreEqual(wantLocks.Length, sim.Locks.Count, where + " locks.Count");
                    foreach (JsonElement wl in wantLocks)
                    {
                        string pid = Str(wl, "pid");
                        Assert.IsTrue(sim.Locks.TryGetValue(pid, out var gl), where + " missing lock " + pid);
                        Assert.AreEqual(Str(wl, "vid"), gl.Vid, where + " lock vid");
                        Assert.AreEqual(Num(wl, "held"), gl.Held, Tol, where + " lock held");
                        Assert.AreEqual(Num(wl, "at"), gl.At, Tol, where + " lock at");
                    }
                    var wantBurns = tr.GetProperty("flareBurn").EnumerateArray().ToArray();
                    Assert.AreEqual(wantBurns.Length, sim.FlareBurn.Count, where + " flareBurn.Count");
                    foreach (JsonElement wb in wantBurns)
                    {
                        string vid = Str(wb, "vid");
                        Assert.IsTrue(sim.FlareBurn.TryGetValue(vid, out double gb), where + " missing flareBurn " + vid);
                        Assert.AreEqual(Num(wb, "left"), gb, Tol, where + " flareBurn left");
                    }
                    ti++;
                }
                Assert.AreEqual(traces.Length, ti, name + " trace count");
            }
        }

        // ================================================================== 6. AirStreaks (TOW + UAV)

        [Test]
        public void VectorTowSteer()
        {
            int idx = 0;
            foreach (JsonElement c in V("towSteer").EnumerateArray())
            {
                V3 got = AirStreaks.TowSteer(
                    Pt(c.GetProperty("dir")),
                    Pt(c.GetProperty("pos")),
                    Pt(c.GetProperty("eye")),
                    Pt(c.GetProperty("aim")),
                    Num(c, "maxTurn"));
                AssertV3(Pt(c.GetProperty("out")), got, $"towSteer #{idx++}");
            }
        }

        [Test]
        public void VectorTowWired()
        {
            int idx = 0;
            foreach (JsonElement c in V("towWired").EnumerateArray())
            {
                bool got = AirStreaks.TowWired(
                    Bool(c, "ownerAlive"),
                    Bool(c, "ownerInVehicle"),
                    Str(c, "heldItem"),
                    Num(c, "clock"),
                    Num(c, "wireAt"));
                Assert.AreEqual(Bool(c, "out"), got, $"towWired #{idx++}");
            }
        }

        [Test]
        public void VectorUavCountdown()
        {
            JsonElement u = V("uav");
            var active = new List<string>();
            bool ok1 = AirStreaks.CanCallUav(active, "blue");
            if (ok1) active.Add("blue");
            bool okDup = AirStreaks.CanCallUav(active, "blue");
            bool okRed = AirStreaks.CanCallUav(active, "red");
            Assert.AreEqual(Bool(u, "ok1"), ok1);
            Assert.AreEqual(Bool(u, "okDup"), okDup);
            Assert.AreEqual(Bool(u, "okRed"), okRed);

            double left = UavSpec.Seconds;
            bool alive = true;
            var byStep = u.GetProperty("ticks").EnumerateArray().ToDictionary(e => Int(e, "step"));
            for (int i = 0; i < 610; i++)
            {
                if (alive)
                {
                    left = AirStreaks.UavLeft(left, Dt);
                    if (!AirStreaks.UavAlive(left)) alive = false;
                }
                if (byStep.TryGetValue(i, out var w))
                {
                    Assert.AreEqual(Bool(w, "alive"), alive, $"uav step {i} alive");
                    if (alive)
                    {
                        Assert.AreEqual(Num(w, "left"), left, Tol, $"uav step {i} left");
                        Assert.AreEqual(Num(w, "hpShown"), AirStreaks.UavShown(left), Tol, $"uav step {i} hpShown");
                    }
                }
            }
        }

        // ================================================================== 7. phần không cắt được (client TSX & heliPilot.ts — kiểm tay)

        /// <summary>
        /// Kiểm tay client AirClient đối chiếu TS: HeliHud.tsx 9/55, Heli.tsx 231/503-516/548-553, AirDefense.tsx 44-91.
        /// </summary>
        [Test]
        public void ClientRulesMatchTsHandChecked()
        {
            // HeliHud.tsx 9, 55: mức 0..3 và ngoài khoảng
            Assert.AreEqual("", AirClient.AlertLabel(-1));
            Assert.AreEqual("", AirClient.AlertLabel(0));
            Assert.AreEqual("⚠ ĐANG BỊ NGẮM KHOÁ", AirClient.AlertLabel(1));
            Assert.AreEqual("⚠ ĐÃ BỊ KHOÁ MỤC TIÊU — THẢ PHÁO SÁNG (X)", AirClient.AlertLabel(2));
            Assert.AreEqual("🚀 TÊN LỬA ĐANG BAY TỚI — THẢ PHÁO SÁNG (X)!", AirClient.AlertLabel(3));
            Assert.AreEqual("", AirClient.AlertLabel(4));

            // Heli.tsx 503-516: tự quay về camera khi không bấm A/D, trong khoảng |diff| ∈ (0.02, 2.4), tắt khi giữ Alt.
            var none = new HeliKeys(false, false, false, false, false, false, false, false, false, false);
            // diff = wrap(viewYaw + π - rotY): viewYaw = -π + 0.3, rotY = 0 => diff = 0.3 => yaw = clamp(-0.3 * 2.2, -1, 1) = -0.66
            var autoTurn = AirClient.ControlsFromKeys(none, -Math.PI + 0.3, 0);
            Assert.AreEqual(-0.66, autoTurn.Yaw, Tol);
            // |diff| <= 0.02 không quay; |diff| >= 2.4 (quay lưng hoàn toàn) không tự quay
            Assert.AreEqual(0, AirClient.ControlsFromKeys(none, -Math.PI + 0.015, 0).Yaw, Tol);
            Assert.AreEqual(0, AirClient.ControlsFromKeys(none, -Math.PI + 2.5, 0).Yaw, Tol);
            // W+S hay E+Q ngược nhau triệt tiêu; Shift hoặc Ctrl hạ xuống
            var cancel = AirClient.ControlsFromKeys(new HeliKeys(true, true, true, true, true, true, false, false, true, true), 0, 0);
            Assert.AreEqual(0, cancel.Pitch, Tol);
            Assert.AreEqual(0, cancel.Yaw, Tol);
            Assert.AreEqual(0, cancel.Strafe, Tol);
            Assert.AreEqual(-1, cancel.Lift, Tol);

            // Heli.tsx 548-553: camera lùi theo viewYaw/viewPitch, không thấp hơn max(heightAt, 0) + 0.5
            VehicleMap landBoxes = MapFor("landBoxes");
            double gx = 20, gz = 20;
            double camYFloor = Math.Max(Frontier.HeightAt(gx, gz), 0) + 0.5;
            V3 cam = AirClient.ChaseCamera(landBoxes, new V3(gx, 0, gz - 13), 0, -0.5, 13);
            Assert.AreEqual(gx, cam.X, Tol);
            Assert.AreEqual(gz - 13 + Math.Cos(-0.5) * 13, cam.Z, Tol);
            Assert.GreaterOrEqual(cam.Y, camYFloor - Tol);

            // AirDefense.tsx 44-65: loại quá gần (<2m), quá xa (>400m), ngoài nón (cos < cos(0.09)), thấp (<3m), bị tường chắn;
            // hàng rào lưới thép (fence) không chặn đường ngắm (bullet = true).
            var helis = new List<AirVehicle>
            {
                new AirVehicle("tooClose") { Kind = "heli", Team = "red", X = 0, Y = 5, Z = 1.5 },
                new AirVehicle("tooFar") { Kind = "heli", Team = "red", X = 0, Y = 50, Z = 405 },
                new AirVehicle("tooLow") { Kind = "heli", Team = "red", X = 0, Y = Math.Max(Frontier.HeightAt(0, 60), 0) + 2.5, Z = 60 },
                new AirVehicle("blocked") { Kind = "heli", Team = "red", X = 40, Y = Frontier.HeightAt(40, 0) + 6, Z = 0 },
                new AirVehicle("throughFence") { Kind = "heli", Team = "red", X = 80, Y = Frontier.HeightAt(80, 0) + 6, Z = 0 },
            };
            // Đứng ở (10, h+2.5, 0) nhìn +x: tường bê tông ở x=18 (cao +5m) chặn tia tới trực thăng ở x=40 (cao h+3.3).
            helis[3].Y = Frontier.HeightAt(18, 0) + 3.3;
            string pBlocked = AirClient.PickTarget(landBoxes, new V3(10, Frontier.HeightAt(18, 0) + 2.5, 0), new V3(1, 0, 0), new List<AirVehicle> { helis[3] }, false, "blue");
            Assert.AreEqual("", pBlocked, "tường bê tông phải chặn khoá");
            // Tia qua hàng rào fence ở x=60 (đứng ở x=50 nhìn x=80): bullet=true xuyên qua fence -> chọn được.
            helis[4].Y = Frontier.HeightAt(60, 0) + 3.3;
            string pFence = AirClient.PickTarget(landBoxes, new V3(50, Frontier.HeightAt(60, 0) + 2.5, 0), new V3(1, 0, 0), new List<AirVehicle> { helis[4] }, false, "blue");
            Assert.AreEqual("throughFence", pFence, "hàng rào fence không chặn tia IGLA");
            string pBad = AirClient.PickTarget(landBoxes, new V3(0, 1.5, 0), new V3(0, 0, 1), new List<AirVehicle> { helis[0], helis[1], helis[2] }, false, "blue");
            Assert.AreEqual("", pBad);

            // AirDefense.tsx 80, 91: progress và lockedNow
            Assert.AreEqual(0, AirClient.LockProgress(null), Tol);
            Assert.AreEqual(0.5, AirClient.LockProgress(new LockState("h1", 1.2, 1000)), Tol);
            Assert.IsFalse(AirClient.LockedNow(new LockState("h1", 2.2, 1000), 1000), "2.2s đủ slack server nhưng HUD đòi >= 2.4s");
            Assert.IsTrue(AirClient.LockedNow(new LockState("h1", 2.4, 1000), 1500));
            Assert.IsFalse(AirClient.LockedNow(new LockState("h1", 2.4, 1000), 1501), "quá gap 500 ms");
        }

        /// <summary>
        /// Kiểm tay luật điều khiển heliPilot.ts 178-221 (cất cánh, né đồi 40 m phía trước, bù rơi rocketLead, kẹp ROCKET_CONE).
        /// </summary>
        [Test]
        public void HeliPilotLeadAndTerrainAvoidanceRules()
        {
            // heliPilot.ts 158-160: rocketLead bù rơi theo HYDRA, không âm.
            V3 lead = HeliWeapons.RocketLead(new V3(0, 35, 0), new V3(0, 0, 150));
            Assert.Greater(lead.Y, 0, "đạn rơi nên phải ngắm cao hơn mục tiêu");
            double pitch = Math.Atan2(lead.Y - 35, 150);
            Assert.Greater(pitch, RocketCone.Down);
            Assert.Less(pitch, RocketCone.Up);
            // heliPilot.ts 207-221: bay 30 nhịp với input kẹp từ HeliFlight.Step không vượt trần, va chạm dưới SafeSink không mất máu.
            VehicleMap map = MapFor("land");
            var pose = new HeliPose(0, HeliFlight.Ground(map, 0, 0) + 10, 0, 0, 0, 0);
            var mot = new HeliMotion(0, 0, 0);
            for (int i = 0; i < 60; i++)
            {
                double lift = Math.Max(-1, Math.Min(1, (HeliFlight.Ground(map, pose.X, pose.Z) + 42 - pose.Y) * 0.3));
                var step = HeliFlight.Step(map, pose, mot, new HeliInput(0.5, 0, 0, lift), Dt);
                pose = step.Pose;
                mot = step.Motion;
                Assert.AreEqual(0, HeliFlight.CrashDamage(step.Impact), Tol);
                Assert.LessOrEqual(pose.Y, HeliSpec.Ceiling + Tol);
            }
        }

        // ================================================================== tiện ích so khớp

        private static void AssertV3(V3 want, V3 got, string what)
        {
            Assert.AreEqual(want.X, got.X, Tol, what + " x");
            Assert.AreEqual(want.Y, got.Y, Tol, what + " y");
            Assert.AreEqual(want.Z, got.Z, Tol, what + " z");
        }

        private static void AssertEventsMatch(JsonElement wantArr, List<AirEvent> gotList, string where)
        {
            JsonElement[] wants = wantArr.EnumerateArray().ToArray();
            Assert.AreEqual(wants.Length, gotList.Count, where + " events.Count");
            for (int i = 0; i < wants.Length; i++)
            {
                JsonElement[] w = wants[i].EnumerateArray().ToArray();
                AirEvent g = gotList[i];
                Assert.AreEqual(w[0].GetString(), g.Kind, $"{where} ev[{i}] kind");
                Assert.AreEqual(w.Length - 1, g.Args.Length, $"{where} ev[{i}] args.Length");
                for (int j = 0; j < g.Args.Length; j++)
                {
                    JsonElement wArg = w[j + 1];
                    object gArg = g.Args[j];
                    if (wArg.ValueKind == JsonValueKind.Number)
                        Assert.AreEqual(wArg.GetDouble(), Convert.ToDouble(gArg), Tol, $"{where} ev[{i}].Args[{j}]");
                    else
                        Assert.AreEqual(wArg.GetString() ?? "", gArg?.ToString() ?? "", $"{where} ev[{i}].Args[{j}]");
                }
            }
        }
    }
}
