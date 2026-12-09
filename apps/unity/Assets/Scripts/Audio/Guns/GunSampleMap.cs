using TenTides.Core.Audio;

namespace TenTides.Audio
{
    /// <summary>
    /// Nhóm mẫu (sample_index.json) cho từng lớp tiếng súng và từng thao tác (docs/AUDIO-ASSETS.md mục 1b). Mẫu thân súng gần / xa /
    /// giảm thanh theo từng khẩu nằm ở AudioEngine.PickGunshotClip (giữ nguyên bảng sẵn có).
    /// </summary>
    public static class GunSampleMap
    {
        public const string TailOpen = "gun_tail_open";
        public const string TailOpenHeavy = "gun_tail_open_heavy";
        public const string Whiz = "bullet_whiz";
        public const string Snap = "bullet_snap";
        public const string Crack = "bullet_crack";

        /// <summary>Lớp cơ khí của mình lúc bắn (B-AUD-3a). Null: không có (RPG).</summary>
        public static string MechGroup(string cls)
        {
            switch (cls)
            {
                case "pistol": return "mech_fire_pistol";
                case "smg": return "mech_fire_smg";
                case "lmg": return "mech_fire_lmg";
                case "dmr": return "mech_fire_dmr";
                case "sniper": return "mech_fire_bolt";
                case "shotgun": return "mech_fire_shotgun";
                case "launcher": return null;
                default: return "mech_fire_ar";
            }
        }

        /// <summary>Mức tuyệt đối (thang web) của lớp cơ khí, quanh −15 dB so với phần khô.</summary>
        public static float MechLevel(string cls)
        {
            switch (cls)
            {
                case "pistol": return 0.28f;
                case "smg": return 0.26f;
                case "lmg": return 0.26f;
                case "dmr": return 0.22f;
                case "sniper": return 0.2f;
                case "shotgun": return 0.22f;
                default: return 0.24f;
            }
        }

        /// <summary>Lớp thump trong 40 m (B-AUD-3b): light = pistol/smg, mid = ar, heavy = còn lại.</summary>
        public static string ThumpGroup(string cls)
        {
            switch (cls)
            {
                case "pistol":
                case "smg":
                    return "gun_thump_light";
                case "ar":
                    return "gun_thump_mid";
                default:
                    return "gun_thump_heavy";
            }
        }

        /// <summary>Đuôi vang theo môi trường của nguồn (B-AUD-3c). Bãi trống: súng lớn hoặc có dội đồi dùng đuôi dày, dài.</summary>
        public static string TailGroup(Acoustic env, string cls, bool hillEcho)
        {
            switch (env)
            {
                case Acoustic.Hilltop: return "gun_tail_hilltop";
                case Acoustic.Forest: return "gun_tail_forest";
                case Acoustic.Urban: return "gun_tail_urban";
                case Acoustic.Indoor: return "gun_tail_indoor";
                default:
                    return hillEcho || cls == "sniper" || cls == "dmr" || cls == "launcher" ? TailOpenHeavy : TailOpen;
            }
        }

        /// <summary>Nhóm mẫu cho một thao tác súng (B-AUD-9).</summary>
        public static string FoleyGroup(GunFoleyKind kind)
        {
            switch (kind)
            {
                case GunFoleyKind.MagOut:
                case GunFoleyKind.MagIn:
                    return "mech_mag";
                case GunFoleyKind.Charge: return "mech_charge";
                case GunFoleyKind.SlideRelease:
                case GunFoleyKind.Clack:
                    return "mech_slide_release";
                case GunFoleyKind.BoltOpen:
                case GunFoleyKind.BoltClose:
                case GunFoleyKind.BoltCycle:
                    return "mech_bolt";
                case GunFoleyKind.Pump: return "mech_pump";
                case GunFoleyKind.ShellInsert: return "mech_shell_insert";
                case GunFoleyKind.CoverOpen:
                case GunFoleyKind.CoverClose:
                    return "mech_lmg_cover";
                default: return "mech_mag";
            }
        }

        /// <summary>Cao độ gợi ý cho thao tác (cùng nhóm mẫu nhưng nghe khác: rút băng hơi cao, đẩy băng hơi trầm).</summary>
        public static float FoleyPitch(GunFoleyKind kind)
        {
            switch (kind)
            {
                case GunFoleyKind.MagOut: return 1.05f;
                case GunFoleyKind.MagIn: return 0.95f;
                case GunFoleyKind.BoltOpen: return 1.04f;
                case GunFoleyKind.BoltClose: return 0.96f;
                case GunFoleyKind.Clack: return 0.9f;
                case GunFoleyKind.CoverOpen: return 1.06f;
                case GunFoleyKind.CoverClose: return 0.94f;
                default: return 1f;
            }
        }

        /// <summary>
        /// Vách giả cho AudioLab (biến thể "khẩu@môi trường"): khoảng cách tới vách theo 8 hướng (m, Infinity: không có).
        /// Null: không có tiếng dội vách.
        /// </summary>
        public static double[] LabWalls(Acoustic env)
        {
            double inf = double.PositiveInfinity;
            switch (env)
            {
                case Acoustic.Urban: return new[] { 7.0, inf, 15, 22, inf, 11, inf, 30 };
                case Acoustic.Indoor: return new[] { 2.5, 3, 4, 3.5, 2.5, 5, 3, 4 };
                default: return null;
            }
        }
    }
}
