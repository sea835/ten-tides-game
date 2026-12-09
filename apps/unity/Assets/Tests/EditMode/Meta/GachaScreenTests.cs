// Màn Kho súng · Gacha: tab Quay skin (bảo hiểm, nút quay, hết xu), mở hòm lật thẻ có âm, kho skin theo khẩu, lắp/bỏ skin.
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Account.UiSound;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using TenTides.EditorTools.Shots;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.Meta
{
    public sealed class GachaScreenTests
    {
        private FakeAccountServer _server;
        private AccountSession _session;
        private MetaActions _meta;
        private VisualElement _host;
        private GachaScreen _screen;

        [SetUp]
        public void SetUp()
        {
            _server = MetaTestSupport.Server();
            _session = _server.SignedInSession();
            _meta = new MetaActions(_session);
            _host = MetaTestSupport.Host();
            _screen = new GachaScreen(_host, _meta, refreshOnOpen: false);
        }

        [TearDown]
        public void TearDown()
        {
            _screen.Dispose();
            MetaTestSupport.Cleanup();
        }

        private T Q<T>(string name) where T : VisualElement => _screen.Overlay.Q<T>(name);

        [Test]
        public void MoRaHienTabQuayVoiXuVaTyLe()
        {
            Assert.IsFalse(_screen.IsOpen);
            _screen.Open();
            Assert.IsTrue(_screen.IsOpen);
            Assert.AreEqual(GachaTab.Roll, _screen.Tab);
            Assert.AreEqual("1.250", Q<Label>("gacha-coins").text);
            Assert.IsTrue(Q<Button>("gacha-tab-roll").ClassListContains("on"));
            Assert.AreEqual(4, Q<VisualElement>("gacha-rates").childCount);
            var pcts = Q<VisualElement>("gacha-rates").Query<Label>(className: "mt-rate-pct").ToList().Select(l => l.text).ToList();
            CollectionAssert.AreEquivalent(new[] { "2.5%", "9.5%", "28%", "60%" }, pcts);
        }

        [Test]
        public void BaoHiemHienDungSoLuotConLai()
        {
            _screen.Open();
            // Đã quay 4 lượt không ra Sử thi (10), 17 không ra Huyền thoại (60): còn 6 và 43 lượt.
            Assert.AreEqual("chắc chắn trong 6 lượt", Q<Label>("gacha-pity-epic-left").text);
            Assert.AreEqual("chắc chắn trong 43 lượt", Q<Label>("gacha-pity-legend-left").text);
            Assert.AreEqual(40f, Q<VisualElement>("gacha-pity-epic-fill").style.width.value.value, 0.01f);
            Assert.AreEqual(17f / 60f * 100f, Q<VisualElement>("gacha-pity-legend-fill").style.width.value.value, 0.01f);

            _server.Pity = new PityState { SinceEpic = 9, SinceLegendary = 59 };
            _session.RefreshProfileAsync().Wait();
            Assert.AreEqual("chắc chắn trong 1 lượt", Q<Label>("gacha-pity-epic-left").text);
            Assert.AreEqual("chắc chắn trong 1 lượt", Q<Label>("gacha-pity-legend-left").text);
        }

        [Test]
        public void NutQuayTheoSoXu()
        {
            _screen.Open();
            Assert.IsTrue(Q<Button>("gacha-roll-1").enabledSelf);
            Assert.IsTrue(Q<Button>("gacha-roll-10").enabledSelf);
            Assert.IsNull(Q<Label>("gacha-hint"));

            _server.Coins = 500;
            _session.RefreshProfileAsync().Wait();
            Assert.IsTrue(Q<Button>("gacha-roll-1").enabledSelf);
            Assert.IsFalse(Q<Button>("gacha-roll-10").enabledSelf, "900 xu mới quay 10");

            _server.Coins = 99;
            _session.RefreshProfileAsync().Wait();
            Assert.IsFalse(Q<Button>("gacha-roll-1").enabledSelf);
            Assert.IsNotNull(Q<Label>("gacha-hint"));
            StringAssert.Contains("Hết xu", Q<Label>("gacha-hint").text);
        }

        [Test]
        public void ChuaDangNhapHienLoiMoiDangNhap()
        {
            var guest = new MetaActions(new FakeAccountServer().NewSession());
            using (var s = new GachaScreen(_host, guest, refreshOnOpen: false))
            {
                s.Open();
                StringAssert.Contains("Đăng nhập", s.Overlay.Q<Label>(className: "mt-empty").text);
                Assert.IsNull(s.Overlay.Q<Button>("gacha-roll-1"));
            }
        }

        [Test]
        public async Task QuayMuoiMoHomVoiMuoiTheVaPhatNhipDon()
        {
            _screen.Open();
            await _screen.RollAsync(10);
            Assert.IsNotNull(_screen.Reveal);
            Assert.AreEqual(10, _screen.Reveal.Count);
            Assert.AreEqual(10, _screen.Overlay.Q<VisualElement>("gacha-cards").childCount);
            Assert.AreEqual(1, UiSfx.PlayCounts[UiSoundKind.Pulse], "một lần dồn nhịp khi mở hòm");
            Assert.AreEqual(1250 - 900, _meta.Coins);
            Assert.AreEqual("350", Q<Label>("gacha-coins").text, "xu cập nhật sau lượt quay");
        }

        [Test]
        public async Task DongHoLatTheTheoNhipVaTiengTheoDoHiem()
        {
            _server.Pity = new PityState { SinceEpic = 9, SinceLegendary = 59 };
            _screen.Open();
            await _screen.RollAsync(10);
            GachaReveal rv = _screen.Reveal;
            Assert.AreEqual(3, rv.Best, "bảo hiểm chắc chắn Huyền thoại");
            Assert.AreEqual(0.6f + 3 * 0.22f, rv.BuildUp, 1e-5f);
            Assert.IsTrue(rv.Charging);

            rv.Tick(rv.BuildUp - 0.01f);
            Assert.AreEqual(0, rv.Flipped, "chưa hết nhịp dồn");
            rv.Tick(0.02f);
            Assert.AreEqual(1, rv.Flipped);
            Assert.AreEqual(SkinRarity.Legendary, rv.RarityAt(0));
            Assert.IsTrue(rv.Lit, "thẻ Huyền thoại bung hào quang");
            Assert.AreEqual(1, UiSfx.PlayCounts[UiSoundKind.Legendary]);

            rv.Tick(GachaReveal.FlipGap);
            Assert.AreEqual(2, rv.Flipped);
            rv.Tick(GachaReveal.FlipGap * 2);
            Assert.AreEqual(4, rv.Flipped);

            // Sau nửa thời gian lật, thẻ đầu đã hiện mặt trước.
            rv.Tick(GachaReveal.FlipSeconds);
            Assert.IsTrue(rv.FaceShownAt(0));
            Assert.IsFalse(rv.FaceShownAt(9));

            rv.FlipAll();
            Assert.IsTrue(rv.IsDone);
            rv.Tick(GachaReveal.FlipSeconds + 0.1f);
            for (int i = 0; i < 10; i++) Assert.IsTrue(rv.FaceShownAt(i));
            int flipSounds = UiSfx.PlayCounts.TryGetValue(UiSoundKind.Flip, out int f) ? f : 0;
            int epicSounds = UiSfx.PlayCounts.TryGetValue(UiSoundKind.Epic, out int ep) ? ep : 0;
            Assert.LessOrEqual(flipSounds + epicSounds + UiSfx.PlayCounts[UiSoundKind.Legendary], 10, "mỗi lần lật có tối đa một tiếng");
        }

        [Test]
        public async Task LatHetMotLanChiVangTiengCuaTheHiemNhat()
        {
            _server.Pity = new PityState { SinceEpic = 9, SinceLegendary = 59 };
            _screen.Open();
            await _screen.RollAsync(10);
            _screen.Reveal.FlipAll();
            Assert.AreEqual(1, UiSfx.PlayCounts[UiSoundKind.Legendary]);
            Assert.IsFalse(UiSfx.PlayCounts.ContainsKey(UiSoundKind.Epic) && UiSfx.PlayCounts[UiSoundKind.Epic] > 0);
            Assert.IsFalse(UiSfx.PlayCounts.ContainsKey(UiSoundKind.Flip) && UiSfx.PlayCounts[UiSoundKind.Flip] > 0);
            _screen.Reveal.FlipAll();
            Assert.AreEqual(1, UiSfx.PlayCounts[UiSoundKind.Legendary], "lật lại không phát thêm");
        }

        [Test]
        public async Task NutSauKhiLatHetXongVaQuayLaiTheoXu()
        {
            _screen.Open();
            await _screen.RollAsync(10);
            GachaReveal rv = _screen.Reveal;
            Assert.AreEqual(DisplayStyle.Flex, rv.Root.Q<Button>("gacha-flip-all").style.display.value);
            Assert.AreEqual(DisplayStyle.None, rv.Root.Q<Button>("gacha-done").style.display.value);
            rv.FlipAll();
            Assert.AreEqual(DisplayStyle.None, rv.Root.Q<Button>("gacha-flip-all").style.display.value);
            Assert.AreEqual("Quay 10 lần nữa", rv.Root.Q<Button>("gacha-again").text);
            Assert.IsFalse(rv.Root.Q<Button>("gacha-again").enabledSelf, "còn 350 xu không đủ 900");
            Assert.IsFalse(_screen.IsBusy);
        }

        [Test]
        public async Task QuayMotLuotMotTheVaThanhCongRoiDong()
        {
            _screen.Open();
            await _screen.RollAsync(1);
            Assert.AreEqual(1, _screen.Reveal.Count);
            Assert.AreEqual(1150, _meta.Coins);
            _screen.Reveal.FlipAll();
            _screen.Reveal.Remove();
            Assert.IsNull(_screen.Overlay.Q<VisualElement>("gacha-reveal"));
        }

        [Test]
        public async Task HetXuHienLoiVaKhongMoHom()
        {
            _server.Coins = 120;
            _session.RefreshProfileAsync().Wait();
            _screen.Open();
            await _screen.RollAsync(10);
            Assert.IsNull(_screen.Reveal);
            StringAssert.Contains("Không đủ xu", _screen.ErrorText);
            Assert.AreEqual(120, _meta.Coins);
        }

        [Test]
        public async Task MatMangHienThongBaoLoi()
        {
            _screen.Open();
            _server.Offline = true;
            await _screen.RollAsync(1);
            Assert.IsNull(_screen.Reveal);
            StringAssert.Contains("Không kết nối", _screen.ErrorText);
            Assert.IsFalse(_screen.IsBusy);
        }

        // ---------------------------------------------------------------- kho skin

        [Test]
        public void KhoSkinSapSkinDaCoLenTruocVaDemDung()
        {
            var fit = GachaScreen.FittingSkins(_meta.Profile, "m416");
            Assert.AreEqual(Skins.List.Count(s => Skins.SkinFitsWeapon(s.Id, "m416")), fit.Count);
            int firstUnowned = fit.FindIndex(s => MetaActions.CountOf(_meta.Profile, s.Id) == 0);
            Assert.Greater(firstUnowned, 0);
            Assert.IsTrue(fit.Skip(firstUnowned).All(s => MetaActions.CountOf(_meta.Profile, s.Id) == 0), "đã có đứng trước chưa có");
            // Trong nhóm đã có: hiếm giảm dần.
            for (int i = 1; i < firstUnowned; i++) Assert.GreaterOrEqual(Rarity.Rank(fit[i - 1].Rarity), Rarity.Rank(fit[i].Rarity));
            Assert.IsFalse(fit.Any(s => s.Weapon != null && s.Weapon != "m416"), "skin riêng của súng khác không lọt vào");
        }

        [Test]
        public void TabKhoHienLuoiVaTrangThaiOKhoaDangDung()
        {
            _screen.Open();
            _screen.SelectTab(GachaTab.Inventory);
            _screen.SelectWeapon("m416");
            Assert.AreEqual(12, Q<VisualElement>("gacha-weapons").Query<Button>(className: "mt-weapon").ToList().Count);
            Button equipped = Q<Button>("gacha-tile-m416-glacier");
            Assert.IsTrue(equipped.ClassListContains("equipped"));
            Assert.IsFalse(equipped.enabledSelf, "đang dùng thì không bấm lại");
            Button owned = Q<Button>("gacha-tile-gold");
            Assert.IsTrue(owned.enabledSelf);
            Button locked = Q<Button>("gacha-tile-neon-cyberpunk");
            Assert.IsTrue(locked.ClassListContains("locked"));
            Assert.IsFalse(locked.enabledSelf);
            Assert.IsFalse(Q<Button>("gacha-tile-default").ClassListContains("equipped"));
        }

        [Test]
        public async Task BamOSkinLapRoiBamMacDinhThao()
        {
            _screen.Open();
            _screen.SelectTab(GachaTab.Inventory);
            _screen.SelectWeapon("akm");
            Assert.IsTrue(Q<Button>("gacha-tile-akm-inferno").ClassListContains("equipped"));
            await _screen.EquipAsync("akm-siberia");
            Assert.AreEqual("akm-siberia", _server.Equipped["akm"]);
            Assert.IsTrue(Q<Button>("gacha-tile-akm-siberia").ClassListContains("equipped"));
            Assert.IsFalse(Q<Button>("gacha-tile-akm-inferno").ClassListContains("equipped"));
            await _screen.EquipAsync("");
            Assert.IsFalse(_server.Equipped.ContainsKey("akm"));
            Assert.IsTrue(Q<Button>("gacha-tile-default").ClassListContains("equipped"));
        }

        [Test]
        public async Task LapSkinLoiHienThongBaoVaGiuNguyen()
        {
            _screen.Open();
            _screen.SelectTab(GachaTab.Inventory);
            _screen.SelectWeapon("awm");
            await _screen.EquipAsync("awm-dragon");
            StringAssert.Contains("chưa có skin", _screen.ErrorText);
            Assert.IsFalse(_server.Equipped.ContainsKey("awm"));
        }

        [Test]
        public void DongBangNutVaEsc()
        {
            int closed = 0;
            _screen.Closed += () => closed++;
            _screen.Open();
            _screen.Close();
            Assert.IsFalse(_screen.IsOpen);
            Assert.AreEqual(1, closed);
            _screen.Close();
            Assert.AreEqual(1, closed, "đóng hai lần chỉ báo một lần");
        }

        [Test]
        public async Task XuTrongBangTaiKhoanCapNhatSauKhiQuay()
        {
            int changes = 0;
            _session.Changed += () => changes++;
            await _meta.RollAsync(1);
            Assert.GreaterOrEqual(changes, 1);
            Assert.AreEqual(1150, _session.Profile.user.coins);
        }
    }
}
