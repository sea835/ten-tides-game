// Màn tài khoản (AccountPanel.uxml + AccountPanelController) và nối vào sảnh (AccountLobbyBinder), chạy với transport giả.
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.UiSound;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.Account
{
    public sealed class AccountPanelTests
    {
        private FakeTransport _t;
        private MemoryTokenStore _store;
        private AccountSession _session;
        private VisualElement _overlay;
        private AccountPanelController _panel;

        [SetUp]
        public void SetUp()
        {
            UiSfx.Enabled = false;
            _t = new FakeTransport();
            _store = new MemoryTokenStore();
            _session = new AccountSession(new AccountClient(new UnityJsonCodec(), _t, _store), _store);

            VisualTreeAsset layout = AccountPanelController.LoadLayout();
            Assert.IsNotNull(layout, "thiếu Resources/AccountPanel.uxml");
            _overlay = layout.Instantiate().Q<VisualElement>("account-overlay");
            Assert.IsNotNull(_overlay);
            _panel = new AccountPanelController(_overlay, _session);
        }

        [TearDown]
        public void TearDown()
        {
            UiSfx.ResetState();
            UiSfx.Enabled = true;
        }

        private T Q<T>(string name) where T : VisualElement => _overlay.Q<T>(name);

        private static bool Shown(VisualElement e) => e.style.display != DisplayStyle.None;

        private async Task ToGuest()
        {
            _t.Reply(200, Samples.Status);
            await _session.InitAsync();
        }

        private void Fill(string user, string pass)
        {
            Q<TextField>("account-user").value = user;
            Q<TextField>("account-pass").value = pass;
        }

        // ---------------------------------------------------------------- khối hiển thị theo trạng thái

        [Test]
        public void DangHoiServer_HienKhoiChoKhongCoNutThuLai()
        {
            Assert.IsTrue(Shown(Q<VisualElement>("account-off-view")));
            Assert.IsFalse(Shown(Q<VisualElement>("account-auth")));
            Assert.IsFalse(Shown(Q<VisualElement>("account-user-view")));
            StringAssert.Contains("Đang kết nối", Q<Label>("account-off-text").text);
            Assert.IsFalse(Shown(Q<Button>("account-retry")));
        }

        [Test]
        public async Task ServerTat_HienThongBaoVaNutThuLai_ThuLaiRaKhach()
        {
            _t.Fail(new System.TimeoutException());
            await _session.InitAsync();
            Assert.IsTrue(Shown(Q<VisualElement>("account-off-view")));
            Assert.IsTrue(Shown(Q<Button>("account-retry")));
            StringAssert.Contains("chơi khách", Q<Label>("account-off-text").text);

            _t.Reply(200, Samples.Status);
            await _panel.RetryAsync();
            Assert.IsTrue(Shown(Q<VisualElement>("account-auth")));
            Assert.IsFalse(Shown(Q<VisualElement>("account-off-view")));
        }

        [Test]
        public async Task Khach_HienTabDangNhap_GoiYChiHienKhiDangKy()
        {
            await ToGuest();
            Assert.IsTrue(Shown(Q<VisualElement>("account-auth")));
            Assert.IsFalse(_panel.IsRegisterMode);
            Assert.AreEqual("Đăng nhập", Q<Button>("account-submit").text);
            Assert.IsFalse(Shown(Q<Label>("account-hint")));
            Assert.IsTrue(Q<Button>("account-tab-login").ClassListContains("on"));

            _panel.SetRegisterMode(true);
            Assert.AreEqual("Tạo tài khoản", Q<Button>("account-submit").text);
            Assert.IsTrue(Shown(Q<Label>("account-hint")));
            StringAssert.Contains("1000 xu", Q<Label>("account-hint").text);
            Assert.IsTrue(Q<Button>("account-tab-register").ClassListContains("on"));
            Assert.IsFalse(Q<Button>("account-tab-login").ClassListContains("on"));
        }

        [Test]
        public async Task MatKhauDuocChe()
        {
            await ToGuest();
            Assert.IsTrue(Q<TextField>("account-pass").isPasswordField);
        }

        [Test]
        public async Task MoVaDongManHinh()
        {
            await ToGuest();
            Assert.IsFalse(_panel.IsOpen);
            _panel.Open();
            Assert.IsTrue(_panel.IsOpen);
            _panel.PlayAsGuest();
            Assert.IsFalse(_panel.IsOpen, "Chơi khách đóng màn tài khoản");
            _panel.Open();
            _panel.Close();
            Assert.IsFalse(_panel.IsOpen);
        }

        // ---------------------------------------------------------------- đăng nhập, lỗi

        [Test]
        public async Task DangNhapSaiMatKhau_HienLoiTiengViet_GiuManHinhMo()
        {
            await ToGuest();
            _panel.Open();
            Fill("hero", "wrongpw");
            _t.Reply(401, Samples.BadCredentials);
            await _panel.SubmitAsync();

            Assert.AreEqual("Sai tên đăng nhập hoặc mật khẩu.", Q<Label>("account-error").text);
            Assert.IsTrue(_panel.IsOpen);
            Assert.IsFalse(_panel.IsBusy);
            Assert.IsTrue(Q<Button>("account-submit").enabledSelf);
            Assert.AreEqual("", Q<Label>("account-status").text);
            Assert.AreEqual("wrongpw", Q<TextField>("account-pass").value, "giữ mật khẩu để sửa");
        }

        [Test]
        public async Task DangKyTrungTen_VaGioiHanTocDo()
        {
            await ToGuest();
            _panel.SetRegisterMode(true);
            Fill("hero", "secret1");
            _t.Reply(409, Samples.UsernameTaken);
            await _panel.SubmitAsync();
            Assert.AreEqual("Tên này đã có người dùng.", Q<Label>("account-error").text);

            _t.Reply(429, Samples.RateLimited);
            await _panel.SubmitAsync();
            Assert.AreEqual("Thử quá nhiều lần, đợi một phút rồi thử lại.", Q<Label>("account-error").text);
        }

        [Test]
        public async Task DangKyTenQuaNgan_ChanTruocKhiGui()
        {
            await ToGuest();
            _panel.SetRegisterMode(true);
            Fill("ab", "secret1");
            int before = _t.Sent.Count;
            await _panel.SubmitAsync();
            Assert.AreEqual("Tên đăng nhập phải từ 3 ký tự.", Q<Label>("account-error").text);
            Assert.AreEqual(before, _t.Sent.Count);
        }

        [Test]
        public async Task MatMang_BaoKhongKetNoiDuoc()
        {
            await ToGuest();
            Fill("hero", "secret1");
            _t.Fail(new System.InvalidOperationException("Cannot connect"));
            await _panel.SubmitAsync();
            Assert.AreEqual("Không kết nối được tới server. Server đã chạy chưa?", Q<Label>("account-error").text);
        }

        [Test]
        public async Task DoiTab_XoaLoiCu()
        {
            await ToGuest();
            Fill("hero", "wrongpw");
            _t.Reply(401, Samples.BadCredentials);
            await _panel.SubmitAsync();
            Assert.AreNotEqual("", Q<Label>("account-error").text);
            _panel.SetRegisterMode(true);
            Assert.AreEqual("", Q<Label>("account-error").text);
        }

        // ---------------------------------------------------------------- đã đăng nhập

        [Test]
        public async Task DangNhapThanhCong_HienHoSo_DongManHinh_XoaMatKhau()
        {
            await ToGuest();
            _panel.Open();
            Fill("hero", "secret1");
            _t.Reply(200, Samples.Login).Reply(200, Samples.Profile);
            await _panel.SubmitAsync();

            Assert.IsFalse(_panel.IsOpen);
            Assert.AreEqual("", Q<TextField>("account-pass").value);
            Assert.IsTrue(Shown(Q<VisualElement>("account-user-view")));
            Assert.IsFalse(Shown(Q<VisualElement>("account-auth")));
            Assert.AreEqual("hero", Q<Label>("account-name").text);
            Assert.AreEqual("H", Q<Label>("account-avatar").text);
            Assert.AreEqual("9 xu", Q<Label>("account-coins").text);

            // xp 1234: quân hàm và thanh tiến độ lấy từ Core.Meta.Ranks.
            RankProgress rp = Ranks.RankProgressOf(1234);
            Assert.AreEqual(Ranks.RankDefOf(rp.Rank).Name, Q<Label>("account-rank").text);
            StringAssert.Contains("XP", Q<Label>("account-xp").text);
            Assert.AreEqual((float)rp.Ratio * 100f, Q<VisualElement>("account-bar-fill").style.width.value.value, 0.01f);

            Assert.AreEqual("2", Q<Label>("account-stat-skins").text);
            Assert.AreEqual("4/" + Gacha.EpicPity, Q<Label>("account-stat-epic").text);
            Assert.AreEqual("17/" + Gacha.LegendaryPity, Q<Label>("account-stat-legend").text);
        }

        [Test]
        public async Task DangXuat_VeFormDangNhap()
        {
            _store.Token = "t";
            _t.Reply(200, Samples.Status).Reply(200, Samples.Profile);
            await _session.InitAsync();
            Assert.IsTrue(Shown(Q<VisualElement>("account-user-view")));

            _t.Reply(200, Samples.Logout);
            await _panel.LogoutAsync();
            Assert.IsTrue(Shown(Q<VisualElement>("account-auth")));
            Assert.IsFalse(Shown(Q<VisualElement>("account-user-view")));
            Assert.IsNull(_store.Token);
        }

        [Test]
        public void ChoGanNutChoManSau_TonTai()
        {
            Assert.IsNotNull(_panel.ExtraSlot, "account-extra: chỗ để Kho súng/Gacha gắn nút");
        }

        // ---------------------------------------------------------------- nối vào sảnh

        private VisualElement LoadLobby(out TextField nameInput)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Lobby/Lobby.uxml");
            Assert.IsNotNull(uxml, "thiếu Lobby.uxml");
            VisualElement root = uxml.Instantiate();
            nameInput = root.Q<TextField>("name-input");
            Assert.IsNotNull(nameInput);
            return root;
        }

        [Test]
        public async Task Sanh_NutTaiKhoan_DoiTheoTrangThai_VaKhoaOTen()
        {
            VisualElement lobby = LoadLobby(out TextField name);
            name.value = "Khách";
            using (AccountLobbyBinder b = AccountLobbyBinder.Attach(lobby, name, _session, autoStart: false))
            {
                Assert.IsNotNull(b, "Lobby.uxml phải có entry-panel và lobby-account-btn");
                Label chipName = lobby.Q<Label>("lobby-account-name");
                Label chipCoins = lobby.Q<Label>("lobby-account-coins");
                Label chipAvatar = lobby.Q<Label>("lobby-account-avatar");
                Button chip = lobby.Q<Button>("lobby-account-btn");

                Assert.AreEqual("Đang kết nối...", chipName.text);
                Assert.IsTrue(chip.ClassListContains("off"));

                await ToGuest();
                Assert.AreEqual("Đăng nhập / Đăng ký", chipName.text);
                Assert.IsFalse(Shown(chipCoins));
                Assert.IsFalse(name.isReadOnly);
                Assert.AreEqual("Khách", name.value);

                _t.Reply(200, Samples.Login).Reply(200, Samples.Profile);
                await _session.LoginAsync("hero", "secret1");
                Assert.AreEqual("hero", chipName.text);
                Assert.AreEqual("9 xu", chipCoins.text);
                Assert.AreEqual("H", chipAvatar.text);
                Assert.IsFalse(chipAvatar.ClassListContains("guest"));
                Assert.IsFalse(chip.ClassListContains("off"));
                Assert.IsTrue(name.isReadOnly, "đã đăng nhập thì ô tên chỉ đọc");
                Assert.AreEqual("hero", name.value);

                _t.Reply(200, Samples.Logout);
                await _session.LogoutAsync();
                Assert.IsFalse(name.isReadOnly);
                Assert.AreEqual("Đăng nhập / Đăng ký", chipName.text);
            }
        }

        [Test]
        public async Task Sanh_ServerTat_NutMoVaGhiNgoaiTuyen()
        {
            VisualElement lobby = LoadLobby(out TextField name);
            using (AccountLobbyBinder b = AccountLobbyBinder.Attach(lobby, name, _session, autoStart: false))
            {
                _t.Fail(new System.TimeoutException());
                await _session.InitAsync();
                Assert.AreEqual("Ngoại tuyến", lobby.Q<Label>("lobby-account-name").text);
                Assert.IsTrue(lobby.Q<Button>("lobby-account-btn").ClassListContains("off"));
                Assert.IsNotNull(b.Panel);
            }
        }

        [Test]
        public void Sanh_ManTaiKhoanNamTrongEntryPanel_NenAnTheoManVaoGame()
        {
            VisualElement lobby = LoadLobby(out TextField name);
            using (AccountLobbyBinder.Attach(lobby, name, _session, autoStart: false))
            {
                VisualElement entry = lobby.Q<VisualElement>("entry-panel");
                Assert.IsNotNull(entry.Q<VisualElement>("account-overlay"), "overlay phải là con của entry-panel để tự ẩn khi sang sảnh phòng");
                Assert.IsNull(lobby.Q<VisualElement>("room-panel").Q<VisualElement>("account-overlay"));
            }
        }

        [Test]
        public void Sanh_ThieuNutTaiKhoan_KhongNoLoi()
        {
            var bare = new VisualElement();
            var entry = new VisualElement { name = "entry-panel" };
            bare.Add(entry);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("lobby-account-btn"));
            Assert.IsNull(AccountLobbyBinder.Attach(bare, new TextField(), _session, autoStart: false));
        }
    }
}
