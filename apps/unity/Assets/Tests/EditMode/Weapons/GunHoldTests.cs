using NUnit.Framework;
using TenTides.Weapons;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>Tư thế cầm súng theo lớp (GunHold.cs) và FOV riêng của viewmodel.</summary>
    public sealed class GunHoldTests
    {
        [Test]
        public void EveryClassSitsLowAndToTheRight_AngledInwardSlightly()
        {
            foreach (string cls in new[] { "pistol", "smg", "ar", "lmg", "dmr", "sniper", "shotgun", "launcher", "" })
            {
                GunHoldPose p = GunHold.For(cls);
                Assert.That(p.X, Is.InRange(0.12f, 0.26f), $"{cls}: bên phải");
                Assert.That(p.Down, Is.InRange(0.14f, 0.30f), $"{cls}: thấp");
                Assert.That(p.Z, Is.InRange(0.38f, 0.55f), $"{cls}: cách mắt");
                Assert.That(p.CantYaw, Is.InRange(0.02f, 0.08f), $"{cls}: nòng nghiêng vào giữa 1–5°");
                Assert.Greater(p.SprintDrop, 0.02f, $"{cls}: nước rút hạ súng");
                Assert.Greater(p.SprintPitch, 0.15f, $"{cls}: nước rút chúi nòng");
            }

            Assert.Less(GunHold.For("pistol").X, GunHold.For("ar").X, "súng ngắn cầm gần giữa hơn");
            Assert.Greater(GunHold.For("lmg").Down, GunHold.For("smg").Down, "súng máy nặng thì thấp hơn");
        }

        [Test]
        public void Tow_IsHeldLowerRightAndFarther_OtherLaunchersUnchanged()
        {
            GunHoldPose tow = GunHold.For("launcher", "tow"), launcher = GunHold.For("launcher");
            Assert.Greater(tow.X, launcher.X);
            Assert.Greater(tow.Down, launcher.Down);
            Assert.Greater(tow.Z, launcher.Z);
            foreach (string id in new[] { "rpg7", "igla" })
                Assert.AreEqual(launcher, GunHold.For("launcher", id), id);
        }

        [Test]
        public void ViewmodelFov_FollowsTheWorldAtNormalFov_AndCompressesTheWideOnes()
        {
            Assert.AreEqual(70f, GunHold.ViewmodelFov(70f));
            Assert.AreEqual(75f, GunHold.ViewmodelFov(75f));
            Assert.AreEqual(78.75f, GunHold.ViewmodelFov(90f), 1e-4f);
            Assert.Less(GunHold.ViewmodelFov(110f), 110f - 20f);
            float prev = 0f;
            for (float f = 50f; f <= 120f; f += 5f)
            {
                float v = GunHold.ViewmodelFov(f);
                Assert.GreaterOrEqual(v, prev, "không giảm khi FOV thế giới tăng");
                prev = v;
            }
        }

        [Test]
        public void IdleBreath_IsTinyAndFadesWhenAimingOrMoving()
        {
            float max = 0f, maxAds = 0f, maxMove = 0f;
            for (int i = 0; i < 400; i++)
            {
                float t = i * 0.02f;
                GunHold.Idle(t, 0f, 0f, out float dy, out float dp);
                max = UnityEngine.Mathf.Max(max, UnityEngine.Mathf.Abs(dy));
                GunHold.Idle(t, 1f, 0f, out float dyA, out _);
                maxAds = UnityEngine.Mathf.Max(maxAds, UnityEngine.Mathf.Abs(dyA));
                GunHold.Idle(t, 0f, 1f, out float dyM, out _);
                maxMove = UnityEngine.Mathf.Max(maxMove, UnityEngine.Mathf.Abs(dyM));
            }

            Assert.That(max, Is.InRange(0.001f, 0.003f), "nhấp nhô vài mm");
            Assert.Less(maxAds, max * 0.3f);
            Assert.Less(maxMove, max * 0.5f);
        }
    }
}
