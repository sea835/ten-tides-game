// Điều khiển màn tài khoản (AccountPanel.uxml): tab Đăng nhập / Đăng ký, chơi khách, đã đăng nhập (tên, xu, quân hàm, bảo hiểm gacha),
// đăng xuất và thông báo lỗi tiếng Việt theo mã server. Vẽ lại theo AccountSession.Status mỗi khi phiên đổi.
// TS: apps/client/src/account/AccountPanel.tsx dòng 14–129
using System;
using System.Threading.Tasks;
using TenTides.Account.Meta;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using TenTides.Localization;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account
{
    public sealed class AccountPanelController
    {
        public const string LayoutResource = "AccountPanel";

        private readonly AccountSession _session;
        private readonly VisualElement _overlay;
        private readonly VisualElement _authView;
        private readonly VisualElement _userView;
        private readonly VisualElement _offView;
        private readonly Button _tabLogin;
        private readonly Button _tabRegister;
        private readonly TextField _userField;
        private readonly TextField _passField;
        private readonly Label _hint;
        private readonly Button _submit;
        private readonly Button _guest;
        private readonly Button _logout;
        private readonly Button _retry;
        private readonly Label _offText;
        private readonly Label _status;
        private readonly Label _error;
        private readonly Label _avatar;
        private readonly Label _name;
        private readonly Label _coins;
        private readonly Label _rank;
        private readonly Label _xp;
        private readonly VisualElement _barFill;
        private readonly Label _statSkins;
        private readonly Label _statEpic;
        private readonly Label _statLegend;

        private bool _registerMode;
        private bool _busy;

        /// <summary>overlay là phần tử "account-overlay" (đã nằm trong cây UI).</summary>
        public AccountPanelController(VisualElement overlay, AccountSession session)
        {
            _overlay = overlay ?? throw new ArgumentNullException(nameof(overlay));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _authView = Need<VisualElement>("account-auth");
            _userView = Need<VisualElement>("account-user-view");
            _offView = Need<VisualElement>("account-off-view");
            _tabLogin = Need<Button>("account-tab-login");
            _tabRegister = Need<Button>("account-tab-register");
            _userField = Need<TextField>("account-user");
            _passField = Need<TextField>("account-pass");
            _hint = Need<Label>("account-hint");
            _submit = Need<Button>("account-submit");
            _guest = Need<Button>("account-guest");
            _logout = Need<Button>("account-logout");
            _retry = Need<Button>("account-retry");
            _offText = Need<Label>("account-off-text");
            _status = Need<Label>("account-status");
            _error = Need<Label>("account-error");
            _avatar = Need<Label>("account-avatar");
            _name = Need<Label>("account-name");
            _coins = Need<Label>("account-coins");
            _rank = Need<Label>("account-rank");
            _xp = Need<Label>("account-xp");
            _barFill = Need<VisualElement>("account-bar-fill");
            _statSkins = Need<Label>("account-stat-skins");
            _statEpic = Need<Label>("account-stat-epic");
            _statLegend = Need<Label>("account-stat-legend");

            _tabLogin.clicked += () => SetRegisterMode(false);
            _tabRegister.clicked += () => SetRegisterMode(true);
            _submit.clicked += () => _ = SubmitAsync();
            _guest.clicked += PlayAsGuest;
            _logout.clicked += () => _ = LogoutAsync();
            _retry.clicked += () => _ = RetryAsync();
            Need<Button>("account-close").clicked += Close;

            // Enter gửi biểu mẫu, Esc đóng. TrickleDown để bắt phím trước khi TextField xử lý.
            _overlay.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            // Bấm vào nền mờ (ngoài thẻ) thì đóng.
            _overlay.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == _overlay) Close();
            });

            TacticalUi.Apply(_overlay);
            _overlay.style.display = DisplayStyle.None;
            _session.Changed += Render;
            SetRegisterMode(false);
            Render();
        }

        /// <summary>Phần tử "account-extra": chỗ để các màn sau (Kho súng, Gunsmith, Thẻ tên) thêm nút cho người đã đăng nhập.</summary>
        public VisualElement ExtraSlot => _overlay.Q<VisualElement>("account-extra");

        public bool IsOpen => _overlay.style.display == DisplayStyle.Flex;

        public bool IsRegisterMode => _registerMode;

        public bool IsBusy => _busy;

        /// <summary>Tải bố cục từ Resources (không cần AssetDatabase nên dùng được trong bản build). null nếu thiếu tệp.</summary>
        public static VisualTreeAsset LoadLayout()
        {
            return Resources.Load<VisualTreeAsset>(LayoutResource);
        }

        public void Open()
        {
            _overlay.style.display = DisplayStyle.Flex;
            _error.text = "";
            Render();
            if (_session.Status == AccountStatus.Guest) _userField.Focus();
        }

        public void Close()
        {
            _overlay.style.display = DisplayStyle.None;
            _error.text = "";
            _passField.value = "";
        }

        public void SetRegisterMode(bool register)
        {
            _registerMode = register;
            _tabLogin.EnableInClassList("on", !register);
            _tabRegister.EnableInClassList("on", register);
            _submit.text = register ? Loc.Tr("Tạo tài khoản") : Loc.Tr("Đăng nhập");
            _hint.text = register ? Loc.Tr("3–20 ký tự (chữ, số, . _ -), mật khẩu từ 6 ký tự. Tài khoản mới được 1000 xu.") : "";
            _hint.style.display = register ? DisplayStyle.Flex : DisplayStyle.None;
            _error.text = "";
        }

        // ------------------------------------------------------------------ hành động (cũng là điểm test gọi vào)

        /// <summary>Đăng nhập hoặc đăng ký theo tab đang chọn, với tên và mật khẩu đang nhập. Lỗi hiện ở nhãn lỗi.</summary>
        public async Task SubmitAsync()
        {
            if (_busy) return;
            SetBusy(true, _registerMode ? Loc.Tr("Đang tạo tài khoản...") : Loc.Tr("Đang đăng nhập..."));
            try
            {
                if (_registerMode) await _session.RegisterAsync(_userField.value, _passField.value);
                else await _session.LoginAsync(_userField.value, _passField.value);
                _passField.value = "";
                _error.text = "";
                Close();
            }
            catch (Exception e)
            {
                _error.text = AccountMessages.Describe(e);
            }
            finally
            {
                SetBusy(false, "");
            }
        }

        public async Task LogoutAsync()
        {
            if (_busy) return;
            SetBusy(true, Loc.Tr("Đang đăng xuất..."));
            try
            {
                await _session.LogoutAsync();
            }
            finally
            {
                SetBusy(false, "");
            }
        }

        /// <summary>Hỏi lại server (khi đang ngoại tuyến).</summary>
        public async Task RetryAsync()
        {
            if (_busy) return;
            SetBusy(true, Loc.Tr("Đang kết nối..."));
            try
            {
                await _session.InitAsync();
            }
            finally
            {
                SetBusy(false, "");
            }
        }

        /// <summary>Chơi khách: đóng màn tài khoản, không đăng nhập.</summary>
        public void PlayAsGuest()
        {
            Close();
        }

        // ------------------------------------------------------------------ hiển thị

        private void SetBusy(bool busy, string status)
        {
            _busy = busy;
            _status.text = status;
            RefreshEnabled();
        }

        private void RefreshEnabled()
        {
            _submit.SetEnabled(!_busy);
            _tabLogin.SetEnabled(!_busy);
            _tabRegister.SetEnabled(!_busy);
            _guest.SetEnabled(!_busy);
            _logout.SetEnabled(!_busy);
            _retry.SetEnabled(!_busy);
            _userField.SetEnabled(!_busy);
            _passField.SetEnabled(!_busy);
        }

        /// <summary>Hiện đúng khối theo trạng thái phiên.</summary>
        public void Render()
        {
            AccountStatus s = _session.Status;
            SetShown(_authView, s == AccountStatus.Guest);
            SetShown(_userView, s == AccountStatus.User);
            SetShown(_offView, s == AccountStatus.Loading || s == AccountStatus.Disabled);
            _retry.style.display = s == AccountStatus.Disabled ? DisplayStyle.Flex : DisplayStyle.None;
            if (s == AccountStatus.Loading) _offText.text = Loc.Tr("Đang kết nối tới server...");
            else if (s == AccountStatus.Disabled) _offText.text = Loc.Tr("Server chưa bật tài khoản hoặc không kết nối được. Bạn vẫn chơi khách được; xu và skin chỉ lưu khi đăng nhập.");
            if (s == AccountStatus.User && _session.Profile != null) RenderUser(_session.Profile);
            RefreshEnabled();
        }

        private void RenderUser(ProfileResponse p)
        {
            string name = p.user.username;
            _avatar.text = AccountFormat.Initial(name);
            _name.text = name;
            _coins.text = AccountFormat.Coins(p.user.coins);

            RankProgress rp = Ranks.RankProgressOf(p.progress.xp);
            RankDef def = Ranks.RankDefOf(rp.Rank);
            _rank.text = def != null ? MetaText.RankName(def) : Loc.Tr("Chiến sĩ");
            _xp.text = rp.Next != null
                ? AccountFormat.Number((long)rp.Into) + " / " + AccountFormat.Number((long)rp.Span) + " XP"
                : Loc.Tr("{0} XP · cấp tối đa", AccountFormat.Number(p.progress.xp));
            _barFill.style.width = Length.Percent((float)Math.Max(0.0, Math.Min(1.0, rp.Ratio)) * 100f);

            _statSkins.text = AccountFormat.Number(p.skins.Count);
            _statEpic.text = Math.Min(p.pity.sinceEpic, Gacha.EpicPity) + "/" + Gacha.EpicPity;
            _statLegend.text = Math.Min(p.pity.sinceLegendary, Gacha.LegendaryPity) + "/" + Gacha.LegendaryPity;
        }

        private void OnKeyDown(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape)
            {
                Close();
                e.StopPropagation();
            }
            else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && _session.Status == AccountStatus.Guest)
            {
                _ = SubmitAsync();
                e.StopPropagation();
            }
        }

        private static void SetShown(VisualElement e, bool shown)
        {
            e.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private T Need<T>(string name) where T : VisualElement
        {
            T e = _overlay.Q<T>(name);
            if (e == null) throw new InvalidOperationException("AccountPanel.uxml thiếu phần tử " + name);
            return e;
        }
    }
}
