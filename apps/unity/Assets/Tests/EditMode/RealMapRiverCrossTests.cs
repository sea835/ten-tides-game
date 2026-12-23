using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Movement;
using TenTides.Map;
using TenTides.Player;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// Thăm dò trên bản đồ thật: đi/bơi qua mọi khúc sông, hồ, vịnh sâu (nhiều làn song song, cả hai chiều) bằng đúng MovementStep +
    /// UnityMovementWorld của người chơi. Kẹt giữa nước mà quanh đó không có vật cản (khối, cây) là lỗi; kẹt sát vật cản thật chỉ ghi nhận.
    /// </summary>
    public class RealMapRiverCrossTests
    {
        private const int MaxLanesPerMap = 14;

        private static readonly string[] Maps = { "verdun", "dienbien", "frontier", "alamein", "stalingrad", "normandy", "island" };

        private struct Lane
        {
            public double X, ZFrom, ZTo;
        }

        [TestCaseSource(nameof(Maps))]
        public void SwimmingAcrossWater_NeverStuckInOpenWater(string mapId)
        {
            using (LoadedMap map = MapLoader.Load(mapId))
            {
                Physics.SyncTransforms();
                double sea = map.Meta.seaLevel;
                double half = map.Meta.half > 0f ? map.Meta.half : 240.0;
                using var world = new UnityMovementWorld(null, map.Terrain) { WaterLevel = (float)sea };

                List<Lane> lanes = PlanLanes(world, sea, half);
                if (lanes.Count == 0) Assert.Ignore($"{mapId}: không có khúc nước sâu nào để thăm dò");

                var failures = new StringBuilder();
                var noted = new StringBuilder();
                int swamLanes = 0;
                foreach (Lane lane in lanes)
                {
                    foreach (bool reverse in new[] { false, true })
                    {
                        double from = reverse ? lane.ZTo : lane.ZFrom;
                        double to = reverse ? lane.ZFrom : lane.ZTo;
                        Result r = Cross(world, lane.X, from, to, sea);
                        if (r.Swam) swamLanes++;
                        if (r.Reached) continue;
                        string msg = $"x={lane.X:F0} z {from:F0}→{to:F0}: kẹt ở z={r.Z:F1} y={r.Y:F2} bơi={r.Swimming}";
                        if (r.NearObstacle) noted.AppendLine("  (sát vật cản) " + msg);
                        else failures.AppendLine("  " + msg);
                    }
                }
                if (noted.Length > 0) TestContext.WriteLine($"{mapId}: kẹt sát vật cản thật:\n{noted}");
                Assert.That(failures.ToString(), Is.Empty, $"{mapId}: kẹt giữa nước/bờ không có vật cản ({swamLanes} lượt có bơi):\n{failures}");
            }
        }

        private struct Result
        {
            public bool Reached, Swam, Swimming, NearObstacle;
            public double Z, Y;
        }

        // Làn dọc trục z (toạ độ web) đi qua một khúc nước sâu (dưới −1,5 m so với mặt nước) có đất khô hai đầu trong 25 m.
        private static List<Lane> PlanLanes(UnityMovementWorld world, double sea, double half)
        {
            var all = new List<Lane>();
            double lo = -half + 20, hi = half - 20;
            for (double x = lo; x <= hi; x += 12)
            {
                int n = (int)(hi - lo);
                double[] g = new double[n + 1];
                for (int k = 0; k <= n; k++) g[k] = world.GroundHeight(x, lo + k) - sea;
                int i = 0;
                while (i <= n)
                {
                    if (g[i] >= -1.5) { i++; continue; }
                    int a = i;
                    while (i <= n && g[i] < -1.5) i++;
                    int b = i - 1;
                    if (b - a < 3) continue;
                    int s = a, e = b;
                    while (s > 0 && a - s < 25 && g[s] < 0.3) s--;
                    while (e < n && e - b < 25 && g[e] < 0.3) e++;
                    if (g[s] < 0.3 || g[e] < 0.3) continue;
                    all.Add(new Lane { X = x, ZFrom = lo + s, ZTo = lo + e });
                }
            }
            if (all.Count <= MaxLanesPerMap) return all;
            var pick = new List<Lane>();
            for (int k = 0; k < MaxLanesPerMap; k++) pick.Add(all[k * all.Count / MaxLanesPerMap]);
            return pick;
        }

        private static Result Cross(UnityMovementWorld world, double x, double zFrom, double zTo, double sea)
        {
            double dir = Math.Sign(zTo - zFrom);
            double len = Math.Abs(zTo - zFrom);
            var start = new V3(x, world.GroundHeight(x, zFrom) + LocalKinematics.FEET_OFFSET + 0.05, zFrom);
            var s = new KinematicState { Pos = start, Spawn = start, Grounded = true };
            var res = new Result();
            double now = 1000.0;
            double yaw = dir > 0 ? Math.PI : 0.0; // heading π: web +z; 0: web −z
            int frames = (int)(60 * (len / 2.5 + 15));
            for (int f = 0; f < frames; f++)
            {
                now += 1000.0 / 60;
                world.SetPosition(s.Pos);
                world.SetGroundedHint(s.Grounded);
                world.WaterLevel = (float)sea;
                var input = new MoveInput
                {
                    RawDt = 1.0 / 60, NowMs = now, Battle = true, GunSpeed = 1, Strength = 3, Stamina = 100, Breath = 100,
                    WaterLevel = sea, Forward = 1, LookYaw = yaw, ViewYaw = yaw, FirstPersonCam = true, AimYaw = yaw, AimAtMs = -10000,
                };
                MovementStep.Step(s, input, world);
                res.Swam |= s.Swimming;
                if ((s.Pos.Z - zFrom) * dir >= len - 0.5) { res.Reached = true; break; }
            }
            res.Z = s.Pos.Z;
            res.Y = s.Pos.Y - LocalKinematics.FEET_OFFSET;
            res.Swimming = s.Swimming;
            if (!res.Reached)
            {
                Vector3 u = UnityMovementWorld.WebToUnity(s.Pos);
                foreach (Collider c in Physics.OverlapSphere(u, 1.6f))
                    if (!(c is TerrainCollider)) { res.NearObstacle = true; break; }
            }
            return res;
        }
    }
}
