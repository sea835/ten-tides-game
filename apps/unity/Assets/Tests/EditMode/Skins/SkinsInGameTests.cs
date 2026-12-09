// Skin trong trận: súng trước mặt (WeaponViewModel) và súng trên lính khác (SoldierGunSkin) phủ/gỡ skin theo nguồn skin, Gunsmith dùng chung vật liệu.
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.Character;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Net;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.SkinsInGame
{
    public sealed class SkinsInGameTests
    {
        private const string WeaponDbPath = "Assets/Prefabs/Weapons/WeaponDatabase.asset";
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";

        private readonly System.Collections.Generic.List<Object> _created = new System.Collections.Generic.List<Object>();

        [TearDown]
        public void TearDown()
        {
            SoldierGunSkin.SkinSource = null;
            foreach (Object o in _created) if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        [Test]
        public void SungTruocMatPhuVaGoSkin()
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(WeaponDbPath);
            Assert.IsNotNull(db);
            var camGo = new GameObject("TestCam");
            camGo.AddComponent<Camera>();
            _created.Add(camGo);
            var vmGo = new GameObject("TestVM");
            _created.Add(vmGo);
            var vm = vmGo.AddComponent<WeaponViewModel>();
            vm.Initialize(db, db.Tables, camGo.GetComponent<Camera>());
            WeaponDef def = db.Tables.Catalog.Weapons["m416"];
            var fs = new FireState();
            fs.Gun.Weapon = "m416";
            var stance = new FireStance { FirstPerson = true };

            void Tick() => vm.UpdateViewModel(5000.0, 1f / 60f, true, true, def, "reddot", "", 30, fs, stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);

            vm.SkinOverride = "";
            Tick();
            Assert.AreEqual("", vm.AppliedSkin);
            Assert.AreEqual(0, vm.SkinnedRenderers);

            vm.SkinOverride = "neon-tsunami";
            Tick();
            Assert.AreEqual("neon-tsunami", vm.AppliedSkin);
            Assert.Greater(vm.SkinnedRenderers, 0, "thân, báng, băng đạn của M416");
            Material m = FindSkinMaterial();
            Assert.IsNotNull(m, "có renderer mang vật liệu skin");
            Assert.AreEqual(1f, m.GetFloat("_NeonOn"));

            vm.SkinOverride = "gold";
            Tick();
            Assert.AreEqual("gold", vm.AppliedSkin);

            vm.SkinOverride = "";
            Tick();
            Assert.AreEqual("", vm.AppliedSkin);
            Assert.AreEqual(0, vm.SkinnedRenderers, "gỡ skin thì dựng lại súng gốc");
            Assert.IsNull(FindSkinMaterial());
        }

        [Test]
        public void SungTrenLinhPhuSkinTheoNguonVaDoiDuocGiuaChung()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(prefab);
            var go = (GameObject)Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            go.name = "Player_p1_Test";
            _created.Add(go);
            SoldierAnimator a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();

            string skin = "tiger-stripe";
            SoldierGunSkin.SkinSource = (soldier, weapon) => weapon == "m416" ? skin : "";
            double now = 1.0;
            for (int i = 0; i < 5; i++)
            {
                now += 1.0 / 60.0;
                a.ApplyMotion(new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = "m416" });
                a.Step(1f / 60f, now);
            }

            SoldierGunSkin s = go.GetComponent<SoldierGunSkin>();
            Assert.IsNotNull(s, "SoldierAnimator đăng ký súng với SoldierGunSkin");
            Assert.AreEqual("tiger-stripe", s.AppliedSkin("m416"));
            Assert.Greater(s.SkinnedRenderers("m416"), 0);

            skin = "gold";
            s.CheckNow();
            Assert.AreEqual("gold", s.AppliedSkin("m416"));

            skin = "";
            s.CheckNow();
            Assert.AreEqual("", s.AppliedSkin("m416"));
            Assert.AreEqual(0, s.SkinnedRenderers("m416"));
            a.ResetAnimatorState();
        }

        [Test]
        public void BotKhongTheoDoiSkin()
        {
            var go = new GameObject("Bot_ai1_X");
            _created.Add(go);
            var gun = new GameObject("gun");
            gun.transform.SetParent(go.transform, false);
            SoldierGunSkin s = SoldierGunSkin.For(go);
            s.Register("m416", gun);
            Assert.AreEqual("", s.AppliedSkin("m416"));
            Assert.AreSame(s, SoldierGunSkin.For(go), "mỗi lính một component");
        }

        private static Material FindSkinMaterial()
        {
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (Material m in r.sharedMaterials)
                    if (m != null && m.name.StartsWith("skin_")) return m;
            return null;
        }
    }
}
