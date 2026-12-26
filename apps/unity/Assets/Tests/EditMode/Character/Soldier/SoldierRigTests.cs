using System.Linq;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>W25 1A.1: bộ xương Humanoid đầy đủ, trọng số chuẩn, pivot cũ không đổi, avatar hợp lệ, ngón gập khi cầm súng.</summary>
    public sealed class SoldierRigTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go == null) return;
            _go.GetComponent<SoldierAnimator>().ResetAnimatorState();
            Object.DestroyImmediate(_go);
            SoldierFootFx.Dispose();
        }

        private SoldierAnimator Spawn()
        {
            _go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab"));
            var a = _go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(0, false);
            return a;
        }

        [Test]
        public void Skeleton_HasAllBones_WeightsNormalised()
        {
            SoldierRig rig = Spawn().Rig;
            for (int i = 0; i < SoldierRig.ExtraBoneNames.Length; i++) Assert.IsNotNull(rig.Extra(i), SoldierRig.ExtraBoneNames[i]);
            SkinnedMeshRenderer smr = rig.BodyRenderer;
            Assert.AreEqual(SoldierRig.BoneCount + SoldierRig.ExtraBoneNames.Length, smr.bones.Length);
            Assert.IsTrue(smr.bones.All(b => b != null));
            Assert.AreEqual(smr.bones.Length, smr.sharedMesh.bindposes.Length);
            foreach (BoneWeight w in smr.sharedMesh.boneWeights)
                Assert.AreEqual(1f, w.weight0 + w.weight1 + w.weight2 + w.weight3, 0.01f);
        }

        [Test]
        public void OldPivots_Unmoved()
        {
            SoldierRig rig = Spawn().Rig;
            float x = 0.195f;
            var expected = new[]
            {
                ("torso", 0f, 1.0f), ("head", 0f, 1.55f), ("hips", 0f, 0f), ("body", 0f, 0f),
                ("thigh_L", -0.095f, 0.93f), ("shin_L", -0.095f, 0.50f), ("foot_L", -0.095f, 0.09f),
                ("thigh_R", 0.095f, 0.93f), ("shin_R", 0.095f, 0.50f), ("foot_R", 0.095f, 0.09f),
                ("upper_L", -x, 1.44f), ("fore_L", -x, 1.15f), ("hand_L", -x, 0.89f),
                ("upper_R", x, 1.44f), ("fore_R", x, 1.15f), ("hand_R", x, 0.89f),
            };
            foreach (var (name, px, py) in expected)
            {
                Transform t = rig.GetBone(System.Array.IndexOf(SoldierRig.BoneNames, name));
                Vector3 p = rig.transform.InverseTransformPoint(t.position);
                Assert.Less(Vector3.Distance(p, new Vector3(px, py, 0f)), 0.001f, name + " " + p.ToString("F4"));
                Assert.Less(Quaternion.Angle(Quaternion.identity, t.rotation), 0.01f, name);
            }
        }

        [Test]
        public void HumanoidAvatar_Valid()
        {
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>("Assets/Models/Soldier/SoldierAvatar.asset");
            Assert.IsNotNull(avatar);
            Assert.IsTrue(avatar.isValid && avatar.isHuman);
        }

        [TestCase("m416")]
        [TestCase("akm")]
        [TestCase("awm")]
        public void LeftHand_StandingAndProne_PalmOnHandguard(string gun)
        {
            SoldierAnimator a = Spawn();
            Vector3 support = WeaponMetrics.SupportOffset(WeaponMetrics.GetSpec(gun), null);
            double now = 1.0;
            foreach (bool prone in new[] { false, true })
            {
                a.ResetAnimatorState();
                a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = gun, Reload = -1f, Prone = prone });
                for (int f = 0; f < 120; f++) a.Step(1f / 60f, now += 1.0 / 60.0);
                Vector3 palm = a.Rig.Body.Find("Weapon_" + gun).InverseTransformPoint(a.Rig.HandL.TransformPoint(SoldierAnimator.PalmL));
                // Được trượt lùi dọc ốp lót tối đa 9 cm khi với không tới; ngoài đoạn đó là hụt tay (ngón đâm vào hộp khoá nòng).
                var onGuard = new Vector3(-support.x, support.y, Mathf.Clamp(palm.z, support.z - 0.09f, support.z));
                Assert.Less(Vector3.Distance(palm, onGuard), 0.01f, $"nằm={prone}: lòng tay trái {palm:F3}, ốp lót {support:F3}");
            }
        }

        [TestCase("m416")]
        [TestCase("deagle")]
        public void Fingers_CurlTowardPalm_WhenHoldingGun(string gun)
        {
            SoldierAnimator a = Spawn();
            Transform Tip(string n) => _go.GetComponentsInChildren<Transform>(true).First(t => t.name == n);
            Transform tipL = Tip("middle3_L"), tipR = Tip("middle3_R"), trigger = Tip("index1_R");
            Vector3 restL = a.Rig.HandL.InverseTransformPoint(tipL.position), restR = a.Rig.HandR.InverseTransformPoint(tipR.position);
            a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = gun, Reload = -1f });
            a.Step(1f / 60f, 1.0);
            // trái: lòng +x; phải: lòng −x
            Assert.Greater(a.Rig.HandL.InverseTransformPoint(tipL.position).x, restL.x + 0.02f, "ngón trái không ôm vào");
            Assert.Less(a.Rig.HandR.InverseTransformPoint(tipR.position).x, restR.x - 0.02f, "ngón phải không nắm");
            Assert.Greater(Quaternion.Angle(Quaternion.identity, Tip("middle2_R").localRotation),
                           Quaternion.Angle(Quaternion.identity, trigger.localRotation), "ngón trỏ để ở cò, gập ít hơn");

            a.ResetAnimatorState();
            a.ApplyMotion(new RemoteSoldierMotion { Hp = 100f, Weapon = "", Reload = -1f });
            a.Step(1f / 60f, 2.0);
            Assert.That(Quaternion.Angle(Quaternion.identity, Tip("middle2_R").localRotation), Is.InRange(10f, 45f), "tay không khép tự nhiên");
        }
    }
}
