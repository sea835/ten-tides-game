using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>Lính cầm súng (góc nhìn ba): lòng bàn tay trái nằm trên ốp lót ở đứng, đi, chạy; khuỷu không duỗi thẳng khi chạy.</summary>
    public sealed class SoldierHandHoldTests
    {
        private const float Dt = 1f / 60f;
        private GameObject _go;
        private double _now = 1.0;

        [TearDown]
        public void TearDown()
        {
            if (_go == null) return;
            _go.GetComponent<SoldierAnimator>().ResetAnimatorState();
            Object.DestroyImmediate(_go);
            SoldierFootFx.Dispose();
        }

        // Trọng tâm bàn tay (kể cả ngón) trong hệ xương hand_L: trọng tâm các đỉnh da/găng gắn chủ yếu vào xương đó.
        private static Vector3 PalmLocal(GameObject go, Transform hand)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (SkinnedMeshRenderer r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                int h = System.Array.IndexOf(r.bones, hand);
                if (h < 0 || r.sharedMesh == null || r.name == SoldierGear.RendererName) continue;
                Vector3[] v = r.sharedMesh.vertices;
                BoneWeight[] w = r.sharedMesh.boneWeights;
                Matrix4x4 bind = r.sharedMesh.bindposes[h];
                for (int i = 0; i < w.Length; i++)
                {
                    if (w[i].boneIndex0 != h || w[i].weight0 < 0.5f) continue;
                    sum += bind.MultiplyPoint3x4(v[i]);
                    n++;
                }
            }
            Assert.Greater(n, 0, "không thấy đỉnh bàn tay trái");
            return sum / n;
        }

        [TestCase("m416", 0f, false)]
        [TestCase("m416", 1.4f, false)]
        [TestCase("m416", 8f, true)]
        [TestCase("sks", 0f, false)]
        [TestCase("sks", 1.4f, false)]
        [TestCase("sks", 8f, true)]
        [TestCase("akm", 8f, true)]
        [TestCase("m249", 8f, true)]
        public void LeftPalm_OnHandguard(string gunId, float speed, bool running)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            _go = Object.Instantiate(prefab);
            var a = _go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(0, false);
            a.ApplyMotion(new RemoteSoldierMotion { Speed = speed, Moving = speed > 0f, Running = running, Hp = 100f, Weapon = gunId, Reload = -1f });
            Vector3 palmLocal = SoldierAnimator.PalmL;
            Vector3 handCentre = PalmLocal(_go, a.Rig.HandL);
            Assert.Less(Vector3.Distance(palmLocal, handCentre), 0.06f, "PalmL phải nằm trong bàn tay: " + handCentre);
            Vector3 p = WeaponMetrics.GetSpec(gunId).Support;
            float maxDist = 0f, sumDist = 0f, maxElbow = 0f, minElbow = 180f;
            int samples = 0;
            for (int f = 0; f < 240; f++)
            {
                _now += Dt;
                _go.transform.position += _go.transform.forward * (speed * Dt);
                a.Step(Dt, _now);
                if (f < 120) continue;
                Transform gun = a.Rig.Body.Find("Weapon_" + gunId);
                Assert.IsNotNull(gun, "không thấy súng trên lính");
                Vector3 palm = a.Rig.HandL.TransformPoint(palmLocal);
                // Đoạn ốp lót quanh điểm đỡ, dọc trục súng.
                Vector3 s0 = gun.TransformPoint(new Vector3(-p.x, p.y, p.z - 0.09f));
                Vector3 s1 = gun.TransformPoint(new Vector3(-p.x, p.y, p.z + 0.07f));
                float t = Mathf.Clamp01(Vector3.Dot(palm - s0, s1 - s0) / (s1 - s0).sqrMagnitude);
                float d = Vector3.Distance(palm, Vector3.Lerp(s0, s1, t));
                float elbow = Vector3.Angle(a.Rig.UpperL.position - a.Rig.ForeL.position, a.Rig.HandL.position - a.Rig.ForeL.position);
                maxDist = Mathf.Max(maxDist, d);
                sumDist += d;
                maxElbow = Mathf.Max(maxElbow, elbow);
                minElbow = Mathf.Min(minElbow, elbow);
                samples++;
            }
            Transform g = a.Rig.Body.Find("Weapon_" + gunId);
            Debug.Log($"[HandHold] {gunId} v={speed} palm→ốp lót max={maxDist:F3} tb={sumDist / samples:F3} m; khuỷu {minElbow:F0}–{maxElbow:F0}°; " +
                      $"vai→điểm đỡ={Vector3.Distance(a.Rig.UpperL.position, g.TransformPoint(new Vector3(-p.x, p.y, p.z))):F3} palmLocal={palmLocal:F3} " +
                      $"súng(torso)={a.Rig.Torso.InverseTransformPoint(g.position):F3} nòng={a.Rig.Torso.InverseTransformDirection(g.forward):F2}");
            Assert.LessOrEqual(maxDist, 0.06f, "lòng bàn tay trái rời ốp lót");
            if (running) Assert.LessOrEqual(maxElbow, 150f, "khuỷu trái duỗi thẳng khi chạy");
        }
    }
}
