using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Core.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// A-MOV: IK chân mọi khoảng cách, giật trúng có hướng, xác theo hướng bắn và không xuyên tường, hạt dưới chân
    /// (≤ 40 hạt/giây), tay chống mép khi vượt.
    /// Toạ độ web: mặt nhìn +Z, trái +X; Unity: x = −x web. Lính quay yaw 0 thì trái của lính là +X web.
    /// </summary>
    public class MovTests
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _created = new List<GameObject>();
        private GameObject _soldierPrefab;
        private double _now = 1.0;

        [SetUp]
        public void SetUp()
        {
            SoldierFootFx.MaxDistance = float.MaxValue;
            _soldierPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(_soldierPrefab, $"Thiếu prefab {SoldierPrefabPath}");
            FootFxWorld.Reset();
            SoldierFootFx.ResetState();
            _now = 1.0;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] == null) continue;
                // EditMode không gọi OnDisable/OnDestroy: trả chỗ ragdoll bằng tay.
                var anim = _created[i].GetComponent<SoldierAnimator>();
                if (anim != null) anim.ResetAnimatorState();
                UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            SoldierFootFx.Dispose();
            SoldierFootFx.MaxDistance = 45f;
            FootFxWorld.Reset();
        }

        /// <summary>Bỏ một lính giữa bài test (trả chỗ ragdoll trước vì EditMode không gọi OnDestroy).</summary>
        private static void Discard(SoldierAnimator a)
        {
            a.ResetAnimatorState();
            UnityEngine.Object.DestroyImmediate(a.gameObject);
        }

        private GameObject Own(GameObject go)
        {
            _created.Add(go);
            return go;
        }

        private void CreateGround(float size = 200f)
        {
            GameObject go = Own(GameObject.CreatePrimitive(PrimitiveType.Cube));
            go.name = "TestGround";
            go.transform.position = new Vector3(0f, -0.5f, 0f);
            go.transform.localScale = new Vector3(size, 1f, size);
            Physics.SyncTransforms();
        }

        private GameObject CreateBox(string name, Vector3 center, Vector3 size)
        {
            GameObject go = Own(GameObject.CreatePrimitive(PrimitiveType.Cube));
            go.name = name;
            go.transform.position = center;
            go.transform.localScale = size;
            Physics.SyncTransforms();
            return go;
        }

        private SoldierAnimator Spawn(Vector3 pos, float yawDeg = 0f, bool groundIk = true)
        {
            GameObject go = Own(UnityEngine.Object.Instantiate(_soldierPrefab, pos, Quaternion.Euler(0f, yawDeg, 0f)));
            go.name = "MovSoldier";
            var anim = go.GetComponent<SoldierAnimator>();
            Assert.IsNotNull(anim);
            anim.EnsureInitialized();
            anim.SetGroundProbeSettings(Physics.DefaultRaycastLayers, groundIk);
            return anim;
        }

        private void Run(SoldierAnimator a, int frames)
        {
            for (int f = 0; f < frames; f++)
            {
                _now += Dt;
                a.Step(Dt, _now);
            }
        }

        private void Hp(SoldierAnimator a, float hp, string weapon = "m416")
        {
            var m = new RemoteSoldierMotion { Speed = 0f, Hp = hp, Weapon = weapon };
            a.ApplyMotion(in m);
        }

        /// <summary>Lính đứng yên HP 100, rồi trúng một phát (hp → 80) với hướng đạn bay web (dx, dz), điểm cuối ở thân.</summary>
        private SoldierAnimator Shot(double dx, double dz, float yawDeg = 0f, bool head = false)
        {
            CreateGround();
            SoldierAnimator a = Spawn(Vector3.zero, yawDeg);
            Hp(a, 100f);
            Run(a, 10);
            double ex = 0, ey = 1.1, ez = 0;
            if (head)
            {
                Vector3 hc = a.Rig.Head.TransformPoint(new Vector3(0f, 0.12f, 0f));
                ex = -hc.x; ey = hc.y; ez = hc.z;
            }
            a.NotifyShot(dx, 0, dz, ex, ey, ez);
            Hp(a, 80f);
            Run(a, 1);
            return a;
        }

        // ------------------------------------------------------------------ B-MOV-1

        [Test]
        public void Hit_FromLeft_RollsRight_FromRight_RollsLeft()
        {
            // Kẻ bắn ở bên trái lính (web +X) nên đạn bay về -X.
            SoldierAnimator fromLeft = Shot(-1, 0);
            Assert.Greater(fromLeft.HitSpringZ, 0.0, "bắn từ trái: _hitZ dương");
            Assert.Greater(fromLeft.HitSpringZVelocity, 0.5);
            Discard(fromLeft);

            SoldierAnimator fromRight = Shot(1, 0);
            Assert.Less(fromRight.HitSpringZ, 0.0, "bắn từ phải: _hitZ âm");
        }

        [Test]
        public void Hit_FromFront_LeansBack_FromBehind_LeansForward()
        {
            SoldierAnimator front = Shot(0, -1);
            Assert.Greater(front.HitSpringX, 0.0, "bắn từ trước: ngửa ra sau");
            Assert.Greater(front.HitSpringXVelocity, 2.0);
            Assert.Less(Math.Abs(front.HitSpringZ), 1e-6, "thẳng trước: không nghiêng ngang");
            Discard(front);

            SoldierAnimator back = Shot(0, 1);
            Assert.Less(back.HitSpringX, 0.0, "bắn từ sau: chúi về trước");
        }

        [Test]
        public void Hit_DirectionFollowsSoldierYaw()
        {
            // Lính quay 90° (Unity Euler y = 90, mặt nhìn +X Unity) thì bên trái là +Z web. Đạn đi về -Z đến từ bên trái.
            SoldierAnimator a = Shot(0, -1, yawDeg: 90f);
            Assert.Greater(a.HitSpringZ, 0.0);
            Discard(a);
            SoldierAnimator b = Shot(0, 1, yawDeg: 90f);
            Assert.Less(b.HitSpringZ, 0.0);
        }

        [Test]
        public void Hit_Headshot_FlicksHeadMuchHarder()
        {
            SoldierAnimator body = Shot(-1, -1);
            double bodyHead = Math.Abs(body.HeadSpringXVelocity);
            Discard(body);
            SoldierAnimator head = Shot(-1, -1, head: true);
            double headHead = Math.Abs(head.HeadSpringXVelocity);
            Assert.Greater(headHead, bodyHead * 4.0, $"đầu trúng ({headHead:F2}) phải giật mạnh hơn nhiều so với trúng thân ({bodyHead:F2})");
        }

        [Test]
        public void Hit_WithoutRecentShot_FallsBackToOldRandomFlinch()
        {
            CreateGround();
            SoldierAnimator a = Spawn(Vector3.zero);
            Hp(a, 100f);
            Run(a, 10);
            a.NotifyShot(-1, 0, 0, 0, 1.1, 0);
            Run(a, 60); // 1 s > HitReact.Window: hướng cũ hết hiệu lực
            Hp(a, 80f);
            Run(a, 1);
            Assert.Greater(a.HitSpringXVelocity, 3.0, "không có hướng: giật ra sau 5k như bản web");
            Assert.Greater(Math.Abs(a.HitSpringZVelocity), 2.0, "nghiêng ngẫu nhiên một bên");
        }

        [Test]
        public void Hit_DirectionIsConsumedByOneHpDrop()
        {
            CreateGround();
            SoldierAnimator a = Spawn(Vector3.zero);
            Hp(a, 100f);
            Run(a, 10);
            a.NotifyShot(-1, 0, 0, 0, 1.1, 0);
            Hp(a, 80f);
            Run(a, 1);
            Assert.Greater(a.HitSpringZ, 0.0);
            // Lần mất máu sau không có phát đạn mới (vd. chảy máu): không dùng lại hướng cũ.
            Run(a, 120);
            Hp(a, 60f);
            Run(a, 1);
            Assert.Greater(a.HitSpringXVelocity, 3.0, "lần này là giật ngẫu nhiên kiểu cũ (pitch 5k)");
        }

        // ------------------------------------------------------------------ B-MOV-2

        private double RagdollPelvisWebX(SoldierAnimator a) => a.CurrentRagdoll.P[Ragdoll.PELVIS * 3];

        private SoldierAnimator Kill(double dx, double dz, Func<SoldierAnimator, double> notify = null)
        {
            CreateGround();
            SoldierAnimator a = Spawn(Vector3.zero);
            Hp(a, 100f);
            Run(a, 10);
            if (notify != null) notify(a);
            else a.NotifyShot(dx, 0, dz, 0, 1.1, 0);
            var dead = new RemoteSoldierMotion { Dead = true, Hp = 0f, Weapon = "m416" };
            a.ApplyMotion(in dead);
            Run(a, 1);
            Assert.IsTrue(a.IsRagdollActive);
            return a;
        }

        [Test]
        public void Ragdoll_FallsAlongShotDirection()
        {
            SoldierAnimator plusX = Kill(1, 0);
            double x0 = RagdollPelvisWebX(plusX);
            Run(plusX, 90);
            Assert.Greater(RagdollPelvisWebX(plusX) - x0, 0.25, "đạn bay về +X: xác trượt về +X");
            Discard(plusX);

            SoldierAnimator minusX = Kill(-1, 0);
            double y0 = RagdollPelvisWebX(minusX);
            Run(minusX, 90);
            Assert.Less(RagdollPelvisWebX(minusX) - y0, -0.25, "đạn bay về -X: xác trượt về -X");
        }

        [Test]
        public void Ragdoll_BlastPushesAwayFromCenter()
        {
            // Tâm nổ ở web x = +3: lính ngã về -X.
            SoldierAnimator a = Kill(0, 0, s => s.NotifyBlast(3, 0.2, 0));
            double x0 = RagdollPelvisWebX(a);
            Run(a, 90);
            Assert.Less(RagdollPelvisWebX(a) - x0, -0.5, "xác bị hất ra xa tâm nổ");
            Assert.AreEqual(-1.0, a.NotifyBlast(40, 0, 0), "ngoài tầm không đẩy");
        }

        [Test]
        public void Ragdoll_CorpseNextToWall_NeverEntersWall()
        {
            CreateGround();
            // Tường cao 3 m dày 0,2 m ở web x = +0,7 (Unity x = −0,7), dài 8 m.
            GameObject wall = CreateBox("TestWall", new Vector3(-0.7f, 1.5f, 0f), new Vector3(0.2f, 3f, 8f));
            Bounds wb = wall.GetComponent<BoxCollider>().bounds;
            SoldierAnimator a = Spawn(Vector3.zero);
            Hp(a, 100f);
            Run(a, 10);
            // Nổ ngay sau lưng lính (web x = −1) hất xác về phía tường.
            a.NotifyBlast(-1, 0.2, 0);
            var dead = new RemoteSoldierMotion { Dead = true, Hp = 0f, Weapon = "m416" };
            a.ApplyMotion(in dead);
            for (int f = 0; f < 150; f++)
            {
                Run(a, 1);
                Ragdoll r = a.CurrentRagdoll;
                Assert.IsNotNull(r);
                for (int i = 0; i < Ragdoll.POINTS; i++)
                {
                    Vector3 p = new Vector3((float)-r.P[i * 3], (float)r.P[i * 3 + 1], (float)r.P[i * 3 + 2]);
                    Assert.Greater(wb.SqrDistance(p), 0.03f * 0.03f, $"khung {f} điểm {i} chạm/đâm vào tường ({p})");
                }
            }
            Assert.Greater(a.CurrentRagdoll.BoxCount, 0, "đã nhận ra hộp tường");
            Assert.Less(RagdollPelvisWebX(a), 0.7, "xác dừng bên này tường");
        }

        [Test]
        public void Ragdoll_NoBoxesNearby_BehavesAsBefore()
        {
            CreateGround();
            SoldierAnimator a = Spawn(Vector3.zero);
            Hp(a, 100f);
            Run(a, 5);
            var dead = new RemoteSoldierMotion { Dead = true, Hp = 0f };
            a.ApplyMotion(in dead);
            Run(a, 480); // hướng ngã ngẫu nhiên theo InstanceID: có xác cần quá 3 s mới nằm yên, nên chờ 8 s
            Assert.LessOrEqual(a.CurrentRagdoll.BoxCount, 1, "chỉ có hộp nền đất của bài test");
            Assert.IsTrue(a.IsRagdollSleeping);
        }

        // ------------------------------------------------------------------ IK mọi khoảng cách

        [Test]
        public void GroundIk_RunsAtAnyCameraDistance()
        {
            CreateGround();
            CreateBox("Step", new Vector3(-0.2f, 0.1f, 0f), new Vector3(0.3f, 0.2f, 1f));
            var camGo = Own(new GameObject("FarCam"));
            camGo.tag = "MainCamera";
            camGo.AddComponent<Camera>();
            camGo.transform.position = new Vector3(0f, 5f, 400f);
            SoldierAnimator a = Spawn(Vector3.zero);
            // Tham số cameraCull = true từ mã cũ phải bị bỏ qua.
            a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true, cameraCull: true);
            Hp(a, 100f);
            Run(a, 90);
            Assert.Greater(a.GroundIkWeight, 0.9f, "lính cách camera 400 m vẫn IK chân");
            Assert.Greater(a.Rig.FootL.position.y, a.Rig.FootR.position.y + 0.12f, "chân trái vẫn bước lên bậc");
        }

        [Test]
        public void GroundIk_CachedProbe_GivesSameResultAsFreshProbeWhenStanding()
        {
            CreateGround();
            CreateBox("Step", new Vector3(-0.2f, 0.1f, 0f), new Vector3(0.3f, 0.2f, 1f));
            SoldierAnimator a = Spawn(Vector3.zero);
            Hp(a, 100f);
            Run(a, 90);
            float cachedL = a.Rig.FootL.position.y;
            // Đổi nền đất: bậc biến mất. Sau tối đa 0,2 s dò lại thì chân phải hạ xuống.
            UnityEngine.Object.DestroyImmediate(GameObject.Find("Step"));
            Physics.SyncTransforms();
            Run(a, 40);
            Assert.Less(a.Rig.FootL.position.y, cachedL - 0.1f, "đất đổi thì IK phải theo trong 0,2 s");
        }

        // ------------------------------------------------------------------ B-MOV-4

        private void Sprint(SoldierAnimator a, float speed, int frames)
        {
            var m = new RemoteSoldierMotion { Moving = true, Running = true, Speed = speed, Hp = 100f, Weapon = "m416" };
            a.ApplyMotion(in m);
            for (int f = 0; f < frames; f++)
            {
                a.transform.position += a.transform.forward * (speed * Dt);
                _now += Dt;
                a.Step(Dt, _now);
            }
        }

        [Test]
        public void FootFx_Desert_RunningEmitsDust_WalkingDoesNot()
        {
            CreateGround(400f);
            FootFxWorld.Set("desert", -1000f);
            SoldierAnimator walker = Spawn(new Vector3(0f, 0f, -12f));
            Sprint(walker, 1.4f, 240);
            Assert.AreEqual(0, SoldierFootFx.TotalEmitted, "đi bộ chậm: không bụi");
            Discard(walker);

            SoldierAnimator runner = Spawn(new Vector3(0f, 0f, -12f));
            Sprint(runner, 5.5f, 240);
            Assert.Greater(SoldierFootFx.TotalEmitted, 10, "chạy 4 s trên đất sa mạc phải có bụi");
            Assert.IsNotNull(SoldierFootFx.DustSystem);
            Assert.Greater(SoldierFootFx.DustSystem.particleCount, 0);
            Assert.AreEqual(0, SoldierFootFx.SnowSystem.particleCount);
        }

        [Test]
        public void FootFx_OtherBiomes_ChooseSnowAndSplash_TemperateNone()
        {
            CreateGround(400f);
            FootFxWorld.Set("snow", -1000f);
            SoldierAnimator a = Spawn(new Vector3(0f, 0f, -12f));
            Sprint(a, 5.5f, 240);
            Assert.Greater(SoldierFootFx.SnowSystem.particleCount, 0, "map tuyết: hạt tuyết");
            Discard(a);

            SoldierFootFx.ResetState();
            FootFxWorld.Set("desert", 0.5f); // mặt biển 0,5 m, đáy 0 m: nước nông sâu 0,5 m
            SoldierAnimator b = Spawn(new Vector3(0f, 0f, -12f));
            Sprint(b, 5.5f, 240);
            Assert.Greater(SoldierFootFx.SplashSystem.particleCount, 0, "nước nông: bọt");
            Assert.AreEqual(0, SoldierFootFx.DustSystem.particleCount, "trong nước không bụi");
            Discard(b);

            SoldierFootFx.ResetState();
            FootFxWorld.Set("temperate", -1000f);
            SoldierAnimator c = Spawn(new Vector3(0f, 0f, -12f));
            int before = SoldierFootFx.TotalEmitted;
            Sprint(c, 5.5f, 240);
            Assert.AreEqual(before, SoldierFootFx.TotalEmitted, "đất cỏ: không hạt");
        }

        [Test]
        public void FootFx_DeepWaterAndBoxes_EmitNothing()
        {
            CreateGround(400f);
            FootFxWorld.Set("desert", 5f); // sâu 5 m: bơi, không bước chân
            SoldierAnimator a = Spawn(new Vector3(0f, 0f, -12f));
            Sprint(a, 5.5f, 240);
            Assert.AreEqual(0, SoldierFootFx.TotalEmitted);
        }

        [Test]
        public void FootFx_Crowd_NeverExceeds40ParticlesInAnySecond()
        {
            CreateGround(400f);
            FootFxWorld.Set("desert", -1000f);
            const int count = 24;
            var soldiers = new SoldierAnimator[count];
            for (int i = 0; i < count; i++) soldiers[i] = Spawn(new Vector3((i - 12) * 2f, 0f, -50f), 0f);
            var m = new RemoteSoldierMotion { Moving = true, Running = true, Speed = 7.5f, Hp = 100f, Weapon = "m416" };
            var stamps = new List<double>();
            int last = 0;
            for (int f = 0; f < 60 * 6; f++)
            {
                _now += Dt;
                for (int i = 0; i < count; i++)
                {
                    soldiers[i].ApplyMotion(in m);
                    soldiers[i].transform.position += soldiers[i].transform.forward * (7.5f * Dt);
                    soldiers[i].Step(Dt, _now);
                }
                int emitted = SoldierFootFx.TotalEmitted;
                for (int k = last; k < emitted; k++) stamps.Add(_now);
                last = emitted;
            }
            Assert.Greater(stamps.Count, 150, "đám đông chạy phải dùng gần hết hạn mức");
            int lo = 0;
            for (int hi = 0; hi < stamps.Count; hi++)
            {
                while (stamps[hi] - stamps[lo] >= 1.0) lo++;
                Assert.LessOrEqual(hi - lo + 1, FootSurface.MaxPerSecond, $"cửa sổ 1 s kết thúc ở {stamps[hi]:F2}");
            }
        }

        // ------------------------------------------------------------------ B-MOV-5

        private SoldierAnimator VaultSetup(float boxHeight, float soldierY, out Vector3 edgeTop)
        {
            CreateGround();
            // Bao cát cao boxHeight, mặt gần ở z = 0,8, dày 0,6 m, rộng 4 m. Lính đứng cách mặt gần 0,1 m.
            CreateBox("Sandbag", new Vector3(0f, boxHeight * 0.5f, 1.1f), new Vector3(4f, boxHeight, 0.6f));
            edgeTop = new Vector3(0f, boxHeight, 0.9f);
            SoldierAnimator a = Spawn(new Vector3(0f, soldierY, 0.7f), 0f);
            a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, false);
            return a;
        }

        private void Climb(SoldierAnimator a, float vy, bool moving = true)
        {
            var m = new RemoteSoldierMotion { Moving = moving, Speed = 2.5f, Vy = vy, Hp = 100f, Weapon = "m416" };
            a.ApplyMotion(in m);
        }

        [Test]
        public void Vault_HandsReachTheLedge_ThenRelease()
        {
            SoldierAnimator a = VaultSetup(1.0f, 0.15f, out Vector3 edgeTop);
            Climb(a, 2.0f);
            Run(a, 3);
            Assert.IsTrue(a.IsVaulting, "đang lên + có mép 0,8 m phía trước = vượt");
            Run(a, 12);
            Assert.Greater(a.VaultWeight, 0.9f);
            Vector3 edge = a.VaultEdgeWorld;
            Assert.AreEqual(1.0f, edge.y, 0.05f, "mép = mặt trên bao cát");
            Assert.AreEqual(edgeTop.z, edge.z, 0.08f);

            float dl = Vector3.Distance(a.Rig.HandL.position, edge - a.transform.right * 0.19f);
            float dr = Vector3.Distance(a.Rig.HandR.position, edge + a.transform.right * 0.19f);
            Assert.Less(dl, 0.2f, $"tay trái cách mép {dl:F3} m");
            Assert.Less(dr, 0.2f, $"tay phải cách mép {dr:F3} m");
            Assert.Less(a.Rig.HandL.position.x, a.Rig.HandR.position.x, "tay trái nằm bên trái tay phải");

            Climb(a, 0f);
            Run(a, 60); // hết pha vượt (0,5 s) thì thả
            Assert.IsFalse(a.IsVaulting);
            Assert.Less(a.VaultWeight, 0.05f);
        }

        [Test]
        public void Vault_NotWhenFlatTooTallOrNotRising()
        {
            SoldierAnimator flat = VaultSetup(0.8f, 0.15f, out _);
            Climb(flat, 0f);
            Run(flat, 20);
            Assert.IsFalse(flat.IsVaulting, "không đang lên: không vượt");
            Discard(flat);
            UnityEngine.Object.DestroyImmediate(GameObject.Find("Sandbag"));

            SoldierAnimator tall = VaultSetup(2.0f, 0.15f, out _);
            Climb(tall, 2.0f);
            Run(tall, 20);
            Assert.IsFalse(tall.IsVaulting, "tường 2 m cao quá mức vượt");
            Discard(tall);
            UnityEngine.Object.DestroyImmediate(GameObject.Find("Sandbag"));

            SoldierAnimator open = Spawn(new Vector3(0f, 0.15f, 0.7f));
            Climb(open, 2.0f);
            Run(open, 20);
            Assert.IsFalse(open.IsVaulting, "không có vật chắn: dốc lên không phải vượt");
        }

        [Test]
        public void Vault_TerrainSlopeIsNotAVault()
        {
            // Sườn dốc ~27° (lên 10 m trên 20 m): tia ngang ở gối chạm sườn trong 1,1 m nhưng đó là Terrain nên không phải mép vượt.
            var tdata = new TerrainData { heightmapResolution = 33, size = new Vector3(20f, 20f, 20f) };
            var heights = new float[33, 33];
            for (int y = 0; y < 33; y++) for (int x = 0; x < 33; x++) heights[y, x] = y / 32f * 0.5f;
            tdata.SetHeights(0, 0, heights);
            GameObject tg = Own(Terrain.CreateTerrainGameObject(tdata));
            tg.transform.position = new Vector3(-10f, -5f, -10f);
            Physics.SyncTransforms();
            SoldierAnimator a = Spawn(new Vector3(0f, 0.05f, 0f));
            Climb(a, 2.0f);
            Run(a, 20);
            Assert.IsFalse(a.IsVaulting, "địa hình dốc không bao giờ là mép vượt");
            UnityEngine.Object.DestroyImmediate(tdata);
        }

        // ------------------------------------------------------------------ bộ nhớ

        [Test]
        public void NewPaths_ZeroAllocationPerFrame()
        {
            CreateGround(400f);
            CreateBox("Sandbag", new Vector3(0f, 0.4f, 31.1f), new Vector3(4f, 0.8f, 0.6f));
            FootFxWorld.Set("desert", -1000f);
            var a = Spawn(new Vector3(0f, 0f, 0f));
            var m = new RemoteSoldierMotion { Moving = true, Running = true, Speed = 6f, Hp = 100f, Weapon = "m416" };
            a.ApplyMotion(in m);
            for (int f = 0; f < 90; f++)
            {
                a.transform.position += a.transform.forward * (6f * Dt);
                _now += Dt;
                a.Step(Dt, _now);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 120; f++)
            {
                a.transform.position += a.transform.forward * (6f * Dt);
                if (f % 20 == 0)
                {
                    a.NotifyShot(0, 0, 1, 0, 1.0, a.transform.position.z);
                    var hit = new RemoteSoldierMotion { Moving = true, Running = true, Speed = 6f, Hp = 100f - f * 0.2f, Weapon = "m416" };
                    a.ApplyMotion(in hit);
                }
                _now += Dt;
                a.Step(Dt, _now);
            }
            long bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 120;
            Assert.AreEqual(0L, bytes, $"đường mới (hạt chân, hướng trúng, vượt) cấp phát {bytes} B/khung");
        }
    }
}
