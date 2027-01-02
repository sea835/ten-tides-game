// Lắp phụ kiện / ống ngắm lên súng và cộng chỉ số thật của khẩu súng đã lắp.
// Port từ packages/content/src/battleItems.ts: attachmentFits, sightFits, withAttachments, parseAttachments, zoomOf, slotsFor.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Weapons
{
    /// <summary>Chỉ số thật của khẩu súng đã lắp (kết quả của WithAttachments).</summary>
    public sealed class AttachmentStats
    {
        public int Mag;
        public double Reload;
        public double RecoilV;
        public double RecoilH;
        public double Spread;
        public bool Suppressed;
        public bool Flashless;
        public double ProneRecoil;
        public bool DualMag;
        /// <summary>Các phụ kiện thực sự lắp được (đã lọc món không vừa khẩu, món lạ).</summary>
        public List<AttachmentDef> Atts = new List<AttachmentDef>();
    }

    public static class Fitting
    {
        /// <summary>Phụ kiện nào lắp được lên súng nào (giống PUBG).</summary>
        public static bool AttachmentFits(string attId, WeaponDef def, WeaponCatalog c)
        {
            if (!c.Attachments.TryGetValue(attId, out AttachmentDef a)) return false;
            string k = def.Class;
            // Súng phóng rocket không lắp phụ kiện.
            if (k == "launcher") return false;
            switch (a.Slot)
            {
                // Ray riêng: khẩu nào cũng kẹp được đèn.
                case "light":
                    return true;
                case "muzzle":
                    if (a.Id == "choke") return k == "shotgun";
                    if (k == "shotgun" || k == "lmg") return false;
                    if (k == "pistol") return a.Id == "suppressor";
                    return true;
                case "grip":
                    // Chân chống chỉ cho súng nòng dài bắn xa.
                    if (a.Id == "bipod") return k == "ar" || k == "lmg" || k == "dmr" || k == "sniper";
                    return k == "ar" || k == "smg" || k == "dmr";
                case "mag":
                    if (k == "shotgun" || def.Id == "kar98k") return false;
                    if (a.Id == "dualmag") return k == "ar" || k == "smg" || k == "dmr";
                    return k != "lmg";
                case "stock":
                    if (a.Id == "cheekpad") return k == "sniper" || k == "dmr";
                    return k == "ar" || k == "smg" || k == "lmg";
                default:
                    throw new ArgumentException("ô phụ kiện lạ: " + a.Slot);
            }
        }

        /// <summary>Ống ngắm nào lắp được lên súng nào (súng lục tới 1,5x, shotgun 2x, tiểu liên 4x, DMR 15x, bắn tỉa 20x).</summary>
        public static bool SightFits(string sight, WeaponDef def, WeaponCatalog c)
        {
            if (!c.Sights.TryGetValue(sight, out SightDef s)) return false;
            if (def.Class == "launcher") return false;
            return s.Zoom <= MaxSightZoom(def);
        }

        /// <summary>Độ phóng lớn nhất của ống lắp được lên loại súng này.</summary>
        public static double MaxSightZoom(WeaponDef def)
        {
            switch (def.Class)
            {
                case "pistol": return 1.5;
                case "shotgun": return 2;
                case "smg": return 4;
                case "sniper": return 20;
                case "dmr": return 15;
                case "launcher": return 0;
                default: return 8;
            }
        }

        /// <summary>Phóng đại khi ngắm: theo ống đang lắp, không có thì theo thước ngắm sắt.</summary>
        public static double ZoomOf(WeaponDef def, string sight, WeaponCatalog c) =>
            c.Sights.TryGetValue(sight, out SightDef s) ? s.Zoom : def.Zoom;

        /// <summary>Cự ly chỉnh thước ngắm: `Base` mặc định, `Max` lớn nhất (m).</summary>
        public sealed class ZeroRangeResult
        {
            public double Base;
            public double Max;
        }

        /// <summary>
        /// Cự ly chỉnh thước (Shooter.tsx zeroRange): 50 m (súng lục, shotgun, tiểu liên) hoặc 100 m; có ống ngắm thì chỉnh
        /// tới 300–1000 m theo loại súng, làm tròn xuống bội 100 m theo tầm đạn còn dò trúng.
        /// </summary>
        public static ZeroRangeResult ZeroRange(WeaponDef def, string sight, WeaponCatalog c)
        {
            double b = def.Class == "pistol" || def.Class == "shotgun" || def.Class == "smg" ? 50 : 100;
            bool scoped = c.Sights.TryGetValue(sight, out SightDef s) && s.Scope;
            if (!scoped) return new ZeroRangeResult { Base = b, Max = b };
            double cls = def.Class == "sniper" ? 1000 : def.Class == "dmr" ? 800 : def.Class == "ar" || def.Class == "lmg" ? 500 : 300;
            return new ZeroRangeResult { Base = b, Max = Math.Max(b, Math.Min(cls, Math.Floor(WeaponRules.MaxRangeOf(def) / 100) * 100)) };
        }

        /// <summary>Ô đeo súng: súng lục một ô, còn lại hai súng chính.</summary>
        public static string[] SlotsFor(WeaponDef def) =>
            def.Class == "pistol" ? new[] { "pistol" } : new[] { "primary1", "primary2" };

        /// <summary>Danh sách "comp,vgrip" thành phụ kiện; id lạ bị bỏ qua.</summary>
        public static List<AttachmentDef> ParseAttachments(string list, WeaponCatalog c)
        {
            var outList = new List<AttachmentDef>();
            if (string.IsNullOrEmpty(list)) return outList;
            foreach (string id in list.Split(','))
            {
                if (c.Attachments.TryGetValue(id, out AttachmentDef a)) outList.Add(a);
            }
            return outList;
        }

        /// <summary>
        /// Chỉ số thật của khẩu súng khi lắp các phụ kiện trong `list`. Băng mở rộng: nếu súng không có extMag thì
        /// round(mag × (1 + magBonus)) (làm tròn nửa lên, như Math.round của JS); thay nhanh nhân thời gian thay đạn.
        /// </summary>
        public static AttachmentStats WithAttachments(WeaponDef def, string list, WeaponCatalog c)
        {
            var atts = new List<AttachmentDef>();
            foreach (AttachmentDef a in ParseAttachments(list, c))
                if (AttachmentFits(a.Id, def, c)) atts.Add(a);
            var r = new AttachmentStats { Mag = def.Mag, Reload = def.Reload, RecoilV = 1, RecoilH = 1, Spread = 1, ProneRecoil = 1, Atts = atts };
            foreach (AttachmentDef a in atts)
            {
                if (a.MagBonus.HasValue && a.MagBonus.Value != 0)
                    r.Mag = def.ExtMag != 0 ? def.ExtMag : (int)JsMath.Round(def.Mag * (1 + a.MagBonus.Value));
                if (a.Reload.HasValue && a.Reload.Value != 0) r.Reload *= a.Reload.Value;
                r.RecoilV *= a.RecoilV ?? 1;
                r.RecoilH *= a.RecoilH ?? 1;
                r.Spread *= a.Spread ?? 1;
                r.Suppressed |= a.Suppressed;
                r.Flashless |= a.Flashless;
                r.ProneRecoil *= a.ProneRecoil ?? 1;
                r.DualMag |= a.DualMag;
            }
            return r;
        }
    }

    /// <summary>Số của một khẩu đã lắp, để so sánh trước → sau trong túi đồ (góc tính bằng độ).</summary>
    public struct GunNumbers
    {
        public double RecoilV, RecoilH, Spread, Reload;
        public int Mag;
    }

    /// <summary>Luật phía máy khách của túi đồ (W30): mã món như cửa hàng (`att:comp`, `sight:x4`). Server vẫn là nơi quyết.</summary>
    public static class BagRules
    {
        public const int Capacity = Combat.WoundState.BagSize;
        public const int Columns = 3;
        public const double FitSeconds = Combat.WoundState.AttachSeconds;
        public const double SightSeconds = Combat.WoundState.SightSeconds;

        /// <summary>Sáu điểm lắp, đúng tên `part` trên dây.</summary>
        public static readonly string[] Parts = { "sight", "muzzle", "grip", "mag", "stock", "light" };

        public static double Seconds(string part) => part == "sight" ? SightSeconds : FitSeconds;

        public static bool TryParse(string code, WeaponCatalog c, out string part, out string id)
        {
            part = id = "";
            if (string.IsNullOrEmpty(code)) return false;
            if (code.StartsWith("sight:", StringComparison.Ordinal))
            {
                id = code.Substring(6);
                part = "sight";
                return c.Sights.ContainsKey(id);
            }

            if (!code.StartsWith("att:", StringComparison.Ordinal)) return false;
            id = code.Substring(4);
            if (!c.Attachments.TryGetValue(id, out AttachmentDef a)) return false;
            part = a.Slot;
            return true;
        }

        public static bool Fits(string code, WeaponDef def, WeaponCatalog c)
        {
            if (def == null || !TryParse(code, c, out string part, out string id)) return false;
            return part == "sight" ? Fitting.SightFits(id, def, c) : Fitting.AttachmentFits(id, def, c);
        }

        /// <summary>Khẩu này có điểm lắp `part` không (có ít nhất một món lắp vừa).</summary>
        public static bool HasPart(WeaponDef def, string part, WeaponCatalog c)
        {
            if (def == null) return false;
            if (part == "sight")
            {
                foreach (string id in c.Sights.Keys)
                    if (Fitting.SightFits(id, def, c)) return true;
                return false;
            }

            foreach (AttachmentDef a in c.Attachments.Values)
                if (a.Slot == part && Fitting.AttachmentFits(a.Id, def, c)) return true;
            return false;
        }

        /// <summary>Các loại súng lắp được món này (để nói lý do khi mờ).</summary>
        public static List<string> ClassesFor(string code, WeaponCatalog c)
        {
            var list = new List<string>();
            foreach (WeaponDef w in c.Weapons.Values)
                if (!list.Contains(w.Class) && Fits(code, w, c)) list.Add(w.Class);
            return list;
        }

        /// <summary>Phụ kiện đang ngồi ở ô `part` trong chuỗi "comp,vgrip" ("" nếu trống).</summary>
        public static string Fitted(string atts, string part, WeaponCatalog c)
        {
            foreach (AttachmentDef a in Fitting.ParseAttachments(atts, c))
                if (a.Slot == part) return a.Id;
            return "";
        }

        /// <summary>Chuỗi phụ kiện sau khi thay ô `part` bằng `id` ("" là tháo).</summary>
        public static string With(string atts, string part, string id, WeaponCatalog c)
        {
            var ids = new List<string>();
            foreach (AttachmentDef a in Fitting.ParseAttachments(atts, c))
                if (a.Slot != part) ids.Add(a.Id);
            if (!string.IsNullOrEmpty(id)) ids.Add(id);
            return string.Join(",", ids);
        }

        public static GunNumbers Numbers(WeaponDef def, string atts, WeaponCatalog c)
        {
            AttachmentStats s = Fitting.WithAttachments(def, atts, c);
            const double deg = 180 / Math.PI;
            return new GunNumbers
            {
                RecoilV = def.Recoil * Recoil.RecoilScale * s.RecoilV * deg,
                RecoilH = def.RecoilSide * Recoil.RecoilScale * s.RecoilH * deg,
                Spread = def.AdsSpread * s.Spread * deg,
                Mag = s.Mag,
                Reload = s.Reload,
            };
        }

        /// <summary>
        /// Di con trỏ bằng phím mũi tên / dpad. 0..5 là sáu điểm lắp (cột bên trái), 6..17 là lưới túi 3 cột.
        /// </summary>
        public static int Move(int focus, int dx, int dy)
        {
            int parts = Parts.Length;
            if (focus < parts)
            {
                if (dx > 0) return parts + Math.Min(focus, Capacity / Columns - 1) * Columns;
                return (focus + dy + parts) % parts;
            }

            int col = (focus - parts) % Columns, row = (focus - parts) / Columns;
            if (dx < 0 && col == 0) return row;
            col = Math.Max(0, Math.Min(Columns - 1, col + dx));
            row = Math.Max(0, Math.Min(Capacity / Columns - 1, row + dy));
            return parts + row * Columns + col;
        }
    }
}
