using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>
    /// Súng bắn tỉa lên đạn tay: tay phải rời tay cầm, nâng cần ~75°, kéo khoá ra sau, đẩy, hạ, tay về (WeaponViewModel.Bolt.cs), camera nhún
    /// theo nhịp, không bắn được khi chưa xong. Đường thời gian ở Core (BoltCycleTests trong CoreTests~).
    /// </summary>
    public sealed class BoltActionTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
        }

        private sealed class Rig
        {
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public FireState Fs = new FireState();
            public FireStance Stance = new FireStance { FirstPerson = true };
            public double NowMs = 10000;
        }

        private Rig Build(string weaponId)
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            Assert.IsNotNull(db);
            var camGo = new GameObject("BoltCam");
            var cam = camGo.AddComponent<Camera>();
            _created.Add(camGo);
            var vmGo = new GameObject("BoltVM");
            _created.Add(vmGo);
            var r = new Rig { Vm = vmGo.AddComponent<WeaponViewModel>() };
            r.Vm.SkinOverride = "";
            r.Vm.Initialize(db, db.Tables, cam);
            r.Def = db.Tables.Catalog.Weapons[weaponId];
            r.Fs.Gun.Weapon = weaponId;
            Step(r, 0.02);
            return r;
        }

        private static void Step(Rig r, double seconds)
        {
            const double dt = 1.0 / 60.0;
            for (double t = 0; t < seconds - 1e-9; t += dt)
            {
                r.NowMs += dt * 1000.0;
                r.Vm.UpdateViewModel(r.NowMs, (float)dt, true, true, r.Def, "", "", 5, r.Fs, r.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
            }
        }

        private static void Shoot(Rig r)
        {
            r.Fs.Recoil.Fired++;
            r.Fs.Gun.LastShot = r.NowMs;
        }

        [TestCase("awm")]
        [TestCase("kar98k")]
        public void BoltCycle_RightHandLeavesTheGrip_LiftsPullsAndComesBack(string id)
        {
            Rig r = Build(id);
            Assert.IsNotNull(r.Vm.ArmsRig, "có tay góc nhìn thứ nhất");
            Assert.IsNotNull(r.Vm.ActionPart, $"{id}: mô hình có nút action (khoá nòng)");
            Transform hand = r.Vm.ArmsRig.Bone("hand_R");
            Assert.IsNotNull(hand);

            Step(r, 0.1);
            Vector3 rest = hand.localPosition;
            Quaternion restRot = r.Vm.ActionPart.localRotation;
            Shoot(r);

            double w = BoltCycle.Window(r.Def.Rpm);
            Step(r, BoltCycle.StartDelay + w * 0.10); // đang đưa tay tới núm
            Assert.AreEqual(1, r.Vm.BoltNow.Phase);

            Step(r, w * 0.36); // t ≈ 0,46: nâng xong, đang kéo
            BoltPose mid = r.Vm.BoltNow;
            Assert.AreEqual(3, mid.Phase, "pha kéo");
            Assert.Greater(Vector3.Distance(hand.localPosition, rest), 0.03f, "tay phải rời tay cầm ≥ 3 cm");
            Assert.Greater(Quaternion.Angle(restRot, r.Vm.ActionPart.localRotation), 30f, "cần khoá đang nâng");

            Step(r, w * 0.12); // t ≈ 0,58: giữ ở cuối hành trình
            Assert.AreEqual(1f, r.Vm.BoltNow.Lift, 0.02f);
            Assert.GreaterOrEqual(Quaternion.Angle(restRot, r.Vm.ActionPart.localRotation), 70f, "nâng ~75°");
            float back = r.Vm.ActionRestLocal.z - r.Vm.ActionPart.localPosition.z;
            Assert.Greater(back, 0.9f * r.Vm.ActionTravel, "khoá đã kéo hết hành trình");

            Step(r, 60.0 / r.Def.Rpm); // qua hết nhịp bắn: tới lúc bắn được phát kế
            Assert.AreEqual(0, r.Vm.BoltNow.Phase);
            Assert.Less(Vector3.Distance(hand.localPosition, rest), 0.004f, "tay về chỗ cũ trước phát kế");
            Assert.Less(Quaternion.Angle(restRot, r.Vm.ActionPart.localRotation), 1f, "khoá đóng lại");
            Assert.Less(Mathf.Abs(r.Vm.ActionPart.localPosition.z - r.Vm.ActionRestLocal.z), 0.002f);
        }

        [Test]
        public void AutoRifle_NeverRunsTheBoltCycle()
        {
            Rig r = Build("m416");
            Shoot(r);
            for (int i = 0; i < 20; i++)
            {
                Step(r, 0.05);
                Assert.AreEqual(0, r.Vm.BoltNow.Phase);
            }
        }

        [Test]
        public void Reloading_CancelsTheCycleAndRestoresTheRightHand()
        {
            Rig r = Build("awm");
            Transform hand = r.Vm.ArmsRig.Bone("hand_R");
            Step(r, 0.1);
            Vector3 rest = hand.localPosition;
            Shoot(r);
            Step(r, 0.55);
            Assert.Greater(r.Vm.BoltNow.Phase, 0);
            r.Fs.Gun.ReloadUntil = r.NowMs + 3000;
            r.Fs.Gun.ReloadDur = 3.0;
            Step(r, 0.17); // tay về trong 0,12 s, không nhảy
            Assert.AreEqual(0, r.Vm.BoltNow.Phase, "nạp đạn thì chu trình khoá dừng");
            Assert.Less(Vector3.Distance(hand.localPosition, rest), 0.004f, "tay phải về tay cầm");
        }

        [Test]
        public void CameraNudge_IsFullyVisibleThroughTheScope_AndSmallWhenHipFiring()
        {
            var lifted = new BoltPose { Lift = 1f, Pull = 1f, Phase = 4 };
            WeaponController.BoltViewDelta(in lifted, true, out float roll, out float pitch, out float yaw);
            Assert.Greater(roll, 0.5f, "ống nghiêng ≥ 0,5° khi nâng cần (nhìn thấy được)");
            Assert.Greater(pitch, 0.3f);
            Assert.Less(Mathf.Abs(roll), 2f, "không quá tay");
            WeaponController.BoltViewDelta(in lifted, false, out float hipRoll, out _, out _);
            Assert.Less(hipRoll, roll * 0.5f);
            WeaponController.BoltViewDelta(default, true, out float r0, out float p0, out float y0);
            Assert.AreEqual(0f, r0 + p0 + y0, "nghỉ thì không nhún");
        }

        [Test]
        public void KnobFollowsTheLiftAndThePull()
        {
            Rig r = Build("awm");
            Vector3 closed = r.Vm.BoltKnobAt(0f, 0f);
            Vector3 lifted = r.Vm.BoltKnobAt(1f, 0f);
            Vector3 pulled = r.Vm.BoltKnobAt(1f, 1f);
            Assert.Greater(lifted.y, closed.y + 0.02f, "núm đi lên khi nâng cần");
            Assert.Less(lifted.x, closed.x, "và vào trong (xoay quanh trục nòng)");
            Assert.AreEqual(closed.z - r.Vm.ActionTravel, pulled.z, 1e-4f);
        }
    }
}
