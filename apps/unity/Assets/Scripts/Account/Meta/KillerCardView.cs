// Băng rôn "Bạn bị hạ bởi ...": thay ba dòng chữ của băng rôn killcam bằng thẻ tên của kẻ hạ mình (huy hiệu, quân hàm, thẻ), như bản web.
// Gắn vào phần tử băng rôn có sẵn của HUD (killer-banner): HUD vẫn lo hiện/ẩn theo giờ; ở đây chỉ chèn thẻ và giấu các dòng chữ cũ khi có thẻ.
// Kẻ hạ là máy hay không rõ (vùng độc, không có thẻ) thì Hide() trả lại ba dòng chữ cũ.
// TS: apps/client/src/progress/BattleProgress.tsx dòng 26–59 (KillerBanner)
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class KillerCardView
    {
        private readonly VisualElement _banner;
        private readonly VisualElement[] _plain;
        private string _key = "";

        public KillerCardView(VisualElement banner, params VisualElement[] plainLabels)
        {
            _banner = banner;
            _plain = plainLabels ?? new VisualElement[0];
            Card = new CallingCardElement(CardSize.Large) { name = "killer-card" };
            Card.style.display = DisplayStyle.None;
            banner.Insert(0, Card);
        }

        public CallingCardElement Card { get; }

        /// <summary>Đang hiện thẻ (các dòng chữ cũ đang ẩn).</summary>
        public bool Showing { get; private set; }

        /// <summary>Hiện thẻ của kẻ hạ. rank 0 (máy, khách) thì không có phù hiệu. Gọi lại cùng dữ liệu thì không làm gì.</summary>
        public void Show(string kicker, string name, int rank, string cardId, string emblemId, string sub)
        {
            string key = kicker + "|" + name + "|" + rank + "|" + cardId + "|" + emblemId + "|" + sub;
            if (!Showing || key != _key)
            {
                _key = key;
                Card.Set(cardId, emblemId, name, rank, kicker, sub);
            }

            if (Showing) return;
            Showing = true;
            Card.style.display = DisplayStyle.Flex;
            foreach (VisualElement e in _plain) if (e != null) e.style.display = DisplayStyle.None;
            // Thẻ đã có nền và viền riêng: bỏ nền, viền, đệm của băng rôn chữ.
            _banner.style.backgroundColor = Color.clear;
            _banner.style.borderTopWidth = _banner.style.borderBottomWidth = _banner.style.borderLeftWidth = _banner.style.borderRightWidth = 0;
            _banner.style.paddingTop = _banner.style.paddingBottom = _banner.style.paddingLeft = _banner.style.paddingRight = 0;
            _banner.style.minWidth = 0;
        }

        /// <summary>Ẩn thẻ, trả lại băng rôn chữ.</summary>
        public void Hide()
        {
            if (!Showing) return;
            Showing = false;
            _key = "";
            Card.style.display = DisplayStyle.None;
            foreach (VisualElement e in _plain) if (e != null) e.style.display = StyleKeyword.Null;
            _banner.style.backgroundColor = StyleKeyword.Null;
            _banner.style.borderTopWidth = _banner.style.borderBottomWidth = _banner.style.borderLeftWidth = _banner.style.borderRightWidth = StyleKeyword.Null;
            _banner.style.paddingTop = _banner.style.paddingBottom = _banner.style.paddingLeft = _banner.style.paddingRight = StyleKeyword.Null;
            _banner.style.minWidth = StyleKeyword.Null;
        }

        /// <summary>Dòng phụ: dòng vũ khí (và "phát vào đầu") có sẵn của HUD, thêm tên quân hàm của kẻ hạ (như web: súng · đầu · quân hàm).</summary>
        public static string SubLine(string weaponLine, int rank)
        {
            RankDef def = Ranks.RankDefOf(rank);
            if (def == null) return weaponLine ?? "";
            string rankName = MetaText.RankName(def);
            if (string.IsNullOrEmpty(weaponLine)) return rankName;
            return weaponLine.Contains(rankName) ? weaponLine : weaponLine + " · " + rankName;
        }
    }
}
