// AUD-OVERHAUL (A): ngân sách voice theo nhóm. Đo trong trận thật (orchestrator 11/12, Frontier 31 lính, đứng yên): 17/25 voice
// đang phát là explosion_far (dài 4–6 s, âm lượng 0,01–0,14, cách 120–277 m) vì mỗi vụ nổ xa phát HAI bản explosion_far (nổ +
// vọng) và giữ voice tới hết mẫu dù đã nhỏ dưới ngưỡng nghe. Bàn đo AudioFixBench (40 bot + m416 10 phát/s): đồng thời 48/48
// nguồn, 373 lần cướp, 356 lần bỏ. Ngân sách cố định mỗi nhóm làm tổng số voice có trần (≤ 32 nguồn one-shot) và để tiếng
// cùng nhóm tự thay nhau thay vì cướp tiếng của nhóm khác (súng mình, tiếng Vital).
using System;

namespace TenTides.Audio.Mix
{
    /// <summary>Nhóm voice one-shot để chia ngân sách.</summary>
    public enum VoiceCategory
    {
        /// <summary>Không thuộc nhóm có ngân sách (đạn rít, trúng đạn, bước chân, thao tác súng, UI 3D…): chỉ VoiceLimiter.</summary>
        Other = 0,
        SelfBody = 1,
        SelfTail = 2,
        SelfReflection = 3,
        RemoteBody = 4,
        RemoteFar = 5,
        RemoteTail = 6,
        RemoteReflection = 7,
        Explosion = 8,
        Ambient = 9,
        /// <summary>Bước chân / vải / đồ nghề của người khác (8 người gần nhất × 2–3 lớp có thể chiếm 24 voice).</summary>
        Footstep = 10,
        /// <summary>Đạn bay sượt tai (bullet_crack 438572 dài 2 s): mới thay cũ.</summary>
        Flyby = 11,
        /// <summary>Đạn găm (impact_*).</summary>
        Impact = 12,
        /// <summary>AUD-P0-FIX: thân của hoả lực nặng không đi qua chuỗi súng (pháo xe / tàu, cối, tên lửa, cú đập hạ âm, mọi mẫu gun_* khác).</summary>
        HeavyBody = 13,
        /// <summary>AUD-P0-FIX: đuôi vang gun_tail_* của hoả lực nặng / lớp nổ nặng (trước đây rơi vào Other: Cap = 0, giữ voice 2–4 s).</summary>
        HeavyTail = 14,
        /// <summary>AUD-P0-FIX: thao tác súng (mech_*, vỏ đạn shell_*): nạp, bolt, bơm.</summary>
        GunFoley = 15,
    }

    /// <summary>Trần voice mỗi nhóm và cách xử khi nhóm đầy.</summary>
    public static class VoiceBudget
    {
        public const int CategoryCount = 16;

        /// <summary>Số nguồn one-shot của AudioEngine (trước 48) và trần VoiceLimiter (trước 40): 2 nguồn dư (và nguồn của voice
        /// đang mờ, vốn đã rời limiter) để voice bị thay mờ dần.</summary>
        public const int Pool = 32;
        public const int LimiterCap = 30;

        /// <summary>Ngưỡng gain hiệu dụng (âm lượng nguồn × độ to mẫu tại đầu đọc): dưới −50 dBFS coi như không nghe được.</summary>
        public const float InaudibleDb = -50f;
        public static readonly float InaudibleGain = (float)Math.Pow(10.0, InaudibleDb / 20.0);

        /// <summary>Voice dưới ngưỡng liên tục quá chừng này giây thì bị thu hồi (mờ 40 ms): 0,12 + 0,04 < 0,2 s.</summary>
        public const float InaudibleHoldSeconds = 0.12f;
        public const float ReclaimFadeSeconds = 0.04f;

        private static readonly int[] Caps =
        {
            0,  // Other
            3,  // SelfBody: phát mới nhất + 2 phát trước còn vang (10 phát/s)
            2,  // SelfTail
            3,  // SelfReflection (1–3 tiếng dội vách mỗi phát)
            9,  // RemoteBody: 9 phát to nhất lúc này (mỗi người bắn chỉ giữ phát mới nhất)
            2,  // RemoteFar
            2,  // RemoteTail
            1,  // RemoteReflection
            3,  // Explosion (nổ + vọng + mảnh vụn của một vụ gần, hoặc 3 vụ xa)
            1,  // Ambient (chiến trường xa của nền âm)
            6,  // Footstep: 2 bước đủ 3 lớp; 3 trước đây để một bước chiếm cả nhóm, địch mất tiếng khi mình / đồng đội cũng đi
            2,  // Flyby
            2,  // Impact
            4,  // HeavyBody: pháo / cối + cú đập hạ âm (2 voice mỗi phát) × 2 phát chồng
            2,  // HeavyTail: đuôi vang của 2 phát pháo gần nhau
            4,  // GunFoley: 3 thao tác nạp + thao tác người khác trong 28 m
        };

        /// <summary>Trần của nhóm (0: không giới hạn riêng).</summary>
        public static int Cap(VoiceCategory c) => Caps[(int)c];

        /// <summary>Tổng trần các nhóm có ngân sách.</summary>
        public static int BudgetedTotal()
        {
            int n = 0;
            for (int i = 0; i < Caps.Length; i++) n += Caps[i];
            return n;
        }

        /// <summary>Mờ khi cắt tuổi (giây).</summary>
        public const float TrimFadeSeconds = 0.15f;

        /// <summary>
        /// Tuổi thọ tối đa của voice người khác (giây; 0: hết mẫu). Thân súng người khác 2,1–2,2 s (m416/akm) nhưng sau ~0,8 s chỉ
        /// còn vang phòng của bản ghi, đã có voice đuôi riêng lo; cắt sớm để 40 bot không giữ hết ngân sách bằng phần đuôi.
        /// </summary>
        public static float MaxLifeSeconds(VoiceCategory c)
        {
            switch (c)
            {
                case VoiceCategory.RemoteBody: return 0.85f;
                case VoiceCategory.RemoteFar: return 1.2f;
                case VoiceCategory.RemoteTail: return 2.2f;
                case VoiceCategory.RemoteReflection: return 0.8f;
                case VoiceCategory.Ambient: return 3f;
                case VoiceCategory.HeavyBody: return 1.8f;
                case VoiceCategory.HeavyTail: return 2.6f;
                case VoiceCategory.GunFoley: return 2f;
                default: return 0f;
            }
        }

        /// <summary>Nhóm của mình: đầy thì voice cũ nhất nhường chỗ (tiếng mới luôn phát). Nhóm khác: chỉ thay voice yếu hơn.</summary>
        public static bool AlwaysAdmit(VoiceCategory c) => c == VoiceCategory.SelfBody || c == VoiceCategory.SelfTail || c == VoiceCategory.SelfReflection || c == VoiceCategory.Flyby;

        /// <summary>
        /// Quyết định khi nhóm đã đầy: thay voice yếu nhất (`weakestScore`, mức còn lại) nếu tiếng mới to hơn nó; nhóm của mình thì
        /// luôn thay voice cũ nhất. Trả true nếu được phát.
        /// </summary>
        public static bool AdmitWhenFull(VoiceCategory c, double newGain, double weakestScore)
        {
            return AlwaysAdmit(c) || newGain > weakestScore;
        }

        /// <summary>Nhóm theo khoá chuỗi AUD-FIX (AudioEngine.Voices.cs): 1/2/4 súng mình; ≥ 16 người khác, 3 bit thấp là lớp.</summary>
        public static VoiceCategory FromChain(int chain)
        {
            switch (chain)
            {
                case 0: return VoiceCategory.Other;
                case 1: return VoiceCategory.SelfBody;
                case 2: return VoiceCategory.SelfTail;
                case 4: return VoiceCategory.SelfReflection;
            }
            if ((chain & 16) == 0) return VoiceCategory.Other; // khoá người khác luôn có bit 16 (có thể âm vì tràn số)
            switch (chain & 7)
            {
                case 1: return VoiceCategory.RemoteBody;
                case 2: return VoiceCategory.RemoteFar;
                case 3: return VoiceCategory.RemoteTail;
                case 4: return VoiceCategory.RemoteReflection;
                default: return VoiceCategory.Other;
            }
        }

        /// <summary>
        /// AUD-P0-FIX: nhóm ngân sách theo tên nhóm mẫu (sample_index.json) cho voice không đi qua chuỗi / cờ đặc biệt. Mọi mẫu súng,
        /// đuôi, nổ, xe, máy bay phải ra khác Other (trước đây `gun_tail_open_heavy` của pháo xe / lớp nổ nặng rơi vào Other: Cap = 0,
        /// MaxLife = 0, giữ voice 2–4 s; đo trận thật 16:15: 7 voice). Bước chân / vải, đạn găm, lựu đạn nảy, vỏ đạn rơi giữ cờ riêng của chúng (Footstep / Impact, không đoán theo nhóm mẫu: bước chân
        /// của mình là Vital, lớp tiếng chi tiết do DetailSfx tự quản); đạn rít: Flyby; nổ, pháo sáng, va chạm xe: Explosion; gun_tail_*: HeavyTail; gun_* / launcher / missile / pháo xe: HeavyBody;
        /// mech_*: GunFoley. Nhóm không liên quan tới súng / nổ (UI, hồi máu, bộ đàm...) vẫn là Other.
        /// </summary>
        public static VoiceCategory CategoryOfGroup(string group)
        {
            if (string.IsNullOrEmpty(group)) return VoiceCategory.Other;
            if (group.StartsWith("gun_tail", StringComparison.Ordinal)) return VoiceCategory.HeavyTail;
            if (group.StartsWith("gun_", StringComparison.Ordinal)
                || group.StartsWith("launcher_", StringComparison.Ordinal)
                || group.StartsWith("missile_", StringComparison.Ordinal)
                || group.StartsWith("veh_cannon", StringComparison.Ordinal)
                || group.StartsWith("whistle_", StringComparison.Ordinal)) return VoiceCategory.HeavyBody;
            if (group.StartsWith("mech_", StringComparison.Ordinal)) return VoiceCategory.GunFoley;
            if (group.StartsWith("explosion_", StringComparison.Ordinal) || group == "flashbang" || group == "flare" || group == "crumble"
                || group.StartsWith("veh_crash", StringComparison.Ordinal)) return VoiceCategory.Explosion;
            if (group.StartsWith("bullet_", StringComparison.Ordinal)) return VoiceCategory.Flyby;
            return VoiceCategory.Other;
        }

        /// <summary>true: nhóm mẫu này là súng / nổ / đạn / xe / máy bay nên không được phép ở Other (test quét sample_index.json).</summary>
        public static bool MustBeBudgeted(string group)
        {
            if (string.IsNullOrEmpty(group)) return false;
            string[] prefixes = { "gun_", "mech_", "explosion_", "launcher_", "missile_", "bullet_", "veh_cannon", "veh_crash", "whistle_" };
            for (int i = 0; i < prefixes.Length; i++)
            {
                if (group.StartsWith(prefixes[i], StringComparison.Ordinal)) return true;
            }
            return group == "flashbang" || group == "flare" || group == "crumble";
        }

        /// <summary>Tên ngắn cho log / snippet.</summary>
        public static string Short(VoiceCategory c)
        {
            switch (c)
            {
                case VoiceCategory.SelfBody: return "selfBody";
                case VoiceCategory.SelfTail: return "selfTail";
                case VoiceCategory.SelfReflection: return "selfRefl";
                case VoiceCategory.RemoteBody: return "remBody";
                case VoiceCategory.RemoteFar: return "remFar";
                case VoiceCategory.RemoteTail: return "remTail";
                case VoiceCategory.RemoteReflection: return "remRefl";
                case VoiceCategory.Explosion: return "boom";
                case VoiceCategory.Ambient: return "amb";
                case VoiceCategory.Footstep: return "step";
                case VoiceCategory.Flyby: return "flyby";
                case VoiceCategory.Impact: return "impact";
                case VoiceCategory.HeavyBody: return "heavy";
                case VoiceCategory.HeavyTail: return "heavyTail";
                case VoiceCategory.GunFoley: return "foley";
                default: return "other";
            }
        }
    }
}
