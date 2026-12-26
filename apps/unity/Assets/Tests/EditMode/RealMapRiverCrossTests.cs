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
    /// Thăm dò trên bản đồ thật: đi/bơi qua mọi khúc sông, hồ, vịnh sâu và ra khơi từ bờ biển/bờ sông rìa bản đồ (nhiều làn song song, cả hai trục và cả hai chiều) bằng đúng MovementStep +
    /// UnityMovementWorld của người chơi. Kẹt giữa nước mà quanh đó không có vật cản (khối, cây) là lỗi; kẹt sát vật cản thật chỉ ghi nhận.
    /// </summary>
    public class RealMapRiverCrossTests
    {
        private const int MaxLanesPerMap = 14;
        private const int MaxShoreLanes = 8;

        private static readonly string[] Maps = { "verdun", "dienbien", "frontier", "alamein", "stalingrad", "normandy", "island" };

        // Làn chạy dọc trục z (AlongX=false, Fixed là x) hoặc dọc trục x (AlongX=true, Fixed là z), toạ độ web.
        private struct Lane
        {
            public bool AlongX;
            public double Fixed, From, To;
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
                Assert.That(lanes.Count, Is.GreaterThan(0), $"{mapId}: không có khúc nước sâu nào để thăm dò (cả hai trục, kể cả làn ra khơi)");

                var failures = new StringBuilder();
                var noted = new StringBuilder();
                int swamLanes = 0;
                foreach (Lane lane in lanes)
                {
                    foreach (bool reverse in new[] { false, true })
                    {
                        double from = reverse ? lane.To : lane.From;
                        double to = reverse ? lane.From : lane.To;
                        Result r = Cross(world, lane, from, to, sea);
                        if (r.Swam) swamLanes++;
                        if (r.Reached) continue;
                        string msg = $"{(lane.AlongX ? "z" : "x")}={lane.Fixed:F0} {(lane.AlongX ? "x" : "z")} {from:F0}→{to:F0}: kẹt ở t={r.T:F1} y={r.Y:F2} bơi={r.Swimming}";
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
            public double T, Y;
        }

        // Làn đi qua một khúc nước sâu (dưới −1,5 m so với mặt nước) có đất khô hai đầu trong 25 m, theo cả hai trục.
        // Nước sâu chỉ có một bờ (sông Volga, biển, đảo) thì lấy làn "ra khơi": từ đất khô bơi ra 30 m rồi (chiều ngược) bơi vào bờ.
        private static List<Lane> PlanLanes(UnityMovementWorld world, double sea, double half)
        {
            var cross = new List<Lane>();
            var shore = new List<Lane>();
            double lo = -half + 20, hi = half - 20;
            int n = (int)(hi - lo);
            foreach (bool alongX in new[] { false, true })
            {
                for (double f = lo; f <= hi; f += 12)
                {
                    double[] g = new double[n + 1];
                    for (int k = 0; k <= n; k++) g[k] = (alongX ? world.GroundHeight(lo + k, f) : world.GroundHeight(f, lo + k)) - sea;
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
                        bool backDry = g[s] >= 0.3, fwdDry = g[e] >= 0.3;
                        if (backDry && fwdDry) cross.Add(new Lane { AlongX = alongX, Fixed = f, From = lo + s, To = lo + e });
                        else if (backDry && b - a >= 8) shore.Add(new Lane { AlongX = alongX, Fixed = f, From = lo + s, To = lo + Math.Min(b, a + 30) });
                        else if (fwdDry && b - a >= 8) shore.Add(new Lane { AlongX = alongX, Fixed = f, From = lo + e, To = lo + Math.Max(a, b - 30) });
                    }
                }
            }
            var pick = Spread(cross, MaxLanesPerMap);
            pick.AddRange(Spread(shore, MaxShoreLanes));
            return pick;
        }

        private static List<Lane> Spread(List<Lane> all, int max)
        {
            if (all.Count <= max) return all;
            var pick = new List<Lane>();
            for (int k = 0; k < max; k++) pick.Add(all[k * all.Count / max]);
            return pick;
        }

        private static Result Cross(UnityMovementWorld world, Lane lane, double from, double to, double sea)
        {
            double dir = Math.Sign(to - from);
            double len = Math.Abs(to - from);
            double X(double t) => lane.AlongX ? t : lane.Fixed;
            double Z(double t) => lane.AlongX ? lane.Fixed : t;
            // Hướng nhìn: 0 → web −z, π → +z, π/2 → −x, −π/2 → +x.
            double yaw = lane.AlongX ? (dir > 0 ? -Math.PI / 2 : Math.PI / 2) : (dir > 0 ? Math.PI : 0.0);
            double ground = world.GroundHeight(X(from), Z(from));
            // Xuất phát giữa vùng nước sâu (làn ra khơi, chiều ngược): đang bơi, chân dưới mặt nước một chút.
            bool deepStart = ground < sea - 1.5;
            double feet = deepStart ? sea - 1.0 : ground + 0.05;
            var start = new V3(X(from), feet + LocalKinematics.FEET_OFFSET, Z(from));
            var s = new KinematicState { Pos = start, Spawn = start, Grounded = !deepStart, Swimming = deepStart };
            var res = new Result();
            double now = 1000.0;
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
                double t = lane.AlongX ? s.Pos.X : s.Pos.Z;
                if ((t - from) * dir >= len - 0.5) { res.Reached = true; break; }
            }
            res.T = lane.AlongX ? s.Pos.X : s.Pos.Z;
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
