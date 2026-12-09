// Đối chiếu Core/Account với server API (apps/server/src/api/*) và vector validator do scripts/unity/vectors/account.ts sinh.
// System.Text.Json chỉ dùng trong test (Core không được dùng thư viện JSON).
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Core.Account;
using TenTides.Core.Tests;

namespace TenTides.Core.Account.Tests
{
    public class AccountTests
    {
        private sealed class TestCodec : IJsonCodec
        {
            private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
            {
                // Khớp JsonUtility: chỉ trường public, khoá JSON = đúng tên trường (phân biệt hoa thường, không đổi tên).
                // Không bật PropertyNameCaseInsensitive: nó từng che lỗi khoá PascalCase / camelCase.
                IncludeFields = true,
            };
            public string Serialize<T>(T v) => JsonSerializer.Serialize(v, Options);
            public T Deserialize<T>(string s) => JsonSerializer.Deserialize<T>(s, Options);
        }

        private sealed class FakeTransport : IAccountTransport
        {
            public readonly List<TransportRequest> Sent = new List<TransportRequest>();
            private readonly Queue<TransportResponse> _queue = new Queue<TransportResponse>();
            private readonly Queue<Exception> _errors = new Queue<Exception>();

            public void Queue(TransportResponse resp) => _queue.Enqueue(resp);
            public void Throw(Exception ex) => _errors.Enqueue(ex);

            public Task<TransportResponse> SendAsync(TransportRequest req, CancellationToken ct)
            {
                Sent.Add(req);
                if (_errors.Count > 0) throw _errors.Dequeue();
                if (_queue.Count > 0) return Task.FromResult(_queue.Dequeue());
                return Task.FromResult(new TransportResponse { StatusCode = 200, BodyJson = "{}" });
            }
        }

        private sealed class FakeTokenStore : ITokenStore
        {
            public string Token = "";
            public bool Cleared;
            public string GetToken() => Token;
            public void SaveToken(string token) => Token = token;
            public void ClearToken() { Token = ""; Cleared = true; }
        }

        private (AccountClient client, FakeTransport transport, FakeTokenStore store) Build()
        {
            var transport = new FakeTransport();
            var store = new FakeTokenStore();
            return (new AccountClient(new TestCodec(), transport, store), transport, store);
        }

        // ---------------------------------------------------------------- vector: validator khớp máy chủ

        /// <summary>Thông báo lỗi zod đầu tiên trong vector (null khi hợp lệ).</summary>
        private static string Message(JsonElement c)
        {
            var m = c.GetProperty("message");
            return m.ValueKind == JsonValueKind.Null ? null : m.GetString();
        }

        [Test]
        public void Vectors_Username_MatchesTs()
        {
            var root = Vectors.Load("account.json");
            int i = 0;
            foreach (var c in root.GetProperty("username").EnumerateArray())
            {
                string input = c.GetProperty("input").GetString();
                bool valid = c.GetProperty("valid").GetBoolean();
                string err = AccountValidator.ValidateUsername(input);
                Assert.That(err == null, Is.EqualTo(valid), $"username[{i}] ({input})");
                Assert.That(err, Is.EqualTo(Message(c)), $"username[{i}] message ({input})");
                i++;
            }
        }

        [Test]
        public void Vectors_Password_MatchesTs()
        {
            var root = Vectors.Load("account.json");
            int i = 0;
            foreach (var c in root.GetProperty("password").EnumerateArray())
            {
                string input = c.GetProperty("input").GetString();
                bool valid = c.GetProperty("valid").GetBoolean();
                string err = AccountValidator.ValidatePassword(input);
                Assert.That(err == null, Is.EqualTo(valid), $"password[{i}] ({input})");
                Assert.That(err, Is.EqualTo(Message(c)), $"password[{i}] message ({input})");
                i++;
            }
        }

        [Test]
        public void Vectors_Credentials_MatchesTs()
        {
            var root = Vectors.Load("account.json");
            int i = 0;
            foreach (var c in root.GetProperty("credentials").EnumerateArray())
            {
                string username = c.GetProperty("username").GetString();
                string password = c.GetProperty("password").GetString();
                bool valid = c.GetProperty("valid").GetBoolean();
                string err = AccountValidator.ValidateCredentials(username, password);
                Assert.That(err == null, Is.EqualTo(valid), $"credentials[{i}] ({username},{password})");
                Assert.That(err, Is.EqualTo(Message(c)), $"credentials[{i}] message ({username},{password})");
                i++;
            }
        }

        // ---------------------------------------------------------------- máy chủ: thành công

        [Test]
        public async Task Register_Success_LuuTokenVaTraVeNguoiDung()
        {
            var (c, t, s) = Build();
            t.Queue(new TransportResponse { StatusCode = 201, BodyJson = "{\"token\":\"tok1\",\"user\":{\"id\":7,\"username\":\"hero\",\"coins\":100}}" });
            var r = await c.RegisterAsync("hero", "123456");
            Assert.That(r.token, Is.EqualTo("tok1"));
            Assert.That(r.user.id, Is.EqualTo(7));
            Assert.That(r.user.username, Is.EqualTo("hero"));
            Assert.That(r.user.coins, Is.EqualTo(100));
            Assert.That(s.Token, Is.EqualTo("tok1"));
            Assert.That(t.Sent.Count, Is.EqualTo(1));
            Assert.That(t.Sent[0].Method, Is.EqualTo("POST"));
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/register"));
            Assert.That(t.Sent[0].Headers.ContainsKey("Authorization"), Is.False);
        }

        [Test]
        public async Task Login_Success_LuuToken()
        {
            var (c, t, s) = Build();
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"token\":\"tok2\",\"user\":{\"id\":3,\"username\":\"x\",\"coins\":5}}" });
            var r = await c.LoginAsync("hero", "abcdef");
            Assert.That(r.token, Is.EqualTo("tok2"));
            Assert.That(s.Token, Is.EqualTo("tok2"));
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/login"));
            Assert.That(t.Sent[0].Headers.ContainsKey("Authorization"), Is.False);
        }

        [Test]
        public async Task GetStatus_TraVeTrangThai()
        {
            var (c, t, _) = Build();
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"accounts\":true}" });
            var r = await c.GetStatusAsync();
            Assert.That(r.accounts, Is.True);
            Assert.That(t.Sent[0].Method, Is.EqualTo("GET"));
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/status"));
        }

        [Test]
        public async Task GetCatalog_TraVeDanhMucGacha()
        {
            var (c, t, _) = Build();
            t.Queue(new TransportResponse
            {
                StatusCode = 200,
                BodyJson = CatalogSample,
            });
            var r = await c.GetCatalogAsync();
            Assert.That(r.rarities.Count, Is.EqualTo(2));
            Assert.That(r.rarities[0].id, Is.EqualTo("common"));
            Assert.That(r.rarities[0].name, Is.EqualTo("Thường"));
            Assert.That(r.rarities[0].weight, Is.EqualTo(60));
            Assert.That(r.rarities[1].weight, Is.EqualTo(9.5));
            Assert.That(r.rarities[1].color, Is.EqualTo("#a855f7"));
            Assert.That(r.costs["1"], Is.EqualTo(100));
            Assert.That(r.costs["10"], Is.EqualTo(900));
            Assert.That(r.pity.epic, Is.EqualTo(10));
            Assert.That(r.pity.legendary, Is.EqualTo(60));
            Assert.That(r.weapons, Is.EqualTo(new[] { "p92", "m416" }));
            Assert.That(r.skins.Count, Is.EqualTo(2));
            Assert.That(r.skins[0].id, Is.EqualTo("desert-sand"));
            Assert.That(r.skins[0].weapon, Is.EqualTo(""));      // vắng mặt trong JSON: giữ giá trị mặc định
            Assert.That(r.skins[1].weapon, Is.EqualTo("p92"));
            Assert.That(r.skins[1].rarity, Is.EqualTo("common"));
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/gacha/catalog"));
        }

        [Test]
        public async Task Logout_XoaToken()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"ok\":true}" });
            var r = await c.LogoutAsync();
            Assert.That(r.ok, Is.True);
            Assert.That(s.Cleared, Is.True);
            Assert.That(s.Token, Is.Empty);
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/logout"));
            Assert.That(t.Sent[0].Headers["Authorization"], Is.EqualTo("Bearer mati"));
        }

        [Test]
        public async Task GetProfile_GuiTokenVaDocDungHinhDangServer()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = ProfileSample });
            var r = await c.GetProfileAsync();
            Assert.That(t.Sent[0].Method, Is.EqualTo("GET"));
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/me"));
            Assert.That(t.Sent[0].Headers["Authorization"], Is.EqualTo("Bearer mati"));
            Assert.That(r.user.id, Is.EqualTo(1));
            Assert.That(r.user.username, Is.EqualTo("hero"));
            Assert.That(r.user.coins, Is.EqualTo(9));
            Assert.That(r.skins.Count, Is.EqualTo(2));
            Assert.That(r.skins[0].skinId, Is.EqualTo("desert-sand"));
            Assert.That(r.skins[0].count, Is.EqualTo(3));
            Assert.That(r.equipped["m416"], Is.EqualTo("desert-sand"));
            Assert.That(r.pity.sinceEpic, Is.EqualTo(4));
            Assert.That(r.pity.sinceLegendary, Is.EqualTo(17));
            Assert.That(r.progress.xp, Is.EqualTo(1234));
            Assert.That(r.progress.rank, Is.EqualTo(5));
            Assert.That(r.progress.card, Is.EqualTo("card-a"));
            Assert.That(r.progress.emblem, Is.EqualTo("emb-b"));
            Assert.That(r.loadouts["m416"].muzzle, Is.EqualTo("comp"));
            Assert.That(r.loadouts["m416"].grip, Is.EqualTo(""));
            Assert.That(r.loadouts["m416"].mag, Is.EqualTo("extmag"));
            Assert.That(r.loadouts["m416"].sight, Is.EqualTo("red-dot"));
        }

        [Test]
        public async Task GetProfile_401_NgoaiLeUnauthorized()
        {
            var (c, t, s) = Build();
            s.Token = "het-han";
            t.Queue(new TransportResponse { StatusCode = 401, BodyJson = "{\"error\":\"unauthorized\",\"message\":\"Chưa đăng nhập hoặc phiên đã hết hạn.\"}" });
            var ex = await Capture<AccountException>(() => c.GetProfileAsync());
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Code, Is.EqualTo(AccountErrorCode.Unauthorized));
            Assert.That(ex.StatusCode, Is.EqualTo(401));
            Assert.That(ex.Message, Is.EqualTo("Chưa đăng nhập hoặc phiên đã hết hạn."));
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/me"));
        }

        [Test]
        public async Task GetProfile_Server500_KhongTraVeHoSoRong()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 503, BodyJson = "{\"error\":\"accounts_disabled\",\"message\":\"Server chưa bật tài khoản (chưa có database).\"}" });
            var ex = await Capture<AccountException>(() => c.GetProfileAsync());
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Code, Is.EqualTo(AccountErrorCode.AccountsDisabled));
            Assert.That(ex.StatusCode, Is.EqualTo(503));
        }

        // ---------------------------------------------------------------- JSON gửi đi: đúng khoá camelCase của server

        [Test]
        public async Task Register_GuiDungJson()
        {
            var (c, t, _) = Build();
            t.Queue(new TransportResponse { StatusCode = 201, BodyJson = "{\"token\":\"t\",\"user\":{\"id\":1,\"username\":\"hero\",\"coins\":0}}" });
            await c.RegisterAsync("hero", "123456");
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo("{\"username\":\"hero\",\"password\":\"123456\"}"));
        }

        [Test]
        public async Task Login_GuiDungJson()
        {
            var (c, t, _) = Build();
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"token\":\"t\",\"user\":{\"id\":1,\"username\":\"hero\",\"coins\":0}}" });
            await c.LoginAsync("hero", "abcdef");
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo("{\"username\":\"hero\",\"password\":\"abcdef\"}"));
        }

        [Test]
        public async Task Logout_KhongCoThan()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"ok\":true}" });
            await c.LogoutAsync();
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo(""));
        }

        [Test]
        public async Task Roll_GuiDungJson()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = RollSample });
            await c.RollGachaAsync(10);
            Assert.That(t.Sent[0].Method, Is.EqualTo("POST"));
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/gacha/roll"));
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo("{\"count\":10}"));
            Assert.That(t.Sent[0].Headers["Authorization"], Is.EqualTo("Bearer mati"));
        }

        [Test]
        public async Task EquipSkin_GuiDungJson()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"equipped\":{\"m416\":\"desert-sand\"}}" });
            await c.EquipSkinAsync("m416", "desert-sand");
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/skins/equip"));
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo("{\"weaponId\":\"m416\",\"skinId\":\"desert-sand\"}"));
        }

        [Test]
        public async Task EquipSkin_Rong_ThaoSkin()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"equipped\":{}}" });
            await c.EquipSkinAsync("m416", null);
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo("{\"weaponId\":\"m416\",\"skinId\":\"\"}"));
        }

        [Test]
        public async Task EquipCard_GuiDungJson()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"progress\":{\"xp\":10,\"rank\":2,\"card\":\"card-a\",\"emblem\":\"\"}}" });
            var r = await c.EquipCardAsync("card-a", "");
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/profile/card"));
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo("{\"cardId\":\"card-a\",\"emblemId\":\"\"}"));
            Assert.That(r.progress.xp, Is.EqualTo(10));
            Assert.That(r.progress.rank, Is.EqualTo(2));
            Assert.That(r.progress.card, Is.EqualTo("card-a"));
            Assert.That(r.progress.emblem, Is.EqualTo(""));
        }

        [Test]
        public async Task SaveLoadout_CoSkin_GuiDungJson()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = GunsmithSample });
            var load = new GunsmithLoadout { muzzle = "comp", grip = "vgrip", mag = "extmag", stock = "", sight = "red-dot" };
            var r = await c.SaveLoadoutAsync("m416", load, "desert-sand");
            Assert.That(t.Sent[0].Path, Is.EqualTo("/api/gunsmith/save"));
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo(
                "{\"weaponId\":\"m416\",\"loadout\":{\"muzzle\":\"comp\",\"grip\":\"vgrip\",\"mag\":\"extmag\",\"stock\":\"\",\"sight\":\"red-dot\"},\"skinId\":\"desert-sand\"}"));
            Assert.That(r.loadouts["m416"].muzzle, Is.EqualTo("comp"));
            Assert.That(r.loadouts["m416"].grip, Is.EqualTo("vgrip"));
            Assert.That(r.loadouts["m416"].mag, Is.EqualTo("extmag"));
            Assert.That(r.loadouts["m416"].stock, Is.EqualTo(""));
            Assert.That(r.loadouts["m416"].sight, Is.EqualTo("red-dot"));
            Assert.That(r.equipped["m416"], Is.EqualTo("desert-sand"));
        }

        [Test]
        public async Task SaveLoadout_SkinNull_BoKhoaSkinId()
        {
            // Server: skinId vắng mặt = không đổi skin; "skinId":null bị zod từ chối.
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = GunsmithSample });
            await c.SaveLoadoutAsync("m416", new GunsmithLoadout { muzzle = "comp" }, null);
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo(
                "{\"weaponId\":\"m416\",\"loadout\":{\"muzzle\":\"comp\",\"grip\":\"\",\"mag\":\"\",\"stock\":\"\",\"sight\":\"\"}}"));
        }

        [Test]
        public async Task SaveLoadout_SkinRong_GuiChuoiRong()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = GunsmithSample });
            await c.SaveLoadoutAsync("m416", null, "");
            Assert.That(t.Sent[0].BodyJson, Is.EqualTo(
                "{\"weaponId\":\"m416\",\"loadout\":{\"muzzle\":\"\",\"grip\":\"\",\"mag\":\"\",\"stock\":\"\",\"sight\":\"\"},\"skinId\":\"\"}"));
        }

        // ---------------------------------------------------------------- phản hồi đúng hình dạng thật của server

        [Test]
        public async Task Roll_DocDungHinhDangServer()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = RollSample });
            var r = await c.RollGachaAsync(1);
            Assert.That(r.results.Count, Is.EqualTo(2));
            Assert.That(r.results[0].skinId, Is.EqualTo("desert-sand"));
            Assert.That(r.results[0].rarity, Is.EqualTo("common"));
            Assert.That(r.results[0].count, Is.EqualTo(3));
            Assert.That(r.results[0].isNew, Is.False);
            Assert.That(r.results[1].skinId, Is.EqualTo("tiger-stripe"));
            Assert.That(r.results[1].isNew, Is.True);
            Assert.That(r.coins, Is.EqualTo(800));
            Assert.That(r.pity.sinceEpic, Is.EqualTo(2));
            Assert.That(r.pity.sinceLegendary, Is.EqualTo(11));
        }

        [Test]
        public async Task EquipSkin_DocEquipped()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 200, BodyJson = "{\"equipped\":{\"m416\":\"desert-sand\",\"akm\":\"gunmetal\"}}" });
            var r = await c.EquipSkinAsync("m416", "desert-sand");
            Assert.That(r.equipped.Count, Is.EqualTo(2));
            Assert.That(r.equipped["akm"], Is.EqualTo("gunmetal"));
        }

        [Test]
        public void ErrorBody_DocDungKhoaErrorVaMessage()
        {
            var e = new TestCodec().Deserialize<ErrorDto>("{\"error\":\"locked\",\"message\":\"Thẻ tên này chưa mở khoá.\"}");
            Assert.That(e.error, Is.EqualTo("locked"));
            Assert.That(e.message, Is.EqualTo("Thẻ tên này chưa mở khoá."));
        }

        // ---------------------------------------------------------------- mã lỗi: chỉ mã server thật sự gửi

        [TestCase("bad_json", AccountErrorCode.BadJson, 400)]
        [TestCase("invalid", AccountErrorCode.Invalid, 400)]
        [TestCase("too_large", AccountErrorCode.TooLarge, 413)]
        [TestCase("unauthorized", AccountErrorCode.Unauthorized, 401)]
        [TestCase("bad_credentials", AccountErrorCode.BadCredentials, 401)]
        [TestCase("locked", AccountErrorCode.Locked, 403)]
        [TestCase("not_owned", AccountErrorCode.NotOwned, 403)]
        [TestCase("not_found", AccountErrorCode.NotFound, 404)]
        [TestCase("username_taken", AccountErrorCode.UsernameTaken, 409)]
        [TestCase("skin_mismatch", AccountErrorCode.SkinMismatch, 400)]
        [TestCase("not_enough_coins", AccountErrorCode.NotEnoughCoins, 402)]
        [TestCase("rate_limited", AccountErrorCode.RateLimited, 429)]
        [TestCase("server_error", AccountErrorCode.ServerError, 500)]
        [TestCase("accounts_disabled", AccountErrorCode.AccountsDisabled, 503)]
        public void ErrorCodes_AnhXaMaServer(string wire, AccountErrorCode expected, int status)
        {
            Assert.That(AccountErrorCodes.FromString(wire), Is.EqualTo(expected));
            Assert.That(AccountErrorCodes.StatusCode(expected), Is.EqualTo(status));
        }

        [Test]
        public void ErrorCodes_MaKhongCoTrenServer_LaUnknown()
        {
            Assert.That(AccountErrorCodes.FromString("forbidden"), Is.EqualTo(AccountErrorCode.Unknown));
            Assert.That(AccountErrorCodes.FromString("conflict"), Is.EqualTo(AccountErrorCode.Unknown));
            Assert.That(AccountErrorCodes.FromString(null), Is.EqualTo(AccountErrorCode.Unknown));
            Assert.That(Enum.GetNames(typeof(AccountErrorCode)), Does.Not.Contain("Forbidden"));
            Assert.That(Enum.GetNames(typeof(AccountErrorCode)), Does.Not.Contain("Conflict"));
        }

        // ---------------------------------------------------------------- máy chủ: lỗi ánh xạ enum

        [Test]
        public async Task Register_UsernameTaken_NgoaiLeUsernameTaken()
        {
            var (c, t, _) = Build();
            t.Queue(new TransportResponse { StatusCode = 409, BodyJson = "{\"error\":\"username_taken\",\"message\":\"T\u00ean n\u00e0y \u0111\u00e3 c\u00f3 ng\u01b0\u1eddi d\u00f9ng.\"}" });
            AccountException ex = null;
            try { await c.RegisterAsync("hero_taken", "123456"); }
            catch (AccountException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Code, Is.EqualTo(AccountErrorCode.UsernameTaken));
            Assert.That(ex.StatusCode, Is.EqualTo(409));
        }

        [Test]
        public async Task Login_BadCredentials_NgoaiLeUnauthorized()
        {
            var (c, t, _) = Build();
            t.Queue(new TransportResponse { StatusCode = 401, BodyJson = "{\"error\":\"bad_credentials\",\"message\":\"Sai t\u00ean \u0111\u01b0\u01a1ng nh\u1eadp ho\u1eb7c m\u1eadt kh\u1ea9u.\"}" });
            AccountException ex = null;
            try { await c.LoginAsync("hero", "123456"); }
            catch (AccountException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Code, Is.EqualTo(AccountErrorCode.BadCredentials));
            Assert.That(ex.StatusCode, Is.EqualTo(401));
        }

        [Test]
        public async Task RollGacha_RateLimited_NgoaiLeRateLimited()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 429, BodyJson = "{\"error\":\"rate_limited\",\"message\":\"Quay ch\u00e0m l\u1ea1i m\u1ed9t ch\u00e1t.\"}" });
            AccountException ex = null;
            try { await c.RollGachaAsync(1); }
            catch (AccountException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Code, Is.EqualTo(AccountErrorCode.RateLimited));
            Assert.That(ex.StatusCode, Is.EqualTo(429));
        }

        [Test]
        public async Task RollGacha_NotEnoughCoins_NgoaiLeNotEnoughCoins()
        {
            var (c, t, s) = Build();
            s.Token = "mati";
            t.Queue(new TransportResponse { StatusCode = 402, BodyJson = "{\"error\":\"not_enough_coins\",\"message\":\"Kh\u00f4ng \u0111\u1ee7 xu\"}" });
            AccountException ex = null;
            try { await c.RollGachaAsync(10); }
            catch (AccountException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Code, Is.EqualTo(AccountErrorCode.NotEnoughCoins));
            Assert.That(ex.StatusCode, Is.EqualTo(402));
        }

        [Test]
        public async Task Server500_NgoaiLeServerError()
        {
            var (c, t, _) = Build();
            t.Queue(new TransportResponse { StatusCode = 500, BodyJson = "{\"error\":\"server_error\",\"message\":\"M\u00e1y chu\u1ea9n g\u1eadp l\u1ed7i.\"}" });
            AccountException ex = null;
            try { await c.GetStatusAsync(); }
            catch (AccountException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Code, Is.EqualTo(AccountErrorCode.ServerError));
            Assert.That(ex.StatusCode, Is.EqualTo(500));
        }

        // ---------------------------------------------------------------- mạng: timeout + lỗi truyền

        [Test]
        public async Task Transport_Timeout_NgoaiLeTransportException()
        {
            var (c, t, _) = Build();
            t.Throw(new OperationCanceledException());
            AccountTransportException ex = null;
            try { await c.GetStatusAsync(); }
            catch (AccountTransportException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
        }

        // ---------------------------------------------------------------- xác thực đầu vào: không gọi mạng khi sai

        [Test]
        public async Task Register_ThieuHopLe_KhongGoiMang()
        {
            var (c, t, _) = Build();
            AccountValidationException ex = null;
            try { await c.RegisterAsync("ab", "123456"); }
            catch (AccountValidationException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            ex = null;
            try { await c.RegisterAsync("hero", "12345"); }
            catch (AccountValidationException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            Assert.That(t.Sent.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task Login_ThieuHopLe_KhongGoiMang()
        {
            var (c, t, _) = Build();
            AccountValidationException ex = null;
            try { await c.LoginAsync("   ", "123456"); }
            catch (AccountValidationException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            ex = null;
            try { await c.LoginAsync("hero", ""); }
            catch (AccountValidationException e) { ex = e; }
            Assert.That(ex, Is.Not.Null);
            Assert.That(t.Sent.Count, Is.EqualTo(0));
        }

        /// <summary>Đăng nhập theo LoginBody (lỏng): tài khoản cũ tên 1–2 ký tự, mật khẩu ngắn vẫn được gửi lên server.</summary>
        [Test]
        public void ValidateLogin_LongHonDangKy()
        {
            Assert.That(AccountValidator.ValidateLogin("ab", "123"), Is.Null);
            Assert.That(AccountValidator.ValidateLogin("a b!", "x"), Is.Null);
            Assert.That(AccountValidator.ValidateLogin(" \u3000", "x"), Is.Not.Null);
            Assert.That(AccountValidator.ValidateLogin(new string('a', 21), "x"), Is.Not.Null);
            Assert.That(AccountValidator.ValidateLogin("hero", new string('x', 129)), Is.Not.Null);
            Assert.That(AccountValidator.ValidateCredentials("ab", "123"), Is.Not.Null);
        }

        [Test]
        public void Validator_HopLe()
        {
            Assert.That(AccountValidator.ValidateUsername("hero"), Is.Null);
            Assert.That(AccountValidator.ValidateUsername("a"), Is.Not.Null);
            Assert.That(AccountValidator.ValidatePassword("123456"), Is.Null);
            Assert.That(AccountValidator.ValidatePassword("12345"), Is.Not.Null);
            Assert.That(AccountValidator.ValidateCredentials("hero", "123456"), Is.Null);
        }

        [Test]
        public void Validator_ThongBaoKhopZod()
        {
            const string userMin = "Tên đăng nhập phải từ 3 ký tự.";
            Assert.That(AccountValidator.ValidateUsername(""), Is.EqualTo(userMin));
            Assert.That(AccountValidator.ValidateUsername("   "), Is.EqualTo(userMin));
            Assert.That(AccountValidator.ValidateUsername(null), Is.EqualTo(userMin));
            Assert.That(AccountValidator.ValidateUsername("ab"), Is.EqualTo(userMin));
            Assert.That(AccountValidator.ValidateUsername(new string('x', 21)), Is.EqualTo("Tên đăng nhập tối đa 20 ký tự."));
            Assert.That(AccountValidator.ValidateUsername("a/bc"), Is.EqualTo("Tên chỉ gồm chữ, số, dấu chấm, gạch dưới, gạch ngang."));
            const string passMin = "Mật khẩu phải từ 6 ký tự.";
            Assert.That(AccountValidator.ValidatePassword(""), Is.EqualTo(passMin));
            Assert.That(AccountValidator.ValidatePassword(null), Is.EqualTo(passMin));
            Assert.That(AccountValidator.ValidatePassword("12345"), Is.EqualTo(passMin));
            Assert.That(AccountValidator.ValidatePassword(new string('x', 129)), Is.EqualTo("Mật khẩu quá dài."));
            Assert.That(AccountValidator.ValidateCredentials("", ""), Is.EqualTo(userMin));
            Assert.That(AccountValidator.ValidateCredentials("hero", ""), Is.EqualTo(passMin));
        }

        // ---------------------------------------------------------------- mẫu phản hồi (hình dạng server thật)

        // api.ts catalog(): rarities = { id, ...RARITY[id] } (id, name, color, weight); costs có khoá "1" và "10"; skin còn có "finish".
        private const string CatalogSample = @"{""rarities"":[{""id"":""common"",""name"":""Thường"",""color"":""#9aa0a6"",""weight"":60},{""id"":""epic"",""name"":""Sử thi"",""color"":""#a855f7"",""weight"":9.5}],""costs"":{""1"":100,""10"":900},""pity"":{""epic"":10,""legendary"":60},""weapons"":[""p92"",""m416""],""skins"":[{""id"":""desert-sand"",""name"":""Cát sa mạc"",""rarity"":""common"",""finish"":{""kind"":""solid"",""color"":""#c2a878"",""metalness"":0.15,""roughness"":0.8}},{""id"":""p92-bronze"",""name"":""P92 Đồng thau"",""rarity"":""common"",""weapon"":""p92"",""finish"":{""kind"":""solid"",""color"":""#9b7340"",""metalness"":0.8,""roughness"":0.4}}]}";

        // db/accounts.ts profile(): pity dùng sinceEpic / sinceLegendary (khác với pity trong catalog).
        private const string ProfileSample = @"{""user"":{""id"":1,""username"":""hero"",""coins"":9},""skins"":[{""skinId"":""desert-sand"",""count"":3},{""skinId"":""tiger-stripe"",""count"":1}],""equipped"":{""m416"":""desert-sand""},""pity"":{""sinceEpic"":4,""sinceLegendary"":17},""progress"":{""xp"":1234,""rank"":5,""card"":""card-a"",""emblem"":""emb-b""},""loadouts"":{""m416"":{""muzzle"":""comp"",""grip"":"""",""mag"":""extmag"",""stock"":"""",""sight"":""red-dot""}}}";

        // db/accounts.ts rollGacha(): results = RollResult & { count, isNew }.
        private const string RollSample = @"{""results"":[{""skinId"":""desert-sand"",""rarity"":""common"",""count"":3,""isNew"":false},{""skinId"":""tiger-stripe"",""rarity"":""rare"",""count"":1,""isNew"":true}],""coins"":800,""pity"":{""sinceEpic"":2,""sinceLegendary"":11}}";

        // api.ts POST /api/gunsmith/save: { loadouts, equipped }.
        private const string GunsmithSample = @"{""loadouts"":{""m416"":{""muzzle"":""comp"",""grip"":""vgrip"",""mag"":""extmag"",""stock"":"""",""sight"":""red-dot""}},""equipped"":{""m416"":""desert-sand""}}";

        /// <summary>Chạy tác vụ, trả ngoại lệ kiểu T (null nếu không có).</summary>
        private static async Task<T> Capture<T>(Func<Task> action) where T : Exception
        {
            try { await action(); }
            catch (T e) { return e; }
            return null;
        }
    }
}
