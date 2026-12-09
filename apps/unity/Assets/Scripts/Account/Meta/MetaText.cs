// Chuỗi giao diện của các màn meta (Kho súng · Gacha, Hồ sơ quân nhân, Gunsmith), tiếng Việt và tiếng Anh.
// Bảng chuỗi chung (Localization/strings.csv) do Claude gộp sau: mọi chuỗi mới nằm ở Localization/pending/meta-ui.csv
// (cùng header key,vi,en,source) và được sinh ra từ bảng này (MetaStringsExport.Write, Editor); test so khớp hai bên.
// Ngôn ngữ mặc định tiếng Việt; Language đổi sang "en" (Localization sẽ nối vào sau).
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using TenTides.Core.Meta;

namespace TenTides.Account.Meta
{
    public static class MetaText
    {
        public sealed class Entry
        {
            public string Key, Vi, En;
            /// <summary>Dòng trong MetaText.cs nơi chuỗi được khai báo (cột source của CSV).</summary>
            public int Line;
        }

        public const string SourceFile = "apps/unity/Assets/Scripts/Account/Meta/MetaText.cs";

        private static readonly Dictionary<string, Entry> ByKey = new Dictionary<string, Entry>();
        private static readonly List<Entry> Ordered = new List<Entry>();

        /// <summary>"vi" hoặc "en".</summary>
        public static string Language { get; set; } = "vi";

        /// <summary>Mọi chuỗi theo thứ tự khai báo.</summary>
        public static IReadOnlyList<Entry> All => Ordered;

        /// <summary>Có khoá này không.</summary>
        public static bool Has(string key) => ByKey.ContainsKey(key);

        /// <summary>Chuỗi theo khoá (khoá lạ thì trả lại chính khoá để lộ ra ở test). Có đối số thì định dạng kiểu string.Format.</summary>
        public static string T(string key, params object[] args)
        {
            if (!ByKey.TryGetValue(key, out Entry e)) return key;
            string s = Pick(e);
            return args == null || args.Length == 0 ? s : string.Format(CultureInfo.InvariantCulture, s, args);
        }

        private static void E(string key, string vi, string en, [CallerLineNumber] int line = 0)
        {
            var e = new Entry { Key = key, Vi = vi, En = en, Line = line };
            ByKey[key] = e;
            Ordered.Add(e);
        }

        // ------------------------------------------------------------------ tra cứu theo dữ liệu Core

        public static string RarityName(SkinRarity r) => T("meta.rarity." + MetaColor.RarityClass(r));

        public static string RankName(RankDef d) => d == null ? "" : Language == "en" ? d.En : d.Name;

        public static string GroupName(RankGroup g) => T("meta.group." + g.ToString().ToLowerInvariant());

        public static string XpLabel(XpKind k) => T("meta.xp." + k.ToString().ToLowerInvariant());

        public static string SkinName(string skinId) => Skins.ById.ContainsKey(skinId) ? T("meta.skin." + Camel(skinId)) : skinId;

        public static string CardName(CallingCardDef c) => T("meta.card." + Camel(c.Id));

        public static string EmblemName(EmblemDef e) => T("meta.emblem." + Camel(e.Id));

        /// <summary>"steel-rain" thành "steelRain": khoá strings.csv chỉ nhận chữ, số, đúng dạng man.phan.muc.</summary>
        public static string Camel(string id)
        {
            var sb = new System.Text.StringBuilder(id.Length);
            bool up = false;
            foreach (char ch in id)
            {
                if (ch == '-' || ch == '_') { up = true; continue; }
                sb.Append(up ? char.ToUpperInvariant(ch) : ch);
                up = false;
            }

            return sb.ToString();
        }

        public static string SlotName(string slot) => T("meta.slot." + slot);

        /// <summary>Mô tả điều kiện mở khoá (Unlock.UnlockText của Core là bản tiếng Việt cố định; đây là bản theo ngôn ngữ).</summary>
        public static string UnlockText(UnlockRule rule)
        {
            switch (rule.Kind)
            {
                case UnlockKind.Free:
                    return T("meta.unlock.free");
                case UnlockKind.Rank:
                {
                    RankDef d = Ranks.RankDefOf(rule.Rank);
                    return T("meta.unlock.rank", d != null ? RankName(d) : rule.Rank.ToString(CultureInfo.InvariantCulture));
                }
                case UnlockKind.Skins:
                {
                    string label = rule.Rarity == SkinRarity.Common ? T("meta.unlock.skinAny")
                        : rule.Rarity == SkinRarity.Rare ? T("meta.unlock.skinRare")
                        : rule.Rarity == SkinRarity.Epic ? T("meta.unlock.skinEpic")
                        : T("meta.unlock.skinLegend");
                    return T("meta.unlock.skins", rule.Count, label);
                }
                default:
                    return "";
            }
        }

        static MetaText()
        {
            // --- nút trong bảng tài khoản dùng lại meta.gacha.title và meta.gs.title
            E("meta.account.record", "Quân hàm · Thẻ tên", "Rank · Calling card");

            // --- chung
            E("common.action.close", "Đóng", "Close");
            E("meta.common.coins", "Xu", "Coins");
            E("meta.common.no", "Không", "No");

            // --- Kho súng · Gacha
            E("meta.gacha.title", "Kho súng · Gacha", "Armory · Gacha");
            E("meta.gacha.tabRoll", "Quay skin", "Roll skins");
            E("meta.gacha.tabInventory", "Kho súng", "Armory");
            E("meta.gacha.needLogin", "Đăng nhập để mở Kho súng.", "Sign in to open the Armory.");
            E("meta.gacha.bannerKicker", "Banner thường trực", "Standing banner");
            E("meta.gacha.bannerTitle", "Thuỷ Triều Huyền Thoại", "Legendary Tides");
            E("meta.gacha.bannerText", "{0} skin súng, bạn đã có {1}. Mỗi {2} lượt chắc chắn có Sử thi trở lên, mỗi {3} lượt chắc chắn có Huyền thoại.",
                "{0} gun skins, you own {1}. Every {2} rolls guarantee an Epic or better, every {3} rolls guarantee a Legendary.");
            E("meta.gacha.pityEpic", "Sử thi+", "Epic+");
            E("meta.gacha.pityLeft", "chắc chắn trong {0} lượt", "guaranteed within {0} rolls");
            E("meta.gacha.roll1", "Quay 1", "Roll 1");
            E("meta.gacha.roll10", "Quay 10", "Roll 10");
            E("meta.gacha.noCoins", "Hết xu rồi. Chơi trận để kiếm thêm: hạ gục, sống sót lâu và thắng trận đều có xu.",
                "Out of coins. Play matches to earn more: kills, surviving long and winning all pay coins.");
            E("meta.gacha.rolling", "Đang quay...", "Rolling...");
            E("meta.gacha.rates", "Tỉ lệ", "Drop rates");

            // --- lật thẻ
            E("meta.reveal.flipAll", "Lật hết", "Flip all");
            E("meta.reveal.done", "Xong", "Done");
            E("meta.reveal.again", "Quay {0} lần nữa", "Roll {0} again");
            E("meta.reveal.new", "MỚI", "NEW");
            E("meta.reveal.anyGun", "Mọi súng", "Any gun");

            // --- kho skin
            E("meta.inv.owned", "Có {0}/{1} skin lắp được", "{0}/{1} skins fit");
            E("common.label.default", "Mặc định", "Default");
            E("meta.inv.inUse", "Đang dùng", "In use");
            E("meta.inv.exclusive", "Riêng", "Exclusive");
            E("meta.inv.notOwned", "Chưa có", "Not owned");
            E("meta.inv.equipTip", "Lắp skin này", "Equip this skin");
            E("meta.inv.equipping", "Đang lắp...", "Equipping...");

            // --- độ hiếm
            E("meta.rarity.common", "Thường", "Common");
            E("meta.rarity.rare", "Hiếm", "Rare");
            E("meta.rarity.epic", "Sử thi", "Epic");
            E("meta.rarity.legendary", "Huyền thoại", "Legendary");

            // --- Hồ sơ quân nhân
            E("meta.record.title", "Hồ sơ quân nhân", "Service record");
            E("meta.record.tabRanks", "Quân hàm", "Ranks");
            E("meta.record.tabCards", "Thẻ tên & Huy hiệu", "Calling card & Emblem");
            E("meta.record.needLogin", "Đăng nhập để có quân hàm, thẻ tên và huy hiệu.", "Sign in to get a rank, calling card and emblem.");
            E("meta.record.yourCard", "Thẻ tên của bạn", "Your calling card");
            E("meta.record.xpTotal", "{0} XP", "{0} XP");
            E("meta.record.maxRank", "Quân hàm cao nhất", "Highest rank");
            E("meta.record.toNext", "{0} / {1} XP tới {2}", "{0} / {1} XP to {2}");
            E("meta.record.cards", "Thẻ tên", "Calling cards");
            E("meta.record.emblems", "Huy hiệu", "Emblems");
            E("meta.record.selected", "Đang chọn", "Selected");
            E("meta.record.unlocked", "Đã mở", "Unlocked");
            E("meta.record.save", "Lưu thẻ tên", "Save card");
            E("meta.record.saved", "Đã lưu. Thẻ hiện cho người bị bạn hạ ở trận sau.", "Saved. Players you defeat see this card next match.");
            E("meta.record.xpEach", "+{0} XP", "+{0} XP");
            E("meta.record.badgeTip", "Quân hàm {0}", "Rank {0}");

            // --- mở khoá
            E("meta.unlock.free", "Có sẵn", "Available");
            E("meta.unlock.rank", "Đạt quân hàm {0}", "Reach rank {0}");
            E("meta.unlock.skins", "Sở hữu {0} {1} (Gacha)", "Own {0} {1} (Gacha)");
            E("meta.unlock.skinAny", "skin", "skins");
            E("meta.unlock.skinRare", "skin Hiếm trở lên", "Rare or better skins");
            E("meta.unlock.skinEpic", "skin Sử thi trở lên", "Epic or better skins");
            E("meta.unlock.skinLegend", "skin Huyền thoại", "Legendary skins");

            // --- XP theo sự kiện (tiếng Việt lấy từ Core)
            string[] xpEn = { "Kill", "Headshot kill", "Capture a point", "Resupply ammo", "Repair a tank", "Revive a teammate", "Hit an enemy ship", "Sink an enemy ship" };
            XpKind[] xpKinds = { XpKind.Kill, XpKind.Headshot, XpKind.Capture, XpKind.Resupply, XpKind.Repair, XpKind.Revive, XpKind.ShipDamage, XpKind.Sink };
            for (int i = 0; i < xpKinds.Length; i++) E("meta.xp." + xpKinds[i].ToString().ToLowerInvariant(), Xp.LabelOf(xpKinds[i]), xpEn[i]);

            // --- nhóm quân hàm
            E("meta.group.enlisted", RankGroupName.Of(RankGroup.Enlisted), "Enlisted");
            E("meta.group.nco", RankGroupName.Of(RankGroup.Nco), "NCO");
            E("meta.group.warrant", RankGroupName.Of(RankGroup.Warrant), "Warrant officer");
            E("meta.group.company", RankGroupName.Of(RankGroup.Company), "Company officer");
            E("meta.group.field", RankGroupName.Of(RankGroup.Field), "Field officer");
            E("meta.group.general", RankGroupName.Of(RankGroup.General), "General officer");

            // --- tên thẻ tên
            string[] cardEn = { "Recruit", "Tide", "Jungle", "Steel Rain", "Officer", "Command", "Marshal", "Collector", "Epic Hunter", "Golden Legend", "Neon City" };
            for (int i = 0; i < CallingCards.List.Length; i++) E("meta.card." + Camel(CallingCards.List[i].Id), CallingCards.List[i].Name, cardEn[i]);

            // --- tên huy hiệu
            string[] emblemEn = { "Anchor", "Gold Star", "Wave", "Crosshair", "Steel Shield", "Eagle Wings", "Crown", "Skull", "Lightning", "Dragon" };
            for (int i = 0; i < Emblems.List.Length; i++) E("meta.emblem." + Camel(Emblems.List[i].Id), Emblems.List[i].Name, emblemEn[i]);

            // --- tên skin (tiếng Việt lấy từ Core)
            var skinEn = new Dictionary<string, string>
            {
                { "desert-sand", "Desert Sand" }, { "olive-drab", "Olive Drab" }, { "arctic-white", "Arctic White" }, { "gunmetal", "Gunmetal" },
                { "navy-blue", "Navy Blue" }, { "rust-red", "Rust Red" }, { "woodland-camo", "Woodland Camo" }, { "urban-camo", "Urban Camo" },
                { "p92-bronze", "P92 Brass" }, { "ump45-slate", "UMP45 Slate" }, { "sks-birch", "SKS Birch Wood" }, { "tiger-stripe", "Tiger Stripe" },
                { "digital-desert", "Digital Desert" }, { "hex-teal", "Teal Honeycomb" }, { "sunset-fade", "Sunset" }, { "tide-fade", "Tidewater" },
                { "m416-carbon", "M416 Carbon Fiber" }, { "akm-siberia", "AKM Siberian Camo" }, { "vector-circuit", "Vector Circuit Board" },
                { "woodland-m81", "Woodland Camo" }, { "desert-storm", "Desert Storm" }, { "urban-digital", "Urban Digital" }, { "arctic-snow", "Arctic Snow" },
                { "carbon-fiber", "Carbon Fiber" }, { "s686-engraved", "S686 Silver Engraved" }, { "damascus", "Damascus Steel" }, { "chrome", "Chrome Mirror" },
                { "crimson-carbon", "Crimson Carbon" }, { "scar-toxic", "SCAR Toxin" }, { "kar98k-royal", "Kar98k Royal" }, { "m249-violet-hex", "M249 Violet Honeycomb" },
                { "deagle-gold-tiger", "Deagle Gold Tiger" }, { "gold", "Pure Gold" }, { "neon-tsunami", "Neon Tsunami" }, { "awm-dragon", "AWM Dragon" },
                { "akm-inferno", "AKM Inferno" }, { "damascus-steel", "Damascus Steel" }, { "gold-plated", "Gold Plated" }, { "neon-cyberpunk", "Neon Cyberpunk" },
                { "m416-glacier", "M416 Glacier" },
            };
            foreach (SkinDef s in Skins.List) E("meta.skin." + Camel(s.Id), s.Name, skinEn.TryGetValue(s.Id, out string en) ? en : s.Name);

            // --- ô phụ kiện Gunsmith (tiếng Việt lấy từ Core)
            string[] slotEn = { "Muzzle", "Grip", "Magazine", "Stock", "Sight" };
            for (int i = 0; i < TenTides.Core.Weapons.Loadout.Slots.Length; i++)
            {
                string slot = TenTides.Core.Weapons.Loadout.Slots[i];
                E("meta.slot." + slot, TenTides.Core.Weapons.Loadout.SlotName(slot), slotEn[i]);
            }

            // --- Gunsmith
            E("meta.gs.title", "Gunsmith", "Gunsmith");
            E("meta.gs.hint", "Kéo để xoay 360°, cuộn để phóng to", "Drag to rotate 360°, scroll to zoom");
            E("meta.gs.empty", "Trống", "Empty");
            E("meta.gs.cannotFit", "Khẩu này không lắp được", "This gun cannot take this slot");
            E("meta.gs.skin", "Skin", "Skin");
            E("meta.gs.needLoginSkins", "Đăng nhập để dùng skin từ Gacha.", "Sign in to use skins from Gacha.");
            E("meta.gs.noSkins", "Chưa có skin nào hợp khẩu này. Quay Gacha để có.", "No skin fits this gun yet. Roll Gacha to get one.");
            E("meta.gs.statMagValue", "{0} viên", "{0} rounds");
            E("meta.gs.statReload", "Thay đạn", "Reload");
            E("meta.gs.statRecoilV", "Giật dọc", "Vertical recoil");
            E("meta.gs.statRecoilH", "Giật ngang", "Horizontal recoil");
            E("meta.gs.statSuppressor", "Giảm thanh", "Suppressor");
            E("meta.gs.yes", "Có", "Yes");
            E("common.action.undo", "Hoàn tác", "Undo");
            E("meta.gs.undoTip", "Bỏ thay đổi", "Discard changes");
            E("meta.gs.save", "Lưu bộ lắp ráp", "Save loadout");
            E("meta.gs.saved", "Đã lưu", "Saved");
            E("meta.gs.needLoginSave", "Đăng nhập để lưu", "Sign in to save");
            E("meta.gs.savedNote", "Đã lưu bộ lắp ráp {0}. Skin tự lắp lên súng ở trận sau.", "Saved the {0} loadout. The skin applies to the gun in your next match.");
            E("meta.gs.unsaved", "Chưa lưu", "Unsaved");
            E("meta.gs.noModel", "Chưa có mô hình 3D cho khẩu này.", "No 3D model for this gun yet.");
            E("meta.gs.weapons", "Chọn súng", "Choose gun");
        }

        // ------------------------------------------------------------------ nối vào bảng chung (U4, ghi cuối tệp để không lệch số dòng nguồn của strings.csv)

        /// <summary>
        /// Tra chuỗi theo (khoá, ngôn ngữ) từ bảng chung Localization/strings.csv; gắn bởi TenTides.Localization.Bridge lúc chạy.
        /// Trả null/rỗng nếu bảng không có khoá thì dùng chuỗi khai báo trong tệp này.
        /// </summary>
        public static System.Func<string, string, string> Resolver;

        private static string Pick(Entry e)
        {
            string r = Resolver?.Invoke(e.Key, Language);
            return string.IsNullOrEmpty(r) ? (Language == "en" ? e.En : e.Vi) : r;
        }
    }
}
