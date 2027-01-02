// Đối chiếu Core/Air/WarJet.cs với vector scripts/unity/vectors/jet.ts (TS: warJet.ts).
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Naval;
using TenTides.Core.Tests;
using TenTides.Core.Vehicles;

namespace TenTides.Core.Air.Tests
{
    public class WarJetTests
    {
        private const double Tol = 1e-9;
        private static readonly JsonElement Vec = Vectors.Load("jet.json");

        private static double Num(JsonElement e, string k) => e.GetProperty(k).GetDouble();
        private static IEnumerable<JsonElement> All(string k) => Vec.GetProperty(k).EnumerateArray();
        private static V3 Pt(JsonElement e) => new V3(Num(e, "x"), Num(e, "y"), Num(e, "z"));
        private static UnitPose Pose(JsonElement e) => new UnitPose(Num(e, "x"), Num(e, "y"), Num(e, "z"), Num(e, "yaw"), Num(e, "pitch"), Num(e, "roll"), Num(e, "speed"));

        private static void Same(JsonElement e, UnitPose p)
        {
            Assert.AreEqual(Num(e, "x"), p.X, Tol);
            Assert.AreEqual(Num(e, "y"), p.Y, Tol);
            Assert.AreEqual(Num(e, "z"), p.Z, Tol);
            Assert.AreEqual(Num(e, "yaw"), p.Yaw, Tol);
            Assert.AreEqual(Num(e, "pitch"), p.Pitch, Tol);
            Assert.AreEqual(Num(e, "roll"), p.Roll, Tol);
            Assert.AreEqual(Num(e, "speed"), p.Speed, Tol);
        }

        private static VehicleMap Map() => new VehicleMap(
            new WarTerrain((x, z) => -2.5 + 0.05 * x),
            Boxes.BuildIndex(All("boxes").Select(e => new BattleBox
            {
                X = Num(e, "x"), Y = Num(e, "y"), Z = Num(e, "z"), W = Num(e, "w"), H = Num(e, "h"), D = Num(e, "d"),
                Rot = Num(e, "rot"), Pitch = Num(e, "pitch"), Mat = BoxMat.Concrete, Solid = true,
            }).ToList()),
            240);

        private static List<MapTree> Trees() => All("trees").Select(e => new MapTree { X = Num(e, "x"), Z = Num(e, "z"), Height = Num(e, "height") }).ToList();

        [Test]
        public void StepAndRollMatchTs()
        {
            foreach (var run in All("steps"))
            {
                var p = Pose(run.GetProperty("from"));
                foreach (var o in run.GetProperty("out").EnumerateArray())
                {
                    p = WarJet.Step(p, Num(run, "wantYaw"), Num(run, "wantPitch"), Num(run, "throttle"), 1.0 / 30);
                    Same(o, p);
                }
            }
            foreach (var run in All("rolls"))
            {
                var p = Pose(run.GetProperty("from"));
                foreach (var o in run.GetProperty("out").EnumerateArray())
                {
                    p = WarJet.Roll(p, Num(run, "throttle"), Num(run, "steer"), 1.0 / 30);
                    Same(o, p);
                }
            }
        }

        [Test]
        public void ParkingMatchesTs()
        {
            var v = Vec.GetProperty("parks");
            var strip = v.GetProperty("strip");
            var pad = v.GetProperty("pad");
            void Check(string key, (double X, double Z, double RotY) got)
            {
                var e = v.GetProperty(key);
                Assert.AreEqual(Num(e, "x"), got.X, Tol);
                Assert.AreEqual(Num(e, "z"), got.Z, Tol);
                Assert.AreEqual(Num(e, "rotY"), got.RotY, Tol);
            }
            Check("runway", WarJet.RunwayPark(Num(strip, "x"), Num(strip, "z1")));
            Check("beside", WarJet.PadPark(Num(pad, "x"), Num(pad, "z"), Num(pad, "rotY")));
        }

        [Test]
        public void BoundsCollisionAndMoveCheckMatchTs()
        {
            var map = Map();
            var trees = Trees();
            foreach (var c in All("bounds")) Assert.AreEqual(c.GetProperty("out").GetInt32(), WarJet.Bounds(Num(c, "x"), Num(c, "z")));
            foreach (var c in All("blocked")) Assert.AreEqual(c.GetProperty("out").GetBoolean(), WarJet.Blocked(map, trees, Num(c, "x"), Num(c, "y"), Num(c, "z")));
            foreach (var c in All("moves")) Assert.AreEqual(c.GetProperty("out").GetBoolean(), WarJet.MoveOk(map, trees, Pt(c.GetProperty("prev")), Pt(c.GetProperty("next")), Num(c, "elapsed")));
            foreach (var c in All("entries")) Same(c.GetProperty("out"), WarJet.Entry(Num(c, "x"), Num(c, "z")));
        }
    }
}
