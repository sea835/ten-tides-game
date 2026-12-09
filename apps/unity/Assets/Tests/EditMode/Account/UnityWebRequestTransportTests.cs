// UnityWebRequestTransport + AccountClient + UnityJsonCodec chạy thật qua HTTP với một máy chủ giả trên loopback (HttpListener):
// kiểm tiêu đề Authorization, thân JSON, ánh xạ mã HTTP lỗi sang mã server, mất kết nối và hết giờ.
// Không dùng server thật của game.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Core.Account;
using UnityEngine.TestTools;

namespace TenTides.Tests.Account
{
    public sealed class UnityWebRequestTransportTests
    {
        private sealed class Seen
        {
            public string Method;
            public string Path;
            public string Authorization;
            public string ContentType;
            public string Body;
        }

        private HttpListener _http;
        private string _baseUrl;
        private volatile Seen _last;
        private volatile int _status = 200;
        private volatile string _reply = "{}";
        private volatile bool _hang;
        private volatile Func<Seen, KeyValuePair<int, string>> _handler;

        [SetUp]
        public void SetUp()
        {
            // NUnit dùng một đối tượng cho cả lớp test: đặt lại mọi trạng thái giữa các test.
            _last = null;
            _status = 200;
            _reply = "{}";
            _hang = false;
            _handler = null;
            _http = null;
            // Cổng trống ngẫu nhiên trên loopback.
            var rnd = new System.Random();
            for (int attempt = 0; attempt < 30 && _http == null; attempt++)
            {
                int port = 20000 + rnd.Next(20000);
                var l = new HttpListener();
                l.Prefixes.Add("http://127.0.0.1:" + port + "/");
                try
                {
                    l.Start();
                    _http = l;
                    _baseUrl = "http://127.0.0.1:" + port;
                }
                catch (Exception)
                {
                    l.Close();
                }
            }

            Assert.IsNotNull(_http, "không mở được HttpListener trên loopback");
            _ = Task.Run(Serve);
        }

        [TearDown]
        public void TearDown()
        {
            try { _http?.Close(); } catch (Exception) { }
            _http = null;
        }

        private async Task Serve()
        {
            while (_http != null && _http.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _http.GetContextAsync(); }
                catch (Exception) { return; }

                var req = ctx.Request;
                string body;
                using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                _last = new Seen
                {
                    Method = req.HttpMethod,
                    Path = req.Url.AbsolutePath,
                    Authorization = req.Headers["Authorization"],
                    ContentType = req.ContentType,
                    Body = body,
                };

                if (_hang)
                {
                    await Task.Delay(8000);
                    try { ctx.Response.Abort(); } catch (Exception) { }
                    continue;
                }

                Func<Seen, KeyValuePair<int, string>> handler = _handler;
                KeyValuePair<int, string> answer = handler != null ? handler(_last) : new KeyValuePair<int, string>(_status, _reply);
                byte[] bytes = Encoding.UTF8.GetBytes(answer.Value);
                ctx.Response.StatusCode = answer.Key;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.Close();
            }
        }

        private AccountClient NewClient(MemoryTokenStore store, int timeoutSeconds = 5, string baseUrl = null)
        {
            string url = baseUrl ?? _baseUrl;
            return new AccountClient(new UnityJsonCodec(), new UnityWebRequestTransport(() => url, timeoutSeconds), store);
        }

        /// <summary>Đợi Task xong trong UnityTest (vòng lặp Editor vẫn chạy để UnityWebRequest hoàn tất).</summary>
        private static IEnumerator Wait(Task task, float maxSeconds = 20f)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(maxSeconds);
            while (!task.IsCompleted)
            {
                if (DateTime.UtcNow > end) Assert.Fail("quá " + maxSeconds + " giây mà tác vụ chưa xong");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Get_Status_DocJson()
        {
            _reply = Samples.Status;
            var store = new MemoryTokenStore();
            Task<StatusResponse> t = NewClient(store).GetStatusAsync();
            yield return Wait(t);
            Assert.IsTrue(t.Result.accounts);
            Assert.AreEqual("GET", _last.Method);
            Assert.AreEqual("/api/status", _last.Path);
            Assert.IsNull(_last.Authorization, "không có token thì không gửi Authorization");
        }

        [UnityTest]
        public IEnumerator Post_Login_GuiThanJson_LuuToken()
        {
            _status = 200;
            _reply = Samples.Login;
            var store = new MemoryTokenStore();
            Task<LoginResponse> t = NewClient(store).LoginAsync("hero", "secret1");
            yield return Wait(t);
            Assert.AreEqual("tok-login", t.Result.token);
            Assert.AreEqual("tok-login", store.Token);
            Assert.AreEqual("POST", _last.Method);
            Assert.AreEqual("/api/login", _last.Path);
            Assert.AreEqual("{\"username\":\"hero\",\"password\":\"secret1\"}", _last.Body);
            StringAssert.StartsWith("application/json", _last.ContentType);
        }

        [UnityTest]
        public IEnumerator Get_Me_GuiBearerToken_DocHoSoDayDu()
        {
            _reply = Samples.Profile;
            var store = new MemoryTokenStore { Token = "tok-xyz" };
            Task<ProfileResponse> t = NewClient(store).GetProfileAsync();
            yield return Wait(t);
            Assert.AreEqual("Bearer tok-xyz", _last.Authorization);
            Assert.AreEqual("/api/me", _last.Path);
            Assert.AreEqual("hero", t.Result.user.username);
            Assert.AreEqual("desert-sand", t.Result.equipped["m416"]);
        }

        [UnityTest]
        public IEnumerator Post_Logout_KhongThan_VanCoBearer()
        {
            _reply = Samples.Logout;
            var store = new MemoryTokenStore { Token = "tok-xyz" };
            Task<LogoutResponse> t = NewClient(store).LogoutAsync();
            yield return Wait(t);
            Assert.AreEqual("POST", _last.Method);
            Assert.AreEqual("Bearer tok-xyz", _last.Authorization);
            Assert.AreEqual("", _last.Body);
            Assert.IsNull(store.Token);
        }

        [UnityTest]
        public IEnumerator MaHttpLoi_DuocAnhXaSangMaLoiServer()
        {
            _status = 401;
            _reply = Samples.BadCredentials;
            Task<LoginResponse> t = NewClient(new MemoryTokenStore()).LoginAsync("hero", "wrongpw");
            yield return Wait(t);
            Assert.IsTrue(t.IsFaulted);
            var e = t.Exception.GetBaseException() as AccountException;
            Assert.IsNotNull(e, t.Exception.GetBaseException().ToString());
            Assert.AreEqual(AccountErrorCode.BadCredentials, e.Code);
            Assert.AreEqual(401, e.StatusCode);
            Assert.AreEqual("Sai tên đăng nhập hoặc mật khẩu.", AccountMessages.Describe(e));
        }

        [UnityTest]
        public IEnumerator Http429_RateLimited()
        {
            _status = 429;
            _reply = Samples.RateLimited;
            Task<RegisterResponse> t = NewClient(new MemoryTokenStore()).RegisterAsync("hero", "secret1");
            yield return Wait(t);
            var e = t.Exception.GetBaseException() as AccountException;
            Assert.IsNotNull(e);
            Assert.AreEqual(AccountErrorCode.RateLimited, e.Code);
        }

        [UnityTest]
        public IEnumerator Http500_ThanKhongPhaiJson_ThanhMaLa()
        {
            _status = 502;
            _reply = "<html>Bad Gateway</html>";
            Task<StatusResponse> t = NewClient(new MemoryTokenStore()).GetStatusAsync();
            yield return Wait(t);
            var e = t.Exception.GetBaseException() as AccountException;
            Assert.IsNotNull(e);
            Assert.AreEqual(AccountErrorCode.Unknown, e.Code);
            Assert.AreEqual(502, e.StatusCode);
            Assert.AreEqual("Lỗi server (mã 502).", AccountMessages.Describe(e));
        }

        [UnityTest]
        public IEnumerator ServerKhongChay_ThanhLoiMang()
        {
            // Cổng vừa đóng: kết nối bị từ chối.
            string dead = _baseUrl;
            _http.Close();
            _http = null;
            Task<StatusResponse> t = NewClient(new MemoryTokenStore(), 3, dead).GetStatusAsync();
            yield return Wait(t);
            Assert.IsTrue(t.IsFaulted);
            Assert.IsInstanceOf<AccountTransportException>(t.Exception.GetBaseException());
            Assert.AreEqual("Không kết nối được tới server. Server đã chạy chưa?", AccountMessages.Describe(t.Exception.GetBaseException()));
        }

        [UnityTest]
        public IEnumerator ServerKhongTraLoi_HetGio()
        {
            _hang = true;
            Task<StatusResponse> t = NewClient(new MemoryTokenStore(), 1).GetStatusAsync();
            yield return Wait(t);
            Assert.IsTrue(t.IsFaulted);
            Exception e = t.Exception.GetBaseException();
            Assert.IsInstanceOf<AccountTransportException>(e);
            StringAssert.StartsWith("Hết thời gian", e.Message);
            Assert.AreEqual("Server không trả lời kịp. Thử lại sau.", AccountMessages.Describe(e));
        }

        [UnityTest]
        public IEnumerator Huy_NganChanTacVu()
        {
            _hang = true;
            var cts = new CancellationTokenSource();
            var transport = new UnityWebRequestTransport(() => _baseUrl, 30);
            Task<TransportResponse> t = transport.SendAsync(new TransportRequest { Method = "GET", Path = "/api/status" }, cts.Token);
            yield return null;
            cts.Cancel();
            yield return Wait(t, 5f);
            Assert.IsTrue(t.IsCanceled || t.IsFaulted);
        }

        [UnityTest]
        public IEnumerator PhienDayDu_TokenHong_VeKhach_RoiDangNhap_RoiDangXuat_QuaHttpThat()
        {
            _handler = seen =>
            {
                switch (seen.Path)
                {
                    case "/api/status": return new KeyValuePair<int, string>(200, Samples.Status);
                    case "/api/me":
                        return seen.Authorization == "Bearer tok-login"
                            ? new KeyValuePair<int, string>(200, Samples.Profile)
                            : new KeyValuePair<int, string>(401, Samples.Unauthorized);
                    case "/api/login": return new KeyValuePair<int, string>(200, Samples.Login);
                    case "/api/logout": return new KeyValuePair<int, string>(200, Samples.Logout);
                    default: return new KeyValuePair<int, string>(404, "{\"error\":\"not_found\",\"message\":\"Không có đường này.\"}");
                }
            };

            var store = new MemoryTokenStore { Token = "dead" };
            var session = new AccountSession(NewClient(store), store);

            Task init = session.InitAsync();
            yield return Wait(init);
            Assert.AreEqual(AccountStatus.Guest, session.Status, "token hỏng phải về khách");
            Assert.IsNull(store.Token);

            Task login = session.LoginAsync("hero", "secret1");
            yield return Wait(login);
            Assert.AreEqual(AccountStatus.User, session.Status);
            Assert.AreEqual("tok-login", store.Token);
            Assert.AreEqual("hero", session.Username);
            Assert.AreEqual(9, session.Profile.user.coins);
            Assert.AreEqual(1234, session.Profile.progress.xp);

            Task logout = session.LogoutAsync();
            yield return Wait(logout);
            Assert.AreEqual(AccountStatus.Guest, session.Status);
            Assert.IsNull(store.Token);
            Assert.AreEqual("/api/logout", _last.Path);
            Assert.AreEqual("Bearer tok-login", _last.Authorization);
        }
    }
}
