using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Core.Combat;
using TenTides.Core.Movement;
using TenTides.Map;
using TenTides.Map.Lab;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class LightTests
    {
        [Test]
        public void LightBit_DoesNotChangePose()
        {
            for (int gait = 0; gait < 8; gait++)
                foreach (bool prone in new[] { false, true })
                    Assert.AreEqual(MoveProtocol.SanitizeGait(gait, prone),
                        MoveProtocol.SanitizeGait(gait | MoveProtocol.GAIT_LIGHT, prone), $"gait {gait}");
        }

        [Test]
        public void SoldierLamps_OnlyFourNearestGetRealLights()
        {
            var soldiers = new List<GameObject>();
            try
            {
                var lamps = new List<SoldierFlashlight>();
                for (int i = 0; i < 6; i++)
                {
                    var go = new GameObject("LightTestSoldier" + i);
                    soldiers.Add(go);
                    go.transform.position = new Vector3(0f, 0f, 10f * (i + 1));
                    var gun = new GameObject("gun");
                    gun.transform.SetParent(go.transform, false);
                    SoldierFlashlight lamp = SoldierFlashlight.For(go);
                    lamp.Feed(new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Atts = "flashlight", Gait = MoveProtocol.GAIT_LIGHT }, gun);
                    lamps.Add(lamp);
                }

                SoldierFlashlight.Allocate(Vector3.zero);
                CollectionAssert.AreEqual(new[] { true, true, true, true, false, false }, lamps.Select(l => l.RealLight.enabled).ToArray());
            }
            finally
            {
                foreach (GameObject go in soldiers) Object.DestroyImmediate(go);
                SoldierFlashlight.Allocate(Vector3.zero); // dọn danh sách tĩnh
            }
        }

        [Test]
        public void Glint_ShowsIntoTheLamp_ButNotThroughWalls()
        {
            var soldier = new GameObject("LightTestSoldier");
            var camGo = new GameObject("LightTestCamera");
            GameObject wall = null;
            try
            {
                var gun = new GameObject("gun");
                gun.transform.SetParent(soldier.transform, false);
                Camera cam = camGo.AddComponent<Camera>();
                cam.transform.SetPositionAndRotation(new Vector3(500f, 0.1f, 10f), Quaternion.Euler(0f, 180f, 0f));
                soldier.transform.position = new Vector3(500f, 0f, 0f);
                var motion = new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Atts = "flashlight", Gait = MoveProtocol.GAIT_LIGHT };

                bool Glint()
                {
                    SoldierFlashlight lamp = SoldierFlashlight.For(soldier);
                    lamp.CameraOverride = cam;
                    Physics.SyncTransforms();
                    System.Threading.Thread.Sleep(150); // nhịp dò tường 0,1 s
                    lamp.Feed(motion, gun);
                    return lamp.Lamp.Find("glint").GetComponent<MeshRenderer>().enabled;
                }

                Assert.IsTrue(Glint());
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = new Vector3(500f, 0f, 5f);
                wall.transform.localScale = new Vector3(6f, 6f, 0.3f);
                Assert.IsFalse(Glint());
            }
            finally
            {
                if (wall != null) Object.DestroyImmediate(wall);
                Object.DestroyImmediate(soldier);
                Object.DestroyImmediate(camGo);
                SoldierFlashlight.Allocate(Vector3.zero);
            }
        }

        [Test]
        public void LampBehindWall_DoesNotLightTheOtherSide()
        {
            var soldier = new GameObject("LightTestSoldier");
            var camGo = new GameObject("LightTestCamera");
            GameObject wall = null;
            try
            {
                var gun = new GameObject("gun");
                gun.transform.SetParent(soldier.transform, false);
                soldier.transform.position = new Vector3(500f, 0f, 0f);
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = new Vector3(500f, 0f, 2f);
                wall.transform.localScale = new Vector3(8f, 8f, 0.3f);
                Camera cam = camGo.AddComponent<Camera>();
                var motion = new RemoteSoldierMotion { Hp = 100f, Weapon = "m416", Atts = "flashlight", Gait = MoveProtocol.GAIT_LIGHT };

                Light Lamp(float camZ)
                {
                    cam.transform.position = new Vector3(500f, 0.1f, camZ);
                    SoldierFlashlight lamp = SoldierFlashlight.For(soldier);
                    lamp.CameraOverride = cam;
                    Physics.SyncTransforms();
                    System.Threading.Thread.Sleep(150);
                    lamp.Feed(motion, gun);
                    SoldierFlashlight.Allocate(cam.transform.position);
                    return lamp.RealLight;
                }

                Light behind = Lamp(8f); // camera bên kia tường
                Assert.IsFalse(behind.enabled);
                Light same = Lamp(-5f);
                Assert.IsTrue(same.enabled);
                Assert.Less(same.range, 3f, "tầm đèn dừng ở tường");
            }
            finally
            {
                if (wall != null) Object.DestroyImmediate(wall);
                Object.DestroyImmediate(soldier);
                Object.DestroyImmediate(camGo);
                SoldierFlashlight.Allocate(Vector3.zero);
            }
        }

        [Test]
        public void NearWall_DimsTheLamp()
        {
            float last = 0f;
            for (float d = 0f; d <= 40f; d += 0.25f)
            {
                float s = LampExposure.NearDim(d);
                Assert.GreaterOrEqual(s, last, $"đơn điệu ở {d} m");
                Assert.That(s, Is.InRange(1e-5f, 1f), $"{d} m");
                last = s;
            }

            Assert.AreEqual(1f, LampExposure.NearDim(15f));
            Assert.AreEqual(1f, LampExposure.NearDim((float)LampExposure.FullDistance - 0.01f), 0.01f, "không nhảy bậc");
            Assert.AreEqual(LampExposure.NearDim(0.1f), LampExposure.NearDim(0f), "sát tường thì kẹp lại");
        }

        [Test]
        public void PowerOffThenOn_ClearsMaterialOverrides()
        {
            var root = new GameObject("LightTestLab");
            var loaded = new LoadedMap();
            bool screenDark = LabStructure.ScreenDark;
            try
            {
                LabStructure.ScreenDark = false; // đường dự phòng: hạ màu bằng property block
                BoxPlacement[] boxes = LabLayout.Placed(0f, 0f, 0f, 0f);
                LabStructure lab = LabLayout.Place(root.transform, boxes, new bool[boxes.Length], loaded, null);
                MeshRenderer[] renderers = lab.GetComponentsInChildren<MeshRenderer>(true);
                int Overridden()
                {
                    var block = new MaterialPropertyBlock();
                    int n = 0;
                    foreach (MeshRenderer r in renderers)
                        for (int i = 0; i < r.sharedMaterials.Length; i++)
                        {
                            r.GetPropertyBlock(block, i);
                            if (!block.isEmpty) n++;
                        }
                    return n;
                }

                int before = Overridden();
                lab.SetPower(false);
                Assert.Greater(Overridden(), before);
                lab.SetPower(true);
                Assert.AreEqual(before, Overridden());
            }
            finally
            {
                LabStructure.ScreenDark = screenDark;
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void NoLamp_SendsNothing_AndRateIsLimited()
        {
            var s = new LightSwitch();
            Assert.IsFalse(s.Press(false, false, 10.0, out _));
            Assert.IsTrue(s.Press(true, false, 10.0, out bool on));
            Assert.IsTrue(on);
            Assert.IsTrue(s.Shown(true, false, 10.1), "phản hồi tức thì");
            Assert.IsFalse(s.Press(true, false, 10.1, out _), "nhịp 0,3 s");
            Assert.IsFalse(s.Shown(true, false, 12.0), "server không bật thì về theo server");
        }

        [Test]
        public void RepairHold_CancelsWhenLeavingOrHit()
        {
            var r = new RepairHold();
            Assert.AreEqual(true, r.Tick(true, true, true, 100, 0.1f));
            Assert.AreEqual(false, r.Tick(false, true, false, 100, 0.1f), "rời xa");
            Assert.AreEqual(0f, r.Progress);
            Assert.IsNull(r.Tick(false, true, true, 100, 0.1f), "phải nhấn lại");
            Assert.AreEqual(true, r.Tick(true, true, true, 100, 0.1f));
            Assert.AreEqual(false, r.Tick(false, true, true, 80, 0.1f), "trúng đạn");
        }
    }
}
