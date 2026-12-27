// AUD-OVERHAUL (B): mỗi khẩu đúng MỘT mẫu thân súng, MỘT mẫu xa, MỘT mẫu giảm thanh; mỗi môi trường đúng MỘT mẫu đuôi.
// Trước đây PickGunshotClip xoay vòng 2–4 mẫu mỗi khẩu (AKM: gun_762_812210 / 812211 / 156073), mẫu lệch nhau tới 7,7 dB và
// khác hẳn âm sắc, nên "bắn lúc âm này lúc âm khác". Đo (ffmpeg → PCM 48 kHz mono, 150 ms đầu sau đoạn im):
//   tệp                       dài   RMS150  đỉnh   tâm phổ  >6 kHz  <200 Hz   → chọn cho
//   gun_556_427596            2,13  −6,5   +1,7   5,7 kHz  −9,4    −10,1     m416, m249 (đầy, punch nhất nhóm 5.56)
//   gun_556_427598            0,80  −14,1  +0,3   5,6 kHz  −9,0    −8,5      scar, minigun (ngắn, gọn, hợp tốc độ bắn cao)
//   gun_556_702225            0,66  −18,5  −2,0   3,5 kHz  −14,8   −9,7      bỏ (mỏng, đục)
//   gun_762_156073            2,23  −8,8   0,0    5,2 kHz  −9,0    −3,6      akm (trầm đầy nhất nhóm 7.62)
//   gun_762_812210            1,40  −9,4   −0,4   4,0 kHz  −12,1   −9,5      dp28
//   gun_762_812211            1,56  −7,9   −0,6   4,4 kHz  −10,7   −12,0     sks
//   gun_762_696023            1,35  −13,1  −1,9   4,9 kHz  −9,8    −12,2     bỏ (nhỏ, mỏng)
//   gun_9mm_828786            0,85  −11,0  −1,3   4,5 kHz  −10,8   −16,7     p92 (ít chói hơn 427592: >6 kHz −10,8 so với −5,8)
//   gun_9mm_427592_v1         1,48  −10,2  −0,5   6,0 kHz  −5,9    −17,3     vector (bản gốc .mp3 có 0,04% mẫu chạm trần)
//   gun_magnum_683175_v1      2,37  −13,6  −0,5   3,1 kHz  −16,2   −4,6      deagle (trầm đầy nhất bộ magnum)
//   gun_45_740897             1,77  −7,0   −0,2   4,8 kHz  −11,0   −3,3      ump45 (734062 nhỏ hơn 7 dB)
//   gun_12g_569309            1,45  −9,7   −0,3   4,4 kHz  −13,3   −10,2     s686
//   gun_12g_702672            0,84  −16,4  −2,3   3,5 kHz  −17,3   −3,7      s1897 (bơm: trầm, ngắn); 159710 bỏ (trễ 60 ms, chạm trần)
//   gun_bolt_802675           0,60  −10,7  0,0    4,6 kHz  −9,9    −6,5      kar98k
//   gun_bolt_737570           2,85  −6,9   +0,4   5,4 kHz  −9,2    −8,3      awm; 431838 bỏ (0,12% chạm trần)
//   gun_cannon_239137         2,78  −5,8   0,0    2,1 kHz  −24,8   −1,6      rpg7, igla, tow
//   gun_distant_201669        1,16  −13,6  −0,2   3,3 kHz  −15,3   −13,7     xa: ar / lmg / shotgun / launcher
//   gun_distant_815476        1,55  −15,8  +0,7   4,4 kHz  −12,5   −20,6     xa: dmr / sniper
//   gun_distant_201671        0,52  −13,4  −0,6   2,0 kHz  −25,7   −10,0     xa: pistol / smg
//   gun_distant_541164        3,29  −17,9  …      1,2 kHz  −49,4   …         bỏ (im 0,31 s đầu, dài 3,3 s giữ voice vô ích)
//   gun_suppressed_827945     0,41  −16,9  −3,0   5,0 kHz  −15,2   −0,3      giảm thanh: pistol / smg
//   gun_suppressed_828790     0,60  −16,5  +1,6   5,8 kHz  −4,8    −16,0     giảm thanh: còn lại (737570 là bản nổ to 2,5 s, không giống giảm thanh)
// W28 (1E.2): 6 khẩu của lát cắt (m416, akm, ump45, sks, awm, p92) dùng bản dẫn xuất riêng cho cả thân và xa
// (scripts/audio/derive.mjs, mục "W28"): trước đó ở 200 m m416≡akm, ump45≡p92, sks≡awm dùng đúng một mẫu.
// Đuôi (1 đoạn / nhóm, đoạn to và gọn nhất): open _2, open_heavy _3, urban _3, forest _1, hilltop _2, indoor _2.
using System;
using System.Collections.Generic;
using TenTides.Core.Audio;

namespace TenTides.Audio
{
    /// <summary>Lựa chọn mẫu của một khẩu: nhóm + tên clip (tên tệp không đuôi) cho thân / xa / giảm thanh.</summary>
    public sealed class GunSampleChoice
    {
        public readonly string WeaponId;
        public readonly string BodyGroup;
        public readonly string BodyClip;
        public readonly string FarClip;
        public readonly string SuppressedClip;

        public GunSampleChoice(string weaponId, string bodyGroup, string bodyClip, string farClip, string suppressedClip)
        {
            WeaponId = weaponId;
            BodyGroup = bodyGroup;
            BodyClip = bodyClip;
            FarClip = farClip;
            SuppressedClip = suppressedClip;
        }
    }

    /// <summary>Bảng mẫu cố định theo khẩu (AUD-OVERHAUL B). Không có mẫu nào của nhóm nổ (explosion_*).</summary>
    public static class GunSampleTable
    {
        public const string FarGroup = "gun_distant";
        public const string SuppressedGroup = "gun_suppressed";

        public const string FarRifle = "gun_distant_201669";
        public const string FarSniper = "gun_distant_815476";
        public const string FarSmall = "gun_distant_201671";
        public const string SupSmall = "gun_suppressed_827945";
        public const string SupRifle = "gun_suppressed_828790";

        /// <summary>Độ to đích (RMS 150 ms đầu, dB) khi chuẩn mẫu thân / xa / giảm thanh: mọi khẩu cùng mốc, phần khác nhau giữa
        /// các khẩu do GunSound.Mix (p.Vol theo nhóm) quyết, không do mẫu ghi to nhỏ khác nhau.</summary>
        public const float BodyTargetDb = -10f;
        public const float FarTargetDb = -15f;
        public const float SuppressedTargetDb = -12f;

        private static GunSampleChoice C(string id, string group, string body, string far, string sup) => new GunSampleChoice(id, group, body, far, sup);

        /// <summary>Mọi khẩu trong Data/Tables/weapons.json (+ minigun của xe / ụ súng).</summary>
        public static readonly GunSampleChoice[] All =
        {
            C("p92", "gun_9mm", "gun_9mm_828786_v2", "gun_distant_201671_v2", SupSmall),
            C("deagle", "gun_magnum", "gun_magnum_683175_v1", FarSmall, SupSmall),
            C("ump45", "gun_45", "gun_45_740897_v2", "gun_distant_201671_v1", SupSmall),
            C("vector", "gun_9mm", "gun_9mm_427592_v1", FarSmall, SupSmall),
            C("m416", "gun_556", "gun_556_427596_v1", "gun_distant_201669_v2", SupRifle),
            C("akm", "gun_762", "gun_762_156073_v1", "gun_distant_201669_v3", SupRifle),
            C("scar", "gun_556", "gun_556_427598", FarRifle, SupRifle),
            C("m249", "gun_556", "gun_556_427596", FarRifle, SupRifle),
            C("dp28", "gun_762", "gun_762_812210", FarRifle, SupRifle),
            C("minigun", "gun_556", "gun_556_427598", FarRifle, SupRifle),
            C("s686", "gun_12g", "gun_12g_569309", FarRifle, SupRifle),
            C("s1897", "gun_12g", "gun_12g_702672", FarRifle, SupRifle),
            C("sks", "gun_762", "gun_762_812211_v1", "gun_distant_815476_v2", SupRifle),
            C("kar98k", "gun_bolt", "gun_bolt_802675", FarSniper, SupRifle),
            C("awm", "gun_bolt", "gun_bolt_737570_v1", "gun_distant_815476_v3", SupRifle),
            C("rpg7", "gun_cannon", "gun_cannon_239137", FarRifle, SupRifle),
            C("igla", "gun_cannon", "gun_cannon_239137", FarRifle, SupRifle),
            C("tow", "gun_cannon", "gun_cannon_239137", FarRifle, SupRifle),
        };

        // Khẩu lạ (AudioLab, vũ khí mới chưa vào bảng): theo nhóm.
        private static readonly GunSampleChoice PistolC = C("*pistol", "gun_9mm", "gun_9mm_828786", FarSmall, SupSmall);
        private static readonly GunSampleChoice SmgC = C("*smg", "gun_45", "gun_45_740897", FarSmall, SupSmall);
        private static readonly GunSampleChoice ArC = C("*ar", "gun_556", "gun_556_427596", FarRifle, SupRifle);
        private static readonly GunSampleChoice LmgC = C("*lmg", "gun_556", "gun_556_427596", FarRifle, SupRifle);
        private static readonly GunSampleChoice DmrC = C("*dmr", "gun_762", "gun_762_812211", FarSniper, SupRifle);
        private static readonly GunSampleChoice SniperC = C("*sniper", "gun_bolt", "gun_bolt_802675", FarSniper, SupRifle);
        private static readonly GunSampleChoice ShotgunC = C("*shotgun", "gun_12g", "gun_12g_569309", FarRifle, SupRifle);
        private static readonly GunSampleChoice LauncherC = C("*launcher", "gun_cannon", "gun_cannon_239137", FarRifle, SupRifle);

        private static Dictionary<string, GunSampleChoice> _byId;

        /// <summary>Có mục riêng cho khẩu này không (test: mọi khẩu trong WeaponDatabase đều có).</summary>
        public static bool HasEntry(string weaponId)
        {
            EnsureMap();
            return !string.IsNullOrEmpty(weaponId) && _byId.ContainsKey(weaponId);
        }

        /// <summary>Mẫu của khẩu; khẩu lạ thì theo nhóm `cls`. Không bao giờ null.</summary>
        public static GunSampleChoice For(string weaponId, string cls)
        {
            EnsureMap();
            if (!string.IsNullOrEmpty(weaponId) && _byId.TryGetValue(weaponId, out GunSampleChoice c)) return c;
            switch (cls)
            {
                case "pistol": return PistolC;
                case "smg": return SmgC;
                case "lmg": return LmgC;
                case "dmr": return DmrC;
                case "sniper": return SniperC;
                case "shotgun": return ShotgunC;
                case "launcher": return LauncherC;
                default: return ArC;
            }
        }

        /// <summary>Mẫu xa theo nhóm (khi chỉ biết nhóm, vd đường PlayGunshot cũ).</summary>
        public static string FarClipFor(string cls)
        {
            switch (cls)
            {
                case "pistol":
                case "smg": return FarSmall;
                case "dmr":
                case "sniper": return FarSniper;
                default: return FarRifle;
            }
        }

        public const string TailValley = "gun_tail_valley";

        /// <summary>Chỉ số đoạn (trong nhóm, theo thứ tự sample_index.json) dùng cho mỗi nhóm đuôi vang.</summary>
        public static int TailVariant(string tailGroup)
        {
            switch (tailGroup)
            {
                case "gun_tail_open": return 1;
                case "gun_tail_open_heavy": return 2;
                case "gun_tail_urban": return 2;
                case "gun_tail_forest": return 0;
                case "gun_tail_hilltop": return 1;
                case "gun_tail_indoor": return 1;
                default: return 0;
            }
        }

        /// <summary>
        /// Nhóm đuôi theo môi trường + nhóm súng, KHÔNG phụ thuộc khoảng cách / dội đồi (trước đây lmg ở bãi trống đổi giữa
        /// gun_tail_open và gun_tail_open_heavy khi qua mốc 110 m vì cờ HillEcho). Dội đồi vẫn thêm bằng tap trên voice đuôi.
        /// </summary>
        public static string TailGroup(Acoustic env, string cls)
        {
            switch (env)
            {
                case Acoustic.Hilltop: return "gun_tail_hilltop";
                case Acoustic.Forest: return "gun_tail_forest";
                case Acoustic.Urban: return "gun_tail_urban";
                case Acoustic.Indoor: return "gun_tail_indoor";
                default:
                    return cls == "sniper" || cls == "dmr" || cls == "launcher" ? GunSampleMap.TailOpenHeavy : GunSampleMap.TailOpen;
            }
        }

        /// <summary>
        /// AUD-OVERHAUL: một mẫu cố định cho mỗi thao tác súng. Trước đây mech_mag xoay vòng 19 đoạn từ 4 bản ghi lệch nhau tới
        /// 22 dB (263513_3 −12,5 dB, 456195_2 −36,2 dB RMS đầu) nên lần nạp này to, lần sau gần như im.
        /// </summary>
        public static string FoleyClip(GunFoleyKind kind)
        {
            switch (kind)
            {
                case GunFoleyKind.MagOut: return "mech_mag_263513_1";
                case GunFoleyKind.MagIn: return "mech_mag_263513_4";
                case GunFoleyKind.Charge: return "mech_charge_900000111_3";
                case GunFoleyKind.SlideRelease:
                case GunFoleyKind.Clack: return "mech_slide_release_900000112_2";
                case GunFoleyKind.BoltOpen: return "mech_bolt_802673_2";
                case GunFoleyKind.BoltClose: return "mech_bolt_802673_1";
                case GunFoleyKind.BoltCycle: return "mech_bolt_204204_1";
                case GunFoleyKind.Pump: return "mech_pump_613801";
                case GunFoleyKind.ShellInsert: return "mech_shell_insert_900000113_1";
                case GunFoleyKind.CoverOpen: return "mech_lmg_cover_900000114_1";
                case GunFoleyKind.CoverClose: return "mech_lmg_cover_900000114_2";
                default: return "mech_mag_263513_1";
            }
        }

        private static void EnsureMap()
        {
            if (_byId != null) return;
            var d = new Dictionary<string, GunSampleChoice>(StringComparer.Ordinal);
            foreach (GunSampleChoice c in All) d[c.WeaponId] = c;
            d["rpg"] = d["rpg7"];
            d["launcher"] = d["rpg7"];
            _byId = d;
        }
    }
}
