using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Core.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace TenTides.Tests.EditMode
{
    public class SoldierAnimatorTests
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private readonly List<GameObject> _created = new List<GameObject>();
        private GameObject _soldierPrefab;

        [SetUp]
        public void SetUp()
        {
            _soldierPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(_soldierPrefab, $"Missing prefab at {SoldierPrefabPath}");
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();
        }

        private GameObject CreateGround(float size = 200f, float y = 0f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "TestGround";
            go.transform.position = new Vector3(0f, y - 0.5f, 0f);
            go.transform.localScale = new Vector3(size, 1f, size);
            _created.Add(go);
            Physics.SyncTransforms();
            return go;
        }

        private SoldierAnimator SpawnSoldier(Vector3 pos, float yawDeg = 0f, bool groundIk = true)
        {
            GameObject go = UnityEngine.Object.Instantiate(_soldierPrefab, pos, Quaternion.Euler(0f, yawDeg, 0f));
            go.name = "TestSoldier";
            _created.Add(go);
            var anim = go.GetComponent<SoldierAnimator>();
            Assert.IsNotNull(anim, "Soldier.prefab must have SoldierAnimator");
            anim.EnsureInitialized();
            anim.SetGroundProbeSettings(Physics.DefaultRaycastLayers, groundIk, cameraCull: false);
            return anim;
        }

        private static float LowestFootPointY(Transform foot)
        {
            // Gót và mũi đế giày tính từ tâm cổ chân (sole tại y = -0.085, mũi tại z = +0.15).
            Vector3 heel = foot.TransformPoint(new Vector3(0f, -0.085f, -0.05f));
            Vector3 mid = foot.TransformPoint(new Vector3(0f, -0.085f, 0.04f));
            Vector3 toe = foot.TransformPoint(new Vector3(0f, -0.085f, 0.15f));
            return Mathf.Min(heel.y, Mathf.Min(mid.y, toe.y));
        }

        private static void AssertAllBonesFiniteAndNatural(SoldierRig rig, string context)
        {
            for (int i = 0; i < SoldierRig.BoneCount; i++)
            {
                Transform b = rig.GetBone(i);
                Assert.IsNotNull(b, $"Bone {i} missing ({context})");
                Vector3 p = b.position;
                Quaternion q = b.rotation;
                Assert.IsFalse(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z), $"NaN position on {b.name} ({context})");
                Assert.IsFalse(float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w), $"NaN rotation on {b.name} ({context})");
            }
        }

        private static float SignedXAngleRad(Quaternion q)
        {
            Vector3 v = q * Vector3.down;
            return Mathf.Atan2(-v.z, -v.y); // dương = gập ra sau (gối), âm = gập ra trước (khuỷu)
        }

        [Test]
        public void PrefabRig_FindsAll16Bones_AndRestPoseIsValid()
        {
            SoldierAnimator anim = SpawnSoldier(Vector3.zero);
            Assert.IsTrue(anim.Rig.AllBonesValid, "SoldierRig should find all 16 bones from soldier_rig.py");
            for (int i = 0; i < SoldierRig.BoneCount; i++)
            {
                Transform b = anim.Rig.GetBone(i);
                Assert.AreEqual(SoldierRig.BoneNames[i], b.name);
            }
        }

        [Test]
        public void WalkRunCrouchProne_FeetDoNotPenetrateGround_AndJointsDoNotInvert()
        {
            CreateGround();
            SoldierAnimator anim = SpawnSoldier(Vector3.zero);
            const float dt = 1f / 60f;
            double now = 1.0;

            void RunPhase(string label, RemoteSoldierMotion motion, float speedZ, int frames)
            {
                anim.ApplyMotion(in motion);
                for (int f = 0; f < frames; f++)
                {
                    Vector3 p = anim.transform.position;
                    p.z += speedZ * dt;
                    anim.transform.position = p;
                    now += dt;
                    anim.Step(dt, now);

                    AssertAllBonesFiniteAndNatural(anim.Rig, $"{label} frame {f}");

                    if (f > 10)
                    {
                        float minL = LowestFootPointY(anim.Rig.FootL);
                        float minR = LowestFootPointY(anim.Rig.FootR);
                        Assert.Greater(minL, -0.02f, $"{label} frame {f}: Left foot penetrated ground ({minL:F4} m)");
                        Assert.Greater(minR, -0.02f, $"{label} frame {f}: Right foot penetrated ground ({minR:F4} m)");

                        // Kiểm tra khớp gối không gập ngược (gập ra sau >= -5 độ).
                        float kneeL = SignedXAngleRad(anim.Rig.ShinL.localRotation);
                        float kneeR = SignedXAngleRad(anim.Rig.ShinR.localRotation);
                        Assert.GreaterOrEqual(kneeL, -0.09f, $"{label} frame {f}: Left knee hyperextended ({kneeL:F3} rad)");
                        Assert.GreaterOrEqual(kneeR, -0.09f, $"{label} frame {f}: Right knee hyperextended ({kneeR:F3} rad)");

                        // Kiểm tra khớp khuỷu tay không gập ngược (gập ra trước <= +5 độ).
                        float elbowL = SignedXAngleRad(anim.Rig.ForeL.localRotation);
                        float elbowR = SignedXAngleRad(anim.Rig.ForeR.localRotation);
                        Assert.LessOrEqual(elbowL, 0.09f, $"{label} frame {f}: Left elbow inverted ({elbowL:F3} rad)");
                        Assert.LessOrEqual(elbowR, 0.09f, $"{label} frame {f}: Right elbow inverted ({elbowR:F3} rad)");
                    }
                }
            }

            RunPhase("IdleStand", new RemoteSoldierMotion { Speed = -1f, Hp = 100f, Weapon = "m416" }, 0f, 60);
            RunPhase("Walk", new RemoteSoldierMotion { Moving = true, Speed = -1f, Hp = 100f, Weapon = "m416" }, 1.4f, 150);
            RunPhase("Run", new RemoteSoldierMotion { Moving = true, Running = true, Speed = -1f, Hp = 100f, Weapon = "m416" }, 5.5f, 150);
            RunPhase("CrouchIdle", new RemoteSoldierMotion { Crouching = true, Speed = -1f, Hp = 100f, Weapon = "m416" }, 0f, 90);
            RunPhase("CrouchWalk", new RemoteSoldierMotion { Moving = true, Crouching = true, Speed = -1f, Hp = 100f, Weapon = "m416" }, 1.4f, 120);
            RunPhase("ProneIdle", new RemoteSoldierMotion { Prone = true, Speed = -1f, Hp = 100f, Weapon = "m416" }, 0f, 90);
            RunPhase("ProneCrawl", new RemoteSoldierMotion { Moving = true, Prone = true, Speed = -1f, Hp = 100f, Weapon = "m416" }, 0.9f, 120);
        }

        [Test]
        public void Walk_StanceFootSlip_IsBelow3cm()
        {
            CreateGround();
            SoldierAnimator anim = SpawnSoldier(Vector3.zero, groundIk: false);
            const float dt = 1f / 60f;
            const float walkSpeed = 1.4f;
            double now = 1.0;

            var motion = new RemoteSoldierMotion { Moving = true, Speed = walkSpeed, Hp = 100f };
            anim.ApplyMotion(in motion);

            // Warmup để đạt tốc độ ổn định.
            for (int f = 0; f < 90; f++)
            {
                anim.transform.position += Vector3.forward * (walkSpeed * dt);
                now += dt;
                anim.Step(dt, now);
            }

            // Đo độ trượt khi bàn chân trái chạm đất phẳng (cổ chân ở gần ANKLE_Y = 0.09 m).
            bool trackingStance = false;
            Vector2 stanceStartXZ = Vector2.zero;
            float maxSlip = 0f;
            int stanceSamples = 0;

            for (int f = 0; f < 180; f++)
            {
                anim.transform.position += Vector3.forward * (walkSpeed * dt);
                now += dt;
                anim.Step(dt, now);

                Vector3 footPos = anim.Rig.FootL.position;
                bool flatStance = footPos.y <= SoldierAnimator.ANKLE_Y + 0.012f;
                if (flatStance)
                {
                    Vector2 xz = new Vector2(footPos.x, footPos.z);
                    if (!trackingStance)
                    {
                        trackingStance = true;
                        stanceStartXZ = xz;
                    }
                    else
                    {
                        float slip = Vector2.Distance(xz, stanceStartXZ);
                        if (slip > maxSlip) maxSlip = slip;
                        stanceSamples++;
                    }
                }
                else
                {
                    trackingStance = false;
                }
            }

            Assert.Greater(stanceSamples, 15, "Should observe flat stance samples during walk");
            Assert.Less(maxSlip, 0.03f, $"Stance foot slipped {maxSlip * 100f:F2} cm (>= 3 cm)");
        }

        [Test]
        public void GroundProbeIK_RaisesFootOntoStepBox()
        {
            CreateGround();
            // Hộp bậc thang bên trái (x = -0.15, mặt trên y = 0.20).
            GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.name = "StepBox";
            step.transform.position = new Vector3(-0.2f, 0.1f, 0f);
            step.transform.localScale = new Vector3(0.3f, 0.2f, 1.0f);
            _created.Add(step);
            Physics.SyncTransforms();

            SoldierAnimator anim = SpawnSoldier(Vector3.zero, groundIk: true);
            var motion = new RemoteSoldierMotion { Speed = 0f, Hp = 100f };
            anim.ApplyMotion(in motion);

            const float dt = 1f / 60f;
            double now = 1.0;
            for (int f = 0; f < 90; f++)
            {
                now += dt;
                anim.Step(dt, now);
            }

            float leftFootY = anim.Rig.FootL.position.y;
            float rightFootY = anim.Rig.FootR.position.y;
            Assert.Greater(leftFootY, rightFootY + 0.12f, $"Left foot should step onto box (L={leftFootY:F3}, R={rightFootY:F3})");
            Assert.Greater(LowestFootPointY(anim.Rig.FootL), 0.18f, "Left sole must not penetrate top of 0.20 m box");
        }

        [Test]
        public void Dead_TriggersRagdoll_SettlesOnGroundWithoutNaN_AndRevivesCleanly()
        {
            CreateGround();
            SoldierAnimator anim = SpawnSoldier(Vector3.zero);
            anim.SeedForTest(1); // kiểu ngã lấy theo InstanceID, không cố định thì kết quả đổi theo thứ tự test
            const float dt = 1f / 60f;
            double now = 1.0;

            var aliveMotion = new RemoteSoldierMotion { Moving = true, Speed = 2.0f, Hp = 100f, Weapon = "m416" };
            anim.ApplyMotion(in aliveMotion);
            for (int f = 0; f < 10; f++)
            {
                anim.transform.position += Vector3.forward * (2.0f * dt);
                now += dt;
                anim.Step(dt, now);
            }

            var deadMotion = new RemoteSoldierMotion { Dead = true, Hp = 0f, Weapon = "m416" };
            anim.ApplyMotion(in deadMotion);

            // Mô phỏng 3 giây (180 khung).
            for (int f = 0; f < 180; f++)
            {
                now += dt;
                anim.Step(dt, now);
                Assert.IsTrue(anim.IsRagdollActive, "Ragdoll should be active when dead");
                AssertAllBonesFiniteAndNatural(anim.Rig, $"Ragdoll frame {f}");
            }

            Ragdoll rag = anim.CurrentRagdoll;
            Assert.IsNotNull(rag);
            for (int i = 0; i < Ragdoll.POINTS; i++)
            {
                double py = rag.P[i * 3 + 1];
                Assert.IsFalse(double.IsNaN(py), $"Ragdoll point {i} Y is NaN");
                Assert.Greater(py, -0.02, $"Ragdoll point {i} fell under ground (y={py:F3})");
            }
            Assert.Less(rag.P[Ragdoll.HEAD * 3 + 1], 0.45, "Ragdoll head should lie near ground after 3 s");
            Assert.Less(rag.P[Ragdoll.PELVIS * 3 + 1], 0.40, "Ragdoll pelvis should lie near ground after 3 s");
            Assert.IsTrue(rag.Sleeping, "Ragdoll should settle to sleep within 3 s");

            // Hồi sinh -> trả về hoạt ảnh thường và giải phóng slot.
            anim.ApplyMotion(in aliveMotion);
            now += dt;
            anim.Step(dt, now);
            Assert.IsFalse(anim.IsRagdollActive, "Ragdoll should release on revive");
            Assert.AreEqual(0, Ragdoll.ActiveSims(), "ActiveSims should be 0 after revive");
        }

        /// <summary>Mọi kiểu ngã phải tự nằm yên và trả chỗ mô phỏng (tối đa MAX_SIMS xác cùng lúc).</summary>
        [Test]
        public void Ragdoll_EveryFallVariant_SleepsAndReleasesItsSlot()
        {
            CreateGround();
            const float dt = 1f / 60f;
            int within3 = 0;
            for (uint seed = 1; seed <= 32; seed++)
            {
                SoldierAnimator anim = SpawnSoldier(Vector3.zero);
                anim.SeedForTest(seed * 2654435761u);
                double now = 1.0;
                var alive = new RemoteSoldierMotion { Moving = true, Speed = 2.0f, Hp = 100f, Weapon = "m416" };
                anim.ApplyMotion(in alive);
                for (int f = 0; f < 10; f++) anim.Step(dt, now += dt);
                var dead = new RemoteSoldierMotion { Dead = true, Hp = 0f, Weapon = "m416" };
                anim.ApplyMotion(in dead);
                int frames = 0;
                do anim.Step(dt, now += dt);
                while (++frames < 360 && !anim.IsRagdollSleeping);
                Assert.IsTrue(anim.IsRagdollSleeping, $"seed {seed}: chưa nằm yên sau 6 s");
                Assert.AreEqual(0, Ragdoll.ActiveSims(), $"seed {seed}: giữ chỗ mô phỏng");
                if (frames <= 180) within3++;
                anim.ResetAnimatorState();
            }
            Assert.GreaterOrEqual(within3, 16, "ít nhất nửa số kiểu ngã nằm yên trong 3 s");
        }

        [Test]
        public void Ragdoll_RespectsMaxSims_AndCleansUpOnDestroy()
        {
            CreateGround();
            var soldiers = new List<SoldierAnimator>();
            for (int i = 0; i < Ragdoll.MAX_SIMS + 3; i++)
            {
                SoldierAnimator s = SpawnSoldier(new Vector3(i * 2f, 0f, 0f));
                var alive = new RemoteSoldierMotion { Hp = 100f };
                s.ApplyMotion(in alive);
                for (int f = 0; f < 5; f++) s.Step(1f / 60f, 1.0 + f / 60.0);
                soldiers.Add(s);
            }

            var dead = new RemoteSoldierMotion { Dead = true, Hp = 0f };
            for (int i = 0; i < soldiers.Count; i++)
            {
                soldiers[i].ApplyMotion(in dead);
                soldiers[i].Step(1f / 60f, 2.0);
            }

            Assert.LessOrEqual(Ragdoll.ActiveSims(), Ragdoll.MAX_SIMS, "Active ragdoll sims must not exceed MAX_SIMS");
            Assert.IsTrue(soldiers[soldiers.Count - 1].IsRagdollSleeping, "Soldiers beyond MAX_SIMS should immediately settle");

            for (int i = 0; i < soldiers.Count; i++)
            {
                soldiers[i].ResetAnimatorState();
            }
            Assert.AreEqual(0, Ragdoll.ActiveSims(), "All ragdoll slots must release cleanly");
        }

        [Test]
        public void AllPostures_SlideDiveSwimSitAndWeapons_ProduceValidTransforms()
        {
            CreateGround();
            SoldierAnimator anim = SpawnSoldier(Vector3.zero);
            const float dt = 1f / 60f;
            double now = 1.0;

            var motions = new[]
            {
                new RemoteSoldierMotion { Moving = true, Sliding = true, Gait = 5, Speed = 9.0f, Hp = 100f, Weapon = "scar" },
                new RemoteSoldierMotion { Moving = true, Diving = true, Prone = true, Gait = 2, Speed = 7.0f, Hp = 100f, Weapon = "ump45" },
                new RemoteSoldierMotion { Moving = true, Swimming = true, Speed = 2.0f, Hp = 100f, Weapon = "m416" },
                new RemoteSoldierMotion { Sitting = true, Speed = 0f, Hp = 100f, Weapon = "deagle" },
                new RemoteSoldierMotion { Moving = true, Aiming = true, AimPitch = 0.25f, Lean = 0.7f, Speed = 2.5f, Hp = 100f, Weapon = "awm" },
            };

            for (int m = 0; m < motions.Length; m++)
            {
                anim.ApplyMotion(in motions[m]);
                for (int f = 0; f < 45; f++)
                {
                    now += dt;
                    anim.Step(dt, now);
                    AssertAllBonesFiniteAndNatural(anim.Rig, $"Posture {m} frame {f}");
                }
            }

            Assert.IsNotNull(anim.Rig.Body.Find("Weapon_awm"), "Expected gun model Weapon_awm attached under body");
        }

        [Test]
        public void Benchmark_100Soldiers_ZeroAlloc_AndUnder4msPerFrame()
        {
            CreateGround(size: 400f);
            const int count = 100;
            var anims = new SoldierAnimator[count];
            var motions = new RemoteSoldierMotion[count];

            for (int i = 0; i < count; i++)
            {
                int row = i / 10;
                int col = i % 10;
                SoldierAnimator a = SpawnSoldier(new Vector3((col - 5) * 2.5f, 0f, row * 2.5f), yawDeg: (i * 17) % 360, groundIk: true);
                motions[i] = new RemoteSoldierMotion
                {
                    Moving = true,
                    Running = (i % 3) == 0,
                    Crouching = (i % 5) == 0,
                    Aiming = (i % 2) == 0,
                    AimPitch = 0.08f,
                    Lean = (i % 4 == 0) ? 0.4f : 0f,
                    Speed = (i % 3) == 0 ? 5.5f : 1.4f,
                    Hp = 100f,
                    Weapon = (i % 4 == 0) ? "scar" : "m416",
                };
                a.ApplyMotion(in motions[i]);
                anims[i] = a;
            }

            const float dt = 1f / 60f;
            double now = 1.0;

            // Warmup 15 khung (dựng cache vũ khí, JIT, Physics).
            for (int f = 0; f < 15; f++)
            {
                now += dt;
                for (int i = 0; i < count; i++)
                {
                    anims[i].transform.position += anims[i].transform.forward * (motions[i].Speed * dt);
                    anims[i].Step(dt, now);
                }
            }

            const int measureFrames = 60;
            var frameMs = new double[measureFrames];
            var sw = new Stopwatch();
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int f = 0; f < measureFrames; f++)
            {
                now += dt;
                for (int i = 0; i < count; i++)
                {
                    anims[i].transform.position += anims[i].transform.forward * (motions[i].Speed * dt);
                }

                sw.Restart();
                for (int i = 0; i < count; i++)
                {
                    anims[i].Step(dt, now);
                }
                sw.Stop();
                frameMs[f] = sw.Elapsed.TotalMilliseconds;
            }

            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long bytesPerFrame = (allocAfter - allocBefore) / measureFrames;

            double sum = 0.0;
            for (int f = 0; f < measureFrames; f++) sum += frameMs[f];
            double avgMs = sum / measureFrames;
            Array.Sort(frameMs);
            double p95Ms = frameMs[(int)(measureFrames * 0.95)];

            Debug.Log($"[SoldierAnimatorBench] 100 soldiers full anim + IK: avg={avgMs:F3} ms/frame, p95={p95Ms:F3} ms/frame, alloc={bytesPerFrame} B/frame");

            Assert.AreEqual(0L, bytesPerFrame, $"Expected 0 B/frame GC allocation, got {bytesPerFrame} B/frame");
            Assert.Less(avgMs, 4.0, $"100 soldiers avg frame time {avgMs:F3} ms exceeded 4.0 ms budget");
        }
    }
}
