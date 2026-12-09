// Tiến trình quân hàm (metagame): XP theo sự kiện trong trận, 30 cấp quân hàm từ Binh Nhì
// tới Đại Tướng, thẻ tên (calling card) và huy hiệu (emblem) mở khoá theo quân hàm hoặc
// theo kho skin gacha.
// TS: packages/content/src/progression.ts dòng 13–40 (XP_AWARD, isXpKind), 49–158 (RankDef, RANKS, rankOf,
// rankDef, rankProgress), 161–258 (UnlockRule, CALLING_CARDS, EMBLEMS, isUnlocked, unlockText, canUseCard/Emblem).
// Thuần logic: không UnityEngine, không thư viện JSON, chạy được cả trong Unity lẫn dotnet test.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Meta
{
    // ------------------------------------------------------------------ XP theo sự kiện

    public enum XpKind
    {
        Kill, Headshot, Capture, Resupply, Repair, Revive, ShipDamage, Sink
    }

    public static class Xp
    {
        private static readonly IReadOnlyDictionary<XpKind, int> Award = new Dictionary<XpKind, int>
        {
            { XpKind.Kill, 100 },
            { XpKind.Headshot, 150 },
            { XpKind.Capture, 400 },
            { XpKind.Resupply, 50 },
            { XpKind.Repair, 50 },
            { XpKind.Revive, 150 },
            { XpKind.ShipDamage, 40 },
            { XpKind.Sink, 500 },
        };

        private static readonly IReadOnlyDictionary<XpKind, string> Label = new Dictionary<XpKind, string>
        {
            { XpKind.Kill, "Hạ gục" },
            { XpKind.Headshot, "Hạ gục bằng phát vào đầu" },
            { XpKind.Capture, "Chiếm cứ điểm" },
            { XpKind.Resupply, "Tiếp tế đạn" },
            { XpKind.Repair, "Sửa xe tăng" },
            { XpKind.Revive, "Hồi sinh đồng đội" },
            { XpKind.ShipDamage, "Bắn trúng tàu địch" },
            { XpKind.Sink, "Đánh chìm tàu địch" },
        };

        // Tên sự kiện khớp khóa của TS (phân hoa thường, hasOwnProperty trên XP_AWARD).
        private static readonly HashSet<string> KindNames = new HashSet<string>
        {
            "kill", "headshot", "capture", "resupply", "repair", "revive", "shipDamage", "sink"
        };

        public const int ShipDamageXpStep = 500;

        /** XP nhận được cho một sự kiện. */
        public static int Of(XpKind kind) => Award[kind];

        /** Nhãn ngắn cho dòng "+N XP" trên HUD. */
        public static string LabelOf(XpKind kind) => Label[kind];

        /** Chuỗi này có phải tên sự kiện XP không (giống hành vi isXpKind của TS). */
        public static bool IsXpKind(string name) => KindNames.Contains(name);
    }

    // ------------------------------------------------------------------ Quân hàm

    public enum RankGroup
    {
        Enlisted, Nco, Warrant, Company, Field, General
    }

    public static class RankGroupName
    {
        private static readonly IReadOnlyDictionary<RankGroup, string> Value = new Dictionary<RankGroup, string>
        {
            { RankGroup.Enlisted, "Binh sĩ" },
            { RankGroup.Nco, "Hạ sĩ quan" },
            { RankGroup.Warrant, "Chuẩn uý" },
            { RankGroup.Company, "Cấp uý" },
            { RankGroup.Field, "Cấp tá" },
            { RankGroup.General, "Cấp tướng" },
        };
        public static string Of(RankGroup g) => Value[g];
    }

    public sealed class RankDef
    {
        /** Số thứ tự 1–30 (0 là khách, không quân hàm). */
        public int Rank;
        public string Name;
        public string En;
        public RankGroup Group;
        /** Số sao trên phù hiệu. */
        public int Stars;
        /** Số vạch chữ V. */
        public int Chevrons;
        /** Bậc phụ trong cùng quân hàm (I, II, III), 0 là không chia bậc. */
        public int Grade;
        /** Tổng XP cần để lên quân hàm này. */
        public int Xp;
    }

    /** Tiến độ lên quân hàm kế. */
    public sealed class RankProgress
    {
        public int Rank;
        public double Into;
        public double Span;
        public double Ratio;
        public RankDef Next;
    }

    public static class Ranks
    {
        public static readonly RankDef[] List;
        public static readonly int MaxRank;

        static Ranks()
        {
            var seeds = new (string name, string en, RankGroup group, int stars, int chevrons, int grade)[]
            {
                ("Binh Nhì", "Private", RankGroup.Enlisted, 0, 1, 0),
                ("Binh Nhất", "Private First Class", RankGroup.Enlisted, 0, 2, 0),
                ("Hạ Sĩ I", "Corporal I", RankGroup.Nco, 0, 1, 1),
                ("Hạ Sĩ II", "Corporal II", RankGroup.Nco, 0, 1, 2),
                ("Trung Sĩ I", "Sergeant I", RankGroup.Nco, 0, 2, 1),
                ("Trung Sĩ II", "Sergeant II", RankGroup.Nco, 0, 2, 2),
                ("Thượng Sĩ I", "Staff Sergeant I", RankGroup.Nco, 0, 3, 1),
                ("Thượng Sĩ II", "Staff Sergeant II", RankGroup.Nco, 0, 3, 2),
                ("Chuẩn Uý", "Warrant Officer", RankGroup.Warrant, 0, 0, 0),
                ("Thiếu Uý I", "Second Lieutenant I", RankGroup.Company, 1, 0, 1),
                ("Thiếu Uý II", "Second Lieutenant II", RankGroup.Company, 1, 0, 2),
                ("Trung Uý I", "First Lieutenant I", RankGroup.Company, 2, 0, 1),
                ("Trung Uý II", "First Lieutenant II", RankGroup.Company, 2, 0, 2),
                ("Thượng Uý I", "Senior Lieutenant I", RankGroup.Company, 3, 0, 1),
                ("Thượng Uý II", "Senior Lieutenant II", RankGroup.Company, 3, 0, 2),
                ("Đại Uý I", "Captain I", RankGroup.Company, 4, 0, 1),
                ("Đại Uý II", "Captain II", RankGroup.Company, 4, 0, 2),
                ("Thiếu Tá I", "Major I", RankGroup.Field, 1, 0, 1),
                ("Thiếu Tá II", "Major II", RankGroup.Field, 1, 0, 2),
                ("Trung Tá I", "Lieutenant Colonel I", RankGroup.Field, 2, 0, 1),
                ("Trung Tá II", "Lieutenant Colonel II", RankGroup.Field, 2, 0, 2),
                ("Thượng Tá I", "Senior Colonel I", RankGroup.Field, 3, 0, 1),
                ("Thượng Tá II", "Senior Colonel II", RankGroup.Field, 3, 0, 2),
                ("Đại Tá I", "Colonel I", RankGroup.Field, 4, 0, 1),
                ("Đại Tá II", "Colonel II", RankGroup.Field, 4, 0, 2),
                ("Đại Tá III", "Colonel III", RankGroup.Field, 4, 0, 3),
                ("Thiếu Tướng", "Major General", RankGroup.General, 1, 0, 0),
                ("Trung Tướng", "Lieutenant General", RankGroup.General, 2, 0, 0),
                ("Thượng Tướng", "Colonel General", RankGroup.General, 3, 0, 0),
                ("Đại Tướng", "General", RankGroup.General, 4, 0, 0),
            };
            var list = new RankDef[seeds.Length];
            for (int i = 0; i < seeds.Length; i++)
            {
                var s = seeds[i];
                list[i] = new RankDef
                {
                    Rank = i + 1,
                    Name = s.name,
                    En = s.en,
                    Group = s.group,
                    Stars = s.stars,
                    Chevrons = s.chevrons,
                    Grade = s.grade,
                    Xp = (int)RankThreshold(i),
                };
            }
            List = list;
            MaxRank = list.Length;
        }

        /** XP cần cho quân hàm thứ i (0 là Binh Nhì): tăng dần, làm tròn trăm. */
        private static double RankThreshold(int i)
        {
            if (i <= 0) return 0;
            // Math.round của TS (làm tròn nửa lên): dùng JsMath để khớp bit với V8.
            return JsMath.Round((800.0 * i + 260.0 * Math.Pow(i, 2.1)) / 100.0) * 100.0;
        }

        /** Quân hàm (1–30) ứng với tổng XP. */
        public static int RankOf(double xp)
        {
            double x = (double.IsNaN(xp) || double.IsInfinity(xp)) ? 0.0 : Math.Max(0.0, xp);
            int lo = 0;
            int hi = List.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (List[mid].Xp <= x) lo = mid;
                else hi = mid - 1;
            }
            return lo + 1;
        }

        /** Thông tin quân hàm theo số thứ tự 1–30, null nếu không có (khách, máy). */
        public static RankDef RankDefOf(int rank)
        {
            if (rank < 1 || rank > List.Length) return null;
            return List[rank - 1];
        }

        public static RankProgress RankProgressOf(double xp)
        {
            int rank = RankOf(xp);
            var cur = List[rank - 1];
            RankDef next = rank < List.Length ? List[rank] : null;
            double x = Math.Max(0.0, xp);
            if (next == null) return new RankProgress { Rank = rank, Into = x - cur.Xp, Span = 0, Ratio = 1, Next = null };
            double span = next.Xp - cur.Xp;
            return new RankProgress
            {
                Rank = rank,
                Into = x - cur.Xp,
                Span = span,
                Ratio = Math.Min(1.0, (x - cur.Xp) / span),
                Next = next,
            };
        }
    }

    // ------------------------------------------------------------------ Thẻ tên, huy hiệu

    public enum UnlockKind
    {
        Free, Rank, Skins
    }

    public sealed class UnlockRule
    {
        public UnlockKind Kind;
        /** Dùng khi Kind = Rank: quân hàm cần đạt. */
        public int Rank;
        /** Dùng khi Kind = Skins: độ hiếm tối thiểu. */
        public SkinRarity Rarity;
        /** Dùng khi Kind = Skins: số skin cần sở hữu. */
        public int Count;
    }

    public enum CardPattern
    {
        Stripes, Chevrons, Grid, Rays, Waves, Camo, Stars, Circuit
    }

    public sealed class CallingCardDef
    {
        public string Id;
        public string Name;
        public UnlockRule Unlock;
        /** Nền chuyển màu, hoa văn phủ lên, màu nhấn. */
        public string From;
        public string To;
        public CardPattern Pattern;
        public string Accent;
    }

    public enum EmblemShape
    {
        Anchor, Star, Crosshair, Shield, Wings, Skull, Lightning, Crown, Wave, Dragon
    }

    public sealed class EmblemDef
    {
        public string Id;
        public string Name;
        public UnlockRule Unlock;
        public EmblemShape Shape;
        public string Color;
        /** Màu nền tròn sau hình. */
        public string Back;
    }

    public static class CallingCards
    {
        public static readonly CallingCardDef[] List =
        {
            new CallingCardDef { Id = "recruit", Name = "Tân binh", Unlock = new UnlockRule { Kind = UnlockKind.Free }, From = "#2b3a2a", To = "#4f6340", Pattern = CardPattern.Stripes, Accent = "#d8c27a" },
            new CallingCardDef { Id = "tide", Name = "Sóng triều", Unlock = new UnlockRule { Kind = UnlockKind.Free }, From = "#0b2e4f", To = "#1a7a8c", Pattern = CardPattern.Waves, Accent = "#8fe9ff" },
            new CallingCardDef { Id = "jungle", Name = "Rừng rậm", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 5 }, From = "#1d2b17", To = "#3d5a2a", Pattern = CardPattern.Camo, Accent = "#a3c46b" },
            new CallingCardDef { Id = "steel-rain", Name = "Mưa thép", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 9 }, From = "#1c2026", To = "#4b5563", Pattern = CardPattern.Chevrons, Accent = "#e5e7eb" },
            new CallingCardDef { Id = "officer", Name = "Sĩ quan", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 14 }, From = "#3a1414", To = "#7f1d1d", Pattern = CardPattern.Stars, Accent = "#facc15" },
            new CallingCardDef { Id = "command", Name = "Bộ chỉ huy", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 20 }, From = "#111827", To = "#1e3a8a", Pattern = CardPattern.Grid, Accent = "#93c5fd" },
            new CallingCardDef { Id = "marshal", Name = "Thống soái", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 27 }, From = "#2a1d05", To = "#a16207", Pattern = CardPattern.Rays, Accent = "#fde68a" },
            new CallingCardDef { Id = "collector", Name = "Nhà sưu tầm", Unlock = new UnlockRule { Kind = UnlockKind.Skins, Rarity = SkinRarity.Common, Count = 10 }, From = "#2e1065", To = "#6d28d9", Pattern = CardPattern.Chevrons, Accent = "#e9d5ff" },
            new CallingCardDef { Id = "epic-hunter", Name = "Thợ săn sử thi", Unlock = new UnlockRule { Kind = UnlockKind.Skins, Rarity = SkinRarity.Epic, Count = 3 }, From = "#3b0764", To = "#a855f7", Pattern = CardPattern.Rays, Accent = "#f5d0fe" },
            new CallingCardDef { Id = "golden-legend", Name = "Huyền thoại vàng", Unlock = new UnlockRule { Kind = UnlockKind.Skins, Rarity = SkinRarity.Legendary, Count = 1 }, From = "#3d2a00", To = "#f5b82e", Pattern = CardPattern.Rays, Accent = "#fff7d6" },
            new CallingCardDef { Id = "neon-city", Name = "Thành phố neon", Unlock = new UnlockRule { Kind = UnlockKind.Skins, Rarity = SkinRarity.Legendary, Count = 3 }, From = "#0a0420", To = "#1b0b3a", Pattern = CardPattern.Circuit, Accent = "#ff3df2" },
        };
        public static readonly IReadOnlyDictionary<string, CallingCardDef> ById = Unlock.BuildMap(List, c => c.Id);
    }

    public static class Emblems
    {
        public static readonly EmblemDef[] List =
        {
            new EmblemDef { Id = "anchor", Name = "Mỏ neo", Unlock = new UnlockRule { Kind = UnlockKind.Free }, Shape = EmblemShape.Anchor, Color = "#e8f1ff", Back = "#1b3a5c" },
            new EmblemDef { Id = "star", Name = "Sao vàng", Unlock = new UnlockRule { Kind = UnlockKind.Free }, Shape = EmblemShape.Star, Color = "#facc15", Back = "#9b1c1c" },
            new EmblemDef { Id = "wave", Name = "Ngọn sóng", Unlock = new UnlockRule { Kind = UnlockKind.Free }, Shape = EmblemShape.Wave, Color = "#7dd3fc", Back = "#0c2a44" },
            new EmblemDef { Id = "crosshair", Name = "Tâm ngắm", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 3 }, Shape = EmblemShape.Crosshair, Color = "#f87171", Back = "#1f2937" },
            new EmblemDef { Id = "shield", Name = "Khiên thép", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 8 }, Shape = EmblemShape.Shield, Color = "#cbd5e1", Back = "#334155" },
            new EmblemDef { Id = "wings", Name = "Cánh đại bàng", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 18 }, Shape = EmblemShape.Wings, Color = "#fde68a", Back = "#3f2d0a" },
            new EmblemDef { Id = "crown", Name = "Vương miện", Unlock = new UnlockRule { Kind = UnlockKind.Rank, Rank = 30 }, Shape = EmblemShape.Crown, Color = "#ffd84d", Back = "#4a1d0a" },
            new EmblemDef { Id = "skull", Name = "Đầu lâu", Unlock = new UnlockRule { Kind = UnlockKind.Skins, Rarity = SkinRarity.Epic, Count = 2 }, Shape = EmblemShape.Skull, Color = "#f4f4f5", Back = "#18181b" },
            new EmblemDef { Id = "lightning", Name = "Tia chớp", Unlock = new UnlockRule { Kind = UnlockKind.Skins, Rarity = SkinRarity.Legendary, Count = 1 }, Shape = EmblemShape.Lightning, Color = "#22e4ff", Back = "#0b1530" },
            new EmblemDef { Id = "dragon", Name = "Long thần", Unlock = new UnlockRule { Kind = UnlockKind.Skins, Rarity = SkinRarity.Legendary, Count = 2 }, Shape = EmblemShape.Dragon, Color = "#ff5a3c", Back = "#2a0a06" },
        };
        public static readonly IReadOnlyDictionary<string, EmblemDef> ById = Unlock.BuildMap(List, e => e.Id);
    }

    public static class Unlock
    {
        public static IReadOnlyDictionary<string, T> BuildMap<T>(T[] items, Func<T, string> key)
        {
            var map = new Dictionary<string, T>();
            foreach (var item in items) map[key(item)] = item;
            return map;
        }

        /** Đã đạt điều kiện mở khoá chưa. `owned` là kho skin (id skin, có thì tính một, không cộng bản trùng). */
        public static bool IsUnlocked(UnlockRule rule, int rank, IReadOnlyList<string> owned)
        {
            switch (rule.Kind)
            {
                case UnlockKind.Free: return true;
                case UnlockKind.Rank: return rank >= rule.Rank;
                case UnlockKind.Skins:
                {
                    int min = Rarity.Rank(rule.Rarity);
                    var seen = new HashSet<string>();
                    int n = 0;
                    foreach (var id in owned)
                    {
                        if (!seen.Add(id)) continue;
                        if (Skins.ById.TryGetValue(id, out var s) && Rarity.Rank(s.Rarity) >= min) n++;
                    }
                    return n >= rule.Count;
                }
                default: return false;
            }
        }

        /** Mô tả điều kiện mở khoá cho giao diện. */
        public static string UnlockText(UnlockRule rule)
        {
            switch (rule.Kind)
            {
                case UnlockKind.Free: return "Có sẵn";
                case UnlockKind.Rank:
                {
                    var d = Ranks.RankDefOf(rule.Rank);
                    return d != null ? $"Đạt quân hàm {d.Name}" : $"Đạt quân hàm {rule.Rank}";
                }
                case UnlockKind.Skins:
                {
                    string label;
                    if (rule.Rarity == SkinRarity.Common) label = "skin";
                    else if (rule.Rarity == SkinRarity.Rare) label = "skin Hiếm trở lên";
                    else if (rule.Rarity == SkinRarity.Epic) label = "skin Sử thi trở lên";
                    else label = "skin Huyền thoại";
                    return $"Sở hữu {rule.Count} {label} (Gacha)";
                }
                default: return "";
            }
        }

        /** Thẻ tên được lắp: có thật và đã mở khoá. Rỗng là thẻ mặc định. */
        public static bool CanUseCard(string cardId, int rank, IReadOnlyList<string> owned)
        {
            if (string.IsNullOrEmpty(cardId)) return true;
            return CallingCards.ById.TryGetValue(cardId, out var c) && IsUnlocked(c.Unlock, rank, owned);
        }

        /** Huy hiệu được lắp: có thật và đã mở khoá. Rỗng là không huy hiệu. */
        public static bool CanUseEmblem(string emblemId, int rank, IReadOnlyList<string> owned)
        {
            if (string.IsNullOrEmpty(emblemId)) return true;
            return Emblems.ById.TryGetValue(emblemId, out var e) && IsUnlocked(e.Unlock, rank, owned);
        }
    }
}
