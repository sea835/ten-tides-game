using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class SelfBodyTests
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] == null) continue;
                var anim = _created[i].GetComponent<SoldierAnimator>();
                if (anim != null) anim.ResetAnimatorState();
                Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
        }

        private RemotePlayers CreateSetup(out GameObject localPlayer, out GameObject capsule, out MeshRenderer capsuleRenderer)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(prefab, SoldierPrefabPath);

            localPlayer = new GameObject("LocalPlayer");
            _created.Add(localPlayer);

            capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "Capsule";
            capsule.transform.SetParent(localPlayer.transform, false);
            capsule.transform.localPosition = new Vector3(0f, 1f, 0f);
            capsuleRenderer = capsule.GetComponent<MeshRenderer>();
            Assert.IsNotNull(capsuleRenderer);
            Assert.IsTrue(capsuleRenderer.enabled);

            var netGo = new GameObject("RemotePlayers");
            _created.Add(netGo);
            var rp = netGo.AddComponent<RemotePlayers>();
            rp.SetTestContext(prefab, capsule, "local-1");
            return rp;
        }

        [Test]
        public void SpawningLocalPlayer_CreatesOneSelfSoldier_RemoteCountZero_DisablesCapsuleRenderer()
        {
            RemotePlayers rp = CreateSetup(out _, out GameObject capsule, out MeshRenderer capsuleRenderer);
            var player = new PlayerState { alive = true, hp = 100, maxHp = 100 };

            rp.TestNotifyPlayerAdded("local-1", player);

            Assert.IsNotNull(rp.SelfBody);
            StringAssert.StartsWith("Player_local-1_", rp.SelfBody.name);
            Assert.AreEqual(rp.transform, rp.SelfBody.transform.parent);
            Assert.AreEqual(1, rp.transform.childCount);
            Assert.AreEqual(0, rp.RemoteCount);
            Assert.IsFalse(capsuleRenderer.enabled);
            Assert.IsTrue(capsule.GetComponent<CapsuleCollider>().enabled);
        }

        [Test]
        public void SpawningLocalPlayer_WithNullCapsuleRoot_LeavesFeatureOff()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(prefab, SoldierPrefabPath);

            var netGo = new GameObject("RemotePlayers");
            _created.Add(netGo);
            var rp = netGo.AddComponent<RemotePlayers>();
            rp.SetTestContext(prefab, null, "local-1");

            rp.TestNotifyPlayerAdded("local-1", new PlayerState { alive = true, hp = 100, maxHp = 100 });

            Assert.IsNull(rp.SelfBody);
            Assert.AreEqual(0, rp.RemoteCount);
        }

        [Test]
        public void Visibility_FollowsCapsuleActiveState_AndCopiesParentPose()
        {
            RemotePlayers rp = CreateSetup(out GameObject localPlayer, out GameObject capsule, out _);
            Vector3 targetPos = new Vector3(12f, 3f, -5f);
            Quaternion targetRot = Quaternion.Euler(0f, 45f, 0f);
            localPlayer.transform.SetPositionAndRotation(targetPos, targetRot);

            var state = new IslandState();
            var player = new PlayerState { alive = true, hp = 100, maxHp = 100 };
            state.players["local-1"] = player;

            rp.TestNotifyPlayerAdded("local-1", player);

            capsule.SetActive(false);
            rp.TestStep(state, 1f / 60f, 1.0);
            Assert.IsFalse(rp.SelfBody.activeSelf);

            capsule.SetActive(true);
            rp.TestStep(state, 1f / 60f, 1.0 + 1.0 / 60.0);
            Assert.IsTrue(rp.SelfBody.activeSelf);
            Assert.Less(Vector3.Distance(targetPos, rp.SelfBody.transform.position), 1e-4f);
            Assert.Less(Quaternion.Angle(targetRot, rp.SelfBody.transform.rotation), 1e-3f);
        }

        [Test]
        public void RemovingLocalPlayer_DestroysSelfSoldier_AndReenablesCapsuleRenderer()
        {
            RemotePlayers rp = CreateSetup(out _, out _, out MeshRenderer capsuleRenderer);
            var player = new PlayerState { alive = true, hp = 100, maxHp = 100 };

            rp.TestNotifyPlayerAdded("local-1", player);
            Assert.IsNotNull(rp.SelfBody);
            Assert.IsFalse(capsuleRenderer.enabled);

            rp.TestNotifyPlayerRemoved("local-1", player);
            Assert.IsNull(rp.SelfBody);
            Assert.AreEqual(0, rp.transform.childCount);
            Assert.IsTrue(capsuleRenderer.enabled);
        }

        [Test]
        public void SoldierAnimator_WithSelfTrue_WhileMoving_NeverAddsSoldierFootsteps()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(prefab, SoldierPrefabPath);

            GameObject go = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _created.Add(go);
            var anim = go.GetComponent<SoldierAnimator>();
            Assert.IsNotNull(anim);
            anim.EnsureInitialized();
            anim.SetGroundProbeSettings(Physics.DefaultRaycastLayers, false);

            double now = 1.0;
            var airMotion = new RemoteSoldierMotion
            {
                Moving = true,
                Airborne = true,
                Vy = -8f,
                Speed = 5f,
                Hp = 100f,
                Weapon = "awm",
                Aiming = true,
                Self = true,
            };
            anim.ApplyMotion(in airMotion);
            for (int i = 0; i < 3; i++)
            {
                now += 1.0 / 60.0;
                anim.Step(1f / 60f, now);
            }

            var walkMotion = new RemoteSoldierMotion
            {
                Moving = true,
                Airborne = false,
                Vy = 0f,
                Speed = 5f,
                Hp = 100f,
                Weapon = "awm",
                Aiming = true,
                Self = true,
            };
            anim.ApplyMotion(in walkMotion);
            for (int i = 0; i < 10; i++)
            {
                now += 1.0 / 60.0;
                anim.Step(1f / 60f, now);
            }

            Assert.IsNull(go.GetComponent<SoldierFootsteps>(), "Self body must not add SoldierFootsteps");
            Assert.IsNull(go.GetComponent<ScopeGlint>(), "Self body must not add ScopeGlint");
        }
    }
}
