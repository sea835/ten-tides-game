// Băng rôn thẻ tên (calling card): nền chuyển màu phủ hoa văn, huy hiệu bên trái, quân hàm và tên. Dùng ở hồ sơ quân nhân, bảng tài khoản,
// và (nơi khác nối vào) băng rôn "Bạn bị hạ bởi ..." và bảng điểm cuối trận.
// TS: apps/client/src/progress/CallingCard.tsx dòng 44–77
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public enum CardSize
    {
        Small,
        Medium,
        Large,
    }

    public sealed class CallingCardElement : VisualElement
    {
        private readonly VisualElement _emblemHost;
        private readonly EmblemElement _emblem;
        private readonly Label _initial;
        private readonly VisualElement _text;
        private readonly Label _kicker;
        private readonly VisualElement _nameRow;
        private readonly RankBadgeElement _badge;
        private readonly Label _name;
        private readonly Label _sub;
        private CardSize _size;

        public CallingCardElement(CardSize size = CardSize.Medium)
        {
            AddToClassList("mt-card");
            pickingMode = PickingMode.Ignore;
            _emblemHost = new VisualElement { pickingMode = PickingMode.Ignore };
            _emblemHost.AddToClassList("mt-card-emblem");
            _emblem = new EmblemElement("", 42f);
            _initial = new Label { pickingMode = PickingMode.Ignore };
            _initial.AddToClassList("mt-card-initial");
            _emblemHost.Add(_emblem);
            _emblemHost.Add(_initial);
            Add(_emblemHost);

            _text = new VisualElement { pickingMode = PickingMode.Ignore };
            _text.AddToClassList("mt-card-text");
            _kicker = new Label { pickingMode = PickingMode.Ignore };
            _kicker.AddToClassList("mt-card-kicker");
            _nameRow = new VisualElement { pickingMode = PickingMode.Ignore };
            _nameRow.AddToClassList("mt-card-namerow");
            _badge = new RankBadgeElement(0, 18f);
            _name = new Label { pickingMode = PickingMode.Ignore };
            _name.AddToClassList("mt-card-name");
            _sub = new Label { pickingMode = PickingMode.Ignore };
            _sub.AddToClassList("mt-card-sub");
            _nameRow.Add(_badge);
            _nameRow.Add(_name);
            _text.Add(_kicker);
            _text.Add(_nameRow);
            _text.Add(_sub);
            Add(_text);
            SetSize(size);
        }

        public string CardId { get; private set; } = "";
        public string EmblemId => _emblem.EmblemId;
        public string PlayerName => _name.text;
        public int Rank => _badge.Rank;
        public string Sub => _sub.text;
        public string Kicker => _kicker.text;
        public CardSize Size => _size;

        public void SetSize(CardSize size)
        {
            _size = size;
            EnableInClassList("sm", size == CardSize.Small);
            EnableInClassList("md", size == CardSize.Medium);
            EnableInClassList("lg", size == CardSize.Large);
            float emblem = size == CardSize.Large ? 54f : size == CardSize.Small ? 30f : 42f;
            _emblem.SetSize(emblem);
            _badge.SetSize(size == CardSize.Large ? 24f : 18f);
        }

        /// <summary>Điền thẻ. cardId rỗng là thẻ mặc định; emblemId rỗng thì hiện chữ cái đầu của tên; rank 0 (khách, máy) thì không có phù hiệu.</summary>
        public void Set(string cardId, string emblemId, string name, int rank, string kicker = null, string sub = null)
        {
            CallingCardDef def = CardArt.Resolve(cardId);
            CardId = cardId ?? "";
            style.backgroundImage = new StyleBackground(Background.FromTexture2D(CardArt.Get(def)));
            style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
            _emblem.SetEmblem(emblemId);
            bool hasEmblem = !string.IsNullOrEmpty(emblemId) && Emblems.ById.ContainsKey(emblemId);
            _initial.style.display = hasEmblem ? DisplayStyle.None : DisplayStyle.Flex;
            _initial.text = AccountFormat.Initial(name);
            _badge.SetRank(rank);
            _name.text = name ?? "";
            _kicker.text = kicker ?? "";
            _kicker.style.display = string.IsNullOrEmpty(kicker) ? DisplayStyle.None : DisplayStyle.Flex;
            _sub.text = sub ?? "";
            _sub.style.display = string.IsNullOrEmpty(sub) ? DisplayStyle.None : DisplayStyle.Flex;
            _kicker.style.color = MetaColor.Hex(def.Accent);
        }
    }
}
