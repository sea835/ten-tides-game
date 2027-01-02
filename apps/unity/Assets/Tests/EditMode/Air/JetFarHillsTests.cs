using System;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.Naval;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.TerrainView;

namespace TenTides.Tests.EditMode.Air
{
    public sealed class JetFarHillsTests
    {
        [Test]
        public void Jet_IsLiftedOverFarHills_TheServerDoesNotKnow()
        {
            using (LoadedMap loaded = MapLoader.Load("dienbien"))
            {
                FarTerrain.Build(loaded);
                double x = 0, best = 0;
                for (double tx = 250; tx <= 800; tx += 10)
                {
                    double h = FarTerrain.Floor(tx, 0);
                    if (h > best) { best = h; x = tx; }
                }
                Assert.Greater(best, 20, "cần một sườn núi xa để thử");

                var map = new VehicleMap(new FlatAirTerrain(), Boxes.BuildIndex(Array.Empty<BattleBox>()), 1000);
                var level = new UnitPose(x, best - 10, 0, Math.PI / 2, 0, 0, 60);
                Assert.IsTrue(JetFlight.TerrainAhead(map, in level, 2.5));
                JetBody b = JetFlight.Step(map, new JetBody { Airborne = true, Pose = level }, default(JetCommand), 1.0 / 60);
                Assert.GreaterOrEqual(b.Pose.Y + 0.01, FarTerrain.Floor(b.Pose.X, b.Pose.Z) + 4);
            }
        }
    }
}
