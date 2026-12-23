using System;
using NUnit.Framework;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Weapons;
using UnityEditor;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>Bắn tỉa không chĩa lên trời: giật vẫn có (nhích vài độ) nhưng tâm ngắm về chỗ cũ trong ~0,3 s, 0,5 s sau còn ≤ 0,5°.</summary>
    public sealed class SniperRecoilTests
    {
        private static WeaponDatabase Db() => AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");

        private static void Run(WeaponDef def, bool scoped, out double peakDeg, out double at03Deg, out double at05Deg)
        {
            var fs = new FireState();
            var look = new LookState();
            var eff = new AttachmentStats { RecoilV = 1, RecoilH = 1, ProneRecoil = 1 };
            var stance = new FireStance { FirstPerson = true, Aiming = scoped, Scoped = scoped, Zoom = scoped ? 4.0 : 1.0 };
            int n = 0;
            Func<double> rand = () => (n++ % 5) / 5.0 + 0.1;
            double now = 20000, shotAt = now;
            fs.Gun.LastShot = now;
            ShotKick k = FireRecoil.ApplyShot(fs, def, eff, stance, rand);
            RecoilFeel.AmplifyAimKick(fs.Recoil, k, def.Class);

            peakDeg = 0;
            at03Deg = at05Deg = 0;
            const double dt = 1.0 / 120;
            Func<double, double> clamp = p => Math.Clamp(p, -1.35, 1.35);
            for (int f = 1; f <= 120; f++)
            {
                now += dt * 1000;
                FireRecoil.UpdateFrame(fs.Recoil, look, dt, now, shotAt, def.Rpm, clamp);
                FireRecoil.SettleSlowGun(fs.Recoil, look, dt, now, shotAt, def.Rpm, clamp);
                double deg = Math.Abs(look.Pitch) * 180.0 / Math.PI;
                peakDeg = Math.Max(peakDeg, deg);
                if (f == 36) at03Deg = deg;
                if (f == 60) at05Deg = deg;
            }
        }

        [TestCase("kar98k", false)]
        [TestCase("kar98k", true)]
        [TestCase("awm", false)]
        [TestCase("awm", true)]
        public void Sniper_KicksAFewDegrees_ThenReturnsToTheTarget(string id, bool scoped)
        {
            WeaponDef def = Db().Tables.Catalog.Weapons[id];
            Run(def, scoped, out double peak, out double at03, out double at05);
            TestContext.WriteLine($"{id} scoped={scoped}: đỉnh {peak:F2}°, 0,3 s {at03:F2}°, 0,5 s {at05:F2}°");
            Assert.Greater(peak, 0.3, "vẫn có giật (tâm ngắm nhích)");
            Assert.LessOrEqual(peak, 3.0, "hất tối đa vài độ, không chĩa lên trời");
            Assert.Less(at05, 0.5, "0,5 s sau phát bắn lệch < 0,5°");
            Assert.Less(at03, peak * 0.5, "đã hồi quá nửa trong ~0,3 s");
        }

        [Test]
        public void Sniper_AimKickIsTamedButOtherClassesAreStillAmplified()
        {
            var r = new RecoilState();
            RecoilFeel.AmplifyAimKick(r, new ShotKick(0.05, 0.01), "ar");
            Assert.Greater(r.PendPitch, 0.0, "súng thường: vẫn khuếch (cộng thêm (gain−1)×kick)");

            var s = new RecoilState { PendPitch = 0.05, PendYaw = 0.01, VPitch = 3.0, VRoll = 2.0 };
            double added = RecoilFeel.AmplifyAimKick(s, new ShotKick(0.05, 0.01), "sniper");
            Assert.Less(added, 0.0, "bắn tỉa: cắt bớt");
            Assert.AreEqual(0.05 * RecoilFeel.BoltAimKeep, s.PendPitch, 1e-9);
            Assert.AreEqual(2.0 * RecoilFeel.BoltAimKeep, s.VRoll, 1e-9);
            Assert.Less(s.VPitch, 3.0);
        }
    }
}
