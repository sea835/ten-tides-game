using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// W23 chars: lính bớt "nhựa, đơ, cứng". Vật liệu: vải nhám có normal map, da smoothness 0,35–0,45; chuyển động thứ cấp:
    /// lệch pha thở giữa lính, mệt khi chạy, lảo đảo khi trúng chân, giật mạnh hơn, liếc đầu theo tiếng súng.
    /// Toán chi tiết nằm ở CoreTests~/SecondaryMotionTests.cs.
    /// </summary>
    public class SoldierSecondaryTests
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private const string MatDir = "Assets/Materials/Soldier";
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _created = new List<GameObject>();
        private GameObject _prefab;
        private double _now = 1.0;

        [SetUp]
        public void SetUp()
        {
            _prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(_prefab);
            _now = 1.0;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] == null) continue;
                var a = _created[i].GetComponent<SoldierAnimator>();
                if (a != null) a.ResetAnimatorState();
                UnityEngine.Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
        }

        private SoldierAnimator Spawn(Vector3 pos)
        {
            GameObject go = UnityEngine.Object.Instantiate(_prefab, pos, Quaternion.identity);
            _created.Add(go);
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(0, false);
            return a;
        }

        private void Run(SoldierAnimator a, int frames)
        {
            for (int f = 0; f < frames; f++)
            {
                _now += Dt;
                a.Step(Dt, _now);
            }
        }

        private static void Apply(SoldierAnimator a, RemoteSoldierMotion m) => a.ApplyMotion(in m);

        // ------------------------------------------------------------------ vật liệu

        private static Material Load(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Assert.IsNotNull(m, "thiếu vật liệu " + path);
            return m;
        }

        [Test]
        public void Suits_AreMatteFabric_WithNormalMap()
        {
            var paths = new List<string> { MatDir + "/Soldier_Suit_Blue.mat", MatDir + "/Soldier_Suit_Red.mat" };
            foreach (string k in OutfitLook.BakedOutfits)
            {
                paths.Add($"{MatDir}/Resources/Soldier_Suit_{k}.mat");
            }

            foreach (string p in paths)
            {
                Material m = Load(p);
                Assert.LessOrEqual(m.GetFloat("_Smoothness"), 0.15f, p + ": vải phải nhám");
                Assert.LessOrEqual(m.GetFloat("_Metallic"), 0.01f, p);
                Assert.IsNotNull(m.GetTexture("_BumpMap"), p + ": phải có normal map vân vải");
            }
        }

        [Test]
        public void SleevesBootsGloves_StayMatte()
        {
            foreach (string k in OutfitLook.BakedOutfits)
            {
                Assert.LessOrEqual(Load($"{MatDir}/Resources/Soldier_Sleeve_{k}.mat").GetFloat("_Smoothness"), 0.15f, k);
            }

            Assert.LessOrEqual(Load(MatDir + "/Human_toigo_ankle_boots_male.mat").GetFloat("_Smoothness"), 0.3f);
            Assert.LessOrEqual(Load(MatDir + "/Human_toigo_gloves_short.mat").GetFloat("_Smoothness"), 0.25f);
        }

        [Test]
        public void Gear_UsesPerTileSmoothnessMask_NotAFlatGloss()
        {
            foreach (string n in new[] { "Soldier_Gear_Blue", "Soldier_Gear_Red" })
            {
                Material m = Load($"{MatDir}/{n}.mat");
                Assert.IsNotNull(m.GetTexture("_MetallicGlossMap"), n + ": độ bóng đến từ mặt nạ từng ô");
                Assert.IsNotNull(m.GetTexture("_BumpMap"), n);
            }
        }

        [Test]
        public void Skin_SmoothnessIs035To045()
        {
            Material m = Load(MatDir + "/Human_body.mat");
            Assert.IsTrue(m.HasProperty("roughnessFactor"));
            float smooth = 1f - m.GetFloat("roughnessFactor");
            Assert.That(smooth, Is.InRange(0.35f, 0.45f), "da không sáp (quá bóng) cũng không phấn (quá nhám)");
        }

        // ------------------------------------------------------------------ chuyển động

        [Test]
        public void TwoSoldiers_BreathOutOfPhase_AndSwapTimersDiffer()
        {
            SoldierAnimator a = Spawn(new Vector3(0f, 0f, 0f)), b = Spawn(new Vector3(3f, 0f, 0f));
            var still = new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" };
            Apply(a, still);
            Apply(b, still);
            Run(a, 30);
            Run(b, 30);
            Assert.Greater(Math.Abs(a.Secondary.Breath - b.Secondary.Breath), 1e-3, "hai lính khác id không thở đồng bộ như robot");
        }

        [Test]
        public void Sprinting_BuildsFatigue()
        {
            SoldierAnimator a = Spawn(Vector3.zero);
            Apply(a, new RemoteSoldierMotion { Moving = true, Running = true, Speed = 7f, Hp = 100f, Weapon = "m416" });
            Run(a, 60 * 5);
            Assert.Greater(a.Secondary.Fatigue, 0.3, "chạy nước rút 5 s thì mệt");
            Apply(a, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            Run(a, 30);
            Assert.Greater(a.Secondary.BreathAmp, 1.3, "dừng lại vẫn thở dốc");
        }

        [Test]
        public void ShotInTheLeg_Staggers_ShotInTheChest_DoesNot()
        {
            SoldierAnimator leg = Spawn(Vector3.zero);
            Apply(leg, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            Run(leg, 10);
            leg.NotifyShot(0, 0, -1, 0, 0.3, 0);
            Apply(leg, new RemoteSoldierMotion { Speed = 0f, Hp = 80f, Weapon = "m416" });
            double drop = 0;
            for (int f = 0; f < 20; f++)
            {
                Run(leg, 1);
                drop = Math.Max(drop, leg.Secondary.StaggerDrop);
            }

            Assert.IsTrue(leg.LastHitWasLeg);
            Assert.Greater(drop, 0.02, "trúng chân thì khuỵu gối");

            SoldierAnimator chest = Spawn(new Vector3(3f, 0f, 0f));
            Apply(chest, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            Run(chest, 10);
            chest.NotifyShot(0, 0, -1, -3, 1.1, 0);
            Apply(chest, new RemoteSoldierMotion { Speed = 0f, Hp = 80f, Weapon = "m416" });
            Run(chest, 20);
            Assert.IsFalse(chest.LastHitWasLeg);
            Assert.AreEqual(0.0, chest.Secondary.StaggerDrop, 1e-9);
        }

        [Test]
        public void HitReact_IsStrongerThanBeforeW23()
        {
            SoldierAnimator a = Spawn(Vector3.zero);
            Apply(a, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            Run(a, 10);
            a.NotifyShot(0, 0, -1, 0, 1.1, 0); // bắn thẳng từ trước, mất 20 HP (k = 1 trước W23)
            Apply(a, new RemoteSoldierMotion { Speed = 0f, Hp = 80f, Weapon = "m416" });
            Run(a, 1);
            // Đo sau 1 khung lò xo (giảm chấn ×0,733): cũ 5,0 → 3,67; mới 5·1,45 → 5,32.
            Assert.Greater(a.HitSpringXVelocity, 4.8, "giật ngửa mạnh hơn mức cũ (3,67 sau một khung)");
        }

        [Test]
        public void HeardShotOnTheLeft_TurnsHeadLeft_ThenReleases()
        {
            SoldierAnimator a = Spawn(Vector3.zero);
            Apply(a, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            Run(a, 10);
            a.NotifyHeardShot(6.0, 0.0); // web +X = bên trái lính quay yaw 0
            Run(a, 40);
            Assert.Greater(a.Secondary.HeadYaw, 0.4, "liếc về phía có tiếng súng");
            Run(a, 60 * 4);
            Assert.Less(Math.Abs(a.Secondary.HeadYaw), 0.05);

            SoldierAnimator b = Spawn(new Vector3(3f, 0f, 0f));
            Apply(b, new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
            Run(b, 10);
            b.NotifyHeardShot(-3.0 - 6.0, 0.0); // phía phải
            Run(b, 40);
            Assert.Less(b.Secondary.HeadYaw, -0.4);
        }

        [Test]
        public void Secondary_AllBonesStayFinite_InEveryPosture()
        {
            SoldierAnimator a = Spawn(Vector3.zero);
            var postures = new[]
            {
                new RemoteSoldierMotion { Moving = true, Running = true, Speed = 8f, Hp = 100f, Weapon = "m416" },
                new RemoteSoldierMotion { Moving = true, Speed = 1.4f, Hp = 100f, Weapon = "m416" },
                new RemoteSoldierMotion { Moving = true, Speed = 4f, Hp = 100f, Weapon = "" }, // tay không: vung tay tự do
                new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "awm", Aiming = true },
                new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416", Crouching = true },
                new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416", Prone = true },
            };
            foreach (RemoteSoldierMotion m in postures)
            {
                Apply(a, m);
                for (int f = 0; f < 90; f++)
                {
                    Run(a, 1);
                    for (int i = 0; i < SoldierRig.BoneCount; i++)
                    {
                        Transform t = a.Rig.GetBone(i);
                        Quaternion q = t.localRotation;
                        Assert.IsFalse(float.IsNaN(q.x + q.y + q.z + q.w) || float.IsNaN(t.position.x + t.position.y + t.position.z), t.name);
                    }
                }
            }
        }
    }
}
