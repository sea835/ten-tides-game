using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.CameraSystem;
using TenTides.Character;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Net;
using TenTides.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Feel
{
    /// <summary>
    /// gun-recoil-vis (wave L): súng trên tay phải giật THẤY ĐƯỢC. Đo bằng số (RecoilViewSim) và bằng viewmodel thật (WeaponDatabase,
    /// mô hình glb, hai tay) với camera 1920×1080 FOV 70°, đi đúng thứ tự khung trong trận: UpdateViewModel (WeaponController, 50) →
    /// camera ngóc FireJolt (CameraDirector, 68) → WeaponViewModel.LateSyncToCamera (95). Ngưỡng theo đề wave L (docs/NEXT-PLAN.md).
    /// </summary>
    public sealed class RecoilVisTests
    {
        private const float StepSec = 0.005f;
        private const string DbPath = "Assets/Prefabs/Weapons/WeaponDatabase.asset";
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";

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

        // ------------------------------------------------------------------ đo bằng số

        private struct Trace
        {
            public float BackPeak, RisePeak, RollPeak, DropPeak, BuzzPeak;
            public float Back150, Rise150;
        }

        /// <summary>Một phát từ nghỉ với độ mạnh THẤP NHẤT (u1 = 0 → ×0,9), bước 1 ms trong 600 ms.</summary>
        private static Trace Single(string cls, float aim = 0f, float u2 = 0.9f)
        {
            RecoilProfile p = RecoilFeel.ProfileFor(cls);
            var sim = new RecoilViewSim();
            sim.Fire(in p, aim, 1, 0f, u2, 1f);
            var t = new Trace();
            for (int i = 1; i <= 600; i++)
            {
                sim.Step(in p, 0.001f);
                t.BackPeak = Mathf.Max(t.BackPeak, sim.BackMeters);
                t.RisePeak = Mathf.Max(t.RisePeak, sim.RiseDeg);
                t.RollPeak = Mathf.Max(t.RollPeak, Mathf.Abs(sim.RollDeg));
                t.DropPeak = Mathf.Max(t.DropPeak, sim.DropMeters);
                t.BuzzPeak = Mathf.Max(t.BuzzPeak, Mathf.Abs(sim.BuzzMeters));
                if (i == 150)
                {
                    t.Back150 = Mathf.Abs(sim.BackMeters);
                    t.Rise150 = Mathf.Abs(sim.RiseDeg);
                }
            }

            return t;
        }

        [Test]
        public void Ar_SingleShot_BacksAtLeast35mm_Rises4Deg_EvenAtTheWeakestRoll()
        {
            Trace t = Single("ar");
            Assert.GreaterOrEqual(t.BackPeak, 0.035f, "lùi ≥ 35 mm");
            Assert.GreaterOrEqual(t.RisePeak, 4f, "ngóc ≥ 4°");
            Assert.That(RecoilFeel.ProfileFor("ar").PeakMs, Is.InRange(35f, 60f), "đỉnh ở 35–60 ms");
        }

        [Test]
        public void Ar_Roll_IsRandomBetween1And3Degrees()
        {
            float lo = float.MaxValue, hi = 0f;
            bool neg = false, pos = false;
            RecoilProfile p = RecoilFeel.ProfileFor("ar");
            for (int a = 0; a <= 10; a++)
            {
                for (int b = 0; b < 10; b++)
                {
                    var sim = new RecoilViewSim();
                    sim.Fire(in p, 0f, 1, a / 10f, b / 10f + 0.05f, 0.5f);
                    float peak = 0f;
                    for (int i = 0; i < 200; i++)
                    {
                        sim.Step(in p, 0.001f);
                        if (Mathf.Abs(sim.RollDeg) > Mathf.Abs(peak)) peak = sim.RollDeg;
                    }

                    lo = Mathf.Min(lo, Mathf.Abs(peak));
                    hi = Mathf.Max(hi, Mathf.Abs(peak));
                    neg |= peak < 0f;
                    pos |= peak > 0f;
                }
            }

            Assert.GreaterOrEqual(lo, 1f, "nghiêng nhỏ nhất ≥ 1°");
            Assert.LessOrEqual(hi, 3f, "nghiêng lớn nhất ≤ 3°");
            Assert.IsTrue(neg && pos, "nghiêng cả hai chiều");
        }

        [Test]
        public void Ar_RecoversTo15Percent_Within150Ms()
        {
            Trace t = Single("ar");
            Assert.LessOrEqual(t.Back150, 0.15f * t.BackPeak, "lùi còn ≤ 15% sau 150 ms");
            Assert.LessOrEqual(t.Rise150, 0.15f * t.RisePeak, "ngóc còn ≤ 15% sau 150 ms");
        }

        [Test]
        public void SniperAndShotgun_Back60mm_Rise8Deg_WithShoulderDip()
        {
            foreach (string cls in new[] { "sniper", "shotgun" })
            {
                Trace t = Single(cls);
                Assert.GreaterOrEqual(t.BackPeak, 0.060f, $"{cls}: lùi ≥ 60 mm");
                Assert.GreaterOrEqual(t.RisePeak, 8f, $"{cls}: ngóc ≥ 8°");
                Assert.GreaterOrEqual(t.DropPeak, 0.02f, $"{cls}: nhún vai ≥ 2 cm");
                Assert.Greater(t.DropPeak, Single("ar").DropPeak * 3f, $"{cls}: nhún rõ hơn súng trường");
            }
        }

        [Test]
        public void Pistol_FlipsNose6Deg_SmgLighterThanAr_LmgHeavierAndBuzzes()
        {
            Trace pistol = Single("pistol"), smg = Single("smg"), ar = Single("ar"), lmg = Single("lmg");
            Assert.GreaterOrEqual(pistol.RisePeak, 6f, "súng ngắn hất mũi ≥ 6°");
            Assert.Less(smg.BackPeak, ar.BackPeak, "SMG lùi ít hơn AR");
            Assert.That(smg.BackPeak / ar.BackPeak, Is.InRange(0.6f, 0.85f), "SMG ~70% AR (lùi)");
            Assert.Greater(lmg.BackPeak, ar.BackPeak, "LMG nặng hơn AR");
            Assert.Greater(lmg.RisePeak, ar.RisePeak);
            Assert.Greater(lmg.BuzzPeak, 2f * ar.BuzzPeak, "LMG rung mạnh hơn hẳn");
            Assert.GreaterOrEqual(lmg.BuzzPeak, 0.002f, "LMG rung ≥ 2 mm");
        }

        [Test]
        public void Ar_TenShotsPerSecond_EveryCycleSwingsAtLeastHalfThePeak()
        {
            RecoilProfile p = RecoilFeel.ProfileFor("ar");
            var sim = new RecoilViewSim();
            const int shots = 30, every = 100; // 10 phát/s, bước 1 ms
            var back = new float[shots * every];
            var rise = new float[shots * every];
            for (int i = 0; i < back.Length; i++)
            {
                if (i % every == 0) sim.Fire(in p, 0f, 1, 0.5f, (i / every) % 2 == 0 ? 0.2f : 0.8f, 0.5f);
                sim.Step(in p, 0.001f);
                back[i] = sim.BackMeters;
                rise[i] = sim.RiseDeg;
            }

            for (int s = 5; s < shots; s++)
            {
                float hb = float.MinValue, lb = float.MaxValue, hr = float.MinValue, lr = float.MaxValue;
                for (int j = s * every; j < (s + 1) * every; j++)
                {
                    hb = Mathf.Max(hb, back[j]);
                    lb = Mathf.Min(lb, back[j]);
                    hr = Mathf.Max(hr, rise[j]);
                    lr = Mathf.Min(lr, rise[j]);
                }

                Assert.GreaterOrEqual((hb - lb) / hb, 0.5f, $"phát {s}: lùi dao động ≥ 50% đỉnh (đỉnh {hb * 1000f:F1} mm, đáy {lb * 1000f:F1} mm)");
                Assert.GreaterOrEqual((hr - lr) / hr, 0.5f, $"phát {s}: ngóc dao động ≥ 50% đỉnh");
                Assert.Less(hb, p.BackMeters * RecoilFeel.BackCapMul, $"phát {s}: chưa chạm trần (không phẳng)");
            }
        }

        [Test]
        public void Ads_KeepsAtLeastHalfOfTheHipMotion()
        {
            foreach (string cls in new[] { "ar", "smg", "lmg", "pistol", "sniper", "shotgun", "dmr" })
            {
                Trace hip = Single(cls), ads = Single(cls, 1f);
                Assert.GreaterOrEqual(ads.BackPeak / hip.BackPeak, 0.5f, $"{cls}: lùi khi ngắm ≥ 50%");
                Assert.GreaterOrEqual(ads.RisePeak / hip.RisePeak, 0.5f, $"{cls}: ngóc khi ngắm ≥ 50%");
            }
        }

        [Test]
        public void ActionCycle_SnapsBackFastThenCloses()
        {
            Assert.AreEqual(0f, RecoilVisMath.ActionCycle(-0.01f, false));
            Assert.Greater(RecoilVisMath.ActionCycle(0.006f, false), 0.6f, "nửa đường lùi đã > 60%");
            Assert.AreEqual(1f, RecoilVisMath.ActionCycle(RecoilVisMath.ActionBackSec, false), 1e-4f, "lùi hết sau 12 ms");
            Assert.Less(RecoilVisMath.ActionCycle(0.06f, false), 0.2f, "gần đóng ở 60 ms");
            Assert.AreEqual(0f, RecoilVisMath.ActionCycle(0.08f, false), "đóng hẳn ở 75 ms");
            Assert.Greater(RecoilVisMath.ActionCycle(0.075f, true), 0f, "khối trượt súng ngắn chậm hơn chút");
        }

        // ------------------------------------------------------------------ viewmodel thật

        private sealed class Rig
        {
            public Camera Cam;
            public WeaponViewModel Vm;
            public WeaponDef Def;
            public string Sight = "";
            public readonly FireState Fs = new FireState();
            public readonly FireStance Stance = new FireStance { FirstPerson = true };
            public readonly FireJolt Jolt = new FireJolt();
            public double NowMs = 5000.0;
        }

        private Rig Build(string weaponId, string sight = "")
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(DbPath);
            Assert.IsNotNull(db, "WeaponDatabase");
            var camGo = new GameObject("RecoilVisTest_Cam");
            _created.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = GameSettings.DefaultFov;
            cam.aspect = 16f / 9f;
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            var vmGo = new GameObject("RecoilVisTest_VM");
            _created.Add(vmGo);
            var r = new Rig { Cam = cam, Sight = sight };
            r.Vm = vmGo.AddComponent<WeaponViewModel>();
            r.Vm.SkinOverride = "";
            r.Vm.Initialize(db, db.Tables, cam);
            r.Def = db.Tables.Catalog.Weapons[weaponId];
            r.Fs.Gun.Weapon = weaponId;
            Step(r, 1);
            if (r.Vm.ViewCamera != null) r.Vm.ViewCamera.aspect = 16f / 9f;
            return r;
        }

        /// <summary>Khung như trong trận: camera gốc → UpdateViewModel → FireJolt xoay camera → LateSyncToCamera.</summary>
        private static void Step(Rig r, int steps, bool lateSync = true)
        {
            for (int i = 0; i < steps; i++)
            {
                r.NowMs += StepSec * 1000.0;
                r.Cam.transform.rotation = Quaternion.identity;
                r.Vm.UpdateViewModel(r.NowMs, StepSec, true, true, r.Def, r.Sight, "", 30, r.Fs, r.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
                r.Jolt.Step(StepSec);
                r.Cam.transform.rotation = Quaternion.Euler(-r.Jolt.PitchDeg, 0f, r.Jolt.RollDeg);
                if (lateSync) r.Vm.LateSyncToCamera();
            }
        }

        private static void Settle(Rig r, bool ads)
        {
            r.Stance.Aiming = ads;
            r.Stance.AdsT = ads ? 1.0 : 0.0;
            Step(r, 140);
        }

        private static void Fire(Rig r)
        {
            r.Fs.Recoil.Fired++;
            GameSettingsData s = GameSettingsData.CreateDefault();
            float strength = FeelMath.ComputeFireStrength(r.Def.Id, r.Def.Class, (float)r.Stance.AdsT, in s);
            r.Jolt.Kick(CameraImpulseLogic.ComputeFirePitchUpDeg(strength, in s), CameraImpulseLogic.ComputeFireBuzzDeg(strength, in s), 1f);
        }

        private static Vector2 Px(Rig r, Vector3 world)
        {
            Camera c = r.Vm.ViewCamera != null ? r.Vm.ViewCamera : r.Cam;
            Vector3 v = c.WorldToViewportPoint(world);
            return new Vector2(v.x * 1920f, v.y * 1080f);
        }

        /// <summary>Đỉnh độ dịch đầu nòng (px) trong 200 ms sau một phát bắn hông.</summary>
        private float PeakMuzzlePx(string weaponId, bool lateSync = true)
        {
            UnityEngine.Random.InitState(3);
            Rig r = Build(weaponId);
            Settle(r, false);
            Vector2 b = Px(r, r.Vm.MuzzleAnchor.position);
            Fire(r);
            float peak = 0f;
            for (int i = 0; i < 40; i++)
            {
                Step(r, 1, lateSync);
                peak = Mathf.Max(peak, (Px(r, r.Vm.MuzzleAnchor.position) - b).magnitude);
            }

            return peak;
        }

        [Test]
        public void Viewmodel_ArMuzzleMovesAtLeast30PxOnScreen_At1080p()
        {
            foreach (string id in new[] { "akm", "m416" })
            {
                float px = PeakMuzzlePx(id);
                Assert.GreaterOrEqual(px, 30f, $"{id}: đầu nòng dịch ≥ 30 px ở 1920×1080 FOV 70°");
            }

            float smg = PeakMuzzlePx("ump45"), ar = PeakMuzzlePx("m416");
            Assert.That(smg / ar, Is.InRange(0.5f, 0.9f), $"SMG ~70% AR theo pixel ({smg:F1} / {ar:F1})");
        }

        [Test]
        public void Viewmodel_CameraJoltNoLongerCancelsTheGunMotion()
        {
            float synced = PeakMuzzlePx("akm", lateSync: true);
            float stale = PeakMuzzlePx("akm", lateSync: false);
            // Không đồng bộ lại: cú ngóc camera kéo súng xuống trên màn hình, độ dịch bị triệt tiêu một phần (lỗi wave K).
            Assert.Greater(synced, stale, "có LateSyncToCamera thì đầu nòng dịch nhiều hơn");
        }

        [Test]
        public void LateSync_RecoilIsAppliedAfterEveryPoseOverwrite_InTheSameFrame()
        {
            Rig r = Build("akm");
            Settle(r, false);
            Fire(r);
            Step(r, 8);
            Vector3 gunLocal = r.Vm.GunGroup.localPosition;
            Quaternion gunRot = r.Vm.GunGroup.localRotation;
            Assert.Greater(r.Vm.RecoilSim.BackMeters, 0.02f, "đang giật");

            // Camera bị xoay thêm sau UpdateViewModel (như CameraDirector): LateSyncToCamera chép tư thế cuối, giữ nguyên giật cục bộ.
            r.Cam.transform.rotation = Quaternion.Euler(-2f, 1f, 0.5f);
            r.Vm.LateSyncToCamera();
            Transform root = r.Vm.GunGroup.parent;
            Assert.Less(Quaternion.Angle(root.rotation, r.Cam.transform.rotation), 1e-3f, "gốc súng = tư thế camera cuối");
            Assert.Less(Vector3.Distance(root.position, r.Cam.transform.position), 1e-5f);
            Assert.AreEqual(gunLocal, r.Vm.GunGroup.localPosition, "giật cục bộ không đổi");
            Assert.AreEqual(gunRot, r.Vm.GunGroup.localRotation);
            Assert.Less(Vector3.Distance(r.Vm.WorldMuzzlePos, r.Vm.MuzzleAnchor.position), 1e-5f, "đầu nòng (cho lửa/vệt đạn) theo tư thế cuối");
            Assert.IsTrue(r.Vm.HasValidMuzzle);

            // Thứ tự: WeaponViewModel.LateUpdate chạy sau WeaponController và CameraDirector.
            int vmOrder = OrderOf(typeof(WeaponViewModel)), wcOrder = OrderOf(typeof(WeaponController)), cdOrder = OrderOf(typeof(CameraDirector));
            Assert.Greater(vmOrder, wcOrder, "sau WeaponController");
            Assert.Greater(vmOrder, cdOrder, "sau CameraDirector (cú ngóc + brain)");
        }

        private static int OrderOf(Type t)
        {
            var a = t.GetCustomAttribute<DefaultExecutionOrder>();
            return a != null ? a.order : 0;
        }

        [Test]
        public void Viewmodel_BoltAndSlide_TravelBackOnEveryShot()
        {
            foreach (string id in new[] { "akm", "p92" })
            {
                Rig r = Build(id);
                Settle(r, false);
                Assert.IsNotNull(r.Vm.ActionPart, $"{id}: mô hình có nút action");
                float travel = r.Vm.ActionTravel;
                Assert.Greater(travel, 0.01f);
                for (int shot = 0; shot < 3; shot++)
                {
                    Fire(r);
                    float maxBack = 0f;
                    for (int i = 0; i < 6; i++)
                    {
                        Step(r, 1);
                        maxBack = Mathf.Max(maxBack, r.Vm.ActionRestLocal.z - r.Vm.ActionPart.localPosition.z);
                    }

                    Assert.GreaterOrEqual(maxBack, 0.8f * travel, $"{id} phát {shot}: khoá nòng lùi ≥ 80% hành trình trong 30 ms");
                    Step(r, 14);
                    Assert.Less(r.Vm.ActionRestLocal.z - r.Vm.ActionPart.localPosition.z, 0.05f * travel, $"{id} phát {shot}: đóng lại trước 100 ms");
                }
            }
        }

        [Test]
        public void Viewmodel_LeftHandStaysOnTheHandguard_WhileTheGunKicks()
        {
            Rig r = Build("akm");
            Settle(r, false);
            Assume.That(r.Vm.ArmsRig, Is.Not.Null, "thiếu prefab soldier_arms");
            Transform hand = r.Vm.ArmsRig.Bone("hand_L");
            Assert.IsNotNull(hand, "xương hand_L");
            Vector3 before = r.Vm.GunGroup.InverseTransformPoint(hand.position);
            Vector3 worldBefore = hand.position;
            Fire(r);
            Step(r, 8);
            Vector3 during = r.Vm.GunGroup.InverseTransformPoint(hand.position);
            Assert.Less(Vector3.Distance(before, during), 0.0005f, "tay trái giữ nguyên chỗ trên súng (≤ 0,5 mm trong toạ độ súng)");
            Assert.Greater(Vector3.Distance(worldBefore, hand.position), 0.01f, "tay trái đi theo súng (dịch > 1 cm khi súng giật)");
        }

        [Test]
        public void Viewmodel_AdsRedDot_StaysWithinAThirdOfTheSightFrame_ButStillKicks()
        {
            UnityEngine.Random.InitState(3);
            Rig r = Build("akm", "reddot");
            Settle(r, true);
            Transform dot = FindDeep(r.Vm.GunGroup, "ReticleDot");
            Assert.IsNotNull(dot, "chấm đỏ");
            Vector2 b = Px(r, dot.position);
            float frame = (Px(r, dot.position + r.Vm.GunGroup.right * 0.015f) - Px(r, dot.position - r.Vm.GunGroup.right * 0.015f)).magnitude;
            Fire(r);
            float shift = 0f, back = 0f, rise = 0f;
            for (int i = 0; i < 40; i++)
            {
                Step(r, 1);
                shift = Mathf.Max(shift, (Px(r, dot.position) - b).magnitude);
                back = Mathf.Max(back, r.Vm.RecoilSim.BackMeters);
                rise = Mathf.Max(rise, r.Vm.RecoilSim.RiseDeg);
            }

            Assert.LessOrEqual(shift, frame / 3f, $"khung kính lệch {shift:F1} px ≤ 1/3 bề rộng {frame:F1} px");
            Assert.GreaterOrEqual(back, 0.5f * 0.035f, "ngắm vẫn lùi ≥ 50% mức hông");
            Assert.GreaterOrEqual(rise, 2f, "ngóc thấy được qua kính (≥ 2°)");
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform f = FindDeep(root.GetChild(i), name);
                if (f != null) return f;
            }

            return null;
        }

        [Test]
        public void UpdateViewModel_AllocatesNothingPerFrame_AfterTheFirstFrame()
        {
            Rig r = Build("akm");
            Settle(r, false);
            Step(r, 5);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                r.NowMs += 16.0;
                r.Vm.UpdateViewModel(r.NowMs, 0.016f, true, true, r.Def, "", "", 30, r.Fs, r.Stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.LessOrEqual(bytes, 0L, $"100 khung cấp phát {bytes} B (trước: dựng chuỗi khoá mỗi khung)");
        }

        // ------------------------------------------------------------------ góc 3: lính bắn giật thân

        [Test]
        public void SoldierKick_ClassTable_AndIdMatching()
        {
            Assert.AreEqual("sniper", SoldierRecoilKick.ClassOf("awm"));
            Assert.AreEqual("pistol", SoldierRecoilKick.ClassOf("p92"));
            Assert.AreEqual("ar", SoldierRecoilKick.ClassOf("unknown"));
            Assert.Greater(SoldierRecoilKick.PeakDegFor("sniper"), SoldierRecoilKick.PeakDegFor("ar"));
            Assert.Greater(SoldierRecoilKick.PeakDegFor("ar"), SoldierRecoilKick.PeakDegFor("smg"));
            Assert.Greater(SoldierRecoilKick.PeakDegFor("smg"), SoldierRecoilKick.PeakDegFor("pistol"));

            var go = new GameObject("Bot_b12_Đại Bàng");
            _created.Add(go);
            var k = go.AddComponent<SoldierRecoilKick>();
            Assert.IsTrue(k.MatchesId("b12"));
            Assert.IsFalse(k.MatchesId("b1"), "không khớp tiền tố");
            Assert.IsFalse(k.MatchesId("b123"));
            Assert.IsFalse(k.MatchesId(""));

            k.Kick("akm", 0.2f);
            float peak = 0f, peakMs = 0f;
            for (int i = 1; i <= 600; i++)
            {
                k.StepSpring(0.001f);
                if (k.PitchDeg > peak)
                {
                    peak = k.PitchDeg;
                    peakMs = i;
                }
            }

            Assert.AreEqual(SoldierRecoilKick.PeakDegFor("ar"), peak, 0.05f, "đỉnh ngả thân đúng bảng");
            Assert.That(peakMs, Is.InRange(30f, 60f), "đỉnh ở 30–60 ms");
            Assert.IsTrue(k.IsResting, "về nghỉ sau 600 ms");
        }

        [Test]
        public void SoldierKick_OnTheRealSoldier_TiltsTorsoAndGunTogether_FeetUntouched()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assume.That(prefab, Is.Not.Null, "thiếu Soldier.prefab");
            var go = (GameObject)Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            go.name = "Bot_t1_Test";
            _created.Add(go);
            var anim = go.GetComponent<SoldierAnimator>();
            var rig = go.GetComponent<SoldierRig>();
            anim.EnsureInitialized();
            anim.SetGroundProbeSettings(0, false);
            var motion = new RemoteSoldierMotion { Weapon = "akm", Sight = "", Atts = "", Reload = -1f, Hp = 100f, Speed = 0f, Team = "", Act = "" };
            anim.ApplyMotion(in motion);
            double now = 1.0;
            for (int i = 0; i < 30; i++)
            {
                now += 1.0 / 60.0;
                anim.Step(1f / 60f, now);
            }

            Transform gun = null;
            for (int i = 0; i < rig.Body.childCount; i++)
            {
                Transform c = rig.Body.GetChild(i);
                if (c.name.StartsWith("Weapon_") && c.gameObject.activeSelf) gun = c;
            }

            Assume.That(gun, Is.Not.Null, "lính chưa cầm súng (thiếu prefab súng góc 3)");
            var kick = go.AddComponent<SoldierRecoilKick>();
            Vector3 handInGun0 = gun.InverseTransformPoint(rig.HandR.position);
            Vector3 foot0 = rig.FootL.position;
            Vector3 tip0 = gun.TransformPoint(Vector3.forward * 0.6f);
            Vector3 head0 = rig.Head.position;

            kick.Kick("akm", 0.7f);
            for (int i = 0; i < 3; i++) // ~50 ms; so trong CÙNG khung: tư thế SoldierAnimator vừa ghi với tư thế sau khi cộng giật
            {
                now += 1.0 / 60.0;
                anim.Step(1f / 60f, now);
                handInGun0 = gun.InverseTransformPoint(rig.HandR.position);
                foot0 = rig.FootL.position;
                tip0 = gun.TransformPoint(Vector3.forward * 0.6f);
                head0 = rig.Head.position;
                kick.Apply(1f / 60f);
            }

            Vector3 handInGun = gun.InverseTransformPoint(rig.HandR.position);
            Assert.Greater(kick.PitchDeg, 1.5f, "đang ngả thân");
            Assert.Less(Vector3.Distance(handInGun0, handInGun), 0.001f, "tay phải vẫn nắm đúng chỗ trên súng");
            Assert.Less(Vector3.Distance(foot0, rig.FootL.position), 1e-5f, "chân không đổi (IK chân giữ nguyên)");
            Assert.Greater(Vector3.Distance(head0, rig.Head.position), 0.01f, "đầu/vai ngả theo (> 1 cm)");
            Assert.Greater(Vector3.Distance(tip0, gun.TransformPoint(Vector3.forward * 0.6f)), 0.015f, "đầu súng dịch > 1,5 cm");
            Assert.Greater(gun.TransformPoint(Vector3.forward * 0.6f).y, tip0.y, "nòng ngóc lên (thân ngả ra sau)");

            for (int i = 0; i < 60; i++)
            {
                now += 1.0 / 60.0;
                anim.Step(1f / 60f, now);
                kick.Apply(1f / 60f);
            }

            Assert.IsTrue(kick.IsResting, "về nghỉ sau 1 s");
            now += 1.0 / 60.0;
            anim.Step(1f / 60f, now);
            Quaternion animTorso = rig.Torso.localRotation;
            Vector3 animGun = gun.localPosition;
            kick.Apply(1f / 60f);
            Assert.Less(Quaternion.Angle(animTorso, rig.Torso.localRotation), 0.01f, "nghỉ rồi thì không đè tư thế thân của SoldierAnimator");
            Assert.Less(Vector3.Distance(animGun, gun.localPosition), 1e-5f, "không đè tư thế súng");
        }
    }
}
