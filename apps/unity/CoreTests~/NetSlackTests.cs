// Dung sai dò trúng theo vận tốc ở Core (ServerHits.SlackAt) phải khớp server (lagComp.ts slackAt, vector netSlack.json do
// scripts/unity/vectors/netSlack.ts sinh từ LagComp thật) và Resolve mặc định (không có speedOf) vẫn dùng LagSlack cố định như trước.
using System.Collections.Generic;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;

namespace TenTides.Core.Tests
{
    public class NetSlackTests
    {
        [Test]
        public void SlackAt_MatchesServerVector()
        {
            JsonElement root = Vectors.Load("netSlack.json");
            Assert.That(ServerHits.LagSlack, Is.EqualTo(root.GetProperty("lagSlack").GetDouble()));
            Assert.That(ServerHits.LagSlackRunTime, Is.EqualTo(root.GetProperty("runTime").GetDouble()));
            Assert.That(ServerHits.LagSlackRunMax, Is.EqualTo(root.GetProperty("runMax").GetDouble()));
            int n = 0;
            foreach (JsonElement c in root.GetProperty("cases").EnumerateArray())
            {
                double speed = c.GetProperty("speed").GetDouble();
                Assert.That(ServerHits.SlackAt(speed), Is.EqualTo(c.GetProperty("slack").GetDouble()).Within(1e-9), $"speed {speed}");
                n++;
            }
            Assert.That(n, Is.GreaterThanOrEqualTo(10));
        }

        [Test]
        public void SlackAt_NeverBeyondDefaultSlack_AndBadSpeedIsStill()
        {
            Assert.That(ServerHits.SlackAt(1000), Is.LessThan(ServerHits.DefaultSlack));
            Assert.That(ServerHits.SlackAt(double.NaN), Is.EqualTo(ServerHits.LagSlack));
            Assert.That(ServerHits.SlackAt(-5), Is.EqualTo(ServerHits.LagSlack));
        }

        private static ServerShotOutcome Shoot(double targetX, System.Func<string, double> speedOf)
        {
            var def = new WeaponDef { Id = "x", Class = "rifle", Ammo = "556", Pellets = 1, Damage = 40, Range = 120, Velocity = 880, Headshot = 2.15 };
            var pose = new BodyPose { X = targetX, Y = 0, Z = 20, RotY = 0, Crouch = false, Prone = false, Lean = 0 };
            var target = new ShotTarget { Id = "t", Team = "b", Alive = true, Pose = pose };
            var hits = new List<FireHit> { new FireHit { Target = "t", Part = HitPart.Body, D = 20, Ray = 0 } };
            var stops = new List<RayStops> { new RayStops { Wall = 100 } };
            return ServerHits.Resolve(def, new V3(0, 1.2, 0), new List<V3> { new V3(0, 0, 1) }, hits, stops, "me", "a", true,
                id => target, id => pose, speedOf);
        }

        [Test]
        public void Resolve_RunnerGetsWiderSlack_StandingKeepsNarrow_NoSpeedOfKeepsOld()
        {
            // Điểm đạn lệch 0,9 m ngang so với trục người bị bắn: ngoài 0,5 m, trong 0,5 + 6 × 0,1 = 1,1 m.
            Assert.That(Shoot(0.9, null).Dealt.Count, Is.EqualTo(0), "không speedOf: LagSlack cố định như cũ");
            Assert.That(Shoot(0.9, id => 0).Dealt.Count, Is.EqualTo(0), "đứng yên: 0,5 m");
            Assert.That(Shoot(0.9, id => 6).Dealt.Count, Is.EqualTo(1), "chạy 6 m/s: 1,1 m");
            Assert.That(Shoot(1.4, id => 60).Dealt.Count, Is.EqualTo(0), "tối đa 1,3 m, không hơn");
        }
    }
}
