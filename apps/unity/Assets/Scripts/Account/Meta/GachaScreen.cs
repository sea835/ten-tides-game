// Màn Kho súng · Gacha: quay skin (1 hoặc 10 lượt, có bảo hiểm), lật thẻ theo độ hiếm, kho skin theo từng khẩu và lắp/tháo skin.
// TS: apps/client/src/gacha/GachaScreen.tsx dòng 1–334
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TenTides.Account.UiSound;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public enum GachaTab
    {
        Roll,
        Inventory,
    }

    public sealed class GachaScreen : IMetaScreen
    {
        private readonly MetaActions _actions;
        private readonly VisualElement _overlay;
        private readonly VisualElement _body;
        private readonly Button _tabRoll;
        private readonly Button _tabInv;
        private readonly Label _coins;
        private readonly Label _error;
        private readonly bool _refreshOnOpen;
        private IVisualElementScheduledItem _ticker;
        private IVisualElementScheduledItem _float;
        private double _lastTick;
        private readonly List<VisualElement> _bannerGuns = new List<VisualElement>();
        private GachaReveal _reveal;
        private GachaTab _tab = GachaTab.Roll;
        private string _weapon = SkinWeaponIds.List[4];
        private bool _busy;
        private bool _disposed;

        public GachaScreen(VisualElement host, MetaActions actions, bool refreshOnOpen = true)
        {
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _refreshOnOpen = refreshOnOpen;
            _overlay = MetaUi.V("mt-overlay");
            _overlay.name = "meta-gacha";
            MetaUi.ApplyStyle(_overlay);
            _overlay.focusable = true;
            VisualElement shell = MetaUi.V("mt-shell", "tt-frame", "tt-accent");
            _overlay.Add(shell);

            VisualElement top = MetaUi.V("mt-top");
            top.Add(MetaUi.L(MetaText.T("meta.gacha.title"), "mt-h2"));
            VisualElement tabs = MetaUi.V("mt-tabs");
            _tabRoll = MetaUi.B(MetaText.T("meta.gacha.tabRoll"), () => SelectTab(GachaTab.Roll), "mt-tab");
            _tabRoll.name = "gacha-tab-roll";
            _tabInv = MetaUi.B(MetaText.T("meta.gacha.tabInventory"), () => SelectTab(GachaTab.Inventory), "mt-tab");
            _tabInv.name = "gacha-tab-inv";
            tabs.Add(_tabRoll);
            tabs.Add(_tabInv);
            top.Add(tabs);
            VisualElement grow = MetaUi.V("mt-grow");
            top.Add(grow);
            _coins = MetaUi.L("", "mt-coin");
            _coins.name = "gacha-coins";
            _coins.tooltip = MetaText.T("meta.common.coins");
            top.Add(_coins);
            Button close = MetaUi.B("×", Close, "mt-close");
            close.name = "gacha-close";
            close.tooltip = MetaText.T("common.action.close");
            top.Add(close);
            shell.Add(top);

            _body = MetaUi.V();
            _body.name = "gacha-body";
            _body.style.flexGrow = 1;
            _body.style.flexShrink = 1;
            shell.Add(_body);
            _error = MetaUi.L("", "mt-error");
            _error.name = "gacha-error";
            shell.Add(_error);
            shell.Add(MetaUi.CloseHintBar());

            _overlay.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape && _reveal == null)
                {
                    Close();
                    e.StopPropagation();
                }
            });
            host.Add(_overlay);
            _actions.Session.Changed += OnSessionChanged;
        }

        public VisualElement Overlay => _overlay;
        public bool IsOpen => _overlay.ClassListContains("open");
        public GachaTab Tab => _tab;
        public string SelectedWeapon => _weapon;
        public GachaReveal Reveal => _reveal;
        public bool IsBusy => _busy;
        public string ErrorText => _error.text;
        public MetaActions Actions => _actions;

        public event Action Closed;

        public void Open()
        {
            _overlay.AddToClassList("open");
            SetError("");
            Render();
            _overlay.Focus();
            _lastTick = Time.realtimeSinceStartupAsDouble;
            _ticker ??= _overlay.schedule.Execute(OnTick).Every(16);
            _ticker.Resume();
            _float ??= _overlay.schedule.Execute(FloatBannerGuns).Every(33);
            _float.Resume();
            // Nạp lại hồ sơ khi mở (xu, kho skin), như bản web.
            if (_refreshOnOpen && _actions.Profile != null) _ = _actions.Session.RefreshProfileAsync();
        }

        public void Close()
        {
            if (!IsOpen) return;
            DropReveal();
            _overlay.RemoveFromClassList("open");
            _ticker?.Pause();
            _float?.Pause();
            Closed?.Invoke();
        }

        public void SelectTab(GachaTab tab)
        {
            _tab = tab;
            SetError("");
            Render();
        }

        public void SelectWeapon(string weaponId)
        {
            _weapon = weaponId;
            Render();
        }

        private void OnSessionChanged()
        {
            if (IsOpen && !_disposed) Render();
        }

        private void SetError(string text)
        {
            _error.text = text ?? "";
            MetaUi.Show(_error, !string.IsNullOrEmpty(text));
        }

        // ------------------------------------------------------------------ vẽ

        public void Render()
        {
            ProfileResponse p = _actions.Profile;
            _tabRoll.EnableInClassList("on", _tab == GachaTab.Roll);
            _tabInv.EnableInClassList("on", _tab == GachaTab.Inventory);
            MetaUi.Clear(_body);
            _bannerGuns.Clear();
            if (p == null)
            {
                _coins.text = "";
                MetaUi.Show(_coins, false);
                _body.Add(MetaUi.L(MetaText.T("meta.gacha.needLogin"), "mt-empty"));
                return;
            }

            MetaUi.Show(_coins, true);
            _coins.text = MetaUi.Num(p.user.coins);
            if (_tab == GachaTab.Roll) BuildRollTab(p);
            else BuildInventoryTab(p);
        }

        private void BuildRollTab(ProfileResponse p)
        {
            VisualElement banner = MetaUi.V("mt-banner", "tt-frame");
            banner.name = "gacha-banner";
            VisualElement art = MetaUi.V("mt-banner-art");
            // Vài skin Huyền thoại đẹp nhất làm ảnh bìa banner.
            List<SkinDef> featured = Skins.ByRarity[SkinRarity.Legendary].Take(4).ToList();
            for (int i = 0; i < featured.Count; i++)
            {
                Image gun = MetaUi.SkinImage(featured[i].Id, "mt-banner-gun");
                gun.style.left = 6 + i * 36;
                gun.style.top = 8 + i * 58;
                gun.style.rotate = new Rotate(Angle.Degrees(-14 + i * 6));
                art.Add(gun);
                _bannerGuns.Add(gun);
            }

            banner.Add(art);

            VisualElement text = MetaUi.V("mt-banner-text");
            text.Add(MetaUi.L(MetaText.T("meta.gacha.bannerKicker").ToUpperInvariant(), "mt-kicker"));
            text.Add(MetaUi.L(MetaText.T("meta.gacha.bannerTitle"), "mt-banner-title"));
            text.Add(MetaUi.L(MetaText.T("meta.gacha.bannerText", Skins.List.Length, p.skins.Count, Gacha.EpicPity, Gacha.LegendaryPity), "mt-banner-p"));
            VisualElement rates = MetaUi.V("mt-rates");
            rates.name = "gacha-rates";
            for (int i = SkinRarities.List.Length - 1; i >= 0; i--)
            {
                SkinRarity r = SkinRarities.List[i];
                Color c = MetaColor.OfRarity(r);
                VisualElement rate = MetaUi.V("mt-rate");
                rate.style.borderTopColor = rate.style.borderBottomColor = rate.style.borderLeftColor = rate.style.borderRightColor = new Color(c.r, c.g, c.b, 0.45f);
                VisualElement dot = MetaUi.V("mt-rate-dot");
                dot.style.backgroundColor = c;
                rate.Add(dot);
                rate.Add(MetaUi.L(MetaText.RarityName(r), "mt-rate-name"));
                Label pct = MetaUi.L(Rarity.Value[r].Weight.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%", "mt-rate-pct");
                pct.style.color = c;
                rate.Add(pct);
                rates.Add(rate);
            }

            text.Add(rates);
            banner.Add(text);
            _body.Add(banner);

            VisualElement pity = MetaUi.V("mt-pity");
            pity.name = "gacha-pity";
            pity.Add(PityBar("gacha-pity-epic", MetaText.T("meta.gacha.pityEpic"), p.pity.sinceEpic, Gacha.EpicPity, SkinRarity.Epic));
            pity.Add(PityBar("gacha-pity-legend", MetaText.T("meta.rarity.legendary"), p.pity.sinceLegendary, Gacha.LegendaryPity, SkinRarity.Legendary));
            TacticalUi.MarkLast(pity);
            _body.Add(pity);

            VisualElement buttons = MetaUi.V("mt-roll-buttons");
            Button one = RollButton("gacha-roll-1", MetaText.T("meta.gacha.roll1"), Gacha.Cost1, 1, false);
            Button ten = RollButton("gacha-roll-10", MetaText.T("meta.gacha.roll10"), Gacha.Cost10, 10, true);
            one.SetEnabled(!_busy && p.user.coins >= Gacha.Cost1);
            ten.SetEnabled(!_busy && p.user.coins >= Gacha.Cost10);
            buttons.Add(one);
            buttons.Add(ten);
            TacticalUi.MarkLast(buttons);
            _body.Add(buttons);
            if (p.user.coins < Gacha.Cost1)
            {
                Label hint = MetaUi.L(MetaText.T("meta.gacha.noCoins"), "mt-hint");
                hint.name = "gacha-hint";
                _body.Add(hint);
            }
        }

        private Button RollButton(string name, string label, int cost, int count, bool primary)
        {
            Button b = MetaUi.B(label + "   ·   " + cost, () => _ = RollAsync(count), "mt-btn", "big");
            if (primary) b.AddToClassList("primary");
            b.name = name;
            return b;
        }

        private static VisualElement PityBar(string name, string label, int value, int max, SkinRarity rarity)
        {
            int left = Math.Max(1, max - value);
            Color c = MetaColor.OfRarity(rarity);
            VisualElement bar = MetaUi.V("mt-pity-bar");
            bar.name = name;
            VisualElement head = MetaUi.V("mt-pity-label");
            Label n = MetaUi.L(label, "mt-pity-name");
            n.style.color = c;
            head.Add(n);
            Label l = MetaUi.L(MetaText.T("meta.gacha.pityLeft", left), "mt-pity-left");
            l.name = name + "-left";
            head.Add(l);
            bar.Add(head);
            VisualElement track = MetaUi.V("mt-pity-track");
            VisualElement fill = MetaUi.V("mt-pity-fill");
            fill.name = name + "-fill";
            fill.style.backgroundColor = c;
            fill.style.width = Length.Percent(Mathf.Min(100f, value / (float)max * 100f));
            track.Add(fill);
            bar.Add(track);
            return bar;
        }

        private void BuildInventoryTab(ProfileResponse p)
        {
            VisualElement inv = MetaUi.V("mt-inv");
            inv.name = "gacha-inv";

            ScrollView weaponScroll = new ScrollView(ScrollViewMode.Vertical);
            weaponScroll.AddToClassList("mt-weapons");
            weaponScroll.name = "gacha-weapons";
            foreach (string w in SkinWeaponIds.List)
            {
                Button b = MetaUi.B("", () => SelectWeapon(w), "mt-weapon");
                b.name = "gacha-weapon-" + w;
                b.EnableInClassList("on", w == _weapon);
                b.Add(MetaUi.SkinImageForWeapon(MetaActions.EquippedOf(p, w), w, "mt-weapon-swatch"));
                b.Add(MetaUi.L(MetaWeapons.Name(w), "mt-weapon-name"));
                weaponScroll.Add(b);
            }

            inv.Add(weaponScroll);

            VisualElement wrap = MetaUi.V("mt-grid-wrap");
            List<SkinDef> fitting = FittingSkins(p, _weapon);
            int ownedFitting = fitting.Count(s => MetaActions.CountOf(p, s.Id) > 0);
            VisualElement head = MetaUi.V("mt-grid-head");
            head.Add(MetaUi.L(MetaWeapons.Name(_weapon), "mt-grid-title"));
            head.Add(MetaUi.L(MetaText.T("meta.inv.owned", ownedFitting, fitting.Count), "mt-sub"));
            wrap.Add(head);

            ScrollView scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            VisualElement grid = MetaUi.V("mt-grid");
            grid.name = "gacha-grid";
            string current = MetaActions.EquippedOf(p, _weapon);
            grid.Add(DefaultTile(current == ""));
            foreach (SkinDef s in fitting) grid.Add(SkinTile(s, MetaActions.CountOf(p, s.Id), current == s.Id));
            scroll.Add(grid);
            wrap.Add(scroll);
            inv.Add(wrap);
            _body.Add(inv);
        }

        /// <summary>Skin hợp khẩu: đã có lên trước, hiếm lên trước, skin riêng của khẩu lên trước (sắp ổn định).</summary>
        public static List<SkinDef> FittingSkins(ProfileResponse p, string weaponId)
        {
            return Skins.List.Where(s => Skins.SkinFitsWeapon(s.Id, weaponId))
                .OrderByDescending(s => MetaActions.CountOf(p, s.Id) > 0 ? 1 : 0)
                .ThenByDescending(s => Rarity.Rank(s.Rarity))
                .ThenByDescending(s => s.Weapon != null ? 1 : 0)
                .ToList();
        }

        private Button DefaultTile(bool equipped)
        {
            Button t = MetaUi.B("", () => _ = EquipAsync(""), "mt-tile", "ui-clack");
            t.name = "gacha-tile-default";
            t.EnableInClassList("equipped", equipped);
            t.style.borderTopColor = t.style.borderBottomColor = t.style.borderLeftColor = t.style.borderRightColor = new Color(1f, 0.93f, 0.8f, 0.2f);
            t.Add(MetaUi.SkinImageForWeapon("", _weapon, "mt-tile-swatch"));
            t.Add(MetaUi.L(MetaText.T("common.label.default"), "mt-tile-name"));
            if (equipped) t.Add(MetaUi.L(MetaText.T("meta.inv.inUse"), "mt-tile-state"));
            t.SetEnabled(!_busy && !equipped);
            return t;
        }

        private Button SkinTile(SkinDef skin, int count, bool equipped)
        {
            bool owned = count > 0;
            Button t = MetaUi.B("", () => _ = EquipAsync(skin.Id), "mt-tile", "ui-clack");
            t.name = "gacha-tile-" + skin.Id;
            t.AddToClassList(MetaColor.RarityClass(skin.Rarity));
            t.EnableInClassList("locked", !owned);
            t.EnableInClassList("equipped", equipped);
            MetaUi.TintRarity(t, skin.Rarity);
            if (equipped) t.style.borderTopColor = t.style.borderBottomColor = t.style.borderLeftColor = t.style.borderRightColor = new Color(1f, 0.82f, 0.48f, 1f);
            t.tooltip = owned ? MetaText.T("meta.inv.equipTip") : MetaText.T("meta.inv.notOwned");
            t.Add(MetaUi.SkinImageForWeapon(skin.Id, _weapon, "mt-tile-swatch"));
            t.Add(MetaUi.L(MetaText.SkinName(skin.Id), "mt-tile-name"));
            VisualElement meta = MetaUi.V("mt-tile-meta");
            Label rar = MetaUi.L(MetaText.RarityName(skin.Rarity), "mt-tile-rarity");
            rar.style.color = MetaColor.OfRarity(skin.Rarity);
            meta.Add(rar);
            if (skin.Weapon != null) meta.Add(MetaUi.L(MetaText.T("meta.inv.exclusive"), "mt-chip"));
            if (count > 1) meta.Add(MetaUi.L("x" + count, "mt-chip"));
            t.Add(meta);
            if (equipped) t.Add(MetaUi.L(MetaText.T("meta.inv.inUse"), "mt-tile-state"));
            t.SetEnabled(!_busy && owned && !equipped);
            return t;
        }

        // ------------------------------------------------------------------ hành động

        /// <summary>Quay 1 hoặc 10 lượt rồi mở màn lật thẻ. Lỗi (hết xu, mất mạng) hiện ở dòng lỗi.</summary>
        public async Task RollAsync(int count)
        {
            if (_busy) return;
            _busy = true;
            SetError("");
            Render();
            try
            {
                RollResponse r = await _actions.RollAsync(count);
                StartReveal(r);
            }
            catch (Exception e)
            {
                SetError(AccountMessages.Describe(e));
            }
            finally
            {
                _busy = false;
                if (!_disposed) Render();
            }
        }

        /// <summary>Lắp skin cho khẩu đang chọn (rỗng là mặc định).</summary>
        public async Task EquipAsync(string skinId)
        {
            if (_busy) return;
            _busy = true;
            SetError("");
            Render();
            try
            {
                await _actions.EquipSkinAsync(_weapon, skinId);
            }
            catch (Exception e)
            {
                SetError(AccountMessages.Describe(e));
            }
            finally
            {
                _busy = false;
                if (!_disposed) Render();
            }
        }

        private void StartReveal(RollResponse r)
        {
            DropReveal();
            _reveal = new GachaReveal(_overlay, r, () => _actions.Coins, DropReveal, n => { DropReveal(); _ = RollAsync(n); });
            _lastTick = Time.realtimeSinceStartupAsDouble;
        }

        private void DropReveal()
        {
            if (_reveal == null) return;
            _reveal.Remove();
            _reveal = null;
        }

        private void OnTick()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = (float)Math.Min(0.1, Math.Max(0.0, now - _lastTick));
            _lastTick = now;
            _reveal?.Tick(dt);
        }

        private void FloatBannerGuns()
        {
            if (_bannerGuns.Count == 0) return;
            float t = (float)Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < _bannerGuns.Count; i++) _bannerGuns[i].style.translate = new Translate(0f, Mathf.Sin(t * 1.5f - i) * 6f);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _actions.Session.Changed -= OnSessionChanged;
            _ticker?.Pause();
            _float?.Pause();
            _overlay.RemoveFromHierarchy();
        }
    }
}
