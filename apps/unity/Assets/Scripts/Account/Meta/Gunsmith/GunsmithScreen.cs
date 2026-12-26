// Gunsmith ở sảnh: xoay mô hình súng 360° (kéo chuột, cuộn để phóng to), lắp phụ kiện từng ô (đầu nòng, tay cầm, băng đạn, báng, kính ngắm)
// và chọn skin đã có theo từng khẩu. Lưu bộ lắp ráp theo khẩu vào tài khoản; skin chọn ở đây là skin ưa thích của khẩu đó.
// Khách xem thử được nhưng không lưu. Số liệu súng sau khi lắp so với súng trơn (băng đạn, thay đạn, giật, giảm thanh).
// TS: apps/client/src/gunsmith/GunsmithScreen.tsx dòng 95–260
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using TenTides.Core.Weapons;
using TenTides.Localization;
using TenTides.Weapons;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta.Gunsmith
{
    public sealed class GunsmithScreen : IMetaScreen
    {
        /// <summary>Bản nháp một khẩu (chưa lưu).</summary>
        public sealed class Draft
        {
            public GunsmithLoadout Loadout = new GunsmithLoadout();
            public string Skin = "";
        }

        /// <summary>Một dòng số liệu: tên, giá trị, có lợi hơn súng trơn không.</summary>
        public sealed class StatRow
        {
            public string Key, Value;
            public bool Good;
        }

        private readonly MetaActions _actions;
        private readonly VisualElement _overlay;
        private readonly VisualElement _weaponList;
        private readonly Image _view;
        private readonly Label _stageName;
        private readonly Label _stageClass;
        private readonly Label _noModel;
        private readonly VisualElement _statsHost;
        private readonly VisualElement _parts;
        private readonly Label _note;
        private readonly Dictionary<string, Draft> _drafts = new Dictionary<string, Draft>();
        private readonly bool _refreshOnOpen;
        private GunPreview3D _preview;
        private IVisualElementScheduledItem _ticker;
        private double _lastTick;
        private string _weapon = SkinWeaponIds.List[4];
        private bool _dragging;
        private double _idleSince;
        private bool _busy;
        private bool _noteOk;
        private bool _disposed;

        public GunsmithScreen(VisualElement host, MetaActions actions, bool refreshOnOpen = true)
        {
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _refreshOnOpen = refreshOnOpen;
            _overlay = MetaUi.V("mt-overlay");
            _overlay.name = "meta-gunsmith";
            MetaUi.ApplyStyle(_overlay);
            _overlay.focusable = true;
            VisualElement shell = MetaUi.V("mt-shell", "tt-frame", "tt-accent");
            _overlay.Add(shell);

            VisualElement top = MetaUi.V("mt-top");
            top.Add(MetaUi.L(MetaText.T("meta.gs.title"), "mt-h2"));
            top.Add(MetaUi.L(MetaText.T("meta.gs.hint"), "mt-sub"));
            top.Add(MetaUi.V("mt-grow"));
            Button close = MetaUi.B("×", Close, "mt-close");
            close.name = "gunsmith-close";
            close.tooltip = MetaText.T("common.action.close");
            top.Add(close);
            shell.Add(top);

            VisualElement body = MetaUi.V("mt-gs-body");
            shell.Add(body);

            var weaponScroll = new ScrollView(ScrollViewMode.Vertical);
            weaponScroll.AddToClassList("mt-weapons");
            weaponScroll.name = "gunsmith-weapons";
            _weaponList = weaponScroll;
            body.Add(weaponScroll);

            VisualElement stage = MetaUi.V("mt-gs-stage");
            stage.name = "gunsmith-stage";
            _view = new Image { scaleMode = ScaleMode.ScaleAndCrop, name = "gunsmith-view" };
            _view.AddToClassList("mt-gs-view");
            _view.style.position = Position.Absolute;
            _view.style.left = 0;
            _view.style.right = 0;
            _view.style.top = 0;
            _view.style.bottom = 0;
            stage.Add(_view);
            _noModel = MetaUi.L(MetaText.T("meta.gs.noModel"), "mt-gs-nomodel");
            _noModel.name = "gunsmith-nomodel";
            stage.Add(_noModel);
            VisualElement title = MetaUi.V("mt-gs-title");
            title.pickingMode = PickingMode.Ignore;
            _stageName = MetaUi.L("", "mt-gs-title-name");
            _stageClass = MetaUi.L("", "mt-gs-title-class");
            title.Add(_stageName);
            title.Add(_stageClass);
            stage.Add(title);
            _statsHost = MetaUi.V("mt-gs-stats");
            _statsHost.name = "gunsmith-stats";
            _statsHost.pickingMode = PickingMode.Ignore;
            stage.Add(_statsHost);
            WirePreviewInput(_view);
            body.Add(stage);

            var partsScroll = new ScrollView(ScrollViewMode.Vertical);
            partsScroll.AddToClassList("mt-gs-parts");
            partsScroll.name = "gunsmith-parts";
            _parts = partsScroll;
            body.Add(partsScroll);
            _note = MetaUi.L("", "mt-hint");
            _note.name = "gunsmith-note";
            shell.Add(_note);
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
        }

        public VisualElement Overlay => _overlay;
        public bool IsOpen => _overlay.ClassListContains("open");
        public string SelectedWeapon => _weapon;
        public bool IsBusy => _busy;
        public GunPreview3D Preview => _preview;
        public string NoteText => _note.text;
        public bool NoteOk => _noteOk;

        public event Action Closed;

        public void Open()
        {
            _overlay.AddToClassList("open");
            _drafts.Clear();
            SetNote("", false);
            EnsurePreview();
            Render();
            _overlay.Focus();
            _lastTick = Time.realtimeSinceStartupAsDouble;
            _ticker ??= _overlay.schedule.Execute(OnTick).Every(16);
            _ticker.Resume();
            if (_refreshOnOpen && _actions.Profile != null) _ = _actions.Session.RefreshProfileAsync();
        }

        public void Close()
        {
            if (!IsOpen) return;
            _overlay.RemoveFromClassList("open");
            _ticker?.Pause();
            DisposePreview();
            Closed?.Invoke();
        }

        private void EnsurePreview()
        {
            if (_preview != null) return;
            WeaponTables tables = GunsmithBootstrap.Tables;
            if (tables == null) return;
            try
            {
                _preview = new GunPreview3D(GunsmithBootstrap.Database, tables);
                _view.image = _preview.Texture;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gunsmith] Không dựng được xem trước 3D: " + e.Message);
                DisposePreview();
            }
        }

        private void DisposePreview()
        {
            _view.image = null;
            _preview?.Dispose();
            _preview = null;
        }

        // ------------------------------------------------------------------ xem trước: kéo xoay, cuộn phóng to

        private void WirePreviewInput(VisualElement view)
        {
            view.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                _dragging = true;
                view.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            view.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_dragging || _preview == null) return;
                _preview.Drag(e.deltaPosition.x, e.deltaPosition.y);
                _idleSince = Time.realtimeSinceStartupAsDouble;
            });
            view.RegisterCallback<PointerUpEvent>(e =>
            {
                _dragging = false;
                if (view.HasPointerCapture(e.pointerId)) view.ReleasePointer(e.pointerId);
            });
            view.RegisterCallback<WheelEvent>(e =>
            {
                _preview?.Zoom(e.delta.y > 0 ? 1f : -1f);
                e.StopPropagation();
            });
        }

        private void OnTick()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = (float)Math.Min(0.1, Math.Max(0.0, now - _lastTick));
            _lastTick = now;
            // Tự xoay chậm khi không kéo (dừng 2 giây sau lần kéo cuối).
            _preview?.Tick(dt, !_dragging && now - _idleSince > 2.0);
        }

        // ------------------------------------------------------------------ dữ liệu

        private void OnSessionChanged()
        {
            if (IsOpen && !_disposed) Render();
        }

        public WeaponCatalog Catalog => GunsmithBootstrap.Tables?.Catalog;

        /// <summary>Bản nháp của khẩu (tạo từ hồ sơ đã lưu nếu chưa có).</summary>
        public Draft DraftOf(string weaponId)
        {
            if (_drafts.TryGetValue(weaponId, out Draft d)) return d;
            return SavedDraft(weaponId);
        }

        private Draft SavedDraft(string weaponId)
        {
            ProfileResponse p = _actions.Profile;
            return new Draft { Loadout = MetaActions.LoadoutOf(p, weaponId), Skin = MetaActions.EquippedOf(p, weaponId) };
        }

        public bool IsDirty(string weaponId)
        {
            if (!_drafts.TryGetValue(weaponId, out Draft d)) return false;
            return !Same(d, SavedDraft(weaponId));
        }

        private static bool Same(Draft a, Draft b)
        {
            foreach (string slot in Loadout.Slots)
                if (MetaActions.SlotOf(a.Loadout, slot) != MetaActions.SlotOf(b.Loadout, slot)) return false;
            return a.Skin == b.Skin;
        }

        private Draft Edit()
        {
            if (!_drafts.TryGetValue(_weapon, out Draft d))
            {
                Draft cur = SavedDraft(_weapon);
                d = cur;
                _drafts[_weapon] = d;
            }

            SetNote("", false);
            return d;
        }

        public void SelectWeapon(string weaponId)
        {
            _weapon = weaponId;
            Render();
        }

        /// <summary>Lắp món vào ô (id rỗng là để trống). Món không lắp được lên khẩu này bị bỏ qua.</summary>
        public void SetSlot(string slot, string id)
        {
            WeaponCatalog c = Catalog;
            if (!string.IsNullOrEmpty(id) && (c == null || !Loadout.Options(_weapon, slot, c).Contains(id))) return;
            Draft d = Edit();
            MetaActions.SetSlot(d.Loadout, slot, id ?? "");
            Render();
        }

        /// <summary>Chọn skin ("" là mặc định). Skin chưa có hay không hợp khẩu bị bỏ qua.</summary>
        public void SetSkin(string skinId)
        {
            if (!string.IsNullOrEmpty(skinId) && (MetaActions.CountOf(_actions.Profile, skinId) <= 0 || !Skins.SkinFitsWeapon(skinId, _weapon))) return;
            Draft d = Edit();
            d.Skin = skinId ?? "";
            Render();
        }

        /// <summary>Bỏ thay đổi chưa lưu của khẩu đang chọn.</summary>
        public void Undo()
        {
            _drafts.Remove(_weapon);
            SetNote("", false);
            Render();
        }

        /// <summary>Lưu bộ lắp ráp và skin của khẩu đang chọn.</summary>
        public async Task SaveAsync()
        {
            if (_busy || _actions.Profile == null || !IsDirty(_weapon)) return;
            Draft d = DraftOf(_weapon);
            _busy = true;
            SetNote("", false);
            Render();
            try
            {
                await _actions.SaveLoadoutAsync(_weapon, d.Loadout, d.Skin);
                _drafts.Remove(_weapon);
                SetNote(MetaText.T("meta.gs.savedNote", MetaWeapons.Name(_weapon)), true);
            }
            catch (Exception e)
            {
                SetNote(AccountMessages.Describe(e), false);
            }
            finally
            {
                _busy = false;
                if (!_disposed) Render();
            }
        }

        private void SetNote(string text, bool ok)
        {
            _noteOk = ok;
            _note.text = text ?? "";
            MetaUi.Show(_note, !string.IsNullOrEmpty(text));
            _note.EnableInClassList("mt-note-ok", ok);
            _note.EnableInClassList("mt-error", !ok);
        }

        /// <summary>Số liệu súng sau khi lắp so với súng trơn (băng đạn, thay đạn, giật dọc, giật ngang, giảm thanh); rỗng nếu thiếu bảng vũ khí.</summary>
        public List<StatRow> StatsOf(string weaponId)
        {
            var rows = new List<StatRow>();
            WeaponCatalog c = Catalog;
            if (c == null || !c.Weapons.TryGetValue(weaponId, out WeaponDef def)) return rows;
            Draft d = DraftOf(weaponId);
            AttachmentStats w = Fitting.WithAttachments(def, AttsString(d.Loadout), c);
            string Pct(double x) => (x < 1 ? "−" : "+") + (int)JsMathRound(Math.Abs(1 - x) * 100) + "%";
            rows.Add(new StatRow { Key = MetaText.T("meta.slot.mag"), Value = MetaText.T("meta.gs.statMagValue", w.Mag), Good = w.Mag > def.Mag });
            rows.Add(new StatRow { Key = MetaText.T("meta.gs.statReload"), Value = w.Reload.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s", Good = w.Reload < def.Reload });
            rows.Add(new StatRow { Key = MetaText.T("meta.gs.statRecoilV"), Value = w.RecoilV == 1 ? "—" : Pct(w.RecoilV), Good = w.RecoilV < 1 });
            rows.Add(new StatRow { Key = MetaText.T("meta.gs.statRecoilH"), Value = w.RecoilH == 1 ? "—" : Pct(w.RecoilH), Good = w.RecoilH < 1 });
            rows.Add(new StatRow { Key = MetaText.T("meta.gs.statSuppressor"), Value = MetaText.T(w.Suppressed ? "meta.gs.yes" : "meta.common.no"), Good = w.Suppressed });
            return rows;
        }

        private static double JsMathRound(double x) => TenTides.Core.JsMath.Round(x);

        /// <summary>"comp,vgrip,extmag": phụ kiện (không gồm kính ngắm) theo thứ tự các ô.</summary>
        public static string AttsString(GunsmithLoadout l)
        {
            var parts = new List<string>();
            foreach (string s in new[] { "muzzle", "grip", "mag", "stock" })
            {
                string id = MetaActions.SlotOf(l, s);
                if (id != "") parts.Add(id);
            }

            return string.Join(",", parts);
        }

        // ------------------------------------------------------------------ vẽ

        public void Render()
        {
            ProfileResponse p = _actions.Profile;
            WeaponCatalog c = Catalog;
            Draft d = DraftOf(_weapon);
            BuildWeaponList(p);

            _stageName.text = MetaWeapons.Name(_weapon);
            _stageClass.text = c != null && c.Weapons.TryGetValue(_weapon, out WeaponDef def) ? def.Class.ToUpperInvariant() : "";
            if (_preview != null)
            {
                _preview.Show(_weapon, MetaActions.SlotOf(d.Loadout, "sight"), AttsString(d.Loadout), d.Skin);
                _preview.Render();
            }

            MetaUi.Show(_noModel, _preview == null || !_preview.HasModel);

            MetaUi.Clear(_statsHost);
            foreach (StatRow r in StatsOf(_weapon))
            {
                VisualElement cell = MetaUi.V("mt-gs-stat");
                cell.EnableInClassList("good", r.Good);
                cell.Add(MetaUi.L(r.Key, "mt-gs-stat-key"));
                cell.Add(MetaUi.L(r.Value, "mt-gs-stat-value"));
                _statsHost.Add(cell);
            }

            TacticalUi.MarkLast(_statsHost);

            BuildParts(p, c, d);
        }

        private void BuildWeaponList(ProfileResponse p)
        {
            MetaUi.Clear(((ScrollView)_weaponList).contentContainer);
            foreach (string w in SkinWeaponIds.List)
            {
                Button b = MetaUi.B("", () => SelectWeapon(w), "mt-weapon");
                b.name = "gunsmith-weapon-" + w;
                b.EnableInClassList("on", w == _weapon);
                string skin = _drafts.TryGetValue(w, out Draft dd) ? dd.Skin : MetaActions.EquippedOf(p, w);
                b.Add(MetaUi.SkinImageForWeapon(skin, w, "mt-weapon-swatch"));
                b.Add(MetaUi.L(MetaWeapons.Name(w), "mt-weapon-name"));
                if (IsDirty(w))
                {
                    VisualElement dot = MetaUi.V("mt-weapon-dot");
                    dot.tooltip = MetaText.T("meta.gs.unsaved");
                    b.Add(dot);
                }

                ((ScrollView)_weaponList).Add(b);
            }
        }

        private void BuildParts(ProfileResponse p, WeaponCatalog c, Draft d)
        {
            var host = ((ScrollView)_parts).contentContainer;
            MetaUi.Clear(host);
            foreach (string slot in Loadout.Slots)
            {
                List<string> opts = c != null ? Loadout.Options(_weapon, slot, c) : new List<string>();
                string cur = MetaActions.SlotOf(d.Loadout, slot);
                VisualElement box = MetaUi.V("mt-gs-slot");
                box.name = "gunsmith-slot-" + slot;
                VisualElement head = MetaUi.V("mt-gs-slot-name");
                head.Add(MetaUi.L(MetaText.SlotName(slot)));
                Label val = MetaUi.L(c != null ? ItemName(slot, cur, c) : "", "mt-gs-slot-value");
                val.name = "gunsmith-slot-value-" + slot;
                head.Add(val);
                box.Add(head);
                if (opts.Count == 0)
                {
                    box.Add(MetaUi.L(MetaText.T("meta.gs.cannotFit"), "mt-gs-none"));
                }
                else
                {
                    VisualElement row = MetaUi.V("mt-gs-options");
                    row.Add(OptionButton(slot, "", MetaText.T("meta.gs.empty"), cur == ""));
                    foreach (string id in opts) row.Add(OptionButton(slot, id, ItemName(slot, id, c), cur == id));
                    box.Add(row);
                }

                host.Add(box);
            }

            // Skin: mặc định + skin đã có hợp khẩu này (hiếm lên trước, skin riêng của khẩu lên trước).
            VisualElement skinBox = MetaUi.V("mt-gs-slot");
            skinBox.name = "gunsmith-skins";
            VisualElement skinHead = MetaUi.V("mt-gs-slot-name");
            skinHead.Add(MetaUi.L(MetaText.T("meta.gs.skin")));
            skinHead.Add(MetaUi.L(d.Skin == "" ? MetaText.T("common.label.default") : MetaText.SkinName(d.Skin), "mt-gs-slot-value"));
            skinBox.Add(skinHead);
            VisualElement skins = MetaUi.V("mt-gs-skins");
            skins.Add(SkinButton("", d.Skin == "", MetaText.T("common.label.default"), SkinRarity.Common));
            List<SkinDef> owned = Skins.List.Where(s => Skins.SkinFitsWeapon(s.Id, _weapon) && MetaActions.CountOf(p, s.Id) > 0)
                .OrderByDescending(s => Rarity.Rank(s.Rarity)).ThenByDescending(s => s.Weapon != null ? 1 : 0).ToList();
            foreach (SkinDef s in owned) skins.Add(SkinButton(s.Id, d.Skin == s.Id, MetaText.SkinName(s.Id) + " · " + MetaText.RarityName(s.Rarity), s.Rarity));
            skinBox.Add(skins);
            if (p == null) skinBox.Add(MetaUi.L(MetaText.T("meta.gs.needLoginSkins"), "mt-gs-none"));
            else if (owned.Count == 0) skinBox.Add(MetaUi.L(MetaText.T("meta.gs.noSkins"), "mt-gs-none"));
            host.Add(skinBox);

            bool dirty = IsDirty(_weapon);
            VisualElement actions = MetaUi.V("mt-gs-actions");
            Button undo = MetaUi.B(MetaText.T("common.action.undo"), Undo, "mt-btn");
            undo.name = "gunsmith-undo";
            undo.tooltip = MetaText.T("meta.gs.undoTip");
            undo.SetEnabled(dirty && !_busy);
            Button save = MetaUi.B(p == null ? MetaText.T("meta.gs.needLoginSave") : dirty ? MetaText.T("meta.gs.save") : MetaText.T("meta.gs.saved"), () => _ = SaveAsync(), "mt-btn", "primary", "ui-clack");
            save.name = "gunsmith-save";
            save.SetEnabled(p != null && dirty && !_busy);
            actions.Add(undo);
            actions.Add(save);
            TacticalUi.MarkLast(actions);
            host.Add(actions);
        }

        private static string ItemName(string slot, string id, WeaponCatalog c)
        {
            // Tên phụ kiện/ống ngắm là chữ Việt trong Tables/*.json (Core): dịch ở đây lúc hiển thị.
            return string.IsNullOrEmpty(id) ? MetaText.T("meta.gs.empty") : Loc.Tr(Loadout.ItemName(slot, id, c));
        }

        private Button OptionButton(string slot, string id, string label, bool on)
        {
            Button b = MetaUi.B(label, () => SetSlot(slot, id), "mt-gs-opt", "ui-clack");
            b.name = "gunsmith-opt-" + slot + "-" + (id == "" ? "none" : id);
            b.EnableInClassList("on", on);
            return b;
        }

        private Button SkinButton(string skinId, bool on, string tip, SkinRarity rarity)
        {
            Button b = MetaUi.B("", () => SetSkin(skinId), "mt-gs-skin", "ui-clack");
            b.name = "gunsmith-skin-" + (skinId == "" ? "default" : skinId);
            b.tooltip = tip;
            b.EnableInClassList("on", on);
            if (skinId != "")
            {
                Color rc = MetaColor.OfRarity(rarity);
                if (!on) b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = new Color(rc.r, rc.g, rc.b, 0.7f);
            }

            b.Add(MetaUi.SkinImageForWeapon(skinId, _weapon, "mt-gs-skin-img"));
            return b;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _actions.Session.Changed -= OnSessionChanged;
            _ticker?.Pause();
            DisposePreview();
            _overlay.RemoveFromHierarchy();
        }
    }
}
