using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Core.Combat;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class SoldierWoundPoseTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) if (go != null) Object.DestroyImmediate(go);
            _created.Clear();
        }

        /// <summary>Đi 2 s với cùng hạt ngẫu nhiên rồi trả tư thế cục bộ của mọi xương.</summary>
        private (Quaternion[] rot, Vector3[] pos, SoldierAnimator anim) Walk(int wounds, bool moving = true, string weapon = "m416")
        {
            TearDown();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            GameObject go = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _created.Add(go);
            var anim = go.GetComponent<SoldierAnimator>();
            anim.SeedForTest(12345);
            var motion = new RemoteSoldierMotion { Hp = 100f, Team = "blue", Weapon = weapon, Reload = -1f, Moving = moving, Speed = moving ? 2.5f : 0f, Wounds = wounds, Self = true };
            for (int f = 0; f < 120; f++)
            {
                go.transform.position = new Vector3(0f, 0f, moving ? f * 2.5f / 60f : 0f);
                anim.ApplyMotion(in motion);
                anim.Step(1f / 60f, 10.0 + f / 60.0);
            }
            var rot = new Quaternion[SoldierRig.BoneCount];
            var pos = new Vector3[SoldierRig.BoneCount];
            for (int i = 0; i < SoldierRig.BoneCount; i++)
            {
                rot[i] = anim.Rig.GetBone(i).localRotation;
                pos[i] = anim.Rig.GetBone(i).localPosition;
            }
            return (rot, pos, anim);
        }

        private static float Difference((Quaternion[] rot, Vector3[] pos, SoldierAnimator anim) a, (Quaternion[] rot, Vector3[] pos, SoldierAnimator anim) b)
        {
            float max = 0f;
            for (int i = 0; i < a.rot.Length; i++)
            {
                max = Mathf.Max(max, Quaternion.Angle(a.rot[i], b.rot[i]));
                max = Mathf.Max(max, (a.pos[i] - b.pos[i]).magnitude * 100f);
            }
            return max;
        }

        [Test]
        public void NoPoseBits_PoseIsUnchanged()
        {
            var healthy = Walk(0);
            Assert.AreEqual(0f, healthy.anim.WoundLayerWeight);
            Assert.IsFalse(healthy.anim.Limp.Active);
            // Bit không đổi dáng (thân chảy máu, garô, mức chảy) phải cho đúng tư thế của người lành.
            var bleeding = Walk(WoundState.Bits.Torso | WoundState.Bits.Tourniquet | (3 << WoundState.Bits.BleedShift));
            Assert.Less(Difference(healthy, bleeding), 0.01f);
        }

        [Test]
        public void Tourniquet_PlaysOnlyWhenBitAppears()
        {
            var already = Walk(WoundState.Bits.LegL | WoundState.Bits.Tourniquet, moving: false);
            Assert.AreEqual(0f, already.anim.TourniquetWeight);

            var hurt = Walk(WoundState.Bits.LegL, moving: false);
            var motion = new RemoteSoldierMotion { Hp = 100f, Team = "blue", Weapon = "m416", Reload = -1f, Self = true, Wounds = WoundState.Bits.LegL | WoundState.Bits.Tourniquet };
            hurt.anim.ApplyMotion(in motion);
            for (int f = 0; f < 20; f++) hurt.anim.Step(1f / 60f, 20.0 + f / 60.0);
            Assert.Greater(hurt.anim.TourniquetWeight, 0.9f);
            for (int f = 0; f < 90; f++) hurt.anim.Step(1f / 60f, 21.0 + f / 60.0);
            Assert.AreEqual(0f, hurt.anim.TourniquetWeight);
        }

        [TestCase(WoundState.Bits.LostArmL, true)]
        [TestCase(WoundState.Bits.LostArmR, false)]
        public void Tourniquet_FreeHandStaysOnStump(int lost, bool leftLost)
        {
            var hurt = Walk(lost, moving: false, weapon: "p92");
            var motion = new RemoteSoldierMotion { Hp = 100f, Team = "blue", Weapon = "p92", Reload = -1f, Self = true, Wounds = lost | WoundState.Bits.Tourniquet };
            hurt.anim.ApplyMotion(in motion);
            SoldierRig rig = hurt.anim.Rig;
            for (int f = 0; f < 50; f++)
            {
                hurt.anim.Step(1f / 60f, 20.0 + f / 60.0);
                if (f < 15) continue; // tay còn đang đưa tới
                Vector3 stump = Vector3.Lerp((leftLost ? rig.UpperL : rig.UpperR).position, (leftLost ? rig.ForeL : rig.ForeR).position, 0.6f);
                Assert.Less(Vector3.Distance((leftLost ? rig.HandR : rig.HandL).position, stump), 0.15f, "khung " + f);
            }
        }

        [Test]
        public void LegAndArmBits_ChangePose()
        {
            var healthy = Walk(0);
            var limping = Walk(WoundState.Bits.LegR);
            Assert.IsTrue(limping.anim.Limp.Active);
            Assert.AreEqual(-1, limping.anim.Limp.Side);

            var oneLeg = Walk(WoundState.Bits.LostLegL, moving: false);
            Assert.AreEqual(1f, oneLeg.anim.WoundLayerWeight);
            Assert.AreEqual(1f, oneLeg.anim.CrutchWeight, "đứng không ngắm thì chống súng");

            var still = Walk(0, moving: false, weapon: "p92");
            var oneArm = Walk(WoundState.Bits.LostArmR, moving: false, weapon: "p92");
            Assert.Greater(Difference(still, oneArm), 5f);
            Assert.Greater(Difference(healthy, limping), 1f);
        }
    }
}
