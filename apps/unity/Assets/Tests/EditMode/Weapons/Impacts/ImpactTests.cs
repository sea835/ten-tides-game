using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Settings;
using TenTides.Weapons;
using TenTides.Weapons.Impacts;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace TenTides.Tests.EditMode.Weapons.Impacts
{
    /// <summary>B-GUN-1 (va chạm theo thời gian bay) và B-GUN-2 (lỗ vào / lỗ ra khi xuyên, nảy).</summary>
    public sealed class ImpactTests
    {
        private const float Frame = 1f / 60f;
        private readonly List<Object> _created = new List<Object>();

        private sealed class CountingSink : IImpactSink
        {
            public int Played;
            public double FirstAt = double.NaN;
            public double FirstPlayedAt = double.NaN;
            public double Now;
            public readonly int[] Kinds = new int[8];

            public void Play(in ImpactEvent e)
            {
                if (Played == 0)
                {
                    FirstAt = e.At;
                    FirstPlayedAt = Now;
                }
                Played++;
                Kinds[(int)e.Kind]++;
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        private static BoxIndex WallIndex(BoxMat mat, double z, double thick)
        {
            var boxes = new List<BattleBox>
            {
                new BattleBox { X = 0, Y = 1.5, Z = z, W = 6, H = 3, D = thick, Mat = mat, Solid = true, Part = BoxPart.Wall },
            };
            return Boxes.BuildIndex(boxes);
        }

        private static WeaponDef Rifle() => new WeaponDef
        {
            Id = "m416", Class = "ar", Ammo = "556", Damage = 40, Pellets = 1, Range = 120, Velocity = 880, Headshot = 2.15,
        };

        [Test]
        public void Sniper300m_FxAppearsAtBulletTime_WithinOneFrame()
        {
            // 300 m, sơ tốc 900: có lực cản bay ≈ 0,375 s (không cản 0,333 s). FX phải hiện ở khung đầu tiên sau mốc đó.
            double expected = BulletPhysics.BulletTime(900, 300);
            Assert.That(expected, Is.InRange(0.36, 0.39));
            Assert.That(ImpactBallistics.ArrivalSec(900, 300), Is.EqualTo(expected).Within(1e-12));

            var queue = new ImpactQueue();
            var sink = new CountingSink();
            var planner = new ImpactPlanner(queue, sink);
            Vector3 listener = new Vector3(0, 1.6f, 0);
            Vector3 point = new Vector3(0, 1f, 300f);
            planner.PlanSurface(0, 900, null, 300, point, Vector3.back, Vector3.forward, 0.16f, DecalKind.BulletConcrete,
                WeaponImpactSurface.Concrete, listener, sound: true);
            Assert.That(queue.Count, Is.EqualTo(2), "hình + tiếng");

            double t = 0;
            while (sink.Played == 0 && t < 2)
            {
                t += Frame;
                sink.Now = t;
                queue.Drain(t, sink);
            }
            Assert.That(sink.Kinds[(int)ImpactKind.Surface], Is.EqualTo(1));
            Assert.That(sink.FirstPlayedAt, Is.GreaterThanOrEqualTo(expected));
            Assert.That(sink.FirstPlayedAt - expected, Is.LessThanOrEqualTo(Frame + 1e-9), "trễ tối đa một khung");

            // Tiếng tới sau thêm quãng / 343 m/s (≈ 0,87 s nữa).
            double soundAt = expected + Vector3.Distance(point, listener) / 343.0;
            queue.Drain(soundAt - 0.01, sink);
            Assert.That(sink.Kinds[(int)ImpactKind.Sound], Is.EqualTo(0), "tiếng chưa tới");
            queue.Drain(soundAt + 1e-6, sink);
            Assert.That(sink.Kinds[(int)ImpactKind.Sound], Is.EqualTo(1));
            Assert.That(queue.Count, Is.EqualTo(0));
        }

        [Test]
        public void Queue_Full_PlaysEarliestEarly_AndNeverGrows()
        {
            var queue = new ImpactQueue(8);
            var sink = new CountingSink();
            for (int i = 0; i < 20; i++)
                queue.Enqueue(new ImpactEvent { At = 10 + i, Kind = ImpactKind.Surface }, sink);
            Assert.That(queue.Count, Is.EqualTo(8));
            Assert.That(queue.Evicted, Is.EqualTo(12));
            Assert.That(sink.Played, Is.EqualTo(12));
            Assert.That(sink.FirstAt, Is.EqualTo(10), "phát sớm sự kiện đến hạn sớm nhất");
            Assert.That(queue.NextAt, Is.EqualTo(22));
            Assert.That(queue.Drain(100, sink), Is.EqualTo(8));
        }

        [Test]
        public void QueueAndPlanner_DoNotAllocate()
        {
            var queue = new ImpactQueue();
            var sink = new CountingSink();
            var planner = new ImpactPlanner(queue, sink);
            BoxIndex wood = WallIndex(BoxMat.Wood, 20, 0.25);
            var o = new V3(0, 1.5, 0);
            var d = new V3(0, 0, 1);
            Vector3 listener = Vector3.zero;
            // Làm nóng (khởi tạo tĩnh).
            planner.PlanPenetrations(wood, o, d, 880, null, 360, 60, Caliber.Rifle, 0, listener, 0.12f, true);
            queue.Drain(1e9, sink);

            Assert.That(() =>
            {
                for (int i = 0; i < 50; i++)
                {
                    planner.PlanPenetrations(wood, o, d, 880, null, 360, 60, Caliber.Rifle, i, listener, 0.12f, true);
                    planner.PlanSurface(i, 880, null, 60, new Vector3(0, 1, 60), Vector3.back, Vector3.forward, 0.12f,
                        DecalKind.BulletDirt, WeaponImpactSurface.Dirt, listener, true);
                    queue.Drain(i + 0.5, sink);
                }
            }, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void SolveRay_RecoversDirectionAndDistance()
        {
            var rng = new System.Random(5);
            for (int i = 0; i < 200; i++)
            {
                double v = 300 + rng.NextDouble() * 700;
                var o = new V3(rng.NextDouble() * 50 - 25, 1 + rng.NextDouble() * 3, rng.NextDouble() * 50 - 25);
                double yaw = rng.NextDouble() * 6.283;
                double pitch = (rng.NextDouble() - 0.5) * 0.3;
                var d = new V3(System.Math.Sin(yaw) * System.Math.Cos(pitch), System.Math.Sin(pitch), System.Math.Cos(yaw) * System.Math.Cos(pitch));
                double s = 5 + rng.NextDouble() * 595;
                V3 end = BulletPhysics.BulletAt(o, d, v, s);
                ImpactBallistics.SolveRay(o, end, v, null, out V3 gd, out double gs);
                Assert.That(gs, Is.EqualTo(s).Within(1e-6), "s");
                Assert.That(gd.X, Is.EqualTo(d.X).Within(1e-8));
                Assert.That(gd.Y, Is.EqualTo(d.Y).Within(1e-8));
                Assert.That(gd.Z, Is.EqualTo(d.Z).Within(1e-8));
            }
        }

        [Test]
        public void Penetration_MatchesServerWallScan()
        {
            WeaponDef def = Rifle();
            BoxIndex wood = WallIndex(BoxMat.Wood, 20, 0.25);
            var o = new V3(0.3, 1.5, 0);
            var d = new V3(0.05, 0.01, 1);
            double l = d.Length;
            d = new V3(d.X / l, d.Y / l, d.Z / l);
            RayStops server = WallScan.ScanRay(def, wood, o, d, (a, b, c) => double.PositiveInfinity, (a, b, c) => double.PositiveInfinity);
            Assert.That(server.Pens.Count, Is.EqualTo(1), "server cho xuyên gỗ 0,25 m");

            var holes = new PenHole[1];
            int n = ImpactBallistics.ScanPenetrations(wood, o, d, def.Velocity, WeaponRules.MaxRangeOf(def), 80, Caliber.Rifle, holes);
            Assert.That(n, Is.EqualTo(1));
            Assert.That(holes[0].SIn, Is.EqualTo(server.Pens[0].S).Within(1e-9), "cùng quãng vào với server");
            Assert.That(holes[0].Mult, Is.EqualTo(server.Pens[0].Mult).Within(1e-12));
            Assert.That(holes[0].In.Z, Is.EqualTo(20 - 0.125).Within(1e-3));
            Assert.That(holes[0].Out.Z, Is.EqualTo(20 + 0.125).Within(1e-3));
            Assert.That(holes[0].NormalIn.Z, Is.EqualTo(-1).Within(1e-9), "pháp tuyến mặt vào hướng về người bắn");
            Assert.That(holes[0].NormalOut.Z, Is.EqualTo(1).Within(1e-9), "pháp tuyến mặt ra hướng ra sau vách");

            // Đạn dừng trước vách, hay găm giữa vách: không có lỗ.
            Assert.That(ImpactBallistics.ScanPenetrations(wood, o, d, def.Velocity, 360, 15, Caliber.Rifle, holes), Is.EqualTo(0));
            Assert.That(ImpactBallistics.ScanPenetrations(wood, o, d, def.Velocity, 360, 20.0, Caliber.Rifle, holes), Is.EqualTo(0));

            // Bê tông dày: server không cho xuyên, client cũng không vẽ lỗ ra.
            BoxIndex concrete = WallIndex(BoxMat.Concrete, 20, 0.25);
            Assert.That(WallScan.ScanRay(def, concrete, o, d, (a, b, c) => double.PositiveInfinity, (a, b, c) => double.PositiveInfinity).Pens.Count, Is.EqualTo(0));
            Assert.That(ImpactBallistics.ScanPenetrations(concrete, o, d, def.Velocity, 360, 80, Caliber.Rifle, holes), Is.EqualTo(0));

            // Gạch 0,25 m: đạn nặng (7.62) xuyên, đạn súng trường 5.56 thì không (SERVER-RULES-1209 mục 4).
            BoxIndex brick = WallIndex(BoxMat.Brick, 20, 0.25);
            Assert.That(ImpactBallistics.ScanPenetrations(brick, o, d, 715, 360, 80, Caliber.Heavy, holes), Is.EqualTo(1));
            Assert.That(ImpactBallistics.ScanPenetrations(brick, o, d, 880, 360, 80, Caliber.Rifle, holes), Is.EqualTo(0));
        }

        [Test]
        public void WoodWall_OnePenetration_SpawnsEntryAndExitDecals()
        {
            var go = new GameObject("ImpactTestFx");
            _created.Add(go);
            var fx = go.AddComponent<WeaponFxPool>();
            fx.Prewarm();
            int sounds = 0;
            var player = new ImpactPlayer(fx, (p, g) => sounds++);
            var queue = new ImpactQueue();
            var planner = new ImpactPlanner(queue, player);

            BoxIndex wood = WallIndex(BoxMat.Wood, 20, 0.25);
            var o = new V3(0, 1.5, 0);
            var d = new V3(0, 0, 1);
            int n = planner.PlanPenetrations(wood, o, d, 880, null, 360, 120, Caliber.Rifle, 0, Vector3.zero, 0.12f, sound: true);
            Assert.That(n, Is.EqualTo(1));
            Assert.That(queue.Drain(0.001, player), Is.EqualTo(0), "chưa tới vách");
            queue.Drain(5, player);

            Assert.That(player.CountOf(ImpactKind.Entry), Is.EqualTo(1));
            Assert.That(player.CountOf(ImpactKind.Exit), Is.EqualTo(1));
            Assert.That(sounds, Is.EqualTo(1), "một tiếng gỗ ở mặt vào");
            Assert.That(fx.ActiveDecalCount, Is.EqualTo(2), "2 decal cho 1 lần xuyên: lỗ vào + lỗ ra");
        }

        [Test]
        public void GrazingMetal_Ricochets_WithSoundAndSparkTracer()
        {
            // Tấm thép 0,3 m dọc theo trục z (mặt hướng −x): đạn bay gần song song mặt thì nảy.
            var boxes = new List<BattleBox>
            {
                new BattleBox { X = 2.15, Y = 1.5, Z = 20, W = 0.3, H = 3, D = 30, Mat = BoxMat.Metal, Solid = true, Part = BoxPart.Wall },
            };
            BoxIndex index = Boxes.BuildIndex(boxes);
            var o = new V3(0, 1.5, 0);
            double ang = 0.12;
            var d = new V3(System.Math.Sin(ang), 0, System.Math.Cos(ang));
            RayHit hit = Boxes.RaycastBoxesHit(index, o, d, 100, true);
            Assert.That(hit.I, Is.EqualTo(0));
            V3 end = new V3(o.X + d.X * hit.T, o.Y + d.Y * hit.T, o.Z + d.Z * hit.T);
            // BulletAt rơi rất ít trong ~17 m; dùng quãng gần đúng như điểm cuối server.
            var queue = new ImpactQueue();
            var sink = new CountingSink();
            var planner = new ImpactPlanner(queue, sink);
            bool rico = planner.PlanRicochet(index, o, d, 880, null, 360, hit.T, end, 0, Vector3.zero, sound: true);
            Assert.That(rico, Is.True, "sượt kim loại dưới góc giới hạn thì nảy");
            queue.Drain(5, sink);
            Assert.That(sink.Kinds[(int)ImpactKind.Ricochet], Is.EqualTo(1));
            Assert.That(sink.Kinds[(int)ImpactKind.Sound], Is.EqualTo(1));

            // Bắn thẳng góc vào thép: không nảy.
            var dStraight = new V3(1, 0, 0);
            var o2 = new V3(0, 1.5, 20);
            RayHit h3 = Boxes.RaycastBoxesHit(index, o2, dStraight, 100, true);
            V3 end3 = new V3(o2.X + h3.T, o2.Y, o2.Z);
            Assert.That(planner.PlanRicochet(index, o2, dStraight, 880, null, 360, h3.T, end3, 0, Vector3.zero, true), Is.False);
        }

        [Test]
        public void Tracer_UsesDragFlightTime()
        {
            Assert.That(WeaponFxPool.TracerFlightSec(900f, 300f, null), Is.EqualTo((float)BulletPhysics.BulletTime(900, 300)).Within(1e-5f));
            Assert.That(WeaponFxPool.TracerFlightSec(900f, 300f, null), Is.GreaterThan(300f / 900f), "lực cản làm đạn tới chậm hơn len/speed");
            float T = WeaponFxPool.TracerFlightSec(900f, 300f, null);
            Assert.That(WeaponFxPool.TracerAlongDrag(900f, 300f, T), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(WeaponFxPool.TracerAlongDrag(900f, 300f, T * 0.5f), Is.GreaterThan(0.5f), "nửa thời gian đi hơn nửa quãng (đạn chậm dần)");
            var boost = new Boost(300, 200);
            Assert.That(WeaponFxPool.TracerFlightSec(120f, 200f, boost), Is.EqualTo((float)BulletPhysics.FlightTime(120, 200, boost)).Within(1e-5f));
        }
    }
}
