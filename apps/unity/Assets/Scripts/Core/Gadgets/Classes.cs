// Port packages/content/src/classes.ts: bốn lớp lính, khí tài, luật gán khí tài theo lớp và ô, hằng số khí tài.
// Bảng dựng tay ở đây (mảng và Dictionary, không UnityEngine); GadgetsTests.cs đối chiếu lại với classes.json, gadgets.json.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Gadgets
{
    /// <summary>Một khí tài (GADGETS trong classes.ts, dòng 26–34). Charges 0 = không tính lượt.</summary>
    public sealed class GadgetDef
    {
        public string Id;
        public string Name;
        public string Icon;
        public int Charges;
        public double Cooldown;
        public string Info;
    }

    /// <summary>Một lớp lính (CLASSES trong classes.ts, dòng 54–101). Outfit, SightFor có thể null.</summary>
    public sealed class ClassDef
    {
        public string Id;
        public string Name;
        public string Icon;
        public string Info;
        public string Role;
        public string[] Guns;
        public string Sight;
        public Dictionary<string, string> SightFor;
        public string Outfit;
        public string[] Extras;
        /// <summary>Khí tài ô 1, ô 2.</summary>
        public string[] Gadgets;
    }

    public static class GadgetCatalog
    {
        public static readonly string[] GadgetIdList = { "syringe", "m203", "binoculars", "ammobox", "sandbag", "repair", "atmine" };

        public static readonly IReadOnlyDictionary<string, GadgetDef> All = new Dictionary<string, GadgetDef>
        {
            ["syringe"] = new GadgetDef { Id = "syringe", Name = "Bơm tiêm Adrenaline", Icon = "💉", Charges = 3, Cooldown = 20, Info = "Chuột trái: chạy nhanh +25% trong 10 giây" },
            ["m203"] = new GadgetDef { Id = "m203", Name = "Phóng lựu M203", Icon = "⊕", Charges = 4, Cooldown = 2.4, Info = "Chuột trái: bắn lựu đạn 40 mm theo đường cong, phá tường ~50 m" },
            ["binoculars"] = new GadgetDef { Id = "binoculars", Name = "Ống nhòm", Icon = "⌖", Charges = 0, Cooldown = 1.5, Info = "Chuột phải: nhìn xa · chuột trái: đánh dấu địch, xe cho cả đội 15 giây" },
            ["ammobox"] = new GadgetDef { Id = "ammobox", Name = "Hộp tiếp đạn", Icon = "▤", Charges = 2, Cooldown = 3, Info = "Chuột trái: đặt xuống, đồng đội đứng gần được nạp đạn, lựu đạn dần; ai dưới 70 máu trong 4 m, ngừng giao tranh 2 s thì được hồi +10 máu/giây (tới 70)" },
            ["sandbag"] = new GadgetDef { Id = "sandbag", Name = "Bờ bao cát", Icon = "▬", Charges = 3, Cooldown = 1.2, Info = "Chuột trái: dựng công sự chắn đạn trước mặt (bị bắn, nổ thì vỡ)" },
            ["repair"] = new GadgetDef { Id = "repair", Name = "Mỏ lết sửa xe", Icon = "🔧", Charges = 0, Cooldown = 0, Info = "Giữ chuột trái cạnh xe phe mình bị hư để sửa" },
            ["atmine"] = new GadgetDef { Id = "atmine", Name = "Mìn chống tăng", Icon = "◉", Charges = 3, Cooldown = 1, Info = "Chuột trái: chôn mìn, chỉ nổ khi xe địch cán qua" },
        };

        public static GadgetDef Get(string id) => id != null && All.TryGetValue(id, out var d) ? d : null;
    }

    public static class ClassCatalog
    {
        public static readonly string[] SoldierClassIds = { "assault", "recon", "support", "engineer" };

        public static readonly IReadOnlyDictionary<string, ClassDef> All = new Dictionary<string, ClassDef>
        {
            ["assault"] = new ClassDef
            {
                Id = "assault", Name = "Đột Kích", Icon = "▲", Role = "rifle",
                Info = "M416 / AKM / SCAR-L · Adrenaline, phóng lựu M203",
                Guns = new[] { "m416", "akm", "scar" }, Sight = "reddot",
                Extras = new[] { "frag", "bandage", "bandage" }, Gadgets = new[] { "syringe", "m203" },
            },
            ["recon"] = new ClassDef
            {
                Id = "recon", Name = "Bắn Tỉa", Icon = "◎", Role = "sniper",
                Info = "Kar98k / SKS / AWM ống 4x–20x · Ghillie, ống nhòm",
                Guns = new[] { "kar98k", "sks", "awm" }, Sight = "x8", SightFor = new Dictionary<string, string> { ["sks"] = "x4" },
                Outfit = "ghillie", Extras = new[] { "smoke", "bandage" }, Gadgets = new[] { "binoculars" },
            },
            ["support"] = new ClassDef
            {
                Id = "support", Name = "Quân Nhu", Icon = "■", Role = "support",
                Info = "M249 / DP-28 · Hộp tiếp đạn (kiêm hồi máu đồng đội tới 70), bờ bao cát",
                Guns = new[] { "m249", "dp28" }, Sight = "holo",
                Extras = new[] { "smoke", "bandage", "bandage" }, Gadgets = new[] { "ammobox", "sandbag" },
            },
            ["engineer"] = new ClassDef
            {
                Id = "engineer", Name = "Kỹ Thuật", Icon = "✹", Role = "antitank",
                Info = "Vector / UMP45 + RPG-7 (hoặc IGLA phòng không) · Mỏ lết sửa xe, mìn chống tăng",
                Guns = new[] { "vector", "ump45" }, Sight = "reddot",
                Extras = new[] { "rpg7", "ammo:rocket:4", "bandage", "bandage" }, Gadgets = new[] { "repair", "atmine" },
            },
        };

        public static bool IsSoldierClass(string c) => c != null && Array.IndexOf(SoldierClassIds, c) >= 0;

        public static ClassDef Get(string c) => c != null && All.TryGetValue(c, out var d) ? d : null;

        /// <summary>Lớp lính của một vai trò máy / lựa chọn hồi sinh (classOfRole, dòng 108–110).</summary>
        public static string ClassOfRole(string role) =>
            role == "sniper" ? "recon" : role == "support" ? "support" : role == "antitank" || role == "tanker" ? "engineer" : "assault";

        /// <summary>Đồ mang theo: Kỹ Thuật đổi RPG-7 thành IGLA và tên lửa 4 thành 2 quả (launcherExtras, dòng 116–121).</summary>
        public static string[] LauncherExtras(string[] extras, bool aa)
        {
            if (!aa) return (string[])extras.Clone();
            var o = new string[extras.Length];
            for (int i = 0; i < extras.Length; i++)
            {
                string e = extras[i];
                o[i] = e == "rpg7" ? "igla" : e.StartsWith("ammo:rocket", StringComparison.Ordinal) ? "ammo:missile:2" : e;
            }
            return o;
        }

        /// <summary>Ống ngắm cho khẩu `gun` của lớp (classSight, dòng 122–124).</summary>
        public static string ClassSight(ClassDef c, string gun)
        {
            if (c.SightFor != null && c.SightFor.TryGetValue(gun, out var s)) return s;
            return c.Sight;
        }

        /// <summary>Khí tài ở ô "gadget1" / "gadget2" của lớp; "" nếu lớp không có ô đó (gadgetIn, dòng 127–133).</summary>
        public static string GadgetIn(string cls, string slot)
        {
            if (!IsSoldierClass(cls)) return "";
            int k = slot == "gadget1" ? 0 : slot == "gadget2" ? 1 : -1;
            if (k < 0) return "";
            var list = Get(cls).Gadgets;
            return k < list.Length ? list[k] : "";
        }
    }
}
