// Luồng khởi động và đăng nhập/đăng ký/đăng xuất của AccountSession với UnityJsonCodec thật và transport giả.
using System;
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Core.Account;

namespace TenTides.Tests.Account
{
    public sealed class AccountSessionTests
    {
        private FakeTransport _t;
        private MemoryTokenStore _store;
        private AccountSession _s;
        private int _changed;

        [SetUp]
        public void SetUp()
        {
            _t = new FakeTransport();
            _store = new MemoryTokenStore();
            _s = new AccountSession(new AccountClient(new UnityJsonCodec(), _t, _store), _store);
            _changed = 0;
            _s.Changed += () => _changed++;
        }

        private static async Task<T> Capture<T>(Func<Task> action) where T : Exception
        {
            try { await action(); }
            catch (T e) { return e; }
            return null;
        }

        // ---------------------------------------------------------------- khởi động

        [Test]
        public void TrangThaiDau_LaLoading()
        {
            Assert.AreEqual(AccountStatus.Loading, _s.Status);
            Assert.IsNull(_s.Profile);
            Assert.AreEqual("", _s.Username);
        }

        [Test]
        public async Task Init_ServerTatTaiKhoan_Disabled()
        {
            _t.Reply(200, Samples.StatusOff);
            await _s.InitAsync();
            Assert.AreEqual(AccountStatus.Disabled, _s.Status);
            Assert.AreEqual(1, _t.Sent.Count);
            Assert.AreEqual("/api/status", _t.Sent[0].Path);
        }

        [Test]
        public async Task Init_KhongCoToken_Guest_KhongGoiMe()
        {
            _t.Reply(200, Samples.Status);
            await _s.InitAsync();
            Assert.AreEqual(AccountStatus.Guest, _s.Status);
            Assert.AreEqual(1, _t.Sent.Count, "không có token thì không được gọi /api/me");
        }

        [Test]
        public async Task Init_TokenHopLe_NapHoSo()
        {
            _store.Token = "tok-good";
            _t.Reply(200, Samples.Status).Reply(200, Samples.Profile);
            await _s.InitAsync();

            Assert.AreEqual(AccountStatus.User, _s.Status);
            Assert.AreEqual("hero", _s.Username);
            Assert.AreEqual(9, _s.Profile.user.coins);
            Assert.AreEqual(2, _s.Profile.skins.Count);
            Assert.AreEqual("desert-sand", _s.Profile.equipped["m416"]);
            Assert.AreEqual(17, _s.Profile.pity.sinceLegendary);
            Assert.AreEqual(1234, _s.Profile.progress.xp);
            Assert.AreEqual("/api/me", _t.Sent[1].Path);
            Assert.AreEqual("GET", _t.Sent[1].Method);
            Assert.AreEqual("Bearer tok-good", _t.Sent[1].Headers["Authorization"]);
            Assert.AreEqual("tok-good", _store.Token, "token hợp lệ phải được giữ");
        }

        [Test]
        public async Task Init_TokenHong_VeKhach_XoaToken()
        {
            _store.Token = "tok-expired";
            _t.Reply(200, Samples.Status).Reply(401, Samples.Unauthorized);
            await _s.InitAsync();

            Assert.AreEqual(AccountStatus.Guest, _s.Status);
            Assert.IsNull(_s.Profile);
            Assert.IsNull(_store.Token, "token hỏng phải bị xoá để lần sau không thử lại");
        }

        [Test]
        public async Task Init_TokenNhungServerLoi500_VeKhachNhungGiuToken()
        {
            _store.Token = "tok-keep";
            _t.Reply(200, Samples.Status).Reply(500, Samples.ServerError);
            await _s.InitAsync();

            Assert.AreEqual(AccountStatus.Guest, _s.Status);
            Assert.AreEqual("tok-keep", _store.Token, "lỗi tạm không được làm mất phiên đăng nhập");
        }

        [Test]
        public async Task Init_MatMang_Disabled_RoiThuLaiDuoc()
        {
            _t.Fail(new TimeoutException("x"));
            await _s.InitAsync();
            Assert.AreEqual(AccountStatus.Disabled, _s.Status);

            _t.Reply(200, Samples.Status);
            await _s.InitAsync();
            Assert.AreEqual(AccountStatus.Guest, _s.Status, "gọi lại sau khi mất mạng phải hỏi server lại");
        }

        [Test]
        public async Task Init_GoiLaiKhiDaDangNhap_ChiNapLaiHoSo()
        {
            _store.Token = "t";
            _t.Reply(200, Samples.Status).Reply(200, Samples.Profile);
            await _s.InitAsync();
            string newer = Samples.Profile.Replace("\"coins\":9", "\"coins\":109");
            _t.Reply(200, newer);
            await _s.InitAsync();

            Assert.AreEqual(3, _t.Sent.Count);
            Assert.AreEqual("/api/me", _t.Sent[2].Path);
            Assert.AreEqual(109, _s.Profile.user.coins);
        }

        [Test]
        public async Task Init_PhatSuKienChanged()
        {
            _t.Reply(200, Samples.Status);
            await _s.InitAsync();
            Assert.GreaterOrEqual(_changed, 1);
        }

        // ---------------------------------------------------------------- đăng nhập, đăng ký, đăng xuất

        [Test]
        public async Task Login_ThanhCong_LuuTokenVaNapHoSo()
        {
            _t.Reply(200, Samples.Login).Reply(200, Samples.Profile);
            await _s.LoginAsync("  hero ", "secret1");

            Assert.AreEqual(AccountStatus.User, _s.Status);
            Assert.AreEqual("tok-login", _store.Token);
            Assert.AreEqual("POST", _t.Sent[0].Method);
            Assert.AreEqual("/api/login", _t.Sent[0].Path);
            Assert.AreEqual("{\"username\":\"hero\",\"password\":\"secret1\"}", _t.Sent[0].BodyJson, "tên được cắt khoảng trắng như web");
            Assert.IsFalse(_t.Sent[0].Headers.ContainsKey("Authorization"));
            Assert.AreEqual("Bearer tok-login", _t.Sent[1].Headers["Authorization"]);
        }

        [Test]
        public async Task Login_SaiMatKhau_NemLoiVaBaoTiengViet()
        {
            _t.Reply(401, Samples.BadCredentials);
            AccountException e = await Capture<AccountException>(() => _s.LoginAsync("hero", "wrongpw"));

            Assert.IsNotNull(e);
            Assert.AreEqual(AccountErrorCode.BadCredentials, e.Code);
            Assert.AreEqual("Sai tên đăng nhập hoặc mật khẩu.", AccountMessages.Describe(e));
            Assert.IsNull(_store.Token);
            Assert.AreNotEqual(AccountStatus.User, _s.Status);
        }

        [Test]
        public async Task Login_ThieuMatKhau_BaoLoiTruocKhiGuiMang()
        {
            AccountValidationException e = await Capture<AccountValidationException>(() => _s.LoginAsync("hero", ""));
            Assert.IsNotNull(e);
            Assert.AreEqual("Nhập mật khẩu.", AccountMessages.Describe(e));
            Assert.AreEqual(0, _t.Sent.Count);
        }

        [Test]
        public async Task Login_DangNhapXongNhungNapHoSoLoi_XoaTokenVaBaoLoi()
        {
            _t.Reply(200, Samples.Login).Fail(new InvalidOperationException("mất mạng"));
            AccountTransportException e = await Capture<AccountTransportException>(() => _s.LoginAsync("hero", "secret1"));

            Assert.IsNotNull(e);
            Assert.IsNull(_store.Token, "không để lại token mà giao diện không biết");
            Assert.AreNotEqual(AccountStatus.User, _s.Status);
        }

        [Test]
        public async Task Register_ThanhCong()
        {
            _t.Reply(201, Samples.Register).Reply(200, Samples.Profile);
            await _s.RegisterAsync("hero", "secret1");

            Assert.AreEqual(AccountStatus.User, _s.Status);
            Assert.AreEqual("tok-register", _store.Token);
            Assert.AreEqual("/api/register", _t.Sent[0].Path);
        }

        [Test]
        public async Task Register_TrungTen_BaoTiengViet()
        {
            _t.Reply(409, Samples.UsernameTaken);
            AccountException e = await Capture<AccountException>(() => _s.RegisterAsync("hero", "secret1"));
            Assert.AreEqual(AccountErrorCode.UsernameTaken, e.Code);
            Assert.AreEqual("Tên này đã có người dùng.", AccountMessages.Describe(e));
        }

        [Test]
        public async Task Register_TenQuaNgan_ValidatorChanTruocKhiGui()
        {
            AccountValidationException e = await Capture<AccountValidationException>(() => _s.RegisterAsync("ab", "secret1"));
            Assert.AreEqual("Tên đăng nhập phải từ 3 ký tự.", AccountMessages.Describe(e));
            Assert.AreEqual(0, _t.Sent.Count);
        }

        [Test]
        public async Task Register_BiGioiHanTocDo_429()
        {
            _t.Reply(429, Samples.RateLimited);
            AccountException e = await Capture<AccountException>(() => _s.RegisterAsync("hero", "secret1"));
            Assert.AreEqual(AccountErrorCode.RateLimited, e.Code);
            Assert.AreEqual(429, e.StatusCode);
            Assert.AreEqual("Thử quá nhiều lần, đợi một phút rồi thử lại.", AccountMessages.Describe(e));
        }

        [Test]
        public async Task Logout_XoaTokenVaVeKhach()
        {
            _store.Token = "t";
            _t.Reply(200, Samples.Status).Reply(200, Samples.Profile).Reply(200, Samples.Logout);
            await _s.InitAsync();
            Assert.AreEqual(AccountStatus.User, _s.Status);

            await _s.LogoutAsync();
            Assert.AreEqual(AccountStatus.Guest, _s.Status);
            Assert.IsNull(_store.Token);
            Assert.IsNull(_s.Profile);
            Assert.AreEqual("/api/logout", _t.Sent[2].Path);
            Assert.AreEqual("Bearer t", _t.Sent[2].Headers["Authorization"]);
        }

        [Test]
        public async Task Logout_ServerKhongTraLoi_VanXoaPhienOMay()
        {
            _store.Token = "t";
            _t.Reply(200, Samples.Status).Reply(200, Samples.Profile).Fail(new InvalidOperationException("down"));
            await _s.InitAsync();
            await _s.LogoutAsync();

            Assert.AreEqual(AccountStatus.Guest, _s.Status);
            Assert.IsNull(_store.Token);
        }

        // ---------------------------------------------------------------- thông báo lỗi

        [Test]
        public void Describe_MatMang_VaHetGio()
        {
            Assert.AreEqual("Không kết nối được tới server. Server đã chạy chưa?", AccountMessages.Describe(new AccountTransportException("Lỗi mạng: Cannot connect to destination host")));
            Assert.AreEqual("Server không trả lời kịp. Thử lại sau.", AccountMessages.Describe(new AccountTransportException("Hết thời gian chờ kết nối (mạng timeout).")));
        }

        [Test]
        public void Describe_ServerKhongKemMessage_DungCauTheoMa()
        {
            Assert.AreEqual("Server chưa bật tài khoản (chưa có database).", AccountMessages.Describe(new AccountException(AccountErrorCode.AccountsDisabled, 503, "")));
            Assert.AreEqual("Không đủ xu.", AccountMessages.Describe(new AccountException(AccountErrorCode.NotEnoughCoins, 402, "")));
        }

        [Test]
        public void Describe_MaLa_KhongLoThanHtml()
        {
            string text = AccountMessages.Describe(new AccountException(AccountErrorCode.Unknown, 502, "<html>Bad Gateway</html>"));
            Assert.AreEqual("Lỗi server (mã 502).", text);
        }

        [Test]
        public void MoiMaLoi_DeuCoCauMacDinh()
        {
            foreach (AccountErrorCode code in Enum.GetValues(typeof(AccountErrorCode)))
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(AccountMessages.ByCode(code)), code.ToString());
            }
        }

        // ---------------------------------------------------------------- địa chỉ server

        [TestCase("", "http://localhost:2567")]
        [TestCase("   ", "http://localhost:2567")]
        [TestCase("ws://localhost:2567", "http://localhost:2567")]
        [TestCase("wss://game.example.com/", "https://game.example.com")]
        [TestCase("http://10.0.0.5:2567//", "http://10.0.0.5:2567")]
        [TestCase("game.example.com:2567", "http://game.example.com:2567")]
        public void Normalize_DiaChiServer(string raw, string want)
        {
            Assert.AreEqual(want, AccountConfig.Normalize(raw));
        }

        [Test]
        public void Format_SoTienVaChuCaiDau()
        {
            Assert.AreEqual("1.234.567", AccountFormat.Number(1234567));
            Assert.AreEqual("0", AccountFormat.Number(0));
            Assert.AreEqual("1.000 xu", AccountFormat.Coins(1000));
            Assert.AreEqual("H", AccountFormat.Initial("hải"));
            Assert.AreEqual("?", AccountFormat.Initial(""));
        }
    }
}
