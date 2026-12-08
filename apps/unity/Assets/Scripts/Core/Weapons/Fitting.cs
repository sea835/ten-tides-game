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
            double max;
            switch (def.Class)
            {
                case "pistol": max = 1.5; break;
                case "shotgun": max = 2; break;
                case "smg": max = 4; break;
                case "sniper": max = 20; break;
                case "dmr": max = 15; break;
                default: max = 8; break;
            }
            return s.Zoom <= max;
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
}
