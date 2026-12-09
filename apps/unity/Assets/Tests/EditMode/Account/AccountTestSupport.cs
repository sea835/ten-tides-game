// Đồ giả dùng chung cho test tài khoản: transport có hàng đợi phản hồi, kho mã phiên trong bộ nhớ, và mẫu JSON của server.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TenTides.Account;
using TenTides.Core.Account;

namespace TenTides.Tests.Account
{
    internal sealed class FakeTransport : IAccountTransport
    {
        private readonly Queue<Func<TransportResponse>> _queue = new Queue<Func<TransportResponse>>();
        public readonly List<TransportRequest> Sent = new List<TransportRequest>();

        public FakeTransport Reply(int status, string body)
        {
            _queue.Enqueue(() => new TransportResponse { StatusCode = status, BodyJson = body });
            return this;
        }

        public FakeTransport Fail(Exception e)
        {
            _queue.Enqueue(() => throw e);
            return this;
        }

        public Task<TransportResponse> SendAsync(TransportRequest req, CancellationToken ct)
        {
            Sent.Add(req);
            if (_queue.Count == 0) throw new InvalidOperationException("FakeTransport hết phản hồi cho " + req.Method + " " + req.Path);
            try
            {
                return Task.FromResult(_queue.Dequeue()());
            }
            catch (Exception e)
            {
                var tcs = new TaskCompletionSource<TransportResponse>();
                tcs.SetException(e);
                return tcs.Task;
            }
        }
    }

    internal sealed class MemoryTokenStore : ITokenStore
    {
        public string Token;
        public string GetToken() => Token;
        public void SaveToken(string token) => Token = token;
        public void ClearToken() => Token = null;
    }

    /// <summary>Mẫu phản hồi theo đúng hình dạng server (apps/server/src/api/api.ts, db/accounts.ts).</summary>
    internal static class Samples
    {
        public const string Register = "{\"token\":\"tok-register\",\"user\":{\"id\":7,\"username\":\"hero\",\"coins\":1000}}";
        public const string Login = "{\"token\":\"tok-login\",\"user\":{\"id\":3,\"username\":\"hero\",\"coins\":250}}";
        public const string Status = "{\"accounts\":true}";
        public const string StatusOff = "{\"accounts\":false}";
        public const string Logout = "{\"ok\":true}";

        public const string Profile = "{\"user\":{\"id\":1,\"username\":\"hero\",\"coins\":9},\"skins\":[{\"skinId\":\"desert-sand\",\"count\":3},{\"skinId\":\"tiger-stripe\",\"count\":1}],\"equipped\":{\"m416\":\"desert-sand\"},\"pity\":{\"sinceEpic\":4,\"sinceLegendary\":17},\"progress\":{\"xp\":1234,\"rank\":5,\"card\":\"card-a\",\"emblem\":\"emb-b\"},\"loadouts\":{\"m416\":{\"muzzle\":\"comp\",\"grip\":\"\",\"mag\":\"extmag\",\"stock\":\"\",\"sight\":\"red-dot\"}}}";

        public const string Roll = "{\"results\":[{\"skinId\":\"desert-sand\",\"rarity\":\"common\",\"count\":3,\"isNew\":false},{\"skinId\":\"tiger-stripe\",\"rarity\":\"rare\",\"count\":1,\"isNew\":true}],\"coins\":800,\"pity\":{\"sinceEpic\":2,\"sinceLegendary\":11}}";

        public const string Gunsmith = "{\"loadouts\":{\"m416\":{\"muzzle\":\"comp\",\"grip\":\"vgrip\",\"mag\":\"extmag\",\"stock\":\"\",\"sight\":\"red-dot\"}},\"equipped\":{\"m416\":\"desert-sand\"}}";

        public const string Unauthorized = "{\"error\":\"unauthorized\",\"message\":\"Phiên đăng nhập không còn hợp lệ.\"}";
        public const string BadCredentials = "{\"error\":\"bad_credentials\",\"message\":\"Sai tên đăng nhập hoặc mật khẩu.\"}";
        public const string UsernameTaken = "{\"error\":\"username_taken\",\"message\":\"Tên này đã có người dùng.\"}";
        public const string RateLimited = "{\"error\":\"rate_limited\",\"message\":\"Thử quá nhiều lần, đợi một phút rồi thử lại.\"}";
        public const string ServerError = "{\"error\":\"server_error\",\"message\":\"Server gặp lỗi, thử lại sau.\"}";
    }
}
