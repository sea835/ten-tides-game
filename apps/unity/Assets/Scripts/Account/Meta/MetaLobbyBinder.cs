// Nối các màn meta vào sảnh: trong bảng tài khoản (chỗ "account-extra") hiện thẻ tên của mình và ba nút (Kho súng · Gacha, Gunsmith,
// Quân hàm · Thẻ tên); huy hiệu đang lắp thay chữ cái đầu ở ảnh đại diện (bảng tài khoản và nút góc phải). Mở màn nào thì đóng bảng tài
// khoản, đóng màn đó thì bảng tài khoản hiện lại (như bản web: các màn mở đè lên sảnh).
// Trong phòng chờ (cột người chơi) có thêm nút "Kho Quân Nhu (Gunsmith)" như nút cc-armory của CommandCenter bản web (khách cũng thấy).
// TS: apps/client/src/account/AccountPanel.tsx dòng 30–70 (huy hiệu, RankLine, nút Kho súng · Gacha / Gunsmith / Quân hàm · Thẻ tên),
//     apps/client/src/game/battle/CommandCenter.tsx dòng 362–368 (cc-armory)
using System;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class MetaLobbyBinder : IDisposable
    {
        private readonly VisualElement _root;
        private readonly AccountPanelController _panel;
        private readonly AccountSession _session;
        private readonly bool _refreshOnOpen;
        private readonly CallingCardElement _card;
        private readonly Button _armory;
        private readonly Button _gunsmith;
        private readonly Button _record;
        private readonly Button _roomArmory;
        private readonly EmblemElement _panelEmblem;
        private readonly Label _panelAvatar;
        private readonly EmblemElement _chipEmblem;
        private readonly Label _chipAvatar;
        private IMetaScreen _current;
        private bool _disposed;

        private MetaLobbyBinder(VisualElement root, AccountPanelController panel, AccountSession session, bool refreshOnOpen)
        {
            _root = root;
            _panel = panel;
            _session = session;
            _refreshOnOpen = refreshOnOpen;
            Actions = new MetaActions(session);
            MetaUi.ApplyStyle(root);

            VisualElement slot = panel.ExtraSlot;
            _card = new CallingCardElement(CardSize.Medium) { name = "meta-lobby-card" };
            _card.style.width = Length.Percent(100);
            _card.style.marginTop = 10;
            slot.Add(_card);

            _armory = MetaUi.B(MetaText.T("meta.gacha.title"), () => OpenGacha(), "ac-btn", "primary");
            _armory.name = "meta-open-gacha";
            slot.Add(_armory);
            VisualElement row = MetaUi.V("mt-row");
            _gunsmith = MetaUi.B(MetaText.T("meta.gs.title"), () => OpenGunsmith(), "ac-btn");
            _gunsmith.name = "meta-open-gunsmith";
            _gunsmith.style.flexGrow = 1;
            _gunsmith.style.flexBasis = 0;
            _gunsmith.style.marginRight = 8;
            _record = MetaUi.B(MetaText.T("meta.account.record"), () => OpenRecord(), "ac-btn");
            _record.name = "meta-open-record";
            _record.style.flexGrow = 1;
            _record.style.flexBasis = 0;
            row.Add(_gunsmith);
            row.Add(_record);
            slot.Add(row);

            _roomArmory = BuildRoomArmory(root);

            _panelAvatar = root.Q<Label>("account-avatar");
            _panelEmblem = SwapInEmblem(_panelAvatar, 52f);
            _chipAvatar = root.Q<Label>("lobby-account-avatar");
            _chipEmblem = SwapInEmblem(_chipAvatar, 28f);

            session.Changed += OnSessionChanged;
            Refresh();
        }

        public MetaActions Actions { get; }
        public CallingCardElement Card => _card;
        public Button ArmoryButton => _armory;
        public Button GunsmithButton => _gunsmith;
        public Button RecordButton => _record;

        /// <summary>Nút "Kho Quân Nhu (Gunsmith)" trong phòng chờ (null nếu sảnh không có cột người chơi).</summary>
        public Button RoomArmoryButton => _roomArmory;
        public EmblemElement PanelEmblem => _panelEmblem;
        public EmblemElement ChipEmblem => _chipEmblem;
        public GachaScreen Gacha { get; private set; }
        public ServiceRecordScreen Record { get; private set; }
        public IMetaScreen GunsmithScreen { get; private set; }

        /// <summary>Màn meta đang mở (null nếu không có).</summary>
        public IMetaScreen Current => _current != null && _current.IsOpen ? _current : null;

        /// <summary>
        /// Gắn vào sảnh sau khi AccountLobbyBinder đã dựng bảng tài khoản. lobbyRoot là gốc cây UI của sảnh (chứa "account-avatar" và
        /// "lobby-account-avatar"); các màn toàn màn hình thêm vào gốc đó.
        /// </summary>
        public static MetaLobbyBinder Attach(VisualElement lobbyRoot, AccountPanelController panel, AccountSession session, bool refreshOnOpen = true)
        {
            if (lobbyRoot == null || panel == null || session == null) return null;
            if (panel.ExtraSlot == null) return null;
            return new MetaLobbyBinder(lobbyRoot, panel, session, refreshOnOpen);
        }

        /// <summary>
        /// Nút mở Gunsmith ngay trong phòng chờ, dưới danh sách người chơi (bản web: nút cc-armory trong CommandCenter, ngay dưới chọn lớp lính).
        /// Dựng bằng mã để khỏi sửa Lobby.uxml.
        /// </summary>
        private Button BuildRoomArmory(VisualElement root)
        {
            VisualElement column = root.Q<VisualElement>("player-list")?.parent;
            if (column == null) return null;
            var b = new Button { name = "meta-room-armory" };
            b.AddToClassList("lb-btn");
            b.clicked += OpenGunsmith;
            b.style.height = StyleKeyword.Auto;
            b.style.minHeight = 44;
            b.style.marginTop = 12;
            b.style.paddingTop = b.style.paddingBottom = 6;
            b.style.flexDirection = FlexDirection.Column;
            b.style.alignItems = Align.FlexStart;
            b.style.justifyContent = Justify.Center;
            Label title = MetaUi.L(InMatchText.T("lobby.armory.title"));
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = 14;
            Label sub = MetaUi.L(InMatchText.T("lobby.armory.sub"));
            sub.style.fontSize = 11;
            sub.style.opacity = 0.7f;
            sub.style.whiteSpace = WhiteSpace.Normal;
            b.Add(title);
            b.Add(sub);
            column.Add(b);
            return b;
        }

        private static EmblemElement SwapInEmblem(Label avatar, float size)
        {
            if (avatar == null || avatar.parent == null) return null;
            var emblem = new EmblemElement("", size);
            emblem.style.marginRight = avatar.resolvedStyle.marginRight > 0 ? avatar.resolvedStyle.marginRight : (size > 40f ? 14f : 9f);
            avatar.parent.Insert(avatar.parent.IndexOf(avatar), emblem);
            return emblem;
        }

        private void OnSessionChanged()
        {
            if (!_disposed) Refresh();
        }

        /// <summary>Cập nhật thẻ tên, huy hiệu ở ảnh đại diện và nút Gunsmith theo hồ sơ hiện tại.</summary>
        public void Refresh()
        {
            ProfileResponse p = Actions.Profile;
            MetaUi.Show(_gunsmith, MetaScreens.GunsmithFactory != null);
            if (_roomArmory != null) MetaUi.Show(_roomArmory, MetaScreens.GunsmithFactory != null);
            string emblemId = p?.progress?.emblem ?? "";
            bool hasEmblem = p != null && Emblems.ById.ContainsKey(emblemId);
            if (_panelEmblem != null)
            {
                _panelEmblem.SetEmblem(hasEmblem ? emblemId : "");
                if (_panelAvatar != null) MetaUi.Show(_panelAvatar, !hasEmblem);
            }

            if (_chipEmblem != null)
            {
                _chipEmblem.SetEmblem(hasEmblem ? emblemId : "");
                if (_chipAvatar != null) MetaUi.Show(_chipAvatar, !hasEmblem);
            }

            if (p == null) return;
            ProgressDto pr = p.progress ?? new ProgressDto();
            int rank = MetaActions.RankOf(pr);
            RankDef def = Ranks.RankDefOf(rank);
            _card.Set(pr.card, pr.emblem, p.user.username, rank, null, MetaText.RankName(def) + "  ·  " + MetaText.T("meta.record.xpTotal", MetaUi.Num(pr.xp)));
        }

        public void OpenGacha() => OpenScreen(Gacha ??= Track(new GachaScreen(_root, Actions, _refreshOnOpen)));

        public void OpenRecord() => OpenScreen(Record ??= Track(new ServiceRecordScreen(_root, Actions, _refreshOnOpen)));

        public void OpenGunsmith()
        {
            if (GunsmithScreen == null)
            {
                if (MetaScreens.GunsmithFactory == null) return;
                GunsmithScreen = Track(MetaScreens.GunsmithFactory(_root, Actions));
                if (GunsmithScreen == null) return;
            }

            OpenScreen(GunsmithScreen);
        }

        private T Track<T>(T screen) where T : IMetaScreen
        {
            if (screen != null) screen.Closed += OnScreenClosed;
            return screen;
        }

        private void OpenScreen(IMetaScreen screen)
        {
            if (_disposed || screen == null) return;
            _panel.Close();
            _current = screen;
            screen.Open();
        }

        private void OnScreenClosed()
        {
            if (_disposed) return;
            _current = null;
            // Về bảng tài khoản như trước khi mở màn.
            if (_session.Status == AccountStatus.User) _panel.Open();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _session.Changed -= OnSessionChanged;
            Gacha?.Dispose();
            Record?.Dispose();
            GunsmithScreen?.Dispose();
        }
    }
}
