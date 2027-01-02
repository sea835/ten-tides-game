using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.Naval;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Tests.EditMode.Air
{
    public sealed class JetFlightTests
    {
        private static VehicleMap Flat() => new VehicleMap(new FlatAirTerrain(), Boxes.BuildIndex(Array.Empty<BattleBox>()), 1000);

        [Test]
        public void Runway_LiftsOffOnlyWhenPulled_AndKeepsClimbingAfterRelease()
        {
            VehicleMap map = Flat();
            JetBody b = JetFlight.Enter(map, 0, 0, 0, 0, 0, 0);
            var cmd = new JetCommand { Lever = JetFlight.LeverMax };
            for (int i = 0; i < 60 * 4; i++) b = JetFlight.Step(map, b, in cmd, 1.0 / 60);
            Assert.IsFalse(b.Airborne);
            Assert.Greater(b.Pose.Speed, WarJetSpec.LiftSpeed);
            cmd.WantPitch = 0.25;
            b = JetFlight.Step(map, b, in cmd, 1.0 / 60);
            Assert.IsTrue(b.Airborne);
            cmd.WantPitch = 0;
            for (int i = 0; i < 120; i++)
            {
                b = JetFlight.Step(map, b, in cmd, 1.0 / 60);
                Assert.IsFalse(WarJet.Blocked(map, null, b.Pose.X, b.Pose.Y, b.Pose.Z));
            }
            Assert.Greater(b.Pose.Y, 10);

            // Đã qua 20 m thì bổ xuống thấp được, không bị ép kéo lên nữa.
            for (int i = 0; i < 600 && b.Pose.Y < 25; i++) b = JetFlight.Step(map, b, in cmd, 1.0 / 60);
            cmd.WantPitch = 0.3;
            for (int i = 0; i < 300 && b.Pose.Y < 40; i++) b = JetFlight.Step(map, b, in cmd, 1.0 / 60);
            cmd.WantPitch = -0.3;
            for (int i = 0; i < 600 && b.Pose.Y >= 10; i++) b = JetFlight.Step(map, b, in cmd, 1.0 / 60);
            Assert.Less(b.Pose.Y, 10);
            Assert.Less(b.Pose.Pitch, 0);
        }

        [Test]
        public void OutsideAirspace_TurnsBackByItself()
        {
            VehicleMap map = Flat();
            JetBody b = new JetBody { Airborne = true, Pose = new UnitPose(0, 120, 950, 0, 0, 0, 80) };
            var cmd = new JetCommand { WantYaw = 0 };
            for (int i = 0; i < 60 * 8 && WarJet.Bounds(b.Pose.X, b.Pose.Z) == 2; i++) b = JetFlight.Step(map, b, in cmd, 1.0 / 60);
            Assert.AreNotEqual(2, WarJet.Bounds(b.Pose.X, b.Pose.Z));
            Assert.Less(Math.Cos(b.Pose.Yaw), 0);
            Assert.Less(Math.Sqrt(b.Pose.X * b.Pose.X + b.Pose.Z * b.Pose.Z), 900);
        }

        [Test]
        public void BombImpact_IsOnGroundAhead_AndTerrainWarningWhenDiving()
        {
            VehicleMap map = Flat();
            var level = new UnitPose(0, 100, 0, 0, 0, 0, 80);
            Assert.IsTrue(JetFlight.BombImpact(map, in level, out V3 hit));
            Assert.AreEqual(0, hit.Y, 0.01);
            Assert.AreEqual(80 * Math.Sqrt(2 * 99.5 / 9.81), hit.Z, 8);
            var o = new V3(0, 99.5, 0);
            double fall = JetFlight.BombFallTime(in o, in hit, 0);
            Assert.AreEqual(Math.Sqrt(2 * 99.5 / 9.81), fall, 0.05);
            Assert.AreEqual(hit.Z, JetFlight.BombAt(in o, in hit, fall, fall).Pos.Z, 1e-6);
            Assert.IsFalse(JetFlight.TerrainAhead(map, in level, 2.5));
            var dive = new UnitPose(0, 100, 0, 0, -0.6, 0, 80);
            Assert.IsTrue(JetFlight.TerrainAhead(map, in dive, 2.5));
        }

        [Test]
        public void MoveMessage_FollowsContractSigns_AndPassesValidation()
        {
            var p = new UnitPose(1, 2, 3, 0.5, 1.0, 1.25, 80);
            VehicleMoveMessage m = JetController.MoveMessage(in p, 0);
            Assert.AreEqual(-1.0, m.tilt.Value, 1e-9);
            Assert.AreEqual(-1.25, m.roll.Value, 1e-9);
            Assert.IsNull(MessageValidator.Validate(m));
        }

        [Test]
        public void PickTarget_OnlyEnemyAircraftInFrontOfNose()
        {
            var own = new UnitPose(0, 100, 0, 0, 0, 0, 80);
            var list = new List<JetContact>
            {
                new JetContact { Id = "friend", Y = 100, Z = 100, Airborne = true },
                new JetContact { Id = "behind", Y = 100, Z = -100, Airborne = true, Enemy = true },
                new JetContact { Id = "ahead", X = 10, Y = 100, Z = 200, Airborne = true, Enemy = true },
            };
            Assert.AreEqual("ahead", JetFlight.PickTarget(Flat(), in own, list));
        }

        [Test]
        public void Cannon_OverheatsAfterSpecSeconds()
        {
            double heat = 0, locked = 0;
            for (int i = 0; i < 260; i++) JetFlight.StepHeat(ref heat, ref locked, true, 0.01);
            Assert.Greater(locked, 0);
        }

        [Test]
        public void PreviewFlag_ParsesKnownModesOnly()
        {
            Assert.AreEqual("fly", JetController.ParsePreview(new[] { "game", "-tt-jet", "FLY" }));
            Assert.AreEqual("", JetController.ParsePreview(new[] { "-tt-jet", "loop" }));
        }

        [Test]
        public void AirWorld_DrawsJet_NotAsHeliOrAa()
        {
            var go = new GameObject("AirWorldJet");
            try
            {
                var world = go.AddComponent<AirWorld>();
                var state = new IslandState();
                state.vehicles["j1"] = new VehicleState { kind = "jet", x = 10, y = 50, z = 20, hp = 700, team = "red" };
                world.ReconcileState(state);
                Assert.IsTrue(world.TryGetEntry("j1", out AirWorld.AirEntry e));
                Assert.IsNotNull(e.Jet);
                Assert.AreEqual(50 + JetFlight.GearHeight, e.Visuals.Root.transform.position.y, 0.01);
                Assert.AreEqual(0, world.HeliCount + world.AaCount);
                world.ClearAll();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
