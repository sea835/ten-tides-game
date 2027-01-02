using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Bench;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Protocol;
using TenTides.Game;
using TenTides.Map;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.Weapons;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Hud
{
    public class HudShopScopeTests
    {
        private static WeaponTables _tables;

        private static WeaponTables Tables => _tables ?? (_tables = WeaponTables.LoadDefault());

        private static BuyCatalog Catalog() => BuyCatalog.Build(Tables.Catalog, BattleShopController.AmmoList(Tables));

        // ---------------------------------------------------------------- luật mở / mua

        [Test]
        public void BuyRules_OpenOnlyWhenAliveInPrepOrBattle()
        {
            Assert.IsTrue(BuyRules.CanOpen("prep", true));
            Assert.IsTrue(BuyRules.CanOpen("battle", true));
            Assert.IsFalse(BuyRules.CanOpen("battle", false), "gục thì không mở");
            Assert.IsFalse(BuyRules.CanOpen("lobby", true));
            Assert.IsFalse(BuyRules.CanOpen("ended", true));
            Assert.IsFalse(BuyRules.CanOpen("", true));
        }

        [Test]
        public void BuyRules_CanHealFollowsShooterTsAndServerRules()
        {
            Assert.IsTrue(BuyRules.CanHeal("bandage", true, false, 2, 60));
            Assert.IsFalse(BuyRules.CanHeal("bandage", true, false, 2, 75), "băng gạc chỉ hồi tới 75 máu");
            Assert.IsTrue(BuyRules.CanHeal("medkit", true, false, 1, 99));
            Assert.IsFalse(BuyRules.CanHeal("medkit", true, false, 1, 100));
            Assert.IsFalse(BuyRules.CanHeal("medkit", true, false, 0, 10), "hết món");
            Assert.IsFalse(BuyRules.CanHeal("medkit", false, false, 1, 10), "gục");
            Assert.IsFalse(BuyRules.CanHeal("medkit", true, true, 1, 10), "đang ngồi xe");
            Assert.IsFalse(BuyRules.CanHeal("syringe", true, false, 5, 10), "món lạ");
        }

        [Test]
        public void BuyRules_MoneyAndPriceLabels()
        {
            Assert.AreEqual("12.500$", BuyRules.MoneyLabel(12500));
            Assert.AreEqual("0$", BuyRules.MoneyLabel(0));
            Assert.AreEqual("Miễn phí", BuyRules.PriceLabel(0));
            Assert.AreEqual("2700$", BuyRules.PriceLabel(2700));
            var item = new BuyItem { Id = "m416", Price = 2700 };
            Assert.IsTrue(BuyRules.CanBuy(item, 2700));
            Assert.IsFalse(BuyRules.CanBuy(item, 2699));
            Assert.IsFalse(BuyRules.CanBuy(new BuyItem { Id = new string('x', 41), Price = 0 }, 100), "item dài quá 40 ký tự bị zod từ chối");
        }

        // ---------------------------------------------------------------- danh mục hàng

        [Test]
        public void Catalog_GunsMatchWebOrderAndText()
        {
            IReadOnlyList<BuyItem> guns = Catalog().Items(BuyTab.Guns);
            Assert.AreEqual(14, guns.Count, "14 khẩu có giá (M249 và AWM chỉ nhặt)");
            string[] expected = { "p92", "deagle", "ump45", "vector", "m416", "akm", "scar", "dp28", "s686", "s1897", "sks", "kar98k", "rpg7", "igla" };
            // Thứ tự nhóm của web: súng lục, tiểu liên, súng trường, súng máy, shotgun, bắn tỉa bán tự động, bắn tỉa, chống tăng.
            string[] ids = new string[guns.Count];
            for (int i = 0; i < guns.Count; i++) ids[i] = guns[i].Id;
            CollectionAssert.AreEquivalent(expected, ids);
            Assert.AreEqual("p92", guns[0].Id);
            Assert.AreEqual("Súng lục", guns[0].Section);
            Assert.AreEqual(250, guns[0].Price);
            Assert.AreEqual("32 sát thương · 450 phát/phút · băng 15 · đạn bay 360 m/s", guns[0].Sub);
            BuyItem s686 = Find(guns, "s686");
            Assert.IsTrue(s686.Sub.Contains("×"), "shotgun hiện số đạn chùm: " + s686.Sub);
            Assert.IsNull(FindOrNull(guns, "m249"));
            Assert.IsNull(FindOrNull(guns, "awm"));
            Assert.IsNull(FindOrNull(guns, "minigun"), "súng chi viện không bán");
        }

        [Test]
        public void Catalog_EveryItemHasServerPriceAndFitsMessageLimit()
        {
            WeaponCatalogCheck(Catalog());
        }

        private static void WeaponCatalogCheck(BuyCatalog c)
        {
            foreach (BuyTab tab in Enum.GetValues(typeof(BuyTab)))
            {
                foreach (BuyItem it in c.Items(tab))
                {
                    Assert.IsFalse(string.IsNullOrEmpty(it.Id), tab + " có mục không id");
                    Assert.LessOrEqual(it.Id.Length, BuyRules.MaxItemLength, it.Id);
                    Assert.GreaterOrEqual(it.Price, 0);
                    if (it.Id.StartsWith("outfit:")) Assert.AreEqual(0, it.Price);
                    else if (it.Id.StartsWith("ammo:")) Assert.IsTrue(Tables.Ammo.ContainsKey(it.Id.Substring(5)), it.Id);
                    else if (it.Id.StartsWith("sight:")) Assert.AreEqual(Tables.Catalog.Sights[it.Id.Substring(6)].Price, it.Price, it.Id);
                    else if (it.Id.StartsWith("att:")) Assert.AreEqual(Tables.Catalog.Attachments[it.Id.Substring(4)].Price, it.Price, it.Id);
                }
            }
        }

        [Test]
        public void Catalog_SightsAttachmentsAmmoAndGearAreComplete()
        {
            BuyCatalog c = Catalog();
            // 5 ống có giá (8x miễn phí chỉ nhặt): reddot, holo, x2, x4, x15, x20 → 6.
            var sights = new List<string>();
            foreach (BuyItem it in c.Items(BuyTab.Sights)) sights.Add(it.Id);
            CollectionAssert.AreEqual(new[] { "sight:reddot", "sight:holo", "sight:x2", "sight:x4", "sight:x15", "sight:x20" }, sights);
            StringAssert.Contains("kính phản xạ", Find(c.Items(BuyTab.Sights), "sight:reddot").Sub);
            StringAssert.Contains("ống kính", Find(c.Items(BuyTab.Sights), "sight:x4").Sub);
            // Súng chống tăng không lắp được ống nào, nên dòng phụ liệt kê tên súng (web cũng vậy: "mọi súng" chỉ khi vừa hết mọi khẩu).
            StringAssert.Contains(Tables.Catalog.Weapons["p92"].Name, Find(c.Items(BuyTab.Sights), "sight:reddot").Sub);
            StringAssert.DoesNotContain(Tables.Catalog.Weapons["rpg7"].Name, Find(c.Items(BuyTab.Sights), "sight:reddot").Sub);
            StringAssert.Contains(Tables.Catalog.Weapons["kar98k"].Name, Find(c.Items(BuyTab.Sights), "sight:x20").Sub);
            StringAssert.DoesNotContain(Tables.Catalog.Weapons["m416"].Name, Find(c.Items(BuyTab.Sights), "sight:x20").Sub);

            // Phụ kiện có giá: 15 loại trừ extquick (giá 0).
            Assert.AreEqual(14, c.Items(BuyTab.Attachments).Count);
            Assert.AreEqual(300, Find(c.Items(BuyTab.Attachments), "att:flashlight").Price);
            Assert.IsNull(FindOrNull(c.Items(BuyTab.Attachments), "att:extquick"));
            Assert.AreEqual("Đầu nòng", c.Items(BuyTab.Attachments)[0].Section);

            Assert.AreEqual(8, c.Items(BuyTab.Ammo).Count);
            Assert.AreEqual("ammo:300", c.Items(BuyTab.Ammo)[0].Id);

            // Giáp cấp 1–2, mũ cấp 1–2, 4 đồ ném, 2 đồ hồi máu.
            IReadOnlyList<BuyItem> gear = c.Items(BuyTab.Gear);
            Assert.AreEqual(2 + 2 + 4 + 2, gear.Count);
            Assert.AreEqual("armor:1", gear[0].Id);
            Assert.AreEqual("bandage", Find(gear, "bandage").Id);
            Assert.AreEqual("+15 máu (tối đa 75) · 2.5s", Find(gear, "bandage").Sub);
            Assert.AreEqual("mang tối đa 4", Find(gear, "frag").Sub);
            Assert.AreEqual(6, c.Items(BuyTab.Outfit).Count);
            Assert.AreEqual("outfit:woodland", c.Items(BuyTab.Outfit)[0].Id);
        }

        [Test]
        public void ShopData_MatchesExportedTables()
        {
            string dir = Path.Combine(Application.dataPath, "Data", "Tables");
            AssertTiers(BattleShopData.Armor, File.ReadAllText(Path.Combine(dir, "armor.json")));
            AssertTiers(BattleShopData.Helmets, File.ReadAllText(Path.Combine(dir, "helmets.json")));

            string thr = File.ReadAllText(Path.Combine(dir, "throwables.json"));
            foreach (BuyConsumable t in BattleShopData.Throwables)
            {
                Match m = Regex.Match(thr, "\"" + t.Id + "\"\\s*:\\s*\\{([^}]*)\\}");
                Assert.IsTrue(m.Success, t.Id);
                Assert.AreEqual(t.Max, IntOf(m.Groups[1].Value, "max"), t.Id + " max");
                Assert.AreEqual(t.Price, IntOf(m.Groups[1].Value, "price"), t.Id + " price");
            }
        }

        private static void AssertTiers(BuyArmorTier[] tiers, string json)
        {
            MatchCollection objs = Regex.Matches(json, "\\{[^}]*\\}");
            Assert.AreEqual(tiers.Length, objs.Count);
            for (int i = 0; i < tiers.Length; i++)
            {
                string o = objs[i].Value;
                Assert.AreEqual(tiers[i].Level, IntOf(o, "level"));
                Assert.AreEqual(tiers[i].Durability, IntOf(o, "durability"));
                Assert.AreEqual(tiers[i].Price, IntOf(o, "price"));
                Assert.AreEqual(tiers[i].Absorb, double.Parse(Regex.Match(o, "\"absorb\"\\s*:\\s*([0-9.]+)").Groups[1].Value, CultureInfo.InvariantCulture), 1e-9);
                StringAssert.Contains(tiers[i].Name, o);
            }
        }

        private static int IntOf(string json, string key)
        {
            return int.Parse(Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?[0-9]+)").Groups[1].Value, CultureInfo.InvariantCulture);
        }

        private static BuyItem Find(IReadOnlyList<BuyItem> list, string id)
        {
            BuyItem it = FindOrNull(list, id);
            Assert.IsNotNull(it, "không thấy " + id);
            return it;
        }

        private static BuyItem FindOrNull(IReadOnlyList<BuyItem> list, string id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return list[i];
            return null;
        }

        // ---------------------------------------------------------------- phần tử cửa hàng

        [Test]
        public void BuyMenu_DisablesUnaffordableAndSendsTheItemIdOnClick()
        {
            var menu = new BuyMenuElement();
            menu.SetCatalog(Catalog());
            menu.SetKit(new BuyKitView { Money = 1000, Armor = 0, Helmet = 0, Outfit = "woodland" });
            Assert.AreEqual("1.000$", menu.MoneyText);
            int guns = menu.ItemButtonCount;
            Assert.AreEqual(14, guns);

            // p92 (250$) mua được, m416 (2700$) mờ đi.
            Button p92 = menu.Q<Button>("buy-p92");
            Button m416 = menu.Q<Button>("buy-m416");
            Assert.IsTrue(p92.enabledSelf);
            Assert.IsFalse(m416.enabledSelf);

            BuyItem got = null;
            menu.BuyClicked += i => got = i;
            Assert.IsTrue(menu.SimulateClick("p92"));
            Assert.AreEqual("p92", got.Id);
            got = null;
            Assert.IsFalse(menu.SimulateClick("m416"), "hết tiền thì bấm không có tác dụng");
            Assert.IsNull(got);
        }

        [Test]
        public void BuyMenu_TabsSwitchLists_AndMarkEquippedGear()
        {
            var menu = new BuyMenuElement();
            menu.SetCatalog(Catalog());
            menu.SetKit(new BuyKitView { Money = 5000, Armor = 2, Helmet = 0, Outfit = "snow" });
            menu.SetTab(BuyTab.Gear);
            Assert.AreEqual(BuyTab.Gear, menu.CurrentTab);
            Assert.AreEqual(10, menu.ItemButtonCount);
            Label sub = menu.Q<Button>("buy-armor:2").Q<Label>(className: "b-buy-sub");
            StringAssert.Contains("đang mặc", sub.text);
            StringAssert.DoesNotContain("đang mặc", menu.Q<Button>("buy-armor:1").Q<Label>(className: "b-buy-sub").text);

            menu.SetTab(BuyTab.Outfit);
            Assert.AreEqual(6, menu.ItemButtonCount);
            Assert.IsTrue(menu.Q<Button>("buy-outfit:snow").ClassListContains("on"));
            Assert.IsFalse(menu.Q<Button>("buy-outfit:woodland").ClassListContains("on"));
            BuyItem got = null;
            menu.BuyClicked += i => got = i;
            Assert.IsTrue(menu.SimulateClick("outfit:desert"), "trang phục miễn phí");
            Assert.AreEqual("outfit:desert", got.Id);
        }

        [Test]
        public void BuyMenu_ServerRejectionShowsAndClearsOnOpen()
        {
            var menu = new BuyMenuElement();
            menu.SetCatalog(Catalog());
            menu.Open();
            Assert.IsTrue(menu.IsOpen);
            menu.ShowMessage("Không đủ tiền.");
            Assert.AreEqual("Không đủ tiền.", menu.MessageText);
            Assert.AreEqual(DisplayStyle.Flex, menu.Q<Label>("buy-msg").style.display.value);
            menu.Close();
            Assert.IsFalse(menu.IsOpen);
            menu.Open();
            Assert.AreEqual(string.Empty, menu.MessageText);
        }

        // ---------------------------------------------------------------- gửi message

        [Test]
        public void ShopController_SendsBattleBuyWithValidatedSchema()
        {
            var go = new GameObject("shop");
            try
            {
                var ctl = go.AddComponent<BattleShopController>();
                string name = null;
                Dictionary<string, object> wire = null;
                ctl.OnOutboundMessageValidated += (n, w) => { name = n; wire = w; };
                Assert.IsTrue(ctl.TrySendBuy("m416"));
                Assert.AreEqual("battleBuy", name);
                Assert.AreEqual("m416", wire["item"]);
                Assert.IsNull(MessageValidator.Validate(new BattleBuyMessage { item = "outfit:woodland" }));

                name = null;
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new Regex("BattleBuyMessage invalid"));
                Assert.IsFalse(ctl.TrySendBuy(new string('a', 41)));
                Assert.IsNull(name, "gói quá dài không được gửi");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ShopController_SendsHealOnlyWhenWebRulesAllow()
        {
            var go = new GameObject("shop");
            try
            {
                var ctl = go.AddComponent<BattleShopController>();
                var sent = new List<string>();
                ctl.OnOutboundMessageValidated += (n, w) => sent.Add(n + ":" + w["kind"]);
                Assert.IsTrue(ctl.TryHeal("bandage", alive: true, inVehicle: false, have: 3, hp: 40));
                Assert.IsTrue(ctl.TryHeal("medkit", true, false, 1, 20));
                Assert.IsFalse(ctl.TryHeal("medkit", true, false, 0, 20));
                Assert.IsFalse(ctl.TryHeal("bandage", true, false, 3, 80));
                Assert.IsFalse(ctl.TryHeal("bandage", true, true, 3, 10));
                CollectionAssert.AreEqual(new[] { "heal:bandage", "heal:medkit" }, sent);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HudModal_BlocksGameplayWhileShopIsOpen()
        {
            HudModal.BuyMenuOpen = false;
            Assert.IsFalse(HudModal.BlocksGameplayInput);
            HudModal.BuyMenuOpen = true;
            Assert.IsTrue(HudModal.BlocksGameplayInput);
            HudModal.BuyMenuOpen = false;
        }

        // ---------------------------------------------------------------- ống ngắm

        [Test]
        public void Scope_EyeRadiusByZoomLikeWeb()
        {
            Assert.AreEqual(44f, ScopeMath.EyeRadiusVmin(2f));
            Assert.AreEqual(36f, ScopeMath.EyeRadiusVmin(4f));
            Assert.AreEqual(32f, ScopeMath.EyeRadiusVmin(8f));
            Assert.AreEqual(28f, ScopeMath.EyeRadiusVmin(15f));
            Assert.AreEqual(28f, ScopeMath.EyeRadiusVmin(20f));
        }

        [Test]
        public void Scope_ReticleKindFollowsSightsJson()
        {
            Assert.AreEqual(ScopeReticleKind.Chevron, ScopeMath.ReticleOf(Tables.Catalog.Sights["x2"].Reticle));
            Assert.AreEqual(ScopeReticleKind.Cross, ScopeMath.ReticleOf(Tables.Catalog.Sights["x4"].Reticle));
            Assert.AreEqual(ScopeReticleKind.Mil, ScopeMath.ReticleOf(Tables.Catalog.Sights["x8"].Reticle));
            Assert.AreEqual(ScopeReticleKind.Mil, ScopeMath.ReticleOf(Tables.Catalog.Sights["x20"].Reticle));
            Assert.AreEqual(ScopeReticleKind.None, ScopeMath.ReticleOf(Tables.Catalog.Sights["reddot"].Reticle));
        }

        [Test]
        public void Scope_BdcTicksStartAboveZeroAndMatchDropFormula()
        {
            var ticks = new List<ScopeTick>();
            // Ống 20x, đạn 400 m/s. Có lực cản (docs/SERVER-RULES-1209.md) nên đạn rơi nhanh, chỉ còn 200–400 m lọt khung.
            ScopeMath.ComputeTicks(20f, 400f, 100f, 600f, 4f, 70f, 1080f, ticks);
            Assert.AreEqual(3, ticks.Count);
            Assert.AreEqual(200, ticks[0].Meters, "vạch đầu ở 200 m khi zero 100 m");
            for (int i = 1; i < ticks.Count; i++)
            {
                Assert.Greater(ticks[i].Meters, ticks[i - 1].Meters);
                Assert.Greater(ticks[i].OffsetPx, ticks[i - 1].OffsetPx, "đạn rơi nhiều hơn thì vạch thấp hơn");
            }

            // Vạch 300 m: tan[(rơi(300)/300) − (rơi(100)/100)], rơi = BulletPhysics.BulletDrop (có lực cản).
            ScopeTick t300 = ticks.Find(t => t.Meters == 300);
            double d300 = TenTides.Core.Combat.BulletPhysics.BulletDrop(400.0, 300.0) / 300.0;
            double d100 = TenTides.Core.Combat.BulletPhysics.BulletDrop(400.0, 100.0) / 100.0;
            Assert.Greater(d300 - d100, 0.5 * 9.81 * (Math.Pow(0.75, 2) / 300.0 - Math.Pow(0.25, 2) / 100.0), "lực cản làm rơi nhiều hơn chân không");
            Assert.AreEqual(Math.Tan(d300 - d100), t300.TanAngle, 1e-6);
            Assert.AreEqual(Math.Max(1.2, 6.0 - 300.0 / 150.0), t300.WidthVh, 1e-5);
        }

        [Test]
        public void Scope_LowZoomHasNoTicksAndFastBulletsDropOverlappingOnes()
        {
            var ticks = new List<ScopeTick>();
            ScopeMath.ComputeTicks(2f, 400f, 100f, 600f, 30f, 70f, 1080f, ticks);
            Assert.AreEqual(0, ticks.Count, "ống 2x không có vạch bù đạn rơi");
            ScopeMath.ComputeTicks(4f, 5000f, 100f, 600f, 17f, 70f, 1080f, ticks);
            Assert.Less(ticks.Count, 5, "đạn rất nhanh: vạch sát nhau bị bỏ bớt");
        }

        [Test]
        public void Scope_FadesInDuringAds()
        {
            Assert.AreEqual(0f, ScopeMath.Opacity(0.2f));
            Assert.AreEqual(0.5f, ScopeMath.Opacity(0.7f), 1e-5f);
            Assert.AreEqual(1f, ScopeMath.Opacity(1f));
        }

        [Test]
        public void ScopeParallax_StillViewOnlySwaysSlightly_TurningLagsOpposite()
        {
            var p = new ScopeParallax();
            Vector2 still = Vector2.zero;
            for (int i = 0; i < 120; i++) still = p.Step(30f, -5f, 0f, 8f, 1080f, 1f / 60f);
            Assert.Less(still.magnitude, 1080f * 0.01f, "đứng yên chỉ lắc nhịp thở rất nhẹ");

            // Quay phải 3° trong một khung: vành kính trôi sang trái (offset x âm).
            var q = new ScopeParallax();
            q.Step(30f, 0f, 0f, 8f, 1080f, 1f / 60f);
            Vector2 turn = q.Step(33f, 0f, 0f, 8f, 1080f, 1f / 60f);
            Assert.Less(turn.x, -1f);
            Assert.LessOrEqual(Mathf.Abs(turn.x), 1080f * 0.035f + 1080f * 0.0035f * 1.3f + 0.01f, "bị chặn ở 3,5% chiều cao màn hình");
        }

        [Test]
        public void ScopeElement_ShowsOnlyWhenActiveAndFullyRaised()
        {
            var el = new ScopeElement();
            var s = new ScopeState { Active = true, Zoom = 4f, Reticle = ScopeReticleKind.Cross, AdsT = 0.3f, SightName = "Ống 4x", ZeroMeters = 100f };
            el.Apply(s, true, Vector2.zero, 1920f, 1080f);
            Assert.IsFalse(el.IsShown, "chưa đưa súng lên đủ thì chưa hiện");
            s.AdsT = 1f;
            s.Ticks.Add(new ScopeTick { Meters = 200, OffsetPx = 40f, WidthVh = 4.7f, TanAngle = 0.001f });
            el.Apply(s, true, Vector2.zero, 1920f, 1080f);
            Assert.IsTrue(el.IsShown);
            Assert.AreEqual(1, el.TickCount);
            Assert.AreEqual(ScopeReticleKind.Cross, el.Reticle);
            el.Apply(s, false, Vector2.zero, 1920f, 1080f);
            Assert.IsFalse(el.IsShown, "gục / lên xe thì tắt");
        }

        [Test]
        public void HudBinder_FillScopeUsesRealWeaponAndSightTables()
        {
            var scope = new ScopeState();
            HudBinder.FillScope(scope, true, Tables, "kar98k", "x8", 100.0, 1.0);
            Assert.IsTrue(scope.Active);
            Assert.AreEqual(8f, scope.Zoom);
            Assert.AreEqual(ScopeReticleKind.Mil, scope.Reticle);
            Assert.AreEqual(Tables.Catalog.Weapons["kar98k"].Velocity, scope.BulletVelocity, 1e-3);
            Assert.AreEqual(TenTides.Core.Weapons.WeaponRules.MaxRangeOf(Tables.Catalog.Weapons["kar98k"]), scope.MaxRangeMeters, 1e-3);
            Assert.AreEqual("Ống 8x", scope.SightName);

            HudBinder.FillScope(scope, true, Tables, "m416", "reddot", 100.0, 1.0);
            Assert.IsFalse(scope.Active, "kính phản xạ không phải ống kính");
            HudBinder.FillScope(scope, false, Tables, "kar98k", "x8", 100.0, 1.0);
            Assert.IsFalse(scope.Active, "chưa ngắm thì không hiện ống");
            HudBinder.FillScope(scope, true, Tables, "kar98k", "", 100.0, 1.0);
            Assert.IsFalse(scope.Active, "không lắp ống");
        }

        // ---------------------------------------------------------------- màn tải

        [Test]
        public void LoadProgress_WeightsAddUpAndNeverGoBackwards()
        {
            Assert.AreEqual(1f, LoadProgressMath.ShaderWeight + LoadProgressMath.BuildWeight + LoadProgressMath.AttachWeight, 1e-6f);
            Assert.AreEqual(1f, LoadProgressMath.Overall(1f, 1f, 1f), 1e-6f);
            Assert.AreEqual(0.30f, LoadProgressMath.Overall(1f, 0f, 0f), 1e-6f);
            Assert.AreEqual(1f, LoadProgressMath.Overall(0f, 1f, 1f, includeShaders: false), 1e-6f);

            float shown = 0.4f;
            Assert.AreEqual(0.4f, LoadProgressMath.SmoothForward(shown, 0.1f, 0.016f), "mục tiêu thấp hơn thì đứng yên, không lùi");
            float next = LoadProgressMath.SmoothForward(shown, 1f, 0.1f);
            Assert.Greater(next, shown);
            Assert.LessOrEqual(next, 1f);
            Assert.AreEqual("0%", LoadProgressMath.PercentText(0f));
            Assert.AreEqual("64%", LoadProgressMath.PercentText(0.649f));
            Assert.AreEqual("100%", LoadProgressMath.PercentText(1.2f));
        }

        [Test]
        public void LoadProgress_EvaluatePicksShadersThenMapStages()
        {
            Assert.IsTrue(LoadProgressMath.Evaluate(true, 0.5f, LoadProgressMath.MapBuilding, 0f, out LoadStage st, out float p));
            Assert.AreEqual(LoadStage.Shaders, st, "đang làm nóng thì hiện phần làm nóng");
            Assert.AreEqual(0.5f, p, 1e-6f);

            Assert.IsTrue(LoadProgressMath.Evaluate(false, 1f, LoadProgressMath.MapPending, 0f, out st, out p));
            Assert.AreEqual(LoadStage.Waiting, st);
            Assert.Less(p, 0.05f);
            Assert.IsTrue(LoadProgressMath.Evaluate(false, 1f, LoadProgressMath.MapBuilding, 0f, out st, out float pb));
            Assert.AreEqual(LoadStage.MapBuild, st);
            Assert.Greater(pb, p);
            Assert.IsTrue(LoadProgressMath.Evaluate(false, 1f, LoadProgressMath.MapAttaching, 0.5f, out st, out float pa));
            Assert.AreEqual(LoadStage.MapAttach, st);
            Assert.Greater(pa, pb);
            Assert.Greater(pa, 0.6f, "dựng xong thì đã quá 64% thanh");
            Assert.IsFalse(LoadProgressMath.Evaluate(false, 1f, LoadProgressMath.MapIdle, 0f, out st, out p));
            Assert.AreEqual(LoadStage.Ready, st);
        }

        [Test]
        public void PsoWarmup_CombinesVariantAndStateProgress()
        {
            Assert.AreEqual(1f, PsoWarmup.CombineProgress(false, 0f, false, 0f));
            Assert.AreEqual(0.5f, PsoWarmup.CombineProgress(true, 0.5f, false, 0f), 1e-6f);
            Assert.AreEqual(0.25f, PsoWarmup.CombineProgress(false, 1f, true, 0.25f), 1e-6f);
            Assert.AreEqual(0.4f + 0.6f * 0.5f, PsoWarmup.CombineProgress(true, 1f, true, 0.5f), 1e-6f);
        }

        [Test]
        public void RoomMapLoader_StartsIdle()
        {
            var go = new GameObject("loader");
            try
            {
                var loader = go.AddComponent<RoomMapLoader>();
                Assert.AreEqual(RoomMapLoader.LoadPhase.Idle, loader.Phase);
                Assert.IsFalse(loader.IsLoading);
                Assert.AreEqual(string.Empty, loader.LoadingMapId);
                Assert.AreEqual((int)RoomMapLoader.LoadPhase.Pending, LoadProgressMath.MapPending);
                Assert.AreEqual((int)RoomMapLoader.LoadPhase.Building, LoadProgressMath.MapBuilding);
                Assert.AreEqual((int)RoomMapLoader.LoadPhase.Attaching, LoadProgressMath.MapAttaching);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void LoadingScreen_BuildsWithBarAndLabels()
        {
            VisualElement root = MapLoadingScreen.Build(null);
            Assert.IsNotNull(root.Q<Label>("load-stage"));
            Assert.IsNotNull(root.Q<Label>("load-percent"));
            Assert.IsNotNull(root.Q<VisualElement>("load-bar-fill"));
            Assert.AreEqual(PickingMode.Position, root.pickingMode, "chặn chuột xuống màn bên dưới");
        }

        // ---------------------------------------------------------------- killcam khi kẻ giết ngồi trong xe

        [Test]
        public void KillcamVehicle_CameraSitsBehindAboveAndLooksWhereTheGunAims()
        {
            double[] half = KillcamVehicleRig.HalfOf("tank");
            Assert.AreEqual(3.1, half[2], 1e-9);
            // rotY = 0: hướng nhìn +z (web). Camera phải ở −z (sau), cao hơn nóc, lệch phải.
            V3 cam = KillcamVehicleRig.CameraWant(10, 5, 20, 0, half);
            V3 look = KillcamVehicleRig.LookWant(10, 5, 20, 0, 0, half);
            Assert.Less(cam.Z, 20 - 6.0, "lùi ra sau xe ít nhất 6 m");
            Assert.AreEqual(20 - Math.Max(KillcamVehicleRig.MinBack, 3.1 + KillcamVehicleRig.BackMargin), cam.Z, 1e-9);
            Assert.Greater(cam.Y, 5 + 2 * half[1], "ở trên nóc xe");
            Assert.Greater(look.Z, 20 + 29, "nhìn thẳng tới 30 m theo hướng ngắm");
            Assert.AreEqual(5 + KillcamVehicleRig.EyeHeight(half), look.Y, 1e-9);

            // Quay 90° (rotY = π/2: hướng +x): camera lùi về −x.
            V3 cam2 = KillcamVehicleRig.CameraWant(0, 0, 0, Math.PI / 2, half);
            Assert.Less(cam2.X, -6.0);
            Assert.AreEqual(0.0, cam2.Z, 1.5);
        }

        [Test]
        public void KillcamVehicle_BiggerBodyPullsFurtherBack_AndHeliFallsBackToTank()
        {
            double[] jeep = KillcamVehicleRig.HalfOf("jeep");
            double[] tank = KillcamVehicleRig.HalfOf("tank");
            double backJeep = -KillcamVehicleRig.CameraWant(0, 0, 0, 0, jeep).Z;
            double backTank = -KillcamVehicleRig.CameraWant(0, 0, 0, 0, tank).Z;
            Assert.GreaterOrEqual(backTank, backJeep);
            Assert.GreaterOrEqual(backJeep, KillcamVehicleRig.MinBack);
            CollectionAssert.AreEqual(tank, KillcamVehicleRig.HalfOf("heli"));
            CollectionAssert.AreEqual(tank, KillcamVehicleRig.HalfOf(""));
            V3 pivot = KillcamVehicleRig.Pivot(1, 2, 3, tank);
            Assert.AreEqual(2 + KillcamVehicleRig.EyeHeight(tank), pivot.Y, 1e-9);
        }
    }
}
