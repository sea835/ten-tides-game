// Chụp ảnh các màn meta (Kho súng · Gacha, lật thẻ, kho skin, hồ sơ quân nhân, thẻ tên trong sảnh) ở 1920 × 1080 bằng server tài khoản giả.
// Chạy: TT_SHOT_DIR=<thư mục> unity_exec.sh <worktree> TenTides.EditorTools.Shots.MetaShots.Capture
// Ảnh nào cũng ghi vào thư mục ảnh; shots.log ghi số điểm ảnh sáng và lỗi.
using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Account.Meta.Gunsmith;
using TenTides.Weapons;
using UnityEditor;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.EditorTools.Shots
{
    public static class MetaShots
    {
        private const string LobbyUxml = "Assets/UI/Lobby/Lobby.uxml";

        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Path.GetTempPath(), "tentides-meta-shots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void Capture()
        {
            string dir = ShotDir();
            var log = new List<string>();
            try
            {
                Gallery(dir, log);
                Screens(dir, log);
            }
            catch (Exception e)
            {
                log.Add("LỖI: " + e);
            }

            File.WriteAllText(Path.Combine(dir, "shots.log"), string.Join("\n", log));
            Debug.Log("[MetaShots] " + string.Join(" | ", log));
        }

        /// <summary>Chỉ ảnh phần tử vector và ô: quân hàm, huy hiệu, thẻ tên, skin.</summary>
        public static void CaptureGallery()
        {
            string dir = ShotDir();
            var log = new List<string>();
            try
            {
                Gallery(dir, log);
            }
            catch (Exception e)
            {
                log.Add("LỖI: " + e);
            }

            File.WriteAllText(Path.Combine(dir, "shots-gallery.log"), string.Join("\n", log));
            Debug.Log("[MetaShots] " + string.Join(" | ", log));
        }

        private static VisualElement Fresh(MetaShotRig rig)
        {
            VisualElement root = rig.Load(LobbyUxml);
            root.Q<VisualElement>("lobby-root").style.display = DisplayStyle.None;
            MetaUi.ApplyStyle(root);
            var host = new VisualElement { name = "shot-host" };
            host.style.position = Position.Absolute;
            host.style.left = 0;
            host.style.right = 0;
            host.style.top = 0;
            host.style.bottom = 0;
            host.style.backgroundColor = new Color(0.047f, 0.067f, 0.09f, 1f);
            host.style.color = new Color(0.96f, 0.94f, 0.89f, 1f);
            root.Add(host);
            return host;
        }

        private static Label Title(string text)
        {
            Label l = MetaUi.L(text, "mt-h2");
            l.style.marginTop = 14;
            l.style.marginBottom = 8;
            l.style.marginLeft = 24;
            l.style.fontSize = 20;
            return l;
        }

        private static void Gallery(string dir, List<string> log)
        {
            using (var rig = new MetaShotRig())
            {
                // 1) 30 quân hàm + 10 huy hiệu.
                VisualElement host = Fresh(rig);
                host.Add(Title("Quân hàm (30)"));
                var ranks = new VisualElement();
                ranks.style.flexDirection = FlexDirection.Row;
                ranks.style.flexWrap = Wrap.Wrap;
                ranks.style.marginLeft = 24;
                foreach (RankDef r in Ranks.List)
                {
                    var cell = new VisualElement();
                    cell.style.alignItems = Align.Center;
                    cell.style.marginRight = 22;
                    cell.style.marginBottom = 10;
                    cell.style.width = 100;
                    cell.Add(new RankBadgeElement(r.Rank, 84f));
                    Label n = MetaUi.L(r.Name, "mt-muted");
                    n.style.fontSize = 12;
                    cell.Add(n);
                    ranks.Add(cell);
                }

                host.Add(ranks);
                host.Add(Title("Huy hiệu (10)"));
                var emblems = new VisualElement();
                emblems.style.flexDirection = FlexDirection.Row;
                emblems.style.marginLeft = 24;
                foreach (EmblemDef e in Emblems.List)
                {
                    var cell = new VisualElement();
                    cell.style.alignItems = Align.Center;
                    cell.style.marginRight = 24;
                    cell.Add(new EmblemElement(e.Id, 120f));
                    Label n = MetaUi.L(e.Name, "mt-muted");
                    n.style.fontSize = 13;
                    cell.Add(n);
                    emblems.Add(cell);
                }

                host.Add(emblems);
                rig.Snap(Path.Combine(dir, "01_ranks_emblems.png"), log);

                // 2) Thẻ tên (11) cỡ lớn, hai cột.
                host = Fresh(rig);
                host.Add(Title("Thẻ tên (11)"));
                var cards = new VisualElement();
                cards.style.flexDirection = FlexDirection.Row;
                cards.style.flexWrap = Wrap.Wrap;
                cards.style.marginLeft = 24;
                for (int i = 0; i < CallingCards.List.Length; i++)
                {
                    CallingCardDef c = CallingCards.List[i];
                    var card = new CallingCardElement(CardSize.Large);
                    card.style.marginRight = 24;
                    card.style.marginBottom = 18;
                    card.Set(c.Id, Emblems.List[i % Emblems.List.Length].Id, "Hải_" + (i + 1), 1 + i * 3, c.Name.ToUpperInvariant(), "Bạn bị hạ bởi · AKM · phát vào đầu");
                    cards.Add(card);
                }

                host.Add(cards);
                var small = new VisualElement();
                small.style.flexDirection = FlexDirection.Row;
                small.style.marginLeft = 24;
                var sm = new CallingCardElement(CardSize.Small);
                sm.style.marginRight = 24;
                sm.Set("neon-city", "dragon", "Rồng", 30);
                small.Add(sm);
                var md = new CallingCardElement(CardSize.Medium);
                md.style.marginRight = 24;
                md.Set("", "", "Khách", 0, null, "Khách");
                small.Add(md);
                host.Add(small);
                rig.Snap(Path.Combine(dir, "02_calling_cards.png"), log);

                // 3) Mọi skin (ô hình súng).
                host = Fresh(rig);
                host.Add(Title("Skin (" + Skins.List.Length + ") + Mặc định"));
                var grid = new VisualElement();
                grid.style.flexDirection = FlexDirection.Row;
                grid.style.flexWrap = Wrap.Wrap;
                grid.style.marginLeft = 24;
                grid.style.marginRight = 24;
                var all = new List<string> { "" };
                foreach (SkinDef s in Skins.List) all.Add(s.Id);
                foreach (string id in all)
                {
                    var cell = new VisualElement();
                    cell.style.alignItems = Align.Center;
                    cell.style.width = 220;
                    cell.style.marginBottom = 10;
                    Image img = MetaUi.SkinImage(id);
                    img.style.width = 200;
                    img.style.height = 67;
                    cell.Add(img);
                    Label n = MetaUi.L(id == "" ? "Mặc định" : Skins.ById[id].Name, "mt-muted");
                    n.style.fontSize = 12;
                    cell.Add(n);
                    grid.Add(cell);
                }

                host.Add(grid);
                rig.Snap(Path.Combine(dir, "03_skins.png"), log);
            }
        }

        private static void Screens(string dir, List<string> log)
        {
            GunsmithBootstrap.Register();
            GunPreview3D.AllowProceduralInEditMode = true;
            GunsmithBootstrap.DatabaseOverride = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            log.Add("db=" + (GunsmithBootstrap.DatabaseOverride != null));
            FakeAccountServer server = FakeAccountServer.Sample();
            AccountSession session = server.SignedInSession();
            using (var rig = new MetaShotRig())
            {
                VisualElement root = rig.Load(LobbyUxml);
                VisualElement entry = root.Q<VisualElement>("entry-panel");
                entry.style.display = DisplayStyle.Flex;
                TextField name = root.Q<TextField>("name-input");
                using (AccountLobbyBinder binder = AccountLobbyBinder.Attach(root, name, session, autoStart: false))
                {
                    log.Add("binder=" + (binder != null));
                    MetaLobbyBinder meta = FindMeta(binder);
                    log.Add("meta=" + (meta != null));

                    // 04: bảng tài khoản với thẻ tên và ba nút.
                    binder.Panel.Open();
                    rig.Snap(Path.Combine(dir, "04_lobby_account_panel.png"), log);

                    // 05: Kho súng · Gacha, tab Quay skin.
                    meta.OpenGacha();
                    rig.Snap(Path.Combine(dir, "05_gacha_roll.png"), log);

                    // 06: bắt đầu quay 10 lượt: nhịp dồn trước thẻ đầu.
                    server.Pity = new PityState { SinceEpic = 9, SinceLegendary = 59 };
                    RunSync(meta.Gacha.RollAsync(10));
                    GachaReveal rv = meta.Gacha.Reveal;
                    log.Add("reveal=" + (rv != null) + " best=" + (rv != null ? rv.Best : -1) + " buildUp=" + (rv != null ? rv.BuildUp : 0f));
                    rv.Tick(0.25f);
                    rig.Snap(Path.Combine(dir, "06_reveal_charging.png"), log);

                    // 07: giữa chừng lật.
                    rv.Tick(rv.BuildUp);
                    rv.Tick(GachaReveal.FlipGap * 3 + 0.4f);
                    rig.Snap(Path.Combine(dir, "07_reveal_flipping.png"), log);

                    // 08: lật hết, có Huyền thoại.
                    rv.FlipAll();
                    rv.Tick(1.3f);
                    rig.Snap(Path.Combine(dir, "08_reveal_10_done.png"), log);

                    // 09: quay 1 lượt (Huyền thoại bảo hiểm).
                    meta.Gacha.Reveal.Remove();
                    server.Pity = new PityState { SinceEpic = 9, SinceLegendary = 59 };
                    server.Coins = 1250;
                    RunSync(meta.Gacha.RollAsync(1));
                    rv = meta.Gacha.Reveal;
                    rv.Tick(rv.BuildUp + 0.1f);
                    rv.Tick(0.9f);
                    rig.Snap(Path.Combine(dir, "09_reveal_single_legendary.png"), log);

                    // 10: kho skin theo khẩu (M416, đang lắp skin).
                    rv.Remove();
                    meta.Gacha.SelectTab(GachaTab.Inventory);
                    meta.Gacha.SelectWeapon("m416");
                    rig.Snap(Path.Combine(dir, "10_inventory_m416.png"), log);

                    // 11: lắp skin AKM Hoả Ngục cho AKM.
                    meta.Gacha.SelectWeapon("akm");
                    RunSync(meta.Gacha.EquipAsync("akm-siberia"));
                    rig.Snap(Path.Combine(dir, "11_inventory_akm_equipped.png"), log);

                    // 12: hết xu.
                    meta.Gacha.SelectTab(GachaTab.Roll);
                    server.Coins = 40;
                    RunSync(session.RefreshProfileAsync());
                    rig.Snap(Path.Combine(dir, "12_gacha_no_coins.png"), log);
                    server.Coins = 1250;
                    RunSync(session.RefreshProfileAsync());
                    meta.Gacha.Close();

                    // 13–14: hồ sơ quân nhân.
                    meta.OpenRecord();
                    rig.Snap(Path.Combine(dir, "13_record_ranks.png"), log);
                    meta.Record.SelectTab(RecordTab.Cards);
                    meta.Record.PickCard("epic-hunter");
                    meta.Record.PickEmblem("skull");
                    rig.Snap(Path.Combine(dir, "14_record_cards.png"), log);
                    RunSync(meta.Record.SaveAsync());
                    rig.Snap(Path.Combine(dir, "15_record_saved.png"), log);
                    meta.Record.Close();

                    // 17–20: Gunsmith.
                    binder.Panel.Open();
                    rig.Snap(Path.Combine(dir, "17_lobby_account_panel_gunsmith_btn.png"), log);
                    meta.OpenGunsmith();
                    GunsmithScreen gs = (GunsmithScreen)meta.GunsmithScreen;
                    log.Add("gs=" + (gs != null) + " preview=" + (gs?.Preview != null) + " model=" + (gs?.Preview != null && gs.Preview.HasModel));
                    gs.Preview?.Tick(0f, false);
                    rig.Snap(Path.Combine(dir, "18_gunsmith_m416.png"), log);
                    gs.SetSlot("muzzle", "suppressor");
                    gs.SetSlot("grip", "vgrip");
                    gs.SetSlot("mag", "extmag");
                    gs.SetSlot("sight", "x4");
                    gs.SetSkin("neon-tsunami");
                    gs.Preview?.Drag(-60f, 0f);
                    rig.Snap(Path.Combine(dir, "19_gunsmith_m416_edited_neon.png"), log);
                    RunSync(gs.SaveAsync());
                    rig.Snap(Path.Combine(dir, "20_gunsmith_saved.png"), log);
                    gs.SelectWeapon("awm");
                    gs.SetSlot("sight", "x8");
                    rig.Snap(Path.Combine(dir, "21_gunsmith_awm.png"), log);
                    gs.SelectWeapon("p92");
                    gs.SetSkin("gold");
                    rig.Snap(Path.Combine(dir, "22_gunsmith_p92_gold.png"), log);
                    gs.Close();

                    // 16: thẻ ở bảng tài khoản đã đổi, nút góc phải.
                    binder.Panel.Close();
                    rig.Snap(Path.Combine(dir, "16_lobby_chip_emblem.png"), log);
                }
            }
        }

        private static MetaLobbyBinder FindMeta(AccountLobbyBinder binder)
        {
            return binder != null ? binder.MetaBinder : null;
        }

        private static void RunSync(System.Threading.Tasks.Task t)
        {
            if (!t.Wait(5000)) throw new TimeoutException("tác vụ không xong");
        }
    }
}
