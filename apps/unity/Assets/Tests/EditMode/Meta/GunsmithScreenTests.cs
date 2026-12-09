// Gunsmith: lựa chọn phụ kiện theo khẩu (từ catalog Core), bản nháp/hoàn tác/lưu, số liệu so với súng trơn, chọn skin, xem trước 3D.
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Account.Meta.Gunsmith;
using TenTides.Core;
using TenTides.Core.Meta;
using TenTides.Core.Weapons;
using TenTides.EditorTools.Shots;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine.UIElements;

namespace TenTides.Tests.Meta
{
    public sealed class GunsmithScreenTests
    {
        private FakeAccountServer _server;
        private AccountSession _session;
        private GunsmithScreen _screen;
        private WeaponCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _server = MetaTestSupport.Server();
            _session = _server.SignedInSession();
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            Assert.IsNotNull(db, "thiếu WeaponDatabase.asset");
            GunsmithBootstrap.Register();
            GunsmithBootstrap.DatabaseOverride = db;
            _catalog = GunsmithBootstrap.Tables.Catalog;
            _screen = new GunsmithScreen(MetaTestSupport.Host(), new MetaActions(_session), refreshOnOpen: false);
            _screen.Open();
            _screen.SelectWeapon("m416");
        }

        [TearDown]
        public void TearDown()
        {
            _screen.Dispose();
            GunsmithBootstrap.Unregister();
            MetaTestSupport.Cleanup();
        }

        private T Q<T>(string name) where T : VisualElement => _screen.Overlay.Q<T>(name);

        [Test]
        public void TenSungLayTuBangVuKhi()
        {
            Assert.AreEqual("SCAR-L", MetaWeapons.Name("scar"));
            Assert.AreEqual("M416", MetaWeapons.Name("m416"));
            Assert.AreEqual(12, Q<ScrollView>("gunsmith-weapons").Query<Button>(className: "mt-weapon").ToList().Count);
        }

        [Test]
        public void MoiOCoDungCacLuaChonCuaCatalog()
        {
            foreach (string slot in Loadout.Slots)
            {
                var opts = Loadout.Options("m416", slot, _catalog);
                int buttons = Q<VisualElement>("gunsmith-slot-" + slot).Query<Button>(className: "mt-gs-opt").ToList().Count;
                Assert.AreEqual(opts.Count + 1, buttons, slot + ": Trống + các món lắp được");
            }

            // Súng lục không có tay cầm và báng.
            _screen.SelectWeapon("p92");
            Assert.AreEqual(0, Q<VisualElement>("gunsmith-slot-grip").Query<Button>(className: "mt-gs-opt").ToList().Count);
            StringAssert.Contains("không lắp được", Q<VisualElement>("gunsmith-slot-grip").Q<Label>(className: "mt-gs-none").text);
        }

        [Test]
        public void ChiLapDuocMonHopKhauVaDanhDauChuaLuu()
        {
            Assert.IsFalse(_screen.IsDirty("m416"));
            _screen.SetSlot("muzzle", "suppressor");
            Assert.IsTrue(_screen.IsDirty("m416"));
            Assert.AreEqual("suppressor", MetaActions.SlotOf(_screen.DraftOf("m416").Loadout, "muzzle"));
            Assert.IsTrue(Q<Button>("gunsmith-opt-muzzle-suppressor").ClassListContains("on"));
            Assert.IsNotNull(Q<Button>("gunsmith-weapon-m416").Q<VisualElement>(className: "mt-weapon-dot"), "chấm chưa lưu ở danh sách súng");

            _screen.SetSlot("muzzle", "bipod");
            Assert.AreEqual("suppressor", MetaActions.SlotOf(_screen.DraftOf("m416").Loadout, "muzzle"), "bipod là tay cầm, không vào ô đầu nòng");
            _screen.SelectWeapon("p92");
            _screen.SetSlot("grip", "vgrip");
            Assert.AreEqual("", MetaActions.SlotOf(_screen.DraftOf("p92").Loadout, "grip"));
            Assert.IsFalse(_screen.IsDirty("p92"));
        }

        [Test]
        public void HoanTacBoNhapVaChuaLuuTungKhau()
        {
            _screen.SetSlot("mag", "quickmag");
            _screen.SelectWeapon("akm");
            Assert.IsFalse(_screen.IsDirty("akm"));
            _screen.SelectWeapon("m416");
            Assert.IsTrue(_screen.IsDirty("m416"), "nháp giữ khi đổi súng");
            _screen.Undo();
            Assert.IsFalse(_screen.IsDirty("m416"));
            Assert.AreEqual("extmag", MetaActions.SlotOf(_screen.DraftOf("m416").Loadout, "mag"), "về bản đã lưu của hồ sơ");
        }

        [Test]
        public void SoLieuSauKhiLapSoVoiSungTron()
        {
            WeaponDef def = _catalog.Weapons["m416"];
            _screen.Undo();
            _screen.SetSlot("muzzle", "comp");
            _screen.SetSlot("mag", "extmag");
            AttachmentStats w = Fitting.WithAttachments(def, "comp,vgrip,extmag", _catalog);
            var rows = _screen.StatsOf("m416");
            Assert.AreEqual(5, rows.Count);
            Assert.AreEqual(w.Mag + " viên", rows[0].Value);
            Assert.IsTrue(rows[0].Good, "băng mở rộng nhiều đạn hơn");
            Assert.AreEqual(w.Reload.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s", rows[1].Value);
            string pct = (w.RecoilV < 1 ? "−" : "+") + (int)JsMath.Round(System.Math.Abs(1 - w.RecoilV) * 100) + "%";
            Assert.AreEqual(w.RecoilV == 1 ? "—" : pct, rows[2].Value);
            Assert.AreEqual(w.RecoilV < 1, rows[2].Good);
            Assert.AreEqual("Không", rows[4].Value);

            _screen.SetSlot("muzzle", "suppressor");
            Assert.AreEqual("Có", _screen.StatsOf("m416")[4].Value);
            Assert.IsTrue(_screen.StatsOf("m416")[4].Good);
            MetaText.Language = "en";
            Assert.AreEqual("Yes", _screen.StatsOf("m416")[4].Value);
        }

        [Test]
        public void ChonSkinChiNhanSkinDaCoVaHopKhau()
        {
            _screen.SetSkin("gold");
            Assert.AreEqual("gold", _screen.DraftOf("m416").Skin);
            _screen.SetSkin("neon-cyberpunk");
            Assert.AreEqual("gold", _screen.DraftOf("m416").Skin, "chưa có");
            _screen.SetSkin("akm-inferno");
            Assert.AreEqual("gold", _screen.DraftOf("m416").Skin, "skin riêng AKM không lắp M416");
            _screen.SetSkin("");
            Assert.AreEqual("", _screen.DraftOf("m416").Skin);
            Assert.IsTrue(Q<Button>("gunsmith-skin-default").ClassListContains("on"));
        }

        [Test]
        public async Task LuuGuiBoPhuKienVaSkinDungKhauRoiHetChuaLuu()
        {
            _screen.SetSlot("grip", "agrip");
            _screen.SetSkin("woodland-camo");
            await _screen.SaveAsync();
            string body = _server.Bodies.Last();
            StringAssert.Contains("\"weaponId\":\"m416\"", body);
            StringAssert.Contains("\"grip\":\"agrip\"", body);
            StringAssert.Contains("\"skinId\":\"woodland-camo\"", body);
            Assert.AreEqual("agrip", _server.Loadouts["m416"].grip);
            Assert.AreEqual("woodland-camo", _server.Equipped["m416"]);
            Assert.IsFalse(_screen.IsDirty("m416"));
            Assert.IsTrue(_screen.NoteOk);
            StringAssert.Contains("M416", _screen.NoteText);
            Assert.IsFalse(Q<Button>("gunsmith-save").enabledSelf, "không còn gì để lưu");
        }

        [Test]
        public async Task ServerTuChoiBoPhuKienThiGiuNhapVaHienLoi()
        {
            _screen.SetSlot("muzzle", "flashhider");
            _server.RejectLoadoutReason = "Đầu nòng: \"flashhider\" không lắp được lên khẩu này.";
            await _screen.SaveAsync();
            Assert.IsFalse(_screen.NoteOk);
            StringAssert.Contains("không lắp được", _screen.NoteText);
            Assert.IsTrue(_screen.IsDirty("m416"));
            Assert.IsFalse(_screen.IsBusy);
        }

        [Test]
        public void KhachXemThuNhungKhongLuuDuoc()
        {
            var guest = new MetaActions(new FakeAccountServer().NewSession());
            using (var s = new GunsmithScreen(MetaTestSupport.Host(), guest, refreshOnOpen: false))
            {
                s.Open();
                s.SelectWeapon("m416");
                s.SetSlot("muzzle", "comp");
                Assert.AreEqual("comp", MetaActions.SlotOf(s.DraftOf("m416").Loadout, "muzzle"), "xem thử được");
                Assert.IsFalse(s.Overlay.Q<Button>("gunsmith-save").enabledSelf);
                StringAssert.Contains("Đăng nhập", s.Overlay.Q<Button>("gunsmith-save").text);
                s.SetSkin("gold");
                Assert.AreEqual("", s.DraftOf("m416").Skin, "khách chưa có skin nào");
            }
        }

        [Test]
        public void XemTruoc3DDungMoHinhVaPhuSkin()
        {
            Assert.IsNotNull(_screen.Preview, "kho vũ khí có GLB nên dựng được xem trước");
            Assert.IsTrue(_screen.Preview.HasModel);
            Assert.AreEqual("m416", _screen.Preview.WeaponId);
            Assert.AreEqual("m416-glacier", _screen.Preview.SkinId, "skin đang lắp theo hồ sơ");
            Assert.Greater(_screen.Preview.SkinnedRenderers, 0);
            Assert.AreEqual("reddot", _screen.Preview.Sight);

            _screen.SetSkin("");
            Assert.AreEqual(0, _screen.Preview.SkinnedRenderers, "mặc định giữ vật liệu gốc");
            _screen.SetSlot("sight", "x4");
            _screen.SetSlot("muzzle", "suppressor");
            Assert.AreEqual("x4", _screen.Preview.Sight);
            StringAssert.Contains("suppressor", _screen.Preview.Attachments);
            Assert.IsTrue(_screen.Preview.HasModel);
        }

        [Test]
        public void KeoXoayVaCuonPhongToCoGioiHan()
        {
            GunPreview3D p = _screen.Preview;
            float yaw = p.Yaw;
            p.Drag(50f, 0f);
            Assert.AreNotEqual(yaw, p.Yaw);
            for (int i = 0; i < 200; i++) p.Drag(0f, 100f);
            Assert.AreEqual(80f, p.Pitch, 1e-3f);
            for (int i = 0; i < 100; i++) p.Zoom(1f);
            Assert.AreEqual(GunPreview3D.MaxDistance, p.Distance, 1e-4f);
            for (int i = 0; i < 100; i++) p.Zoom(-1f);
            Assert.AreEqual(GunPreview3D.MinDistance, p.Distance, 1e-4f);
            p.Tick(0.1f, true);
            Assert.IsTrue(p.Texture.IsCreated());
        }

        [Test]
        public void DongManHuyXemTruocVaBaoChoSanh()
        {
            int closed = 0;
            _screen.Closed += () => closed++;
            _screen.Close();
            Assert.IsNull(_screen.Preview);
            Assert.AreEqual(1, closed);
            _screen.Open();
            Assert.IsNotNull(_screen.Preview, "mở lại thì dựng lại");
        }

        [Test]
        public void KhongCoKhoVuKhiThiKhongCoMoHinhNhungVanMoVaLapPhuKien()
        {
            GunsmithBootstrap.Unregister();
            using (var s = new GunsmithScreen(MetaTestSupport.Host(), new MetaActions(_session), refreshOnOpen: false))
            {
                // Editor vẫn đọc được Data/Tables nên có bảng phụ kiện, nhưng không có GLB để dựng.
                s.Open();
                s.SelectWeapon("m416");
                Assert.IsNotNull(s.Preview);
                Assert.IsFalse(s.Preview.HasModel);
                Assert.AreEqual(DisplayStyle.Flex, s.Overlay.Q<Label>("gunsmith-nomodel").style.display.value);
                s.SetSlot("muzzle", "comp");
                Assert.AreEqual("comp", MetaActions.SlotOf(s.DraftOf("m416").Loadout, "muzzle"));
            }
        }
    }
}
