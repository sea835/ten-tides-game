using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>Lính khác đang bơi: gốc ở mặt nước − 1,3 m (như chân người chơi bơi); thân phải chìm, chỉ đầu và vai nhô, không "đứng" trên nước.</summary>
    public class SwimPoseTests
    {
        private const float RootY = -1.3f; // WaterLevel − SWIM_FLOAT
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) if (go != null) Object.DestroyImmediate(go);
            _created.Clear();
        }

        private SoldierAnimator Spawn()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            Assert.IsNotNull(prefab);
            GameObject go = Object.Instantiate(prefab, new Vector3(0f, RootY, 0f), Quaternion.identity);
            _created.Add(go);
            var anim = go.GetComponent<SoldierAnimator>();
            anim.EnsureInitialized();
            anim.SetGroundProbeSettings(Physics.DefaultRaycastLayers, false, cameraCull: false);
            return anim;
        }

        private static void Run(SoldierAnimator anim, RemoteSoldierMotion m)
        {
            anim.ApplyMotion(in m);
            double now = 1.0;
            for (int f = 0; f < 240; f++) { now += 1.0 / 60; anim.Step(1f / 60f, now); }
        }

        // Nguyên nhân: đứng bơi thì hông ở 1,04 m trên gốc, đầu ~+0,48 m trên mặt nước: nửa người nổi hẳn, như đứng trên mặt nước.
        [Test]
        public void IdleSwim_OnlyHeadAndShouldersAboveWater()
        {
            SoldierAnimator anim = Spawn();
            Run(anim, new RemoteSoldierMotion { Swimming = true, Speed = 0f, Hp = 100f, Weapon = "m416" });
            float head = anim.Rig.Head.position.y;
            Assert.That(head, Is.InRange(-0.1f, 0.35f), $"đầu ở y={head:F2} so với mặt nước 0 (mắt người chơi bơi: +0,15)");
            Assert.That(anim.Rig.Body.position.y, Is.LessThan(-0.05f), "gốc thân phải chìm");
        }

        [Test]
        public void MovingSwim_BodyAwashHeadAtSurface()
        {
            SoldierAnimator anim = Spawn();
            Run(anim, new RemoteSoldierMotion { Swimming = true, Moving = true, Speed = 2f, Hp = 100f, Weapon = "m416" });
            Assert.That(anim.Rig.Head.position.y, Is.InRange(-0.25f, 0.35f));
            Assert.That(anim.Rig.Body.position.y, Is.LessThan(-0.3f));
        }

        [Test]
        public void SwimDrop_IsZeroOnLand()
        {
            Assert.AreEqual(0f, SoldierAnimator.SwimDrop(0f, 0f));
            Assert.AreEqual(0.3f, SoldierAnimator.SwimDrop(1f, 0f), 1e-5f);
            Assert.AreEqual(0.1f, SoldierAnimator.SwimDrop(1f, 1.3f), 1e-5f);
        }
    }
}
