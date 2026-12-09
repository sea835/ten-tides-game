// Nối màn tài khoản vào sảnh (Lobby.uxml): điền nút tài khoản ở màn vào game (tên, xu), mở màn tài khoản, khoá ô tên khi đã
// đăng nhập (dùng tên tài khoản, như bản web), nạp lại hồ sơ mỗi lần quay về màn vào game (xu vừa thưởng sau trận),
// và gắn tiếng giao diện (rê, bấm) cho sảnh và màn Cài đặt.
// TS: apps/client/src/Lobby.tsx dòng 109–113 (AccountPanel onUsername, ô tên readOnly khi đã đăng nhập)
using System;
using System.Collections.Generic;
using TenTides.Account.UiSound;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account
{
    public sealed class AccountLobbyBinder : IDisposable
    {
        /// <summary>Số lần (mỗi 0,5 giây) tìm màn Cài đặt để gắn tiếng; quá số này thì thôi, không quét suốt trận.</summary>
        private const int MaxSettingsScans = 40;

        private readonly AccountSession _session;
        private readonly VisualElement _root;
        private readonly VisualElement _entry;
        private readonly TextField _nameInput;
        private readonly Button _chip;
        private readonly Label _chipAvatar;
        private readonly Label _chipName;
        private readonly Label _chipCoins;
        private readonly HashSet<VisualElement> _soundRoots = new HashSet<VisualElement>();
        private IVisualElementScheduledItem _poll;
        private bool _entryWasShown;
        private bool _disposed;
        private int _settingsScans;
        private bool _settingsAttached;
        private Meta.MetaLobbyBinder _meta;

        private AccountLobbyBinder(VisualElement root, TextField nameInput, AccountSession session, AccountPanelController panel)
        {
            _root = root;
            _nameInput = nameInput;
            _session = session;
            Panel = panel;
            _entry = root.Q<VisualElement>("entry-panel");
            _chip = root.Q<Button>("lobby-account-btn");
            _chipAvatar = root.Q<Label>("lobby-account-avatar");
            _chipName = root.Q<Label>("lobby-account-name");
            _chipCoins = root.Q<Label>("lobby-account-coins");
        }

        public AccountPanelController Panel { get; }

        /// <summary>Phần meta (Kho súng · Gacha, Gunsmith, Hồ sơ quân nhân) gắn vào bảng tài khoản; null nếu thiếu chỗ gắn.</summary>
        public Meta.MetaLobbyBinder MetaBinder => _meta;

        /// <summary>
        /// Gắn vào cây UI của sảnh (phần tử gốc có "entry-panel"). Trả về null nếu bố cục thiếu nút tài khoản hoặc thiếu AccountPanel.uxml
        /// (sảnh vẫn chạy, chỉ không có tài khoản). session null thì dùng AccountServices.Session; autoStart false để test tự điều khiển.
        /// </summary>
        public static AccountLobbyBinder Attach(VisualElement lobbyRoot, TextField nameInput, AccountSession session = null, bool autoStart = true)
        {
            if (lobbyRoot == null) return null;
            VisualElement entry = lobbyRoot.Q<VisualElement>("entry-panel");
            if (entry == null || lobbyRoot.Q<Button>("lobby-account-btn") == null)
            {
                Debug.LogWarning("[Account] Lobby.uxml thiếu entry-panel hoặc lobby-account-btn: bỏ qua màn tài khoản.");
                return null;
            }

            VisualTreeAsset layout = AccountPanelController.LoadLayout();
            if (layout == null)
            {
                Debug.LogWarning("[Account] Không tìm thấy Resources/AccountPanel: bỏ qua màn tài khoản.");
                return null;
            }

            TemplateContainer tree = layout.Instantiate();
            tree.style.position = Position.Absolute;
            tree.style.left = 0;
            tree.style.right = 0;
            tree.style.top = 0;
            tree.style.bottom = 0;
            tree.pickingMode = PickingMode.Ignore;
            VisualElement overlay = tree.Q<VisualElement>("account-overlay");
            entry.Add(tree);

            AccountSession s = session ?? AccountServices.Session;
            var panel = new AccountPanelController(overlay, s);
            var binder = new AccountLobbyBinder(lobbyRoot, nameInput, s, panel);
            // Kho súng · Gacha, Gunsmith, Quân hàm · Thẻ tên trong bảng tài khoản (Account/Meta).
            binder._meta = Meta.MetaLobbyBinder.Attach(lobbyRoot, panel, s, autoStart);
            binder.Start(autoStart);
            return binder;
        }

        private void Start(bool autoStart)
        {
            _chip.clicked += OnChip;
            _session.Changed += OnSessionChanged;
            UiSfx.Attach(_root);
            _soundRoots.Add(_root);
            OnSessionChanged();
            if (!autoStart) return;
            _entryWasShown = IsEntryShown();
            _ = _session.InitAsync();
            // Theo dõi màn vào game hiện lại (sau trận hay rời phòng) để nạp lại hồ sơ, và gắn tiếng cho màn Cài đặt khi nó xuất hiện.
            _poll = _root.schedule.Execute(Poll).Every(500);
        }

        private void OnChip()
        {
            Panel.Open();
            // Đang ngoại tuyến thì mở màn là thử kết nối lại luôn.
            if (_session.Status == AccountStatus.Disabled) _ = Panel.RetryAsync();
        }

        private bool IsEntryShown() => _entry.resolvedStyle.display != DisplayStyle.None;

        private void Poll()
        {
            if (_disposed) return;
            bool shown = IsEntryShown();
            if (shown && !_entryWasShown) _ = _session.InitAsync();
            _entryWasShown = shown;
            if (!_settingsAttached && _settingsScans++ < MaxSettingsScans) AttachSettingsSounds();
        }

        /// <summary>Màn Cài đặt là UIDocument riêng (SettingsMenuController): tìm theo phần tử "settings-overlay" và gắn tiếng.</summary>
        private void AttachSettingsSounds()
        {
            UIDocument[] docs = UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None);
            for (int i = 0; i < docs.Length; i++)
            {
                VisualElement root = docs[i] != null ? docs[i].rootVisualElement : null;
                if (root == null || _soundRoots.Contains(root)) continue;
                if (root.Q<VisualElement>("settings-overlay") == null) continue;
                UiSfx.Attach(root);
                _soundRoots.Add(root);
                _settingsAttached = true;
            }
        }

        private void OnSessionChanged()
        {
            UpdateChip();
            UpdateNameInput();
        }

        /// <summary>Nút tài khoản: khách "Đăng nhập", đã đăng nhập "tên + xu", đang hỏi server hoặc ngoại tuyến thì mờ.</summary>
        public void UpdateChip()
        {
            switch (_session.Status)
            {
                case AccountStatus.User:
                    _chipAvatar.text = AccountFormat.Initial(_session.Username);
                    _chipAvatar.EnableInClassList("guest", false);
                    _chipName.text = _session.Username;
                    _chipCoins.text = AccountFormat.Coins(_session.Profile.user.coins);
                    _chipCoins.style.display = DisplayStyle.Flex;
                    break;
                case AccountStatus.Guest:
                    _chipAvatar.text = "?";
                    _chipAvatar.EnableInClassList("guest", true);
                    _chipName.text = Loc.Tr("Đăng nhập / Đăng ký");
                    _chipCoins.style.display = DisplayStyle.None;
                    break;
                case AccountStatus.Disabled:
                    _chipAvatar.text = "!";
                    _chipAvatar.EnableInClassList("guest", true);
                    _chipName.text = Loc.Tr("Ngoại tuyến");
                    _chipCoins.style.display = DisplayStyle.None;
                    break;
                default:
                    _chipAvatar.text = "…";
                    _chipAvatar.EnableInClassList("guest", true);
                    _chipName.text = Loc.Tr("Đang kết nối...");
                    _chipCoins.style.display = DisplayStyle.None;
                    break;
            }

            _chip.EnableInClassList("off", _session.Status == AccountStatus.Disabled || _session.Status == AccountStatus.Loading);
        }

        /// <summary>Đã đăng nhập: ô tên dùng tên tài khoản và chỉ đọc; về khách thì mở lại.</summary>
        private void UpdateNameInput()
        {
            if (_nameInput == null) return;
            if (_session.Status == AccountStatus.User)
            {
                _nameInput.value = _session.Username;
                _nameInput.isReadOnly = true;
                _nameInput.tooltip = Loc.Tr("Đã đăng nhập: dùng tên tài khoản");
            }
            else
            {
                _nameInput.isReadOnly = false;
                _nameInput.tooltip = "";
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _meta?.Dispose();
            _poll?.Pause();
            _session.Changed -= OnSessionChanged;
            _chip.clicked -= OnChip;
            foreach (VisualElement r in _soundRoots) UiSfx.Detach(r);
            _soundRoots.Clear();
        }
    }
}
