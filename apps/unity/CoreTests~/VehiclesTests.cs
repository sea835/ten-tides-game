// Đối chiếu Core/Vehicles với (1) vector do scripts/unity/vectors/vehicles.ts sinh từ server và packages/content (sai số
// 1e-9 cho điểm lẻ, 1e-7 cho lượt lái nhiều nhịp), (2) kịch bản: tốc độ tối đa, không leo dốc quá, tháp pháo trong cung,
// giáp trước giảm sát thương, cối trúng điểm đã tính trong phạm vi lệch, (3) luật đối chiếu tính tay từ đọc TS (ghi dòng).
// System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Tests;

namespace TenTides.Core.Vehicles.Tests
{
    public class VehiclesTests
    {
        private const double Tol = 1e-9;
        private const double TolDrive = 1e-9;
        private const double Dt = 1.0 / 30.0;

        // ------------------------------------------------------------------ nạp dữ liệu

        private static readonly Lazy<JsonElement> Vec = new Lazy<JsonElement>(() => Vectors.Load("vehicles.json"));
        private static JsonElement V(string name) => Vec.Value.GetProperty(name);

        private static double D(JsonElement e) => e.GetDouble();
        private static double[] Arr(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();
        private static V3 Pt(JsonElement e) => new V3(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());
        private static double Num(JsonElement e, string k) => e.GetProperty(k).GetDouble();
        private static string Str(JsonElement e, string k) => e.GetProperty(k).GetString();
        private static VehiclePose PoseOf(JsonElement e, string kind = null) =>
            new VehiclePose(Num(e, "x"), Num(e, "y"), Num(e, "z"), Num(e, "rotY"), kind ?? (e.TryGetProperty("kind", out var k) ? k.GetString() : "tank"));
        private static ArmorFace FaceOf(string s) => Enum.Parse<ArmorFace>(s, true);

        private static readonly ITerrain Frontier = WarMaps.TerrainOf("frontier");
        private static readonly ITerrain Sea = new WarTerrain((x, z) => -2.5 + 0.05 * x);
        private static readonly ITerrain Flat = new WarTerrain((x, z) => 0);

        private static VehicleMap MapOf(ITerrain t, double half = 240) => new VehicleMap(t, Boxes.BuildIndex(new List<BattleBox>()), half);
        private static readonly VehicleMap Land = MapOf(Frontier);
        private static readonly VehicleMap SeaMap = MapOf(Sea);
        private static readonly VehicleMap FlatMap = MapOf(Flat);

        // ================================================================== 1. vector (vehicles.json)

        [Test]
        public void VectorHeightsMatchFrontierTerrain()
        {
            foreach (JsonElement s in V("heightSamples").EnumerateArray())
            {
                double[] a = Arr(s);
                Assert.AreEqual(a[2], Frontier.HeightAt(a[0], a[1]), Tol, $"heightAt({a[0]}, {a[1]})");
            }
        }

        [Test]
        public void VectorFootprintFits()
        {
            foreach (JsonElement f in V("fits").EnumerateArray())
            {
                string fn = Str(f, "fn");
                double x = Num(f, "x"), z = Num(f, "z"), r = Num(f, "rotY");
                bool want = f.GetProperty("out").GetBoolean();
                bool got = fn switch
                {
                    "tankFits" => VehicleFit.TankFits(Land, x, z, r),
                    "jeepFits" => VehicleFit.JeepFits(Land, x, z, r),
                    "boatFits" => VehicleFit.BoatFits(SeaMap, x, z, r, BoatSpec.Boat),
                    _ => throw new InvalidOperationException(fn),
                };
                Assert.AreEqual(want, got, $"{fn}({x}, {z}, {r})");
            }
        }

        /// <summary>Lượt lái nhiều nhịp: từng nhịp so với TS (vị trí, hướng, vận tốc, có đâm không).</summary>
        [Test]
        public void VectorDriveRunsTickByTick()
        {
            double maxErr = 0;
            int ticks = 0;
            foreach (JsonElement run in V("drive").EnumerateArray())
            {
                string kind = Str(run, "kind");
                VehicleMap map = Str(run, "map") == "sea" ? SeaMap : Land;
                JsonElement st = run.GetProperty("start");
                VehiclePose pose = new VehiclePose(Num(st, "x"), Num(st, "y"), Num(st, "z"), Num(st, "rotY"), kind);
                double speed = Num(st, "speed");
                JsonElement[] ctl = run.GetProperty("ticks").EnumerateArray().ToArray();
                JsonElement[] outs = run.GetProperty("out").EnumerateArray().ToArray();
                for (int i = 0; i < ctl.Length; i++)
                {
                    double[] c = Arr(ctl[i]);
                    DriveStep r = VehicleDrive.VehicleStep(kind, map, pose, c[0], c[1], speed, Dt, c[2] > 0.5);
                    double[] want = Arr(outs[i]);
                    string where = $"{kind} tick {i}";
                    Assert.AreEqual(want[0], r.Pose.X, TolDrive, where + " x");
                    Assert.AreEqual(want[1], r.Pose.Y, TolDrive, where + " y");
                    Assert.AreEqual(want[2], r.Pose.Z, TolDrive, where + " z");
                    Assert.AreEqual(want[3], r.Pose.RotY, TolDrive, where + " rotY");
                    Assert.AreEqual(want[4], r.Speed, TolDrive, where + " speed");
                    Assert.AreEqual(want[5] > 0.5, r.Blocked, where + " blocked");
                    maxErr = Math.Max(maxErr, Math.Abs(want[0] - r.Pose.X));
                    pose = r.Pose;
                    speed = r.Speed;
                    ticks++;
                }
            }
            TestContext.WriteLine($"lái nhiều nhịp: {ticks} nhịp, lệch x lớn nhất {maxErr:E2}");
        }

        [Test]
        public void VectorSeatPositions()
        {
            foreach (JsonElement s in V("seats").EnumerateArray())
            {
                string kind = Str(s, "kind");
                int seat = (int)Num(s, "seat");
                V3 got = VehicleGeometry.SeatPos(kind, PoseOf(s, kind), seat);
                Assert.AreEqual(Arr(s.GetProperty("out"))[0], got.X, Tol);
                Assert.AreEqual(Arr(s.GetProperty("out"))[1], got.Y, Tol);
                Assert.AreEqual(Arr(s.GetProperty("out"))[2], got.Z, Tol);
            }
        }

        [Test]
        public void VectorMuzzles()
        {
            foreach (JsonElement m in V("muzzles").EnumerateArray())
            {
                if (m.TryGetProperty("turret", out _))
                {
                    Muzzle got = VehicleGeometry.CannonMuzzle(PoseOf(m, "tank"), Num(m, "turret"), Num(m, "pitch"));
                    AssertV3(Pt(m.GetProperty("o")), got.O, "cannon o");
                    AssertV3(Pt(m.GetProperty("d")), got.D, "cannon d");
                }
                else
                {
                    string kind = Str(m, "kind");
                    Muzzle got = VehicleGeometry.MountMuzzle(kind, PoseOf(m, kind), Num(m, "yaw"), Num(m, "pitch"));
                    AssertV3(Pt(m.GetProperty("pivot")), got.Pivot, "mount pivot");
                    AssertV3(Pt(m.GetProperty("o")), got.O, "mount o");
                    AssertV3(Pt(m.GetProperty("d")), got.D, "mount d");
                }
            }
        }

        [Test]
        public void VectorCannonPitch()
        {
            foreach (JsonElement p in V("pitch").EnumerateArray())
                Assert.AreEqual(D(p.GetProperty("out")), VehicleGeometry.CannonPitch(Num(p, "d"), Num(p, "dy")), Tol);
        }

        [Test]
        public void VectorClamps()
        {
            foreach (JsonElement c in V("clamps").EnumerateArray())
            {
                if (c.TryGetProperty("elev", out _))
                {
                    Assert.AreEqual(Num(c, "clampElev"), VehicleAim.ClampElevation(Num(c, "elev")), Tol);
                    continue;
                }
                double rotY = Num(c, "rotY"), yaw = Num(c, "yaw");
                Assert.AreEqual(Num(c, "clamp"), VehicleAim.ClampTraverse("hmg_nest", rotY, yaw), Tol);
                Assert.AreEqual(c.GetProperty("inside").GetBoolean(), VehicleAim.InTraverse("hmg_nest", rotY, yaw, 0.1));
            }
        }

        [Test]
        public void VectorRayVehicle()
        {
            foreach (JsonElement r in V("rays").EnumerateArray())
            {
                VehiclePose v = PoseOf(r, Str(r, "kind"));
                V3 o = Pt(r.GetProperty("o")), d = Pt(r.GetProperty("d"));
                VehicleHit? h = VehicleArmor.RayVehicle(v, o, d, Num(r, "max"));
                bool want = r.GetProperty("hit").GetBoolean();
                Assert.AreEqual(want, h.HasValue, "hit");
                if (!want) continue;
                Assert.AreEqual(Num(r, "t"), h.Value.T, Tol, "t");
                Assert.AreEqual(FaceOf(Str(r, "face")), h.Value.Face, "face");
                Assert.AreEqual(Num(r, "cos"), h.Value.Cos, Tol, "cos");
            }
        }

        [Test]
        public void VectorArmorFactor()
        {
            foreach (JsonElement a in V("armor").EnumerateArray())
            {
                ArmorResult r = VehicleArmor.ArmorFactor(Str(a, "kind"), FaceOf(Str(a, "face")), Num(a, "cos"), Num(a, "roll"));
                Assert.AreEqual(Num(a, "mult"), r.Mult, Tol);
                Assert.AreEqual(a.GetProperty("ricochet").GetBoolean(), r.Ricochet);
            }
        }

        [Test]
        public void VectorTrackHit()
        {
            foreach (JsonElement t in V("tracks").EnumerateArray())
            {
                var v = new VehiclePose(0, 0, 0, Num(t, "rotY"), Str(t, "kind"));
                bool got = VehicleArmor.TrackHit(v, Num(t, "x"), Num(t, "y"), Num(t, "z"), Str(t, "weapon"));
                Assert.AreEqual(t.GetProperty("out").GetBoolean(), got);
            }
        }

        [Test]
        public void VectorMortarRangeAndFlight()
        {
            foreach (JsonElement r in V("mortarRange").EnumerateArray())
                Assert.AreEqual(Num(r, "out"), Mortar.Range(Num(r, "elev"), Num(r, "drop")), Tol);
            foreach (JsonElement f in V("mortarFlight").EnumerateArray())
                Assert.AreEqual(Num(f, "out"), Mortar.FlightTime(Num(f, "elev"), Num(f, "drop")), Tol);
        }

        [Test]
        public void VectorMortarElevationFor()
        {
            foreach (JsonElement e in V("mortarElev").EnumerateArray())
            {
                double? got = Mortar.ElevationFor(Num(e, "range"), Num(e, "drop"));
                JsonElement want = e.GetProperty("out");
                if (want.ValueKind == JsonValueKind.Null) Assert.IsNull(got);
                else Assert.AreEqual(want.GetDouble(), got.Value, Tol);
            }
        }

        [Test]
        public void VectorMortarMuzzleAndDir()
        {
            foreach (JsonElement m in V("mortarMuzzle").EnumerateArray())
            {
                double az = Num(m, "az"), elev = Num(m, "elev");
                Muzzle got = Mortar.MuzzleOf(new VehiclePose(Num(m, "x"), Num(m, "y"), Num(m, "z"), 0, "mortar"), az, elev);
                AssertV3(Pt(m.GetProperty("pivot")), got.Pivot, "pivot");
                AssertV3(Pt(m.GetProperty("o")), got.O, "o");
                AssertV3(Pt(m.GetProperty("d")), got.D, "d");
                AssertV3(Pt(m.GetProperty("dir")), Mortar.Dir(az, elev), "dir");
            }
        }

        [Test]
        public void VectorMortarImpactOnFrontier()
        {
            foreach (JsonElement m in V("mortarImpact").EnumerateArray())
            {
                var im = Mortar.Impact(Frontier, Pt(m.GetProperty("o")), Pt(m.GetProperty("d")), MortarSpec.Velocity, 0.05);
                Assert.AreEqual(Num(m, "x"), im.X, Tol, "x");
                Assert.AreEqual(Num(m, "y"), im.Y, Tol, "y");
                Assert.AreEqual(Num(m, "z"), im.Z, Tol, "z");
                Assert.AreEqual(Num(m, "t"), im.T, Tol, "t");
            }
        }

        /// <summary>Đạn cối từng khung 1/30 s qua Mortar.StepShell, so với server stepShell (trạng thái, khung nổ, điểm nổ).</summary>
        [Test]
        public void VectorShellStepFrames()
        {
            var world = new MortarWorld { Terrain = Frontier, Index = Land.Index };
            foreach (JsonElement s in V("shellStep").EnumerateArray())
            {
                V3 o = Pt(s.GetProperty("o"));
                V3 d = Pt(s.GetProperty("d"));
                MortarShell sh = new MortarShell
                {
                    X = o.X, Y = o.Y, Z = o.Z,
                    Vx = d.X * MortarSpec.Velocity, Vy = d.Y * MortarSpec.Velocity, Vz = d.Z * MortarSpec.Velocity,
                    Age = 0, From = "e1", Whistled = false,
                };
                MortarStep res = default;
                int frame = -1;
                for (int f = 0; f < 900; f++)
                {
                    res = Mortar.StepShell(sh, Dt, world);
                    if (res.Status != MortarStatus.Flying) { frame = f; break; }
                }
                Assert.AreNotEqual(-1, frame, "đạn không nổ trong 30 s");
                Assert.AreEqual(Str(s, "status"), res.Status == MortarStatus.Exploded ? "exploded" : "gone");
                Assert.AreEqual((int)Num(s, "frame"), frame, "khung nổ");
                if (res.Status == MortarStatus.Exploded)
                {
                    JsonElement ex = s.GetProperty("explode");
                    Assert.AreEqual(ex[0].GetDouble(), res.BlastX, TolDrive, "nổ x");
                    Assert.AreEqual(ex[1].GetDouble(), res.BlastY, TolDrive, "nổ y");
                    Assert.AreEqual(ex[2].GetDouble(), res.BlastZ, TolDrive, "nổ z");
                    Assert.AreEqual(Str(s, "direct") ?? "", res.Direct ?? "");
                }
            }
        }

        /// <summary>Bắn cối qua server fire (lệch ngẫu nhiên từ hai số r1, r2 theo thứ tự gọi): vận tốc, gốc đạn.</summary>
        [Test]
        public void VectorEmplacementFire()
        {
            foreach (JsonElement f in V("emplaceFire").EnumerateArray())
            {
                var v = new VehiclePose(Num(f, "x"), Num(f, "y"), Num(f, "z"), 0, "mortar");
                MortarShell sh = Mortar.Launch(v, "e1", Num(f, "turret"), Num(f, "elev"), Num(f, "r1"), Num(f, "r2"), out _);
                Assert.AreEqual(Num(f, "vx"), sh.Vx, Tol, "vx");
                Assert.AreEqual(Num(f, "vy"), sh.Vy, Tol, "vy");
                Assert.AreEqual(Num(f, "vz"), sh.Vz, Tol, "vz");
                Assert.AreEqual(Num(f, "ox"), sh.X, Tol, "ox");
                Assert.AreEqual(Num(f, "oy"), sh.Y, Tol, "oy");
                Assert.AreEqual(Num(f, "oz"), sh.Z, Tol, "oz");
            }
        }

        /// <summary>Đạn xe tăng dò đường bay một lần (server launch) có xe khác trên đường (ca chẵn).</summary>
        [Test]
        public void VectorLaunchShell()
        {
            foreach (JsonElement l in V("launch").EnumerateArray())
            {
                var list = new List<(string Id, VehiclePose Pose)>();
                if (l.GetProperty("veh").ValueKind != JsonValueKind.Null)
                    list.Add(("v9", new VehiclePose(Num(l.GetProperty("veh"), "x"), Num(l.GetProperty("veh"), "y"), Num(l.GetProperty("veh"), "z"), Num(l.GetProperty("veh"), "rotY"), "tank")));
                ShellPlan p = VehicleLaunch.Launch(Pt(l.GetProperty("o")), Pt(l.GetProperty("d")), TankSpec.Velocity, 450, null, Frontier, Land.Index,
                    (o, d, max) => double.PositiveInfinity, list, "", (o, d, max) => double.PositiveInfinity);
                Assert.AreEqual(Num(l, "left"), p.Left, TolDrive, "left");
                AssertV3(new V3(Num(l, "ex"), Num(l, "ey"), Num(l, "ez")), p.E, "điểm nổ");
                Assert.AreEqual(Str(l, "direct") ?? "", p.Direct);
                Assert.AreEqual(FaceOf(Str(l, "face")), p.Face);
                Assert.AreEqual(Num(l, "cos"), p.Cos, Tol);
            }
        }

        [Test]
        public void VectorExitSpot()
        {
            foreach (JsonElement e in V("exit").EnumerateArray())
            {
                string kind = Str(e, "kind");
                V3 got = VehicleRules.ExitSpot(kind, PoseOf(e, kind), Land);
                JsonElement o = e.GetProperty("out");
                AssertV3(new V3(Num(o, "x"), Num(o, "y"), Num(o, "z")), got, "exit");
            }
        }

        // ================================================================== 2. kịch bản

        /// <summary>Xe tăng tiến hết ga trên đất phẳng: đạt 8 m/s, không vượt; lùi chạm 3,5 m/s.</summary>
        [Test]
        public void TankReachesTopSpeedAndNotMore()
        {
            VehiclePose p = new VehiclePose(0, 0, 0, 0, "tank");
            double v = 0, maxV = 0;
            for (int i = 0; i < 900; i++)
            {
                DriveStep s = VehicleDrive.TankStep(FlatMap, p, 1, 0, v, Dt);
                p = s.Pose;
                v = s.Speed;
                maxV = Math.Max(maxV, v);
            }
            Assert.AreEqual(TankSpec.Forward, v, 1e-12, "vận tốc cuối");
            Assert.LessOrEqual(maxV, TankSpec.Forward + 1e-12, "không vượt tốc độ tối đa");
            Assert.Greater(p.Z, 200, "đã đi được quãng dài");

            double back = 0;
            for (int i = 0; i < 900; i++)
            {
                DriveStep s = VehicleDrive.TankStep(FlatMap, p, -1, 0, v, Dt);
                p = s.Pose;
                v = s.Speed;
                back = Math.Min(back, v);
            }
            Assert.AreEqual(-TankSpec.Reverse, v, 1e-12, "lùi tới tốc độ lùi tối đa");
            Assert.GreaterOrEqual(back, -TankSpec.Reverse - 1e-12, "lùi không quá nhanh");
        }

        /// <summary>Dốc 0,5 (leo được): xe leo lên; dốc 1,2 (quá 0,94: mẫu cách 3,4 m chênh > 3,2 m): xe dừng trước chân dốc.</summary>
        [Test]
        public void TankCannotClimbBeyondMaxSlope()
        {
            // Dốc theo z bắt đầu từ z = 10, mẫu mũi cách tâm 3,4 m: chênh cao > 3,2 m thì không đứng được.
            ITerrain gentle = new WarTerrain((x, z) => z > 10 ? 0.5 * (z - 10) : 0);
            VehicleMap gm = MapOf(gentle);
            VehiclePose p = new VehiclePose(0, 0, 0, 0, "tank");
            double v = 0;
            bool blockedOnce = false;
            for (int i = 0; i < 900; i++)
            {
                DriveStep s = VehicleDrive.TankStep(gm, p, 1, 0, v, Dt);
                p = s.Pose;
                v = s.Speed;
                blockedOnce |= s.Blocked;
            }
            Assert.Greater(p.Z, 30, "leo dốc 0,5 được");
            Assert.Greater(p.Y, 5, "đang ở trên dốc");
            Assert.IsFalse(blockedOnce, "dốc thoải không chặn xe");

            ITerrain steep = new WarTerrain((x, z) => z > 10 ? 1.2 * (z - 10) : 0);
            VehicleMap sm = MapOf(steep);
            p = new VehiclePose(0, 0, 0, 0, "tank");
            v = 0;
            for (int i = 0; i < 900; i++)
            {
                DriveStep s = VehicleDrive.TankStep(sm, p, 1, 0, v, Dt);
                p = s.Pose;
                v = s.Speed;
            }
            Assert.LessOrEqual(p.Z, 10.0, "không leo dốc 1,2");
            Assert.LessOrEqual(p.Y, 1e-9, "vẫn trên mặt phẳng");
            Assert.AreEqual(0.0, v, 1e-12, "dừng hẳn");
        }

        /// <summary>
        /// Tháp pháo và nòng: góc nòng luôn trong [PitchDown, PitchUp] dù đích ở đâu; tháp xoay ≤ TurretRate·dt mỗi nhịp;
        /// ổ đại liên chỉ quay trong cung 120° (±60°); cối kẹp 45°–85°.
        /// </summary>
        [Test]
        public void TurretStaysWithinLimits()
        {
            Assert.AreEqual(TankSpec.PitchDown, VehicleGeometry.CannonPitch(1, -1000), Tol);
            Assert.AreEqual(TankSpec.PitchUp, VehicleGeometry.CannonPitch(500, 1000), Tol);

            var p = new VehiclePose(0, 0, 0, 0, "tank");
            double turret = 0, pitch = 0;
            double maxStep = 0;
            V3 aim = new V3(100, 200, 0); // đích ngang và rất cao
            for (int i = 0; i < 300; i++)
            {
                double prev = turret;
                (turret, pitch) = VehicleAim.TankAimStep(p, turret, pitch, aim, 0.1);
                maxStep = Math.Max(maxStep, Math.Abs(turret - prev));
            }
            Assert.LessOrEqual(maxStep, TankSpec.TurretRate * 0.1 + 1e-12, "tháp quay không quá nhanh");
            Assert.AreEqual(Math.PI / 2, turret, 1e-6, "tháp quay tới đích");
            Assert.LessOrEqual(pitch, TankSpec.PitchUp + 1e-12);
            Assert.GreaterOrEqual(pitch, TankSpec.PitchDown - 1e-12);

            // Máy xạ thủ bắn: không vượt cung nòng và tốc độ quay.
            turret = 0;
            pitch = 0;
            for (int i = 0; i < 200; i++)
            {
                var (t2, p2, _, _) = VehicleRules.AiAim(p, turret, pitch, true, new V3(60, 0.5, 0), false, false, false, 0.1);
                Assert.LessOrEqual(Math.Abs(t2 - turret), TankSpec.TurretRate * 0.1 + 1e-12);
                Assert.LessOrEqual(p2, TankSpec.PitchUp + 1e-9);
                Assert.GreaterOrEqual(p2, TankSpec.PitchDown - 1e-9);
                turret = t2;
                pitch = p2;
            }

            // Ổ đại liên: quay tới đâu cũng kẹp trong ±60° quanh hướng đặt.
            Assert.AreEqual(NestSpec.Arc / 2, VehicleAim.ClampTraverse("hmg_nest", 0, 2.5), 1e-12);
            Assert.AreEqual(-NestSpec.Arc / 2, VehicleAim.ClampTraverse("hmg_nest", 0, -2.5), 1e-12);
            Assert.AreEqual(2.5, VehicleAim.ClampTraverse("mortar", 0, 2.5), 0, "cối xoay đủ vòng");

            // Cối: góc ngẩng trong [45°, 85°].
            Assert.AreEqual(MortarSpec.ElevMin, VehicleAim.ClampElevation(0), 1e-12);
            Assert.AreEqual(MortarSpec.ElevMax, VehicleAim.ClampElevation(2), 1e-12);
            double e = MortarSpec.ElevMin;
            for (int i = 0; i < 2000; i++) e = VehicleAim.MortarPitchStep(e, i % 2 == 0 ? 1 : -1, 0, 1.0 / 30);
            Assert.GreaterOrEqual(e, MortarSpec.ElevMin - 1e-12);
            Assert.LessOrEqual(e, MortarSpec.ElevMax + 1e-12);
        }

        /// <summary>
        /// Giáp trước: đạn nổ đâm vào mặt trước giảm còn 40% (TS HULL_ARMOR.front), hông 100%, đuôi 140%; đạn sượt
        /// vào mặt trước có thể nảy đi không mất máu (TS armorFactor, vehicles.ts 489-496).
        /// </summary>
        [Test]
        public void FrontalArmourReducesDamagePerServerRule()
        {
            var tank = new VehiclePose(0, 0, 0, 0, "tank");
            // Từ trước xe (z dương) bắn về phía sau: vỏ mũi.
            VehicleHit? front = VehicleArmor.RayVehicle(tank, new V3(0, 1.2, 20), new V3(0, 0, -1), 60);
            VehicleHit? side = VehicleArmor.RayVehicle(tank, new V3(20, 1.2, 0), new V3(-1, 0, 0), 60);
            VehicleHit? rear = VehicleArmor.RayVehicle(tank, new V3(0, 1.2, -20), new V3(0, 0, 1), 60);
            Assert.IsTrue(front.HasValue && side.HasValue && rear.HasValue);
            Assert.AreEqual(ArmorFace.Front, front.Value.Face);
            Assert.AreEqual(ArmorFace.Side, side.Value.Face);
            Assert.AreEqual(ArmorFace.Rear, rear.Value.Face);

            double armor = TankSpec.ArmorDamage;
            var fDmg = VehicleRules.ShellOnHull("tank", front.Value.Face, front.Value.Cos, 0.99, armor);
            var sDmg = VehicleRules.ShellOnHull("tank", side.Value.Face, side.Value.Cos, 0.99, armor);
            var rDmg = VehicleRules.ShellOnHull("tank", rear.Value.Face, rear.Value.Cos, 0.99, armor);
            Assert.IsFalse(fDmg.Ricochet);
            Assert.AreEqual(armor * HullArmor.Front, fDmg.Damage, Tol, "trước 40%");
            Assert.AreEqual(armor, sDmg.Damage, Tol, "hông 100%");
            Assert.AreEqual(armor * HullArmor.Rear, rDmg.Damage, Tol, "đuôi 140%");
            Assert.Less(fDmg.Damage, sDmg.Damage, "giáp trước dày hơn hông");

            // Sượt vào mặt trước (cos nhỏ) và xúc xắc dưới 55%: nảy đi, không mất máu.
            var glance = VehicleRules.ShellOnHull("tank", ArmorFace.Front, 0.1, 0.2, armor);
            Assert.IsTrue(glance.Ricochet);
            Assert.AreEqual(0, glance.Damage, Tol);
            // Sượt nhưng xúc xắc trên 55%: không nảy, vẫn chịu 40%.
            Assert.AreEqual(armor * HullArmor.Front, VehicleRules.ShellOnHull("tank", ArmorFace.Front, 0.1, 0.9, armor).Damage, Tol);

            // Xe trinh sát không có giáp nghiêng: hệ số 1 mọi mặt.
            Assert.AreEqual(1, VehicleArmor.ArmorFactor("jeep", ArmorFace.Front, 1, 0.99).Mult, Tol);
        }

        /// <summary>
        /// Cối bắn trúng điểm đã giải: góc ngẩng giải theo tầm (MortarElevationFor), đạn không lệch thì rơi trong 0,5 m
        /// điểm đã tính; lệch ±SPREAD theo phương vị và góc ngẩng thì rơi trong bán kính lệch cho phép.
        /// </summary>
        [Test]
        public void MortarHitsSolvedPointWithinSpread()
        {
            const double range = 180;
            var world = new MortarWorld { Terrain = Flat, Index = FlatMap.Index };
            // Giải góc ngẩng với độ cao nòng (lặp hai lần vì nòng cao theo góc). Tầm đo từ đầu nòng, theo phương vị 0,3.
            var v = new VehiclePose(0, 0, 0, 0, "mortar");
            double elev = Mortar.ElevationFor(range, 1.0) ?? throw new InvalidOperationException("ngoài tầm");
            Muzzle m = Mortar.MuzzleOf(v, 0.3, elev);
            elev = Mortar.ElevationFor(range, m.O.Y) ?? throw new InvalidOperationException("ngoài tầm");
            m = Mortar.MuzzleOf(v, 0.3, elev);
            V3 target = new V3(m.O.X + range * Math.Sin(0.3), 0, m.O.Z + range * Math.Cos(0.3));

            double Impact(double r1, double r2)
            {
                MortarShell sh = Mortar.Launch(v, "e1", 0.3, elev, r1, r2, out _);
                for (int f = 0; f < 900; f++)
                {
                    MortarStep st = Mortar.StepShell(sh, Dt, world);
                    if (st.Status == MortarStatus.Exploded)
                        return Math.Sqrt((st.BlastX - target.X) * (st.BlastX - target.X) + (st.BlastZ - target.Z) * (st.BlastZ - target.Z));
                }
                throw new InvalidOperationException("đạn không nổ");
            }

            double center = Impact(0.5, 0.5);
            Assert.Less(center, 0.5, $"không lệch: rơi cách điểm giải {center:F3} m");

            // Lệch cực đại theo cả hai trục (±SPREAD): ảnh của hộp lệch qua đạo hàm tầm theo góc ngẩng
            // dR/dθ = 2v²cos2θ/g, cộng lệch phương vị R·SPREAD (trực giao), cộng 0,5 m sai số bước mô phỏng.
            double c2 = Math.Cos(2 * elev);
            double dRdTheta = 2 * MortarSpec.Velocity * MortarSpec.Velocity * c2 / 9.81;
            double bound = MortarSpec.Spread * Math.Sqrt(range * range + dRdTheta * dRdTheta) + 0.5;
            foreach (var (r1, r2) in new[] { (0.0, 0.0), (0.0, 1.0), (1.0, 0.0), (1.0, 1.0) })
            {
                double d = Impact(r1, r2);
                Assert.Less(d, bound, $"lệch ({r1},{r2}): {d:F3} m, cho phép {bound:F3} m");
            }
        }

        // ================================================================== 3. luật đối chiếu tính tay

        /// <summary>vehicles.ts damage 579-589: máu làm tròn, không âm; bắn xe đội mình (không đấu đơn, không phải người trên xe) thì bỏ qua.</summary>
        [Test]
        public void DamageHpAndFriendlyFire()
        {
            Assert.AreEqual(860, VehicleRules.HpAfter(1000, 140.4), 0, "1000 − 140,4 làm tròn 860");
            Assert.AreEqual(0, VehicleRules.HpAfter(10, 50), 0, "không âm");
            Assert.IsTrue(VehicleRules.IgnoredFriendlyFire(true, "red", "red", false, false));
            Assert.IsFalse(VehicleRules.IgnoredFriendlyFire(true, "red", "red", true, false), "đấu đơn thì bắn được");
            Assert.IsFalse(VehicleRules.IgnoredFriendlyFire(true, "red", "red", false, true), "người trên xe thì tính");
            Assert.IsFalse(VehicleRules.IgnoredFriendlyFire(true, "blue", "red", false, false), "địch thì tính");
        }

        /// <summary>vehicles.ts blast 610-620: nổ tâm xe được hệ số blastFactor; ngoài bán kính không mất máu.</summary>
        [Test]
        public void BlastDamageFalloff()
        {
            // Điểm nổ ngay tâm xe ở độ cao 1,2 m: d = max(0, 0 − 2) = 0, k = 1.
            double? at = VehicleRules.BlastDamage(0, 0, 0, 0, 1.2, 0, MortarSpec.Damage, MortarSpec.Radius, TankSpec.BlastFactor);
            Assert.AreEqual(MortarSpec.Damage * TankSpec.BlastFactor, at.Value, Tol);
            // Cách 8 m: d = 8 − 2 = 6, đúng bán kính → k = 0.
            Assert.AreEqual(0, VehicleRules.BlastDamage(0, 0, 0, 8, 1.2, 0, MortarSpec.Damage, MortarSpec.Radius, TankSpec.BlastFactor).Value, Tol);
            // Cách 9 m: ngoài bán kính.
            Assert.IsNull(VehicleRules.BlastDamage(0, 0, 0, 9, 1.2, 0, MortarSpec.Damage, MortarSpec.Radius, TankSpec.BlastFactor));
            // Đạn thường: raw × bulletFactor × giáp.
            Assert.AreEqual(50 * TankSpec.BulletFactor * 1, VehicleRules.BulletDamage(50, TankSpec.BulletFactor, 1), Tol);
        }

        /// <summary>vehicles.ts trackHit 502-516: lựu đạn sát dải xích hai bên (trong 0,75 m mép) thì đứt; nổ trên cao thì không.</summary>
        [Test]
        public void TrackBreakNeedsGroundLevelBlastNearTrack()
        {
            var tank = new VehiclePose(0, 0, 0, 0, "tank");
            // Hai mép: dải xích từ mép ngoài (x = 1,7) vào 0,75 m, tức x ∈ [0,95; 1,7]. Lựu đạn: cách dải ≤ 1,8 m.
            Assert.IsTrue(VehicleArmor.TrackHit(tank, 1.3, 0.2, 0, "frag"), "trên dải xích");
            Assert.IsFalse(VehicleArmor.TrackHit(tank, 0, 0.2, 6, "frag"), "xa dải và xa thân trước");
            Assert.IsFalse(VehicleArmor.TrackHit(tank, 1.3, 3.0, 0, "frag"), "nổ trên cao (quá 1,6 m) thì không");
            Assert.IsFalse(VehicleArmor.TrackHit(tank, 1.3, 0.2, 0, "rpg"), "chỉ lựu đạn và mìn");
            // Mìn: cách dải ≤ 3 m. Cách 2,12 m (dọc 1,9 m) thì trúng, cách 3,05 m thì không.
            Assert.IsTrue(VehicleArmor.TrackHit(tank, 0, 0.2, 5, "mine"));
            Assert.IsFalse(VehicleArmor.TrackHit(tank, 0, 0.2, 6, "mine"));
        }

        /// <summary>vehicles.ts enter/nearestEnterable 346-372, switchSeat 375-389: ghế và quyền lên xe.</summary>
        [Test]
        public void SeatRules()
        {
            Assert.AreEqual(1, VehicleRules.FreeSeat(4, k => k == 0 || k == 2 || k == 3));
            Assert.AreEqual(-1, VehicleRules.FreeSeat(2, k => true));
            Assert.IsTrue(VehicleRules.SwitchSeatAllowed(2, 4, false, 1));
            Assert.IsFalse(VehicleRules.SwitchSeatAllowed(2, 4, true, 1), "ghế có người");
            Assert.IsFalse(VehicleRules.SwitchSeatAllowed(1, 4, false, 1), "đang ở ghế đó");
            // Xe tăng có người lái: chỉ máy cùng đội; trống của phe khác thì không.
            Assert.IsTrue(VehicleRules.TankBoardable(true, true, "red", "red", false));
            Assert.IsFalse(VehicleRules.TankBoardable(true, false, "red", "red", false), "người lái là người chơi");
            Assert.IsFalse(VehicleRules.TankBoardable(false, false, "blue", "red", false), "xe phe khác trống");
            Assert.IsTrue(VehicleRules.TankBoardable(false, false, "blue", "red", true), "đấu đơn thì lên được");
            // Xe trinh sát có người: chỉ lên cùng đồng đội.
            Assert.IsFalse(VehicleRules.SeatedBoardable(1, 1, false, false, "red", "blue"));
            Assert.IsTrue(VehicleRules.SeatedBoardable(1, 1, true, false, "red", "blue"));
            Assert.IsFalse(VehicleRules.SeatedBoardable(-1, 0, true, false, "red", "blue"), "đầy ghế");
        }

        /// <summary>vehicles.ts move 407-416: vượt 1,8× tốc độ tối đa (+0,5 m) thì bị kéo lại; xích đứt không rời chỗ.</summary>
        [Test]
        public void MoveSpeedCapAndTracks()
        {
            // Tank: 8 m/s × 1,8 = 14,4 m/s; trong 0,1 s cho phép 1,94 m.
            Assert.IsTrue(VehicleRules.MoveAllowed("tank", 0, 0, 1.9, 0, 100, 0, Flat, 240));
            Assert.IsFalse(VehicleRules.MoveAllowed("tank", 0, 0, 2.0, 0, 100, 0, Flat, 240));
            Assert.IsFalse(VehicleRules.MoveAllowed("tank", 0, 0, 1, 0, 100, 3, Flat, 240), "đứt xích không rời chỗ quá 0,6 m");
            Assert.IsTrue(VehicleRules.MoveAllowed("tank", 0, 0, 0.5, 0, 100, 3, Flat, 240));
            // Thuyền không lên cạn: đất cao hơn 0,2 m thì không.
            Assert.IsFalse(VehicleRules.MoveAllowed("boat", 0, 0, 0, 0, 1000, 0, new WarTerrain((x, z) => 1), 240));
        }

        /// <summary>vehicles.ts driveAI 636-662 và tickBot 401-402: lái về mục tiêu, đâm kẹt thì lùi, tỉ lệ trúng.</summary>
        [Test]
        public void DriverAiAndGunnerOdds()
        {
            var v = new VehiclePose(0, 0, 0, 0, "tank");
            // Mục tiêu phía sau (z âm): quay đầu, ga 0,1 vì lệch π > 1,1 rad; lái bẻ hết cỡ.
            var (throttle, steer, backUp) = VehicleRules.AiSteer(0, true, 0, -100, v, Dt);
            Assert.AreEqual(0.1, throttle, Tol);
            Assert.AreEqual(-1, steer, Tol);
            Assert.AreEqual(0, backUp, Tol);
            // Đang lùi ra: ga −1, lái 0,7, đếm ngược giảm dt.
            var (t2, s2, b2) = VehicleRules.AiSteer(1.4, true, 0, -100, v, 0.5);
            Assert.AreEqual(-1, t2, Tol);
            Assert.AreEqual(0.7, s2, Tol);
            Assert.AreEqual(0.9, b2, Tol);
            // Kẹt: đâm khi đang tiến quá 1,2 s thì lùi 1,4 s.
            var (st1, back1) = VehicleRules.AiStuck(0, true, 1, 0, 1.0);
            Assert.IsFalse(back1);
            var (st2, back2) = VehicleRules.AiStuck(st1, true, 1, 0, 1.0);
            Assert.IsTrue(back2, "quá 1,2 s thì lùi");
            Assert.AreEqual(0, st2, Tol);
            // Xạ thủ máy: 0,45 tầm gần, nhân 0,6 khi nằm, 0,8 khi cúi / đang chạy.
            Assert.AreEqual(0.45, VehicleRules.BotHitChance(0, false, false, false), Tol);
            Assert.AreEqual(0.06, VehicleRules.BotHitChance(1000, false, false, false), Tol);
            Assert.AreEqual(0.45 * 0.6, VehicleRules.BotHitChance(0, true, false, false), Tol);
            Assert.AreEqual(0.45 * 0.8 * 0.8, VehicleRules.BotHitChance(0, false, true, true), Tol);
        }

        /// <summary>client Vehicles.tsx 436-446, 470-473, EmplacementHud.tsx 12, Emplacements.tsx 28-29, 524: aim, HUD, phím.</summary>
        [Test]
        public void ClientAimAndInputRules()
        {
            Assert.AreEqual(1, VehicleAim.Throttle(false, true, false), Tol);
            Assert.AreEqual(0, VehicleAim.Throttle(true, true, false), Tol, "đang gõ chữ thì không lái");
            Assert.AreEqual(-1, VehicleAim.Steer(false, false, true), Tol);
            Assert.AreEqual(0, VehicleAim.Steer(false, true, true), Tol, "hai phím ngược thì 0");
            // Phương vị la bàn: hướng bắn 0 là 0°, −π/2 là 90°.
            Assert.AreEqual(0, VehicleAim.Bearing(0), Tol);
            Assert.AreEqual(90, VehicleAim.Bearing(-Math.PI / 2), Tol);
            // Kính ngắm: FOV 60° thu còn 1/4 tiêu cự tang, khoảng 16°.
            double z = VehicleAim.ZoomFov(60);
            Assert.Greater(z, 10);
            Assert.Less(z, 20);
            // Nạp đạn: vừa bắn xong là 0, nạp xong là 1.
            Assert.AreEqual(0, VehicleAim.ReloadFraction(4500, 0, TankSpec.Reload), Tol);
            Assert.AreEqual(1, VehicleAim.ReloadFraction(0, 1000, TankSpec.Reload), Tol);
            Assert.IsTrue(VehicleAim.BlockedByVehicle(0, 0, 10, 0, 3, 0));
            Assert.IsFalse(VehicleAim.BlockedByVehicle(0, 0, 10, 0, 30, 0));
        }

        /// <summary>
        /// Tường bê tông (khối đặc cao 3 m, dày 2 m, ngang 20 m, mặt gần ở z = 7) chắn đường tiến. Mẫu mũi cách tâm
        /// hl + 0,3 = 3,4 m với đệm 0,15 m nên tâm dừng ở z = 7 − 0,15 − 3,4 = 3,45 m. TS: tankFits, squad.ts 377-410.
        /// </summary>
        [Test]
        public void TankStopsAtWall()
        {
            var wall = new BattleBox { X = 0, Y = 1.5, Z = 8, W = 20, H = 3, D = 2, Rot = 0, Pitch = 0, Mat = BoxMat.Concrete, Solid = true, Part = BoxPart.Wall };
            var map = new VehicleMap(Flat, Boxes.BuildIndex(new List<BattleBox> { wall }));
            var p = new VehiclePose(0, 0, 0, 0, "tank");
            double v = 0;
            bool blocked = false;
            for (int i = 0; i < 600; i++)
            {
                DriveStep s = VehicleDrive.TankStep(map, p, 1, 0, v, Dt);
                p = s.Pose;
                v = s.Speed;
                blocked |= s.Blocked;
            }
            Assert.IsTrue(blocked, "phải đâm tường");
            Assert.AreEqual(3.45, p.Z, 0.01, "tâm dừng đúng ở 3,45 m");
            Assert.AreEqual(0.0, v, 1e-12, "dừng hẳn");
        }

        /// <summary>vehicles.ts fire 511-517: bắn cách nhau nạp đạn 4,5 s; sớm hơn thì từ chối.</summary>
        [Test]
        public void FireGateRespectsReload()
        {
            double readyAt = VehicleRules.NextReady(1000, TankSpec.Reload);
            Assert.AreEqual(5500, readyAt, 0);
            Assert.IsFalse(VehicleRules.FireReady(5499, readyAt));
            Assert.IsTrue(VehicleRules.FireReady(5500, readyAt));
            Assert.AreEqual(1000 + 60000 / MountSpec.HmgRpm * 0.8, VehicleRules.NextGunShot(1000), Tol);
        }

        /// <summary>Phép đuổi chung: quay ngắn nhất, kẹp đúng đường vòng.</summary>
        [Test]
        public void SlewTakesShortestWay()
        {
            // Từ π − 0,05 tới −π + 0,05 đi qua π: bước 0,1 là cộng thêm 0,1 (không phải trừ).
            Assert.AreEqual(Math.PI + 0.05, VehicleAim.SlewAngle(Math.PI - 0.05, -Math.PI + 0.05, 0.1), 1e-12);
            Assert.AreEqual(0.1, VehicleAim.SlewLinear(0, 1, 0.1), 1e-12);
        }

        private static void AssertV3(V3 want, V3 got, string what)
        {
            Assert.AreEqual(want.X, got.X, Tol, what + " x");
            Assert.AreEqual(want.Y, got.Y, Tol, what + " y");
            Assert.AreEqual(want.Z, got.Z, Tol, what + " z");
        }
    }
}
