// Hồ sơ quân nhân: bậc thang 30 quân hàm (XP cần, đang ở đâu) và chọn thẻ tên, huy hiệu đã mở khoá, lưu vào tài khoản.
// TS: apps/client/src/progress/ServiceRecord.tsx dòng 40–178
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public enum RecordTab
    {
        Ranks,
        Cards,
    }

    public sealed class ServiceRecordScreen : IMetaScreen
    {
        private static readonly XpKind[] XpKinds =
        {
            XpKind.Kill, XpKind.Headshot, XpKind.Capture, XpKind.Resupply, XpKind.Repair, XpKind.Revive, XpKind.ShipDamage, XpKind.Sink,
        };

        private readonly MetaActions _actions;
        private readonly VisualElement _overlay;
        private readonly VisualElement _cardHost;
        private readonly CallingCardElement _card;
        private readonly VisualElement _body;
        private readonly Button _tabRanks;
        private readonly Button _tabCards;
        private readonly Label _error;
        private readonly bool _refreshOnOpen;
        private RecordTab _tab = RecordTab.Ranks;
        private string _pickedCard;
        private string _pickedEmblem;
        private bool _saved;
        private bool _busy;
        private bool _disposed;

        public ServiceRecordScreen(VisualElement host, MetaActions actions, bool refreshOnOpen = true)
        {
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _refreshOnOpen = refreshOnOpen;
            _overlay = MetaUi.V("mt-overlay");
            _overlay.name = "meta-record";
            MetaUi.ApplyStyle(_overlay);
            _overlay.focusable = true;
            VisualElement shell = MetaUi.V("mt-shell", "tt-frame", "tt-accent");
            _overlay.Add(shell);

            VisualElement top = MetaUi.V("mt-top");
            top.Add(MetaUi.L(MetaText.T("meta.record.title"), "mt-h2"));
            VisualElement tabs = MetaUi.V("mt-tabs");
            _tabRanks = MetaUi.B(MetaText.T("meta.record.tabRanks"), () => SelectTab(RecordTab.Ranks), "mt-tab");
            _tabRanks.name = "record-tab-ranks";
            _tabCards = MetaUi.B(MetaText.T("meta.record.tabCards"), () => SelectTab(RecordTab.Cards), "mt-tab");
            _tabCards.name = "record-tab-cards";
            tabs.Add(_tabRanks);
            tabs.Add(_tabCards);
            top.Add(tabs);
            top.Add(MetaUi.V("mt-grow"));
            Button close = MetaUi.B("×", Close, "mt-close");
            close.name = "record-close";
            close.tooltip = MetaText.T("common.action.close");
            top.Add(close);
            shell.Add(top);

            _cardHost = MetaUi.V();
            _cardHost.style.flexShrink = 0;
            _card = new CallingCardElement(CardSize.Large) { name = "record-card" };
            _cardHost.Add(_card);
            shell.Add(_cardHost);

            _body = MetaUi.V("mt-record-body");
            _body.name = "record-body";
            _body.style.flexShrink = 1;
            shell.Add(_body);
            _error = MetaUi.L("", "mt-error");
            _error.name = "record-error";
            shell.Add(_error);
            shell.Add(MetaUi.CloseHintBar());

            _overlay.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    Close();
                    e.StopPropagation();
                }
            });
            host.Add(_overlay);
            _actions.Session.Changed += OnSessionChanged;
            Loc.Changed += OnSessionChanged; // đổi ngôn ngữ lúc đang mở: dựng lại với chữ của ngôn ngữ mới
        }

        public VisualElement Overlay => _overlay;
        public bool IsOpen => _overlay.ClassListContains("open");
        public RecordTab Tab => _tab;
        public bool IsBusy => _busy;
        public string ErrorText => _error.text;
        public CallingCardElement Card => _card;

        /// <summary>Thẻ đang chọn (chưa lưu) hoặc thẻ đã lắp.</summary>
        public string PickedCard => _pickedCard ?? _actions.Profile?.progress.card ?? "";

        public string PickedEmblem => _pickedEmblem ?? _actions.Profile?.progress.emblem ?? "";

        public bool Dirty
        {
            get
            {
                ProgressDto pr = _actions.Profile?.progress;
                return pr != null && (PickedCard != (pr.card ?? "") || PickedEmblem != (pr.emblem ?? ""));
            }
        }

        public event Action Closed;

        public void Open()
        {
            _overlay.AddToClassList("open");
            _error.text = "";
            _saved = false;
            Render();
            _overlay.Focus();
            if (_refreshOnOpen && _actions.Profile != null) _ = _actions.Session.RefreshProfileAsync();
        }

        public void Close()
        {
            if (!IsOpen) return;
            _overlay.RemoveFromClassList("open");
            Closed?.Invoke();
        }

        public void SelectTab(RecordTab tab)
        {
            _tab = tab;
            Render();
        }

        /// <summary>Chọn thẻ (thẻ chưa mở khoá bị bỏ qua, như nút bị vô hiệu bên web).</summary>
        public void PickCard(string cardId)
        {
            ProfileResponse p = _actions.Profile;
            if (p == null || !Unlock.CanUseCard(cardId, MetaActions.RankOf(p.progress), MetaActions.OwnedIds(p))) return;
            _pickedCard = cardId ?? "";
            _saved = false;
            Render();
        }

        /// <summary>Chọn huy hiệu (rỗng là bỏ; huy hiệu chưa mở khoá bị bỏ qua).</summary>
        public void PickEmblem(string emblemId)
        {
            ProfileResponse p = _actions.Profile;
            if (p == null || !Unlock.CanUseEmblem(emblemId, MetaActions.RankOf(p.progress), MetaActions.OwnedIds(p))) return;
            _pickedEmblem = emblemId ?? "";
            _saved = false;
            Render();
        }

        private void OnSessionChanged()
        {
            if (IsOpen && !_disposed) Render();
        }

        public void Render()
        {
            ProfileResponse p = _actions.Profile;
            _tabRanks.EnableInClassList("on", _tab == RecordTab.Ranks);
            _tabCards.EnableInClassList("on", _tab == RecordTab.Cards);
            MetaUi.Clear(_body);
            if (p == null)
            {
                MetaUi.Show(_cardHost, false);
                _body.Add(MetaUi.L(MetaText.T("meta.record.needLogin"), "mt-empty"));
                return;
            }

            MetaUi.Show(_cardHost, true);
            ProgressDto pr = p.progress ?? new ProgressDto();
            int rank = MetaActions.RankOf(pr);
            _card.Set(PickedCard, PickedEmblem, p.user.username, rank, MetaText.T("meta.record.yourCard").ToUpperInvariant(), MetaText.T("meta.record.xpTotal", MetaUi.Num(pr.xp)));
            if (_tab == RecordTab.Ranks) BuildRanks(pr);
            else BuildCards(p, rank);
        }

        private void BuildRanks(ProgressDto pr)
        {
            var line = new RankLineElement(34f) { name = "record-rankline" };
            line.Set(pr.xp);
            _body.Add(line);

            VisualElement rules = MetaUi.V("mt-xp-rules");
            foreach (XpKind k in XpKinds)
            {
                VisualElement rule = MetaUi.V("mt-xp-rule");
                rule.Add(MetaUi.L(MetaText.XpLabel(k)));
                rule.Add(MetaUi.L(MetaText.T("meta.record.xpEach", Xp.Of(k)), "mt-xp-rule-amount"));
                rules.Add(rule);
            }

            _body.Add(rules);

            int current = MetaActions.RankOf(pr);
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "record-ladder" };
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            scroll.style.minHeight = 120;
            foreach (RankDef r in Ranks.List)
            {
                VisualElement row = MetaUi.V("mt-ladder-row");
                row.EnableInClassList("current", r.Rank == current);
                row.EnableInClassList("done", r.Rank < current);
                row.Add(new RankBadgeElement(r.Rank, 30f));
                row.Add(MetaUi.L(MetaText.RankName(r), "mt-ladder-name"));
                // Tên bản kia của quân hàm: en thì không hiện lại tên tiếng Việt.
                row.Add(MetaUi.L(Language() == "en" ? "" : r.En, "mt-ladder-en"));
                row.Add(MetaUi.L(MetaText.T("meta.record.xpTotal", MetaUi.Num(r.Xp)), "mt-ladder-xp"));
                scroll.Add(row);
            }

            _body.Add(scroll);
        }

        private static string Language() => MetaText.Language;

        private void BuildCards(ProfileResponse p, int rank)
        {
            var owned = MetaActions.OwnedIds(p);
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "record-cards-scroll" };
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1;
            scroll.style.minHeight = 120;

            scroll.Add(MetaUi.L(MetaText.T("meta.record.cards"), "mt-cards-h3"));
            VisualElement grid = MetaUi.V("mt-card-grid");
            grid.name = "record-card-grid";
            string pickedCard = PickedCard;
            foreach (CallingCardDef c in CallingCards.List)
            {
                bool open = Unlock.IsUnlocked(c.Unlock, rank, owned);
                bool on = pickedCard == c.Id || (string.IsNullOrEmpty(pickedCard) && c == CallingCards.List[0]);
                Button tile = MetaUi.B("", () => PickCard(c.Id), "mt-card-tile");
                tile.name = "record-card-" + c.Id;
                tile.EnableInClassList("on", on);
                tile.EnableInClassList("locked", !open);
                tile.tooltip = MetaText.UnlockText(c.Unlock);
                var art = MetaUi.V("mt-card-tile-art");
                art.style.backgroundImage = new StyleBackground(Background.FromTexture2D(CardArt.Get(c)));
                art.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
                art.pickingMode = PickingMode.Ignore;
                tile.Add(art);
                tile.Add(MetaUi.L(MetaText.CardName(c), "mt-card-tile-name"));
                tile.Add(MetaUi.L(open ? (on ? MetaText.T("meta.record.selected") : MetaText.T("meta.record.unlocked")) : MetaText.UnlockText(c.Unlock), "mt-card-tile-rule"));
                tile.SetEnabled(open);
                grid.Add(tile);
            }

            scroll.Add(grid);

            scroll.Add(MetaUi.L(MetaText.T("meta.record.emblems"), "mt-cards-h3"));
            VisualElement eg = MetaUi.V("mt-emblem-grid");
            eg.name = "record-emblem-grid";
            string pickedEmblem = PickedEmblem;
            Button none = MetaUi.B("", () => PickEmblem(""), "mt-emblem-tile");
            none.name = "record-emblem-none";
            none.EnableInClassList("on", pickedEmblem == "");
            none.Add(MetaUi.L("—", "mt-emblem-none"));
            none.Add(MetaUi.L(MetaText.T("meta.common.no"), "mt-emblem-name"));
            eg.Add(none);
            foreach (EmblemDef e in Emblems.List)
            {
                bool open = Unlock.IsUnlocked(e.Unlock, rank, owned);
                Button tile = MetaUi.B("", () => PickEmblem(e.Id), "mt-emblem-tile");
                tile.name = "record-emblem-" + e.Id;
                tile.EnableInClassList("on", pickedEmblem == e.Id);
                tile.EnableInClassList("locked", !open);
                tile.tooltip = MetaText.UnlockText(e.Unlock);
                tile.Add(new EmblemElement(e.Id, 52f));
                tile.Add(MetaUi.L(MetaText.EmblemName(e), "mt-emblem-name"));
                if (!open) tile.Add(MetaUi.L(MetaText.UnlockText(e.Unlock), "mt-emblem-rule"));
                tile.SetEnabled(open);
                eg.Add(tile);
            }

            scroll.Add(eg);
            _body.Add(scroll);

            VisualElement actions = MetaUi.V("mt-cards-actions");
            if (_saved && !Dirty)
            {
                Label note = MetaUi.L(MetaText.T("meta.record.saved"), "mt-note-ok");
                note.name = "record-saved";
                actions.Add(note);
            }

            Button save = MetaUi.B(MetaText.T("meta.record.save"), () => _ = SaveAsync(), "mt-btn", "primary");
            save.name = "record-save";
            save.SetEnabled(Dirty && !_busy);
            actions.Add(save);
            _body.Add(actions);
        }

        /// <summary>Lưu thẻ tên và huy hiệu đang chọn.</summary>
        public async Task SaveAsync()
        {
            if (_busy || !Dirty) return;
            _busy = true;
            _error.text = "";
            MetaUi.Show(_error, false);
            try
            {
                await _actions.EquipCardAsync(PickedCard, PickedEmblem);
                _pickedCard = null;
                _pickedEmblem = null;
                _saved = true;
            }
            catch (Exception e)
            {
                _error.text = AccountMessages.Describe(e);
                MetaUi.Show(_error, true);
            }
            finally
            {
                _busy = false;
                if (!_disposed) Render();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _actions.Session.Changed -= OnSessionChanged;
            Loc.Changed -= OnSessionChanged;
            _overlay.RemoveFromHierarchy();
        }
    }
}
