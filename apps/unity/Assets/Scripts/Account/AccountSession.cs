// Trạng thái tài khoản của máy này (khách / đã đăng nhập / tắt) và các thao tác đăng nhập, đăng ký, đăng xuất, nạp hồ sơ.
// Không biết gì về UI hay Unity: nhận AccountClient (Core) và ITokenStore nên test được bằng transport giả.
// Chỉ gọi từ luồng chính (sự kiện Changed bắn ngay tại luồng gọi).
using System;
using System.Threading.Tasks;
using TenTides.Core.Account;

namespace TenTides.Account
{
    public enum AccountStatus
    {
        /// <summary>Đang hỏi server (lúc khởi động).</summary>
        Loading,

        /// <summary>Server không bật tài khoản (chưa có database) hoặc không tới được server: ẩn nút tài khoản.</summary>
        Disabled,

        /// <summary>Chưa đăng nhập (chơi khách).</summary>
        Guest,

        /// <summary>Đã đăng nhập, Profile có dữ liệu.</summary>
        User,
    }

    // TS: apps/client/src/account/account.ts dòng 99–174 (store: initAccount, refreshProfile, login, register, logout)
    public sealed class AccountSession
    {
        private readonly AccountClient _client;
        private readonly ITokenStore _tokens;
        private bool _started;
        private bool _initRunning;

        public AccountSession(AccountClient client, ITokenStore tokens)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        }

        public AccountStatus Status { get; private set; } = AccountStatus.Loading;

        /// <summary>Hồ sơ hiện tại; chỉ có khi Status = User.</summary>
        public ProfileResponse Profile { get; private set; }

        /// <summary>Tên tài khoản đang đăng nhập, rỗng nếu là khách.</summary>
        public string Username => Status == AccountStatus.User && Profile != null ? Profile.user.username : "";

        /// <summary>Có mã phiên lưu trên máy (dù đã xác nhận hay chưa).</summary>
        public bool HasToken => !string.IsNullOrEmpty(_tokens.GetToken());

        public AccountClient Client => _client;

        public event Action Changed;

        /// <summary>
        /// Hỏi server có bật tài khoản không; có mã phiên cũ thì nạp hồ sơ, mã hỏng thì về khách. Gọi lại sau khi đã chạy xong:
        /// đang đăng nhập thì chỉ nạp lại hồ sơ (xu vừa được thưởng sau trận); đang tắt do mất mạng thì thử lại.
        /// </summary>
        public async Task InitAsync()
        {
            if (_initRunning) return;
            if (_started)
            {
                if (Status == AccountStatus.User) await RefreshProfileAsync();
                return;
            }

            _initRunning = true;
            _started = true;
            try
            {
                bool enabled;
                try
                {
                    enabled = (await _client.GetStatusAsync()).accounts;
                }
                catch (Exception)
                {
                    _started = false; // lần sau vào sảnh thử lại
                    SetState(AccountStatus.Disabled, null);
                    return;
                }

                if (!enabled)
                {
                    SetState(AccountStatus.Disabled, null);
                    return;
                }

                if (!HasToken)
                {
                    SetState(AccountStatus.Guest, null);
                    return;
                }

                await RefreshProfileAsync();
            }
            finally
            {
                _initRunning = false;
            }
        }

        /// <summary>Nạp lại hồ sơ (xu, kho skin...). Phiên hết hạn (401) thì xoá mã và về khách.</summary>
        public async Task RefreshProfileAsync()
        {
            if (!HasToken)
            {
                SetState(AccountStatus.Guest, null);
                return;
            }

            try
            {
                ProfileResponse p = await _client.GetProfileAsync();
                SetState(AccountStatus.User, p);
            }
            catch (AccountException e) when (e.StatusCode == 401)
            {
                _tokens.ClearToken();
                SetState(AccountStatus.Guest, null);
            }
            catch (Exception)
            {
                // Lỗi tạm (mất mạng, server 500): giữ mã phiên để lần sau thử lại; đang chờ thì coi như khách.
                if (Status == AccountStatus.Loading) SetState(AccountStatus.Guest, null);
            }
        }

        /// <summary>Đăng nhập rồi nạp hồ sơ. Ném AccountValidationException, AccountException hoặc AccountTransportException khi lỗi.</summary>
        public async Task LoginAsync(string username, string password)
        {
            await _client.LoginAsync((username ?? "").Trim(), password);
            await FinishSignInAsync();
        }

        /// <summary>Đăng ký (server tặng xu khởi đầu) rồi nạp hồ sơ. Lỗi như LoginAsync.</summary>
        public async Task RegisterAsync(string username, string password)
        {
            await _client.RegisterAsync((username ?? "").Trim(), password);
            await FinishSignInAsync();
        }

        /// <summary>Đăng xuất. Server không trả lời thì vẫn xoá phiên ở máy mình.</summary>
        public async Task LogoutAsync()
        {
            try
            {
                await _client.LogoutAsync();
            }
            catch (Exception)
            {
                // bỏ qua: xoá ở máy mình ngay dưới
            }

            _tokens.ClearToken();
            SetState(AccountStatus.Guest, null);
        }

        /// <summary>Hồ sơ vừa được sửa tại chỗ (xu, skin, thẻ tên sau khi quay/lắp): báo cho giao diện vẽ lại. Dùng bởi Account/Meta/MetaActions.</summary>
        public void NotifyProfileChanged()
        {
            Changed?.Invoke();
        }

        private async Task FinishSignInAsync()
        {
            await RefreshProfileAsync();
            if (Status == AccountStatus.User) return;

            // Đăng nhập được nhưng nạp hồ sơ thất bại: không để lại mã phiên mà giao diện không biết.
            _tokens.ClearToken();
            throw new AccountTransportException("Đăng nhập xong nhưng không nạp được hồ sơ.");
        }

        private void SetState(AccountStatus status, ProfileResponse profile)
        {
            Status = status;
            Profile = profile;
            Changed?.Invoke();
        }
    }
}
