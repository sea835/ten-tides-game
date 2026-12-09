// Client tài khoản: dùng IJsonCodec (JSON), IAccountTransport (mạng) và ITokenStore (mã phiên).
// Không tự viết UnityWebRequest hay lưu trữ bảo mật — chủ dự án triển khai sau.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace TenTides.Core.Account
{
    public sealed class AccountClient
    {
        private readonly IJsonCodec _codec;
        private readonly IAccountTransport _transport;
        private readonly ITokenStore _tokens;

        public AccountClient(IJsonCodec codec, IAccountTransport transport, ITokenStore tokens)
        {
            _codec = codec ?? throw new ArgumentNullException(nameof(codec));
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        }

        public async Task<StatusResponse> GetStatusAsync(CancellationToken ct = default)
        {
            var resp = await SendRequestAsync("GET", "/api/status", null, ct);
            return _codec.Deserialize<StatusResponse>(resp.BodyJson);
        }

        public async Task<CatalogResponse> GetCatalogAsync(CancellationToken ct = default)
        {
            var resp = await SendRequestAsync("GET", "/api/gacha/catalog", null, ct);
            return _codec.Deserialize<CatalogResponse>(resp.BodyJson);
        }

        public async Task<RegisterResponse> RegisterAsync(string username, string password, CancellationToken ct = default)
        {
            var ve = AccountValidator.ValidateCredentials(username, password);
            if (ve != null) throw new AccountValidationException(ve);
            var body = _codec.Serialize(new CredentialsDto { username = username, password = password });
            var resp = await SendRequestAsync("POST", "/api/register", body, ct, null);
            var result = _codec.Deserialize<RegisterResponse>(resp.BodyJson);
            _tokens.SaveToken(result.token);
            return result;
        }

        public async Task<LoginResponse> LoginAsync(string username, string password, CancellationToken ct = default)
        {
            var ve = AccountValidator.ValidateLogin(username, password);
            if (ve != null) throw new AccountValidationException(ve);
            var body = _codec.Serialize(new CredentialsDto { username = username, password = password });
            var resp = await SendRequestAsync("POST", "/api/login", body, ct, null);
            var result = _codec.Deserialize<LoginResponse>(resp.BodyJson);
            _tokens.SaveToken(result.token);
            return result;
        }

        public async Task<LogoutResponse> LogoutAsync(CancellationToken ct = default)
        {
            var resp = await SendRequestAsync("POST", "/api/logout", null, ct, _tokens.GetToken());
            _tokens.ClearToken();
            return _codec.Deserialize<LogoutResponse>(resp.BodyJson);
        }

        public async Task<ProfileResponse> GetProfileAsync(CancellationToken ct = default)
        {
            var resp = await SendRequestAsync("GET", "/api/me", null, ct, _tokens.GetToken());
            return _codec.Deserialize<ProfileResponse>(resp.BodyJson);
        }

        public async Task<RollResponse> RollGachaAsync(int count, CancellationToken ct = default)
        {
            var resp = await SendRequestAsync("POST", "/api/gacha/roll", _codec.Serialize(new RollRequest { count = count }), ct, _tokens.GetToken());
            return _codec.Deserialize<RollResponse>(resp.BodyJson);
        }

        public async Task<EquipSkinResponse> EquipSkinAsync(string weaponId, string skinId, CancellationToken ct = default)
        {
            var resp = await SendRequestAsync("POST", "/api/skins/equip", _codec.Serialize(new EquipSkinRequest { weaponId = weaponId ?? "", skinId = skinId ?? "" }), ct, _tokens.GetToken());
            return _codec.Deserialize<EquipSkinResponse>(resp.BodyJson);
        }

        public async Task<CardResponse> EquipCardAsync(string cardId, string emblemId, CancellationToken ct = default)
        {
            var resp = await SendRequestAsync("POST", "/api/profile/card", _codec.Serialize(new CardRequest { cardId = cardId ?? "", emblemId = emblemId ?? "" }), ct, _tokens.GetToken());
            return _codec.Deserialize<CardResponse>(resp.BodyJson);
        }

        /// <summary>
        /// Lưu bộ phụ kiện. skinId = null: không đổi skin (khoá "skinId" không được gửi);
        /// skinId = "": tháo skin; còn lại: lắp skin đó.
        /// </summary>
        public async Task<GunsmithResponse> SaveLoadoutAsync(string weaponId, GunsmithLoadout loadout, string skinId, CancellationToken ct = default)
        {
            var load = loadout ?? new GunsmithLoadout();
            var body = skinId == null
                ? _codec.Serialize(new GunsmithNoSkinRequest { weaponId = weaponId ?? "", loadout = load })
                : _codec.Serialize(new GunsmithRequest { weaponId = weaponId ?? "", loadout = load, skinId = skinId });
            var resp = await SendRequestAsync("POST", "/api/gunsmith/save", body, ct, _tokens.GetToken());
            return _codec.Deserialize<GunsmithResponse>(resp.BodyJson);
        }

        private async Task<TransportResponse> SendRequestAsync(string method, string path, string bodyJson, CancellationToken ct, string token = null)
        {
            var req = new TransportRequest { Method = method, Path = path, BodyJson = bodyJson ?? "" };
            if (!string.IsNullOrEmpty(token)) req.Headers["Authorization"] = "Bearer " + token;
            TransportResponse resp;
            try
            {
                resp = await _transport.SendAsync(req, ct);
            }
            catch (OperationCanceledException)
            {
                throw new AccountTransportException("Hết thời gian chờ kết nối (mạng timeout).");
            }
            catch (Exception ex)
            {
                throw new AccountTransportException("Lỗi mạng: " + ex.Message, ex);
            }
            CheckError(resp);
            return resp;
        }

        private void CheckError(TransportResponse resp)
        {
            if (resp.StatusCode >= 200 && resp.StatusCode < 300) return;
            string code = "unknown";
            string message = "";
            try
            {
                var err = _codec.Deserialize<ErrorDto>(resp.BodyJson);
                code = err.error ?? "unknown";
                message = err.message ?? "";
            }
            catch
            {
                code = "unknown";
                message = resp.BodyJson ?? "";
            }
            var mapped = AccountErrorCodes.FromString(code);
            throw new AccountException(mapped, resp.StatusCode, message);
        }
    }

    public sealed class AccountValidationException : Exception
    {
        public AccountValidationException(string message) : base(message ?? "") { }
    }
}
