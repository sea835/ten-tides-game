using System;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode
{
    /// <summary>Chân theo mocap (W26). Cần asset của SoldierGaitBake.</summary>
    public class SoldierGaitTests
    {
        private const float Dt = 1f / 60f;
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        private SoldierAnimator Spawn()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            _go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab"));
            var a = _go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(0, false);
            return a;
        }

        [Test]
        public void EightDirections_ThreeSpeeds_PlantedFootDoesNotSlip_KneesForward()
        {
            Assert.IsNotNull(SoldierGaitSet.Default, "chạy menu Ten Tides/Animations/Bake Soldier Gait");
            foreach (float speed in new[] { 1.4f, 3.5f, 6f })
                for (int dir = 0; dir < 8; dir++)
                {
                    SoldierAnimator a = Spawn();
                    var m = new RemoteSoldierMotion { Moving = true, Speed = speed, Hp = 100f, Weapon = "m416", Reload = -1f };
                    a.ApplyMotion(in m);
                    Vector3 v = Quaternion.Euler(0f, dir * 45f, 0f) * Vector3.forward * speed;
                    var anchor = new Vector3[2];
                    var was = new bool[2];
                    int planted = 0;
                    string at = $"speed {speed} dir {dir * 45}";
                    for (int f = 0; f < 60 + 120; f++)
                    {
                        a.transform.position += v * Dt;
                        a.Step(Dt, 1.0 + f * Dt);
                        for (int s = 0; s < 2; s++)
                        {
                            Transform foot = s == 0 ? a.Rig.FootL : a.Rig.FootR;
                            Transform shin = s == 0 ? a.Rig.ShinL : a.Rig.ShinR;
                            Assert.IsFalse(float.IsNaN(foot.position.x + foot.position.y + foot.position.z), "NaN " + at);
                            Vector3 bend = shin.localRotation * Vector3.down;
                            Assert.Less(bend.z, 0.09f, "gối gập ngược " + at);
                            bool down = f >= 60 && a.FootPlanted(s == 0 ? 1 : -1);
                            if (down)
                            {
                                if (!was[s]) anchor[s] = foot.position;
                                planted++;
                                Vector3 d = foot.position - anchor[s];
                                Assert.Less(new Vector2(d.x, d.z).magnitude, 0.03f, "chân trụ trượt " + at);
                            }
                            was[s] = down;
                        }
                    }
                    Assert.Greater(planted, 30, "gần như không lúc nào chân khoá được: " + at);
                }
        }

        [Test]
        public void Run_FlightIsLow_CrouchWalk_FeetSkim()
        {
            Assert.IsNotNull(SoldierGaitSet.Default, "chạy menu Ten Tides/Animations/Bake Soldier Gait");
            foreach (var c in new (float speed, bool crouch)[] { (3f, false), (4f, false), (5f, false), (6f, false), (7f, false), (1.4f, true) })
            {
                SoldierAnimator a = Spawn();
                var m = new RemoteSoldierMotion { Moving = true, Crouching = c.crouch, Speed = c.speed, Hp = 100f, Weapon = "m416", Reload = -1f };
                a.ApplyMotion(in m);
                float flight = 0f, lowest = 0f, highest = 0f;
                for (int f = 0; f < 60 + 180; f++)
                {
                    a.transform.position += Vector3.forward * (c.speed * Dt);
                    a.Step(Dt, 1.0 + f * Dt);
                    if (f < 60) continue;
                    float l = a.Rig.FootL.position.y - SoldierAnimator.ANKLE_Y, r = a.Rig.FootR.position.y - SoldierAnimator.ANKLE_Y;
                    lowest = Mathf.Max(lowest, Mathf.Min(l, r));
                    highest = Mathf.Max(highest, Mathf.Max(l, r));
                    if (!a.FootPlanted(1) && !a.FootPlanted(-1)) flight = Mathf.Max(flight, Mathf.Min(l, r));
                }
                if (c.crouch) Assert.Less(highest, 0.16f, "ngồi đi nhấc chân quá cao");
                else
                {
                    Assert.Less(lowest, 0.10f, $"{c.speed} m/s: bay quá cao");
                    Assert.Greater(flight, 0.02f, $"{c.speed} m/s: mất khoảnh khắc rời đất");
                }
            }
        }

        [Test]
        public void SpeedChange_PhaseContinuous_AndStandingStillIsFinite()
        {
            Assert.IsNotNull(SoldierGaitSet.Default, "chạy menu Ten Tides/Animations/Bake Soldier Gait");
            SoldierAnimator a = Spawn();
            double prev = 0;
            for (int f = 0; f < 300; f++)
            {
                float speed = f < 100 ? 1.4f : f < 200 ? 6f : 0f;
                var m = new RemoteSoldierMotion { Moving = speed > 0f, Speed = speed, Hp = 100f, Reload = -1f };
                a.ApplyMotion(in m);
                a.transform.position += Vector3.forward * (speed * Dt);
                a.Step(Dt, 1.0 + f * Dt);
                double p = a.GaitPhase01;
                if (f > 0)
                {
                    double step = p - prev - Math.Floor(p - prev);
                    Assert.Less(step, 0.12, $"pha nhảy ở khung {f}");
                }
                prev = p;
                Assert.IsFalse(float.IsNaN(a.Rig.FootL.position.y), "NaN");
            }
            Assert.AreEqual(0f, a.GaitClipWeight, 1e-3f, "đứng yên thì trả về tư thế đứng cũ");
        }
    }
}
