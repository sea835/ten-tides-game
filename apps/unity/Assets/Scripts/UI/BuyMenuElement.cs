using System;
using System.Collections.Generic;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>Phần kho đồ của mình mà cửa hàng cần để làm mờ nút hết tiền và đánh dấu món đang mặc.</summary>
    public struct BuyKitView
    {
        public long Money;
        public int Armor;
        public int Helmet;
        public string Outfit;
    }

    /// <summary>
    /// Cửa hàng trong trận (phím B): tiêu đề + tiền, sáu tab, lưới món, dòng thông báo của server, chân trang.
    /// Không biết gì về mạng: bấm món thì phát <see cref="BuyClicked"/>, bấm X hay ra ngoài thì phát <see cref="CloseRequested"/>.
    /// // TS: apps/client/src/game/battle/BattleHud.tsx dòng 757–884 (BuyMenu); battle.css dòng 771–945.
    /// </summary>
    public sealed class BuyMenuElement : VisualElement
    {
        public const string RootName = "buy-menu";
        /// <summary>Lớp trên ô món khi không đủ tiền.</summary>
        public const string PoorClass = "tt-poor";
        /// <summary>Lớp trên ô món đang mặc / đang dùng.</summary>
        public const string OwnedClass = "tt-owned";

        private static readonly Color[] OutfitSwatch =
        {
            new Color(0.42f, 0.44f, 0.28f), // woodland
            new Color(0.82f, 0.74f, 0.57f), // desert
            new Color(0.60f, 0.60f, 0.60f), // urban
            new Color(0.36f, 0.42f, 0.27f), // digital
            new Color(0.93f, 0.95f, 0.96f), // snow
            new Color(0.24f, 0.29f, 0.14f), // ghillie
        };

        private readonly VisualElement _panel;
        private readonly Label _moneyLabel;
        private readonly VisualElement _tabRow;
        private readonly ScrollView _body;
        private readonly Label _msgLabel;
        private readonly List<Button> _tabButtons = new List<Button>(6);
        private readonly List<Button> _itemButtons = new List<Button>(48);

        private BuyCatalog _catalog;
        private BuyKitView _kit;
        private BuyTab _tab = BuyTab.Guns;

        public event Action<BuyItem> BuyClicked;
        public event Action CloseRequested;

        public BuyMenuElement()
        {
            name = RootName;
            AddToClassList("b-buy-backdrop");
            pickingMode = PickingMode.Position;
            RegisterCallback<PointerDownEvent>(OnBackdropPointerDown);
            style.display = DisplayStyle.None;

            _panel = new VisualElement();
            _panel.name = "buy-panel";
            _panel.AddToClassList("b-buy");
            _panel.pickingMode = PickingMode.Position;
            _panel.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            TacticalFrame.Attach(_panel);
            Add(_panel);

            var header = new VisualElement();
            header.AddToClassList("b-buy-header");
            header.pickingMode = PickingMode.Ignore;
            var title = new Label(Loc.Tr("Cửa hàng"));
            title.AddToClassList("b-buy-title");
            title.pickingMode = PickingMode.Ignore;
            _moneyLabel = new Label("0$");
            _moneyLabel.name = "buy-money";
            _moneyLabel.AddToClassList("b-buy-money");
            _moneyLabel.pickingMode = PickingMode.Ignore;
            _moneyLabel.AddToClassList("tt-num");
            TacticalFrame.Attach(_moneyLabel);
            var close = new Button(() => CloseRequested?.Invoke()) { text = "✕", name = "buy-close" };
            close.AddToClassList("b-buy-close");
            header.Add(title);
            header.Add(_moneyLabel);
            header.Add(close);
            _panel.Add(header);

            _tabRow = new VisualElement();
            _tabRow.AddToClassList("b-buy-tabs");
            _tabRow.pickingMode = PickingMode.Ignore;
            foreach (BuyTab t in Enum.GetValues(typeof(BuyTab)))
            {
                BuyTab captured = t;
                var b = new Button(() => SetTab(captured)) { text = BattleShopData.TabLabel(t), name = "buy-tab-" + (int)t };
                b.AddToClassList("b-buy-tab");
                TacticalFrame.Attach(b);
                _tabRow.Add(b);
                _tabButtons.Add(b);
            }

            _panel.Add(_tabRow);

            _body = new ScrollView(ScrollViewMode.Vertical);
            _body.name = "buy-body";
            _body.AddToClassList("b-buy-body");
            _panel.Add(_body);

            _msgLabel = new Label();
            _msgLabel.name = "buy-msg";
            _msgLabel.AddToClassList("b-buy-msg");
            _msgLabel.pickingMode = PickingMode.Ignore;
            _msgLabel.style.display = DisplayStyle.None;
            _panel.Add(_msgLabel);

            // Hàng phím tắt: [B] [ESC] Đóng, và cách quay lại điều khiển. Bảng kiểu chung chỉ gắn vào hàng này (không đụng HUD).
            var footer = new VisualElement { name = "buy-hints" };
            footer.AddToClassList("b-buy-footer");
            footer.AddToClassList("tt-buy-hints");
            footer.pickingMode = PickingMode.Ignore;
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.alignItems = Align.Center;
            VisualElement closeHint = TacticalUi.KeyHints(UiText.BuyClose, "B", "ESC");
            closeHint.style.marginLeft = 0f;
            footer.Add(closeHint);
            var outside = new Label(UiText.BuyOutside);
            outside.AddToClassList("tt-hint-text");
            outside.pickingMode = PickingMode.Ignore;
            outside.style.marginLeft = 18f;
            footer.Add(outside);
            TacticalUi.Apply(footer);
            _panel.Add(footer);
        }

        public bool IsOpen => style.display == DisplayStyle.Flex;
        public BuyTab CurrentTab => _tab;
        public int ItemButtonCount => _itemButtons.Count;
        public string MoneyText => _moneyLabel.text;
        public string MessageText => _msgLabel.text;

        public Button GetItemButton(int index) => index >= 0 && index < _itemButtons.Count ? _itemButtons[index] : null;

        /// <summary>Bấm món có id này như người chơi bấm nút (dùng trong test và công cụ chụp ảnh). False nếu không có hoặc đang mờ.</summary>
        public bool SimulateClick(string itemId)
        {
            Button b = this.Q<Button>("buy-" + itemId);
            if (b == null || !b.enabledSelf || _catalog == null)
            {
                return false;
            }

            IReadOnlyList<BuyItem> items = _catalog.Items(_tab);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Id == itemId)
                {
                    BuyClicked?.Invoke(items[i]);
                    return true;
                }
            }

            return false;
        }

        public void SetCatalog(BuyCatalog catalog)
        {
            _catalog = catalog;
            Rebuild();
        }

        public void SetKit(in BuyKitView kit)
        {
            bool same = _kit.Money == kit.Money && _kit.Armor == kit.Armor && _kit.Helmet == kit.Helmet && _kit.Outfit == kit.Outfit;
            _kit = kit;
            string money = BuyRules.MoneyLabel(kit.Money);
            if (_moneyLabel.text != money)
            {
                _moneyLabel.text = money;
            }

            if (!same)
            {
                Rebuild();
            }
        }

        public void SetTab(BuyTab tab)
        {
            _tab = tab;
            Rebuild();
        }

        public void Open()
        {
            style.display = DisplayStyle.Flex;
            ShowMessage(string.Empty);
        }

        public void Close()
        {
            style.display = DisplayStyle.None;
        }

        /// <summary>Lý do server từ chối ("Không đủ tiền.", "Không mang thêm được."…) hiện dưới lưới món.</summary>
        public void ShowMessage(string text)
        {
            bool has = !string.IsNullOrEmpty(text);
            _msgLabel.text = has ? text : string.Empty;
            _msgLabel.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnBackdropPointerDown(PointerDownEvent e)
        {
            // Bấm ra ngoài khung = đóng và chơi tiếp (web: bấm vào canvas).
            if (e.target == this)
            {
                CloseRequested?.Invoke();
                e.StopPropagation();
            }
        }

        private void Rebuild()
        {
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                _tabButtons[i].EnableInClassList("on", i == (int)_tab);
            }

            _body.Clear();
            _itemButtons.Clear();
            if (_catalog == null)
            {
                return;
            }

            IReadOnlyList<BuyItem> items = _catalog.Items(_tab);
            VisualElement grid = null;
            string section = null;
            for (int i = 0; i < items.Count; i++)
            {
                BuyItem item = items[i];
                if (grid == null || item.Section != section)
                {
                    section = item.Section;
                    if (!string.IsNullOrEmpty(section))
                    {
                        var h = new Label(section.ToUpperInvariant());
                        h.AddToClassList("b-buy-section");
                        h.pickingMode = PickingMode.Ignore;
                        _body.Add(h);
                    }

                    grid = new VisualElement();
                    grid.AddToClassList("b-buy-grid");
                    grid.pickingMode = PickingMode.Ignore;
                    _body.Add(grid);
                }

                Button b = _tab == BuyTab.Outfit ? MakeOutfit(item, i) : MakeItem(item);
                grid.Add(b);
                _itemButtons.Add(b);
            }

            string note = BattleShopData.TabNote(_tab);
            if (!string.IsNullOrEmpty(note))
            {
                var n = new Label(note);
                n.AddToClassList("b-buy-note");
                n.pickingMode = PickingMode.Ignore;
                _body.Add(n);
            }
        }

        private Button MakeItem(BuyItem item)
        {
            BuyItem captured = item;
            var b = new Button(() => BuyClicked?.Invoke(captured));
            b.AddToClassList("b-buy-item");
            b.name = "buy-" + item.Id;
            bool canBuy = BuyRules.CanBuy(item, _kit.Money);
            b.SetEnabled(canBuy);
            TacticalFrame.Attach(b);

            var left = new VisualElement();
            left.AddToClassList("b-buy-left");
            left.pickingMode = PickingMode.Ignore;
            var nm = new Label(item.Name);
            nm.AddToClassList("b-buy-name");
            nm.pickingMode = PickingMode.Ignore;
            left.Add(nm);

            string sub = item.Sub;
            bool owned = (item.EquipKind == "armor" && _kit.Armor == item.Level) || (item.EquipKind == "helmet" && _kit.Helmet == item.Level);
            if (item.EquipKind == "armor" && _kit.Armor == item.Level) sub += " · " + Loc.Tr("đang mặc");
            else if (item.EquipKind == "helmet" && _kit.Helmet == item.Level) sub += " · " + Loc.Tr("đang đội");
            if (!string.IsNullOrEmpty(sub))
            {
                var s = new Label(sub);
                s.AddToClassList("b-buy-sub");
                s.pickingMode = PickingMode.Ignore;
                left.Add(s);
            }

            // Cột phải: giá (số lớn, canh phải) + nhãn trạng thái (không đủ tiền / đang dùng).
            var right = new VisualElement { name = "buy-right" };
            right.AddToClassList("b-buy-right");
            right.pickingMode = PickingMode.Ignore;
            var price = new Label(BuyRules.PriceLabel(item.Price));
            price.AddToClassList("b-buy-price");
            price.AddToClassList("tt-num");
            price.pickingMode = PickingMode.Ignore;
            right.Add(price);
            bool poor = !canBuy && item.Price > _kit.Money;
            b.EnableInClassList(PoorClass, poor);
            b.EnableInClassList(OwnedClass, owned);
            if (poor || owned)
            {
                var state = new Label(owned ? HudText.Owned : HudText.NotEnoughMoney) { name = "buy-state" };
                state.AddToClassList("b-buy-state");
                state.AddToClassList(owned ? "owned" : "poor");
                state.pickingMode = PickingMode.Ignore;
                right.Add(state);
            }

            b.Add(left);
            b.Add(right);
            return b;
        }

        private Button MakeOutfit(BuyItem item, int index)
        {
            BuyItem captured = item;
            var b = new Button(() => BuyClicked?.Invoke(captured));
            b.AddToClassList("b-buy-outfit");
            b.name = "buy-" + item.Id;
            bool on = !string.IsNullOrEmpty(_kit.Outfit) && item.Id == "outfit:" + _kit.Outfit;
            b.EnableInClassList("on", on);
            b.EnableInClassList(OwnedClass, on);
            TacticalFrame.Attach(b);

            var sw = new VisualElement();
            sw.AddToClassList("b-buy-swatch");
            sw.pickingMode = PickingMode.Ignore;
            sw.style.backgroundColor = OutfitSwatch[Mathf.Clamp(index, 0, OutfitSwatch.Length - 1)];
            var nm = new Label(item.Name);
            nm.AddToClassList("b-buy-name");
            nm.pickingMode = PickingMode.Ignore;
            b.Add(sw);
            b.Add(nm);
            return b;
        }
    }
}
