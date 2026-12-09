using System;
using System.Collections.Generic;
using TenTides.Core.Weapons;

namespace TenTides.UI
{
    /// <summary>Các tab của cửa hàng trong trận (phím B).</summary>
    public enum BuyTab
    {
        Guns = 0,
        Sights = 1,
        Attachments = 2,
        Ammo = 3,
        Gear = 4,
        Outfit = 5,
    }

    /// <summary>Một dòng trong cửa hàng. <see cref="Id"/> là đúng chuỗi gửi lên server (BattleBuyMessage.item).</summary>
    public sealed class BuyItem
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        /// <summary>Dòng phụ nhỏ dưới tên (sát thương, phóng đại, phụ kiện lắp được…).</summary>
        public string Sub = string.Empty;
        /// <summary>0 = miễn phí.</summary>
        public int Price;
        /// <summary>Tiêu đề nhóm trong tab ("Súng trường", "Giáp và mũ"…).</summary>
        public string Section = string.Empty;
        /// <summary>"armor" hoặc "helmet" cho món có cấp, để biết món đang mặc; còn lại rỗng.</summary>
        public string EquipKind = string.Empty;
        public int Level;
    }

    /// <summary>Thông tin một loại đạn (bên gọi lấy từ WeaponTables.Ammo; UI không đọc JSON).</summary>
    public struct BuyAmmoInfo
    {
        public string Id;
        public string Name;
        public int Pack;
        public int Price;
    }

    /// <summary>Một bậc giáp hoặc mũ.</summary>
    public readonly struct BuyArmorTier
    {
        public readonly int Level;
        public readonly string Name;
        public readonly double Absorb;
        public readonly int Durability;
        public readonly int Price;

        public BuyArmorTier(int level, string name, double absorb, int durability, int price)
        {
            Level = level; Name = name; Absorb = absorb; Durability = durability; Price = price;
        }
    }

    /// <summary>Đồ ném / gài, hồi máu: bảng nhỏ không có trong Tables/*.json nên giữ ở đây (đối chiếu trong test).</summary>
    public readonly struct BuyConsumable
    {
        public readonly string Id;
        public readonly string Name;
        public readonly int Price;
        public readonly int Max;
        public readonly int Amount;
        public readonly int Cap;
        public readonly double Seconds;

        public BuyConsumable(string id, string name, int price, int max, int amount = 0, int cap = 0, double seconds = 0)
        {
            Id = id; Name = name; Price = price; Max = max; Amount = amount; Cap = cap; Seconds = seconds;
        }
    }

    /// <summary>
    /// Bảng giá và mô tả cho tab "Giáp · ném · hồi máu" và "Trang phục", chép từ nội dung web.
    /// // TS: packages/content/src/battleItems.ts dòng 407–441 (THROWABLES, ARMOR, HELMETS, HEALS, OUTFITS).
    /// Giáp, mũ, đồ ném cũng có trong Assets/Data/Tables (armor.json, helmets.json, throwables.json); test đối chiếu để bắt lệch.
    /// </summary>
    public static class BattleShopData
    {
        public static readonly BuyArmorTier[] Armor =
        {
            new BuyArmorTier(1, "Áo giáp cấp 1", 0.3, 200, 400),
            new BuyArmorTier(2, "Áo giáp cấp 2", 0.4, 220, 900),
            new BuyArmorTier(3, "Áo giáp cấp 3", 0.55, 250, 0),
        };

        public static readonly BuyArmorTier[] Helmets =
        {
            new BuyArmorTier(1, "Mũ cấp 1", 0.3, 80, 300),
            new BuyArmorTier(2, "Mũ cấp 2", 0.4, 150, 700),
            new BuyArmorTier(3, "Mũ cấp 3", 0.55, 230, 0),
        };

        public static readonly BuyConsumable[] Throwables =
        {
            new BuyConsumable("frag", "Lựu đạn", 300, 4),
            new BuyConsumable("smoke", "Bom khói", 200, 4),
            new BuyConsumable("flash", "Bom choáng", 250, 3),
            new BuyConsumable("mine", "Mìn", 450, 3),
        };

        public static readonly BuyConsumable[] Heals =
        {
            new BuyConsumable("bandage", "Băng gạc", 100, 10, 15, 75, 2.5),
            new BuyConsumable("medkit", "Hộp cứu thương", 600, 3, 100, 100, 6.0),
        };

        public static readonly KeyValuePair<string, string>[] Outfits =
        {
            new KeyValuePair<string, string>("woodland", "Rừng rậm"),
            new KeyValuePair<string, string>("desert", "Sa mạc"),
            new KeyValuePair<string, string>("urban", "Thành phố"),
            new KeyValuePair<string, string>("digital", "Kỹ thuật số"),
            new KeyValuePair<string, string>("snow", "Tuyết"),
            new KeyValuePair<string, string>("ghillie", "Ghillie (nấp cỏ)"),
        };

        /// <summary>Thứ tự nhóm súng trong tab Súng (thứ tự xuất hiện đầu tiên trong WEAPONS của web).</summary>
        public static readonly string[] ClassOrder = { "pistol", "smg", "ar", "lmg", "shotgun", "dmr", "sniper", "launcher" };

        /// <summary>
        /// Nhãn nhóm súng. // TS: BattleHud.tsx dòng 71.
        /// </summary>
        public static string ClassLabel(string cls)
        {
            switch (cls)
            {
                case "pistol": return "Súng lục";
                case "smg": return "Tiểu liên";
                case "ar": return "Súng trường";
                case "lmg": return "Súng máy";
                case "dmr": return "Súng bắn tỉa bán tự động";
                case "sniper": return "Súng bắn tỉa";
                case "shotgun": return "Shotgun";
                case "launcher": return "Chống tăng";
                default: return cls ?? string.Empty;
            }
        }

        /// <summary>Tên tab hiển thị. // TS: BattleHud.tsx dòng 806–813.</summary>
        public static string TabLabel(BuyTab tab)
        {
            switch (tab)
            {
                case BuyTab.Guns: return "Súng";
                case BuyTab.Sights: return "Ống ngắm";
                case BuyTab.Attachments: return "Phụ kiện";
                case BuyTab.Ammo: return "Đạn";
                case BuyTab.Gear: return "Giáp · ném · hồi máu";
                default: return "Trang phục";
            }
        }

        /// <summary>Ghi chú cuối mỗi tab (có chữ thì hiện). // TS: BattleHud.tsx dòng 825, 836, 843.</summary>
        public static string TabNote(BuyTab tab)
        {
            switch (tab)
            {
                case BuyTab.Guns:
                    return "M249, AWM và giáp, mũ cấp 3 chỉ có trong Kho vũ khí, trên tàu và ở bãi mìn. Mua súng được tặng 2 băng đạn.";
                case BuyTab.Attachments:
                    return "Mua hay nhặt phụ kiện thì tự lắp lên khẩu đang cầm (hoặc khẩu hợp còn trống chỗ), món cũ cùng chỗ rơi xuống đất. Băng mở rộng thay nhanh chỉ nhặt được ở kho vũ khí.";
                case BuyTab.Sights:
                    return "Mua hay nhặt ống ngắm thì tự lắp lên khẩu đang cầm (hoặc khẩu hợp nhất), ống cũ rơi xuống đất. Ống 8x chỉ nhặt được ở kho vũ khí, trên tàu. Ống 15x lắp được cho súng bắn tỉa tầm xa (DMR trở lên), ống 20x chỉ cho súng bắn tỉa; súng trường, súng máy tối đa 8x. Shift khi nhìn qua ống để nín thở (giữ vững tay). Có ống kính thì PageUp/PageDown chỉnh cự ly ngắm (đạn rơi theo quỹ đạo, bắn xa phải ngắm cao hơn hoặc dùng vạch bù).";
                default:
                    return string.Empty;
            }
        }

        public static string AttachmentSlotLabel(string slot)
        {
            switch (slot)
            {
                case "muzzle": return "Đầu nòng";
                case "grip": return "Tay cầm";
                case "mag": return "Băng đạn";
                case "stock": return "Báng";
                default: return slot ?? string.Empty;
            }
        }
    }

    /// <summary>
    /// Danh mục hàng của cửa hàng, dựng từ bảng súng / phụ kiện / ống ngắm / đạn.
    /// // TS: apps/client/src/game/battle/BattleHud.tsx dòng 757–884 (BuyMenu).
    /// </summary>
    public sealed class BuyCatalog
    {
        private readonly Dictionary<BuyTab, List<BuyItem>> _items = new Dictionary<BuyTab, List<BuyItem>>();

        public IReadOnlyList<BuyItem> Items(BuyTab tab)
        {
            return _items.TryGetValue(tab, out List<BuyItem> list) ? list : (IReadOnlyList<BuyItem>)Array.Empty<BuyItem>();
        }

        public int TotalCount
        {
            get
            {
                int n = 0;
                foreach (KeyValuePair<BuyTab, List<BuyItem>> kv in _items) n += kv.Value.Count;
                return n;
            }
        }

        /// <summary>Súng thuộc danh sách WEAPONS của web (loại súng chi viện như minigun, tow).</summary>
        public static bool IsMainWeapon(WeaponDef def) => def != null && (def.Price > 0 || def.Rare);

        public static BuyCatalog Build(WeaponCatalog catalog, IReadOnlyList<BuyAmmoInfo> ammo)
        {
            var c = new BuyCatalog();
            if (catalog == null)
            {
                return c;
            }

            var main = new List<WeaponDef>();
            foreach (KeyValuePair<string, WeaponDef> kv in catalog.Weapons)
            {
                if (IsMainWeapon(kv.Value)) main.Add(kv.Value);
            }

            c.BuildGuns(main);
            c.BuildSights(catalog, main);
            c.BuildAttachments(catalog, main);
            c.BuildAmmo(main, ammo);
            c.BuildGear();
            c.BuildOutfits();
            return c;
        }

        private List<BuyItem> ListOf(BuyTab tab)
        {
            if (!_items.TryGetValue(tab, out List<BuyItem> list))
            {
                list = new List<BuyItem>();
                _items[tab] = list;
            }

            return list;
        }

        private void BuildGuns(List<WeaponDef> main)
        {
            List<BuyItem> list = ListOf(BuyTab.Guns);
            foreach (string cls in BattleShopData.ClassOrder)
            {
                foreach (WeaponDef w in main)
                {
                    if (w.Class != cls || w.Price <= 0) continue;
                    string dmg = Num(w.Damage) + (w.Pellets > 1 ? "×" + w.Pellets : "");
                    list.Add(new BuyItem
                    {
                        Id = w.Id,
                        Name = w.Name,
                        Price = w.Price,
                        Section = BattleShopData.ClassLabel(cls),
                        Sub = dmg + " sát thương · " + Num(w.Rpm) + " phát/phút · băng " + w.Mag + " · đạn bay " + Num(w.Velocity) + " m/s",
                    });
                }
            }
        }

        private void BuildSights(WeaponCatalog catalog, List<WeaponDef> main)
        {
            List<BuyItem> list = ListOf(BuyTab.Sights);
            foreach (string id in catalog.SightOrder)
            {
                if (!catalog.Sights.TryGetValue(id, out SightDef s) || s.Price <= 0) continue;
                int fitsAll = 0;
                var names = new List<string>();
                foreach (WeaponDef w in main)
                {
                    if (!Fitting.SightFits(id, w, catalog)) continue;
                    fitsAll++;
                    if (w.Price > 0) names.Add(w.Name);
                }

                string fits = fitsAll == main.Count ? "mọi súng" : string.Join(", ", names);
                list.Add(new BuyItem
                {
                    Id = "sight:" + id,
                    Name = s.Name,
                    Price = s.Price,
                    Sub = "phóng " + Num(s.Zoom) + "x · " + (s.Scope ? "ống kính" : "kính phản xạ") + " · lắp cho " + fits,
                });
            }
        }

        private void BuildAttachments(WeaponCatalog catalog, List<WeaponDef> main)
        {
            List<BuyItem> list = ListOf(BuyTab.Attachments);
            foreach (string slot in new[] { "muzzle", "grip", "mag", "stock" })
            {
                foreach (string id in catalog.AttachmentOrder)
                {
                    if (!catalog.Attachments.TryGetValue(id, out AttachmentDef a) || a.Slot != slot || a.Price <= 0) continue;
                    var fits = new List<string>();
                    foreach (WeaponDef w in main)
                    {
                        if (w.Price > 0 && Fitting.AttachmentFits(id, w, catalog)) fits.Add(w.Name);
                    }

                    string desc = AttachmentDesc(a);
                    list.Add(new BuyItem
                    {
                        Id = "att:" + id,
                        Name = a.Name,
                        Price = a.Price,
                        Section = BattleShopData.AttachmentSlotLabel(slot),
                        Sub = desc + " · lắp cho " + (fits.Count > 5 ? fits.Count + " khẩu" : string.Join(", ", fits)),
                    });
                }
            }
        }

        /// <summary>Mô tả ngắn: bản xuất sang C# chưa mang trường desc của web, nên dựng từ hệ số.</summary>
        public static string AttachmentDesc(AttachmentDef a)
        {
            var parts = new List<string>();
            if (a.RecoilV.HasValue && a.RecoilV.Value < 1) parts.Add("giảm " + Pct(1 - a.RecoilV.Value) + "% giật dọc");
            if (a.RecoilH.HasValue && a.RecoilH.Value < 1) parts.Add("giảm " + Pct(1 - a.RecoilH.Value) + "% giật ngang");
            if (a.Spread.HasValue && a.Spread.Value < 1) parts.Add("chụm hơn " + Pct(1 - a.Spread.Value) + "%");
            if (a.MagBonus.HasValue && a.MagBonus.Value > 0) parts.Add("thêm khoảng " + Pct(a.MagBonus.Value) + "% đạn mỗi băng");
            if (a.Reload.HasValue && a.Reload.Value < 1) parts.Add("thay đạn nhanh hơn " + Pct(1 - a.Reload.Value) + "%");
            if (a.ProneRecoil.HasValue && a.ProneRecoil.Value < 1) parts.Add("nằm sấp giảm " + Pct(1 - a.ProneRecoil.Value) + "% giật");
            if (a.Suppressed) parts.Add("tiếng súng nhỏ");
            else if (a.Flashless) parts.Add("không loé lửa");
            if (a.DualMag) parts.Add("lật băng nhanh gấp đôi");
            return parts.Count == 0 ? "phụ kiện" : string.Join(", ", parts);
        }

        private void BuildAmmo(List<WeaponDef> main, IReadOnlyList<BuyAmmoInfo> ammo)
        {
            if (ammo == null) return;
            List<BuyItem> list = ListOf(BuyTab.Ammo);
            for (int i = 0; i < ammo.Count; i++)
            {
                BuyAmmoInfo a = ammo[i];
                var users = new List<string>();
                foreach (WeaponDef w in main)
                {
                    if (w.Ammo == a.Id) users.Add(w.Name);
                }

                list.Add(new BuyItem
                {
                    Id = "ammo:" + a.Id,
                    Name = a.Name,
                    Price = a.Price,
                    Sub = a.Pack + " viên · dùng cho " + string.Join(", ", users),
                });
            }
        }

        private void BuildGear()
        {
            List<BuyItem> list = ListOf(BuyTab.Gear);
            foreach (BuyArmorTier a in BattleShopData.Armor)
            {
                if (a.Price <= 0) continue;
                list.Add(new BuyItem
                {
                    Id = "armor:" + a.Level,
                    Name = a.Name,
                    Price = a.Price,
                    Section = "Giáp và mũ",
                    Sub = "chặn " + Pct(a.Absorb) + "% sát thương thân",
                    EquipKind = "armor",
                    Level = a.Level,
                });
            }

            foreach (BuyArmorTier h in BattleShopData.Helmets)
            {
                if (h.Price <= 0) continue;
                list.Add(new BuyItem
                {
                    Id = "helmet:" + h.Level,
                    Name = h.Name,
                    Price = h.Price,
                    Section = "Giáp và mũ",
                    Sub = "chặn " + Pct(h.Absorb) + "% sát thương đầu",
                    EquipKind = "helmet",
                    Level = h.Level,
                });
            }

            foreach (BuyConsumable t in BattleShopData.Throwables)
            {
                list.Add(new BuyItem { Id = t.Id, Name = t.Name, Price = t.Price, Section = "Ném, gài", Sub = "mang tối đa " + t.Max });
            }

            foreach (BuyConsumable h in BattleShopData.Heals)
            {
                list.Add(new BuyItem
                {
                    Id = h.Id,
                    Name = h.Name,
                    Price = h.Price,
                    Section = "Hồi máu",
                    Sub = "+" + h.Amount + " máu (tối đa " + h.Cap + ") · " + Num(h.Seconds) + "s",
                });
            }
        }

        private void BuildOutfits()
        {
            List<BuyItem> list = ListOf(BuyTab.Outfit);
            foreach (KeyValuePair<string, string> o in BattleShopData.Outfits)
            {
                list.Add(new BuyItem { Id = "outfit:" + o.Key, Name = o.Value, Price = 0 });
            }
        }

        private static string Num(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        private static string Pct(double v) => ((int)Math.Round(v * 100.0, MidpointRounding.AwayFromZero)).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Luật mở/mua của cửa hàng. Server vẫn là người quyết (BattleRoom.buy); đây chỉ chặn sớm để khỏi gửi gói vô ích.
    /// // TS: BattleHud.tsx dòng 762 (chỉ mở khi còn sống, phase prep hoặc battle), Shooter.tsx dòng 309–317.
    /// // TS: apps/server/src/battle/BattleRoom.ts dòng 1606–1620 (buy).
    /// </summary>
    public static class BuyRules
    {
        public const string PhasePrep = "prep";
        public const string PhaseBattle = "battle";
        /// <summary>BattleBuyMessage.item dài tối đa 40 ký tự (zod).</summary>
        public const int MaxItemLength = 40;

        public static bool CanOpen(string phase, bool alive)
        {
            return alive && (phase == PhasePrep || phase == PhaseBattle);
        }

        public const string KindBandage = "bandage";
        public const string KindMedkit = "medkit";

        /// <summary>
        /// Băng bó / túi y tế (phím 8, 9): còn món, còn sống, không ngồi xe và máu dưới mức tối đa của món đó.
        /// // TS: apps/client/src/game/battle/Shooter.tsx dòng 510–521; server BattleRoom.ts dòng 419–425.
        /// </summary>
        public static bool CanHeal(string kind, bool alive, bool inVehicle, int have, double hp)
        {
            if (!alive || inVehicle || have <= 0)
            {
                return false;
            }

            foreach (BuyConsumable h in BattleShopData.Heals)
            {
                if (h.Id == kind)
                {
                    return hp < h.Cap;
                }
            }

            return false;
        }

        public static bool IsAffordable(int price, long money) => price <= money;

        /// <summary>Hết tiền thì nút mờ đi (web: disabled khi price &gt; money).</summary>
        public static bool CanBuy(BuyItem item, long money)
        {
            return item != null && !string.IsNullOrEmpty(item.Id) && item.Id.Length <= MaxItemLength && IsAffordable(item.Price, money);
        }

        public static string PriceLabel(int price)
        {
            return price > 0 ? price.ToString(System.Globalization.CultureInfo.InvariantCulture) + "$" : "Miễn phí";
        }

        /// <summary>Số tiền kiểu vi-VN: dấu chấm ngăn nghìn.</summary>
        public static string MoneyLabel(long money)
        {
            return money.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '.') + "$";
        }
    }
}
