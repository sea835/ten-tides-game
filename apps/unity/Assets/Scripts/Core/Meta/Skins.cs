// Skin súng cho Battleground: danh mục, độ hiếm, luật quay gacha (có bảo hiểm).
// TS: packages/content/src/skins.ts dòng 4–27 (độ hiếm), 29–116 (SkinFinish, SKINS, skinFitsWeapon),
// 119–190 (GACHA, gachaCost, PityState, rollOnce, rollSkins). Hàm quay thuần, nhận hàm ngẫu nhiên từ ngoài vào (server
// dùng crypto, test dùng PRNG có seed). Thuần logic: không UnityEngine, không thư viện JSON.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Meta
{
    // ------------------------------------------------------------------ Độ hiếm

    public enum SkinRarity
    {
        Common, Rare, Epic, Legendary
    }

    public static class SkinRarities
    {
        public static readonly SkinRarity[] List =
        {
            SkinRarity.Common, SkinRarity.Rare, SkinRarity.Epic, SkinRarity.Legendary
        };
    }

    public sealed class RarityInfo
    {
        public string Name;
        public string Color;
        public double Weight;
    }

    public static class Rarity
    {
        public static readonly IReadOnlyDictionary<SkinRarity, RarityInfo> Value = new Dictionary<SkinRarity, RarityInfo>
        {
            { SkinRarity.Common, new RarityInfo { Name = "Thường", Color = "#9aa0a6", Weight = 60 } },
            { SkinRarity.Rare, new RarityInfo { Name = "Hiếm", Color = "#3d8bfd", Weight = 28 } },
            { SkinRarity.Epic, new RarityInfo { Name = "Sử thi", Color = "#a855f7", Weight = 9.5 } },
            { SkinRarity.Legendary, new RarityInfo { Name = "Huyền thoại", Color = "#f5b82e", Weight = 2.5 } },
        };

        /** Vị trí trong SKIN_RARITIES (thứ tự từ thường tới hiếm nhất). */
        public static int Rank(SkinRarity r) => Array.IndexOf(SkinRarities.List, r);
    }

    // ------------------------------------------------------------------ Vẻ ngoài skin

    public enum SkinFinishKind
    {
        Solid, Camo, Gradient, Pattern, Gold, Chrome, Neon
    }

    public enum SkinPattern
    {
        Tiger, Hex, Digital, Carbon, Damascus, Woodland, Chip, Marpat, Snow, Filigree
    }

    public sealed class SkinFinish
    {
        public SkinFinishKind Kind;
        public string Color;
        public double Metalness;
        public double Roughness;
        public IReadOnlyList<string> Palette;
        public string From;
        public string To;
        public SkinPattern Pattern;
        public IReadOnlyList<string> Colors;
        public string Accent;
        public double Glow;
    }

    // ------------------------------------------------------------------ Danh mục skin

    public sealed class SkinDef
    {
        public string Id;
        public string Name;
        public SkinRarity Rarity;
        /** Chỉ lắp được lên khẩu này; null là khẩu nào cũng lắp được. */
        public string Weapon;
        public SkinFinish Finish;
    }

    public static class SkinWeaponIds
    {
        public static readonly string[] List =
        {
            "p92", "deagle", "ump45", "vector", "m416", "akm", "scar", "m249", "s686", "sks", "kar98k", "awm"
        };
    }

    public static class Skins
    {
        public static readonly SkinDef[] List =
        {
            // Thường: màu trơn, rằn ri đơn giản.
            new SkinDef { Id = "desert-sand", Name = "Cát sa mạc", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#c2a878", Metalness = 0.15, Roughness = 0.8 } },
            new SkinDef { Id = "olive-drab", Name = "Xanh ô liu", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#55603f", Metalness = 0.15, Roughness = 0.75 } },
            new SkinDef { Id = "arctic-white", Name = "Trắng Bắc Cực", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#e4e8ec", Metalness = 0.1, Roughness = 0.7 } },
            new SkinDef { Id = "gunmetal", Name = "Thép xám", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#4a4f57", Metalness = 0.75, Roughness = 0.35 } },
            new SkinDef { Id = "navy-blue", Name = "Xanh hải quân", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#23395b", Metalness = 0.3, Roughness = 0.55 } },
            new SkinDef { Id = "rust-red", Name = "Gỉ sét", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#8a3b24", Metalness = 0.35, Roughness = 0.85 } },
            new SkinDef { Id = "woodland-camo", Name = "Rằn ri rừng", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Camo, Palette = new List<string> { "#3f4a2c", "#6b6a3a", "#2a2419", "#8a7d52" } } },
            new SkinDef { Id = "urban-camo", Name = "Rằn ri phố", Rarity = SkinRarity.Common, Finish = new SkinFinish { Kind = SkinFinishKind.Camo, Palette = new List<string> { "#5c5f63", "#8d9094", "#2e3033", "#b8babd" } } },
            new SkinDef { Id = "p92-bronze", Name = "P92 Đồng thau", Rarity = SkinRarity.Common, Weapon = "p92", Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#9b7340", Metalness = 0.8, Roughness = 0.4 } },
            new SkinDef { Id = "ump45-slate", Name = "UMP45 Đá phiến", Rarity = SkinRarity.Common, Weapon = "ump45", Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#3b4450", Metalness = 0.2, Roughness = 0.7 } },
            new SkinDef { Id = "sks-birch", Name = "SKS Gỗ bạch dương", Rarity = SkinRarity.Common, Weapon = "sks", Finish = new SkinFinish { Kind = SkinFinishKind.Solid, Color = "#c9ab7c", Metalness = 0.05, Roughness = 0.6 } },

            // Hiếm: hoa văn, chuyển màu.
            new SkinDef { Id = "tiger-stripe", Name = "Vằn hổ", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Tiger, Colors = new List<string> { "#c9822b", "#1b1510" } } },
            new SkinDef { Id = "digital-desert", Name = "Số hoá sa mạc", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Digital, Colors = new List<string> { "#c8b08a", "#9c8360", "#6e5a3f", "#e0cfae" } } },
            new SkinDef { Id = "hex-teal", Name = "Tổ ong ngọc bích", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Hex, Colors = new List<string> { "#0f3d3e", "#2bb3a3" } } },
            new SkinDef { Id = "sunset-fade", Name = "Hoàng hôn", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Gradient, From = "#ff7a45", To = "#6b2d8f" } },
            new SkinDef { Id = "tide-fade", Name = "Thuỷ triều", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Gradient, From = "#0b3d6b", To = "#4fd1c5" } },
            new SkinDef { Id = "m416-carbon", Name = "M416 Sợi carbon", Rarity = SkinRarity.Rare, Weapon = "m416", Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Carbon, Colors = new List<string> { "#1a1b1e", "#3a3d42" } } },
            new SkinDef { Id = "akm-siberia", Name = "AKM Rằn ri Siberia", Rarity = SkinRarity.Rare, Weapon = "akm", Finish = new SkinFinish { Kind = SkinFinishKind.Camo, Palette = new List<string> { "#dfe4e8", "#9aa3ab", "#5b646c", "#c4cbd1" } } },
            new SkinDef { Id = "vector-circuit", Name = "Vector Mạch điện", Rarity = SkinRarity.Rare, Weapon = "vector", Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Digital, Colors = new List<string> { "#0c1a12", "#1f6f43", "#35c27a", "#0f2f1f" } } },
            new SkinDef { Id = "woodland-m81", Name = "Woodland Camo", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Woodland, Colors = new List<string> { "#7a6f45", "#3e4f2a", "#5b4430", "#16140f" } } },
            new SkinDef { Id = "desert-storm", Name = "Desert Storm", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Chip, Colors = new List<string> { "#d6c29a", "#9e8257", "#b9a37a", "#1b1712", "#f3eee4" } } },
            new SkinDef { Id = "urban-digital", Name = "Urban Digital", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Marpat, Colors = new List<string> { "#7d8288", "#4f545a", "#a9adb2", "#2d3034" } } },
            new SkinDef { Id = "arctic-snow", Name = "Arctic Snow", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Snow, Colors = new List<string> { "#eef2f6", "#a7b6c6", "#5f7184" } } },
            new SkinDef { Id = "carbon-fiber", Name = "Carbon Fiber", Rarity = SkinRarity.Rare, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Carbon, Colors = new List<string> { "#121316", "#2f3238" } } },
            new SkinDef { Id = "s686-engraved", Name = "S686 Chạm bạc", Rarity = SkinRarity.Rare, Weapon = "s686", Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Damascus, Colors = new List<string> { "#6e7176", "#c8ccd1" } } },

            // Sử thi: kim loại đặc biệt, hoa văn đậm.
            new SkinDef { Id = "damascus", Name = "Thép Damascus", Rarity = SkinRarity.Epic, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Damascus, Colors = new List<string> { "#2d2f33", "#9ea4ab", "#5d6268" } } },
            new SkinDef { Id = "chrome", Name = "Gương chrome", Rarity = SkinRarity.Epic, Finish = new SkinFinish { Kind = SkinFinishKind.Chrome } },
            new SkinDef { Id = "crimson-carbon", Name = "Carbon đỏ thẫm", Rarity = SkinRarity.Epic, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Carbon, Colors = new List<string> { "#1a0d0f", "#8e1b24" } } },
            new SkinDef { Id = "scar-toxic", Name = "SCAR Độc tố", Rarity = SkinRarity.Epic, Weapon = "scar", Finish = new SkinFinish { Kind = SkinFinishKind.Gradient, From = "#101510", To = "#8cff3f" } },
            new SkinDef { Id = "kar98k-royal", Name = "Kar98k Hoàng gia", Rarity = SkinRarity.Epic, Weapon = "kar98k", Finish = new SkinFinish { Kind = SkinFinishKind.Gradient, From = "#2a0f3d", To = "#c9a14a" } },
            new SkinDef { Id = "m249-violet-hex", Name = "M249 Tổ ong tím", Rarity = SkinRarity.Epic, Weapon = "m249", Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Hex, Colors = new List<string> { "#1c0f2e", "#9b5cff" } } },
            new SkinDef { Id = "deagle-gold-tiger", Name = "Deagle Hổ vàng", Rarity = SkinRarity.Epic, Weapon = "deagle", Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Tiger, Colors = new List<string> { "#e3b341", "#221607" } } },

            // Huyền thoại: vàng ròng, neon phát sáng.
            new SkinDef { Id = "gold", Name = "Hoàng kim", Rarity = SkinRarity.Legendary, Finish = new SkinFinish { Kind = SkinFinishKind.Gold } },
            new SkinDef { Id = "neon-tsunami", Name = "Neon Sóng Thần", Rarity = SkinRarity.Legendary, Finish = new SkinFinish { Kind = SkinFinishKind.Neon, Color = "#22e4ff", Glow = 1.6 } },
            new SkinDef { Id = "awm-dragon", Name = "AWM Long Thần", Rarity = SkinRarity.Legendary, Weapon = "awm", Finish = new SkinFinish { Kind = SkinFinishKind.Neon, Color = "#ff3b3b", Glow = 1.8 } },
            new SkinDef { Id = "akm-inferno", Name = "AKM Hoả Ngục", Rarity = SkinRarity.Legendary, Weapon = "akm", Finish = new SkinFinish { Kind = SkinFinishKind.Neon, Color = "#ff8a1f", Glow = 1.7 } },
            new SkinDef { Id = "damascus-steel", Name = "Damascus Steel", Rarity = SkinRarity.Legendary, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Damascus, Colors = new List<string> { "#16181c", "#c9cfd6", "#3f5f93", "#b0884a", "#7d848c" } } },
            new SkinDef { Id = "gold-plated", Name = "Gold Plated", Rarity = SkinRarity.Legendary, Finish = new SkinFinish { Kind = SkinFinishKind.Pattern, Pattern = SkinPattern.Filigree, Colors = new List<string> { "#e8b83e", "#8a5d12", "#fff1b8" } } },
            new SkinDef { Id = "neon-cyberpunk", Name = "Neon Cyberpunk", Rarity = SkinRarity.Legendary, Finish = new SkinFinish { Kind = SkinFinishKind.Neon, Color = "#ff2fd6", Glow = 1.7, Accent = "#22e4ff" } },
            new SkinDef { Id = "m416-glacier", Name = "M416 Băng Hà", Rarity = SkinRarity.Legendary, Weapon = "m416", Finish = new SkinFinish { Kind = SkinFinishKind.Neon, Color = "#9fd8ff", Glow = 1.4 } },
        };

        public static readonly IReadOnlyDictionary<string, SkinDef> ById = BuildMap(List, s => s.Id);

        /** Skin theo độ hiếm, dùng cho quay gacha. */
        public static readonly IReadOnlyDictionary<SkinRarity, List<SkinDef>> ByRarity = BuildByRarity(List);

        private static IReadOnlyDictionary<string, T> BuildMap<T>(T[] items, Func<T, string> key)
        {
            var map = new Dictionary<string, T>();
            foreach (var item in items) map[key(item)] = item;
            return map;
        }

        private static Dictionary<SkinRarity, List<SkinDef>> BuildByRarity(SkinDef[] items)
        {
            var map = new Dictionary<SkinRarity, List<SkinDef>>();
            foreach (var r in SkinRarities.List) map[r] = new List<SkinDef>();
            foreach (var s in items) map[s.Rarity].Add(s);
            return map;
        }

        /** Skin này lắp được lên khẩu này không. */
        public static bool SkinFitsWeapon(string skinId, string weaponId)
        {
            if (!ById.TryGetValue(skinId, out var s)) return false;
            if (Array.IndexOf(SkinWeaponIds.List, weaponId) < 0) return false;
            return s.Weapon == null || s.Weapon == weaponId;
        }
    }

    // ------------------------------------------------------------------ Gacha

    public static class Gacha
    {
        public const int Cost1 = 100;
        public const int Cost10 = 900;
        /** Trong mỗi chừng này lượt chắc chắn có ít nhất một skin sử thi trở lên. */
        public const int EpicPity = 10;
        /** Trong mỗi chừng này lượt chắc chắn có một skin huyền thoại. */
        public const int LegendaryPity = 60;
        public static int Cost(int count) => count == 10 ? Cost10 : Cost1;
    }

    public sealed class PityState
    {
        public int SinceEpic;
        public int SinceLegendary;
    }

    public sealed class RollResult
    {
        public string SkinId;
        public SkinRarity Rarity;
    }

    public sealed class RollOutcome
    {
        public RollResult Result;
        public PityState Pity;
    }

    public sealed class RollSkinsResult
    {
        public IReadOnlyList<RollResult> Results;
        public PityState Pity;
    }

    public static class GachaRoll
    {
        /** Một lượt quay. Trả về kết quả và bộ đếm bảo hiểm mới (không sửa bộ đếm cũ). */
        public static RollOutcome RollOnce(PityState pity, Func<double> rng)
        {
            SkinRarity[] pool = SkinRarities.List;
            // Lượt này là lượt thứ 60 liền chưa ra huyền thoại: chắc chắn huyền thoại.
            if (pity.SinceLegendary + 1 >= Gacha.LegendaryPity) pool = new SkinRarity[] { SkinRarity.Legendary };
            // Lượt thứ 10 liền chưa ra sử thi+: chỉ còn sử thi hoặc huyền thoại (giữ đúng tỷ lệ giữa hai loại).
            else if (pity.SinceEpic + 1 >= Gacha.EpicPity) pool = new SkinRarity[] { SkinRarity.Epic, SkinRarity.Legendary };
            var rarity = PickWeighted(pool, rng());
            var list = Skins.ByRarity[rarity];
            int idx = Math.Min(list.Count - 1, (int)Math.Floor(rng() * list.Count));
            var skin = list[idx];
            var rank = Rarity.Rank(rarity);
            return new RollOutcome
            {
                Result = new RollResult { SkinId = skin.Id, Rarity = rarity },
                Pity = new PityState
                {
                    SinceEpic = rank >= Rarity.Rank(SkinRarity.Epic) ? 0 : pity.SinceEpic + 1,
                    SinceLegendary = rarity == SkinRarity.Legendary ? 0 : pity.SinceLegendary + 1,
                },
            };
        }

        /** Quay nhiều lượt liền (1 hoặc 10), bộ đếm bảo hiểm chuyền qua từng lượt. */
        public static RollSkinsResult RollSkins(int count, PityState pity, Func<double> rng)
        {
            var results = new List<RollResult>(count);
            var state = new PityState { SinceEpic = Math.Max(0, pity.SinceEpic), SinceLegendary = Math.Max(0, pity.SinceLegendary) };
            for (int i = 0; i < count; i++)
            {
                var out_ = RollOnce(state, rng);
                results.Add(out_.Result);
                state = out_.Pity;
            }
            return new RollSkinsResult { Results = results, Pity = state };
        }

        private static SkinRarity PickWeighted(SkinRarity[] rarities, double r)
        {
            double total = 0;
            foreach (var k in rarities) total += Rarity.Value[k].Weight;
            double x = r * total;
            foreach (var k in rarities)
            {
                x -= Rarity.Value[k].Weight;
                if (x < 0) return k;
            }
            return rarities[rarities.Length - 1];
        }
    }
}
