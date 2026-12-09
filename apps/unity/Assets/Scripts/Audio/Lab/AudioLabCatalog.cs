using UnityEngine;

namespace TenTides.Audio.Lab
{
    /// <summary>Nhóm sự kiện âm thanh AudioLab có thể phát.</summary>
    public enum LabEvent
    {
        SelfGun = 0,
        OtherGun = 1,
        OtherGunSuppressed = 2,
        Explosion = 3,
        BulletWhiz = 4,
        Impact = 5,
        Hurt = 6,
        HitMarker = 7,
        Radio = 8,
        Thunder = 9,
        Footstep = 10
    }

    /// <summary>
    /// Dữ liệu thuần của AudioLab: danh sách sự kiện + biến thể, khoảng cách, 8 hướng, vị trí nguồn quanh người nghe.
    /// Tách khỏi MonoBehaviour để test EditMode.
    /// </summary>
    public static class AudioLabCatalog
    {
        /// <summary>Các khoảng cách thử (mét).</summary>
        public static readonly float[] Distances = { 10f, 50f, 150f, 400f };

        public const int DirectionCount = 8;

        /// <summary>
        /// Các âm phương tiện / hoả lực nặng (B-AUD-4/5) để nghe thử: phát bằng AudioEngine.PlayLabVehicleSound(variant, pos, distance).
        /// Nghe ở trang 2 của AudioLab (PageDown; AudioLabPages, AudioLabController.Pages.cs); test kiểm mọi mục đều có mẫu.
        /// </summary>
        public static readonly string[] VehicleVariants = VehicleLabVariants.All;

        /// <summary>Đạn rít chỉ phát khi trượt trong 12 m (AudioEngine.PlayBulletWhiz); ở AudioLab kẹp ở mức này.</summary>
        public const float BulletWhizMaxMiss = 11f;

        private static readonly string[] DirectionNames =
        {
            "Trước", "Trước-phải", "Phải", "Sau-phải", "Sau", "Sau-trái", "Trái", "Trước-trái"
        };

        private static readonly string[] Weapons =
        {
            "m416", "p92", "ump45", "s686", "m249", "sks", "awm", "rpg",
            // AUD-GUNS: thêm khẩu, rồi "khẩu@môi trường" (ép môi trường quanh chỗ bắn; không có hậu tố là bãi trống / theo bản đồ).
            "akm", "scar", "kar98k", "deagle", "vector", "dp28", "s1897",
            "m416@urban", "m416@indoor", "m416@forest", "m416@hilltop",
            "akm@urban", "akm@indoor", "akm@forest", "akm@hilltop",
            "kar98k@urban", "kar98k@indoor", "kar98k@forest", "kar98k@hilltop",
            "awm@urban", "awm@indoor", "awm@forest", "awm@hilltop",
            "p92@urban", "p92@indoor", "p92@forest", "p92@hilltop",
            "s686@urban", "s686@indoor", "s686@forest", "s686@hilltop",
        };
        private static readonly string[] ExplosionKinds = { "frag", "flash", "smoke" };
        // Sáu nhóm đầu là va chạm đạn; các nhóm sau là chi tiết chiến trường (B-AUD-8): PlayImpact phát được mọi nhóm mẫu,
        // nên nghe thử nguyên mẫu ở khoảng cách/hướng đã chọn. Bản có logic bề mặt, trễ theo khoảng cách, hồi âm: xem DetailSfxTable.
        private static readonly string[] ImpactGroups =
        {
            "impact_concrete", "impact_dirt", "impact_metal", "impact_wood", "impact_water", "impact_flesh",
            "grenade_bounce", "grenade_pin", "grenade_throw", "mine_beep", "shell_brass", "shell_soft",
            "crumble", "place", "wrench", "inject", "knife_swing",
            "veh_crash_light", "veh_crash_heavy"
        };
        private static readonly string[] HitKinds = { "body", "head", "kill", "kill-head" };
        // Tám bề mặt của B-AUD-2 (thêm step_dirt, step_snow) rồi các lớp phụ: đáp đất, vải, trườn, đồ nghề.
        private static readonly string[] StepGroups =
        {
            "step_grass", "step_sand", "step_concrete", "step_wood", "step_metal", "step_water",
            "step_dirt", "step_snow", "land", "foley_cloth", "foley_crawl", "foley_gear"
        };
        private static readonly string[] NoVariant = { "-" };

        public static int EventCount => System.Enum.GetValues(typeof(LabEvent)).Length;

        /// <summary>Tên hiển thị của sự kiện.</summary>
        public static string NameOf(LabEvent ev)
        {
            switch (ev)
            {
                case LabEvent.SelfGun: return "Súng của mình";
                case LabEvent.OtherGun: return "Súng người khác";
                case LabEvent.OtherGunSuppressed: return "Súng giảm thanh (người khác)";
                case LabEvent.Explosion: return "Vụ nổ";
                case LabEvent.BulletWhiz: return "Đạn rít qua tai";
                case LabEvent.Impact: return "Va chạm / đạn trúng bề mặt";
                case LabEvent.Hurt: return "Bị trúng (có hướng)";
                case LabEvent.HitMarker: return "Dấu trúng / hạ gục";
                case LabEvent.Radio: return "Bộ đàm";
                case LabEvent.Thunder: return "Sấm";
                case LabEvent.Footstep: return "Bước chân";
                default: return ev.ToString();
            }
        }

        /// <summary>Nhãn phím phát sự kiện: 1–9, 0 rồi P.</summary>
        public static string KeyLabelOf(LabEvent ev)
        {
            int i = (int)ev;
            if (i < 9) return (i + 1).ToString();
            return i == 9 ? "0" : "P";
        }

        /// <summary>Các biến thể của sự kiện (vũ khí, loại nổ, bề mặt...). Luôn có ít nhất một phần tử.</summary>
        public static string[] VariantsOf(LabEvent ev)
        {
            switch (ev)
            {
                case LabEvent.SelfGun:
                case LabEvent.OtherGun:
                case LabEvent.OtherGunSuppressed:
                    return Weapons;
                case LabEvent.Explosion: return ExplosionKinds;
                case LabEvent.Impact: return ImpactGroups;
                case LabEvent.HitMarker:
                case LabEvent.Hurt:
                    return ev == LabEvent.HitMarker ? HitKinds : new[] { "no-armor", "armor" };
                case LabEvent.Footstep: return StepGroups;
                default: return NoVariant;
            }
        }

        /// <summary>Cộng `delta` vào chỉ số, quay vòng trong [0, count).</summary>
        public static int Wrap(int index, int delta, int count)
        {
            if (count <= 0) return 0;
            int r = (index + delta) % count;
            return r < 0 ? r + count : r;
        }

        /// <summary>Nền âm (B-AUD-10): các bản đồ có hồ sơ riêng, để AudioLab duyệt bằng tai nghe.</summary>
        public static readonly string[] AmbienceMaps = Ambience.AmbienceProfiles.MapIds;

        /// <summary>Nền âm: các lúc thử (giờ × thời tiết × chỗ đứng).</summary>
        public static readonly string[] AmbienceMoments = { "Rạng sáng", "Trưa", "Đêm", "Mưa bão", "Trong nhà, mưa", "Bờ biển, chiều" };

        /// <summary>Đầu vào nền âm cho lúc thử `moment` (chỉ số trong AmbienceMoments), đứng trong đất liền `inland` mét.</summary>
        public static Ambience.AmbienceInputs AmbienceInputsFor(int moment, float time, float inland = 200f)
        {
            var s = new Ambience.AmbienceInputs { Time = time, Inland = inland, Altitude = 8f, Battle = true };
            switch (Wrap(moment, 0, AmbienceMoments.Length))
            {
                case 0: s.Clock = 0.06f; s.Dusk = 0.9f; s.Day = 0.1f; break;
                case 1: s.Clock = 0.41f; s.Dusk = 1f; s.Day = 1f; break;
                case 2: s.Clock = 0.9f; s.Night = 1f; break;
                case 3: s.Clock = 0.5f; s.Dusk = 1f; s.Day = 1f; s.Rain = 1f; s.Storm = 1f; break;
                case 4: s.Clock = 0.5f; s.Dusk = 1f; s.Day = 1f; s.Rain = 1f; s.Indoor = 1f; break;
                default: s.Clock = 0.72f; s.Dusk = 0.6f; s.Day = 0.3f; s.Inland = 6f; break;
            }

            return s;
        }

        public static string DirectionName(int dir)
        {
            return DirectionNames[Wrap(dir, 0, DirectionCount)];
        }

        /// <summary>
        /// Vị trí nguồn: cách người nghe `distance` mét theo hướng `dir` (0 = trước, tăng dần theo chiều kim đồng hồ nhìn từ trên,
        /// mỗi bước 45°), cùng độ cao người nghe.
        /// </summary>
        public static Vector3 PositionFor(Vector3 listenerPos, Vector3 listenerForward, int dir, float distance)
        {
            Vector3 fwd = listenerForward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude < 1e-6f ? Vector3.forward : fwd.normalized;
            float angle = Wrap(dir, 0, DirectionCount) * 45f;
            Vector3 d = Quaternion.AngleAxis(angle, Vector3.up) * fwd;
            return listenerPos + d * Mathf.Max(0f, distance);
        }

        // ------------------------------------------------------------------ AUD-MIX (bảng phím riêng của AudioMixLab, F5–F11)

        /// <summary>Môi trường vang thử ở AudioLab (F5): "Tự dò" rồi 6 môi trường của lớp trộn (thứ tự Mix.MixEnv).</summary>
        public static readonly string[] MixEnvironmentNames =
        {
            "Tự dò", "Bãi trống (Outdoor)", "Đỉnh đồi (Hilltop)", "Rừng (Forest)", "Phố (Urban)", "Trong nhà (Indoor)", "Hầm (Tunnel)"
        };

        private const double Inf = double.PositiveInfinity;

        /// <summary>
        /// Khoảng cách vách 8 hướng (m) giả lập cho từng môi trường ở AudioLab (cảnh không có nhà): phố có vách 6–25 m quanh,
        /// trong nhà vách sát 2–4 m, hầm hai vách dọc, rừng / đồi / bãi trống không có vách. Chỉ số theo MixEnv.
        /// </summary>
        public static readonly double[][] MixEnvironmentWalls =
        {
            new[] { Inf, Inf, Inf, Inf, Inf, Inf, Inf, Inf },
            new[] { Inf, Inf, Inf, Inf, Inf, Inf, Inf, Inf },
            new[] { Inf, Inf, Inf, Inf, Inf, Inf, Inf, Inf },
            new[] { 7.0, 18.0, Inf, 11.0, 24.0, Inf, 9.0, 31.0 },
            new[] { 3.0, 2.5, 4.0, 2.0, 3.5, 2.5, 4.0, 2.2 },
            new[] { 2.0, Inf, 2.0, Inf, 2.0, Inf, 2.0, Inf },
        };

        /// <summary>Biến thể bộ đàm thử (F6): một câu lệnh ngắn, câu dài, bấm/nhả tay (như voice chat).</summary>
        public static readonly string[] RadioVariants = { "lệnh 0,55 s", "lệnh 1,4 s", "bấm-nhả 2 s" };

        /// <summary>Thời gian nói của từng biến thể bộ đàm (giây).</summary>
        public static readonly float[] RadioTalkSeconds = { 0.55f, 1.4f, 2.0f };

        /// <summary>4 loại bíp đánh dấu (F7) + "spotted" (đánh dấu địch tự động).</summary>
        public static readonly string[] PingKinds = { "spot", "enemy", "danger", "order", "spotted" };

        /// <summary>Thử trận đông (F8): số bot bắn quanh người nghe và thời gian chạy (giây).</summary>
        public const int CrowdBots = 40;
        public const float CrowdSeconds = 6f;
    }
}
