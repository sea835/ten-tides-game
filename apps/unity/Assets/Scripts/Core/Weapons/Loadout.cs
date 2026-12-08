// Gunsmith: bộ lắp ráp của mỗi khẩu (đầu nòng, tay cầm, băng, báng, ống ngắm). Port từ packages/content/src/loadout.ts.
// Server kiểm tra bộ gửi lên trước khi ghi database; client liệt kê lựa chọn.
using System.Collections.Generic;

namespace TenTides.Core.Weapons
{
    public static class Loadout
    {
        /// <summary>Thứ tự các ô trong Gunsmith (LOADOUT_SLOTS).</summary>
        public static readonly string[] Slots = { "muzzle", "grip", "mag", "stock", "sight" };

        /// <summary>Tên ô hiển thị (LOADOUT_SLOT_NAME).</summary>
        public static string SlotName(string slot)
        {
            switch (slot)
            {
                case "muzzle": return "Đầu nòng";
                case "grip": return "Tay cầm";
                case "mag": return "Băng đạn";
                case "stock": return "Báng";
                case "sight": return "Kính ngắm";
                default: return slot;
            }
        }

        /// <summary>Lựa chọn lắp được vào ô `slot` của khẩu `weaponId` (không gồm "để trống"), theo thứ tự catalog.</summary>
        public static List<string> Options(string weaponId, string slot, WeaponCatalog c)
        {
            var list = new List<string>();
            if (!c.Weapons.TryGetValue(weaponId, out WeaponDef def)) return list;
            if (slot == "sight")
            {
                foreach (string s in c.SightOrder)
                    if (Fitting.SightFits(s, def, c)) list.Add(s);
                return list;
            }
            foreach (string a in c.AttachmentOrder)
                if (c.Attachments[a].Slot == slot && Fitting.AttachmentFits(a, def, c)) list.Add(a);
            return list;
        }

        /// <summary>Tên hiển thị của một lựa chọn ("Trống" nếu rỗng).</summary>
        public static string ItemName(string slot, string id, WeaponCatalog c)
        {
            if (string.IsNullOrEmpty(id)) return "Trống";
            if (slot == "sight") return c.Sights.TryGetValue(id, out SightDef s) ? s.Name : id;
            return c.Attachments.TryGetValue(id, out AttachmentDef a) ? a.Name : id;
        }

        /// <summary>
        /// Kiểm tra bộ gửi lên: khẩu phải chỉnh được, mỗi ô chỉ nhận món đúng ô và lắp vừa khẩu đó. Khoá lạ bị bỏ qua.
        /// Trả về bộ đủ năm ô (rỗng là để trống), hoặc false kèm lý do (chuỗi tiếng Việt như bản TS).
        /// </summary>
        public static bool Validate(string weaponId, IDictionary<string, string> raw, WeaponCatalog c, out Dictionary<string, string> loadout, out string reason)
        {
            loadout = null;
            reason = null;
            if (System.Array.IndexOf(c.GunsmithWeaponIds, weaponId) < 0 || !c.Weapons.ContainsKey(weaponId))
            {
                reason = "Không có khẩu súng này.";
                return false;
            }
            var outMap = new Dictionary<string, string>();
            foreach (string slot in Slots) outMap[slot] = "";
            foreach (string slot in Slots)
            {
                string id = raw != null && raw.TryGetValue(slot, out string v) ? v ?? "" : "";
                if (id == "") continue;
                if (!Options(weaponId, slot, c).Contains(id))
                {
                    reason = $"{SlotName(slot)}: \"{id}\" không lắp được lên khẩu này.";
                    return false;
                }
                outMap[slot] = id;
            }
            loadout = outMap;
            return true;
        }

        /// <summary>Chuỗi phụ kiện (không gồm ống ngắm) theo kiểu "comp,vgrip,extmag".</summary>
        public static string AttachmentsString(IDictionary<string, string> l)
        {
            var parts = new List<string>();
            foreach (string s in new[] { "muzzle", "grip", "mag", "stock" })
            {
                string id = l != null && l.TryGetValue(s, out string v) ? v ?? "" : "";
                if (id != "") parts.Add(id);
            }
            return string.Join(",", parts);
        }
    }
}
