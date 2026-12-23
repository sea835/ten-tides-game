using System;
using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Loại tiếng phản hồi chiến đấu (dấu trúng, xác nhận hạ, bị trúng, giáp đỡ đạn).</summary>
    public enum HitSoundKind
    {
        /// <summary>Dấu trúng thân (tích ngắn).</summary>
        Body = 0,
        /// <summary>Dấu trúng đầu (tích + chuông kim loại).</summary>
        Head = 1,
        /// <summary>Hạ gục (thụp trầm + tích chuông ngắn).</summary>
        Kill = 2,
        /// <summary>Hạ gục bằng phát trúng đầu (chuông kim loại ngân dài).</summary>
        KillHead = 3,
        /// <summary>Mình trúng đạn: va chạm đục và thụp trầm.</summary>
        Hurt = 4,
        /// <summary>Giáp đỡ đạn: tiếng tấm giáp kêu "cạch".</summary>
        ArmorHit = 5,
        /// <summary>Mình bắn trúng địch có giáp: "keng" kim loại đục, khác tiếng giáp của mình (W23).</summary>
        ArmorMark = 6,
        /// <summary>Bắn trúng đồng đội: "bụp" trầm xuống giọng, không có tiếng thưởng (W23).</summary>
        Friendly = 7,
        /// <summary>Hạ bằng dao / cận chiến: thụp nặng + lưỡi xé gió, không chuông (W23).</summary>
        KillMelee = 8,
        /// <summary>Mình bị bắn trúng đầu: "ping" kim loại sát tai + thụp (W23).</summary>
        HurtHead = 9,
        /// <summary>Ù tai 2 s sau cú bắn đầu: hai tông cao lệch nhau, tắt dần theo <see cref="HurtFeel.TinnitusLevel"/> (W23).</summary>
        Tinnitus = 10,
        /// <summary>Nhịp tim "thịch-thịch" lúc máu thấp (W23).</summary>
        Heartbeat = 11
    }

    /// <summary>
    /// Bộ tổng hợp tiếng phản hồi chiến đấu bằng code, mô phỏng v.osc / v.noise của web (đường bao mũ
    /// attack → decay, bộ lọc biquad cho tiếng ồn). Không dùng mẫu thu sẵn, không cấp phát trong lúc trận chạy
    /// (mỗi loại chỉ dựng một lần).
    /// TS: apps/client/src/game/sound/guns.ts dòng 1142–1195 (playHitMarker, playKillConfirm), 1231 (playArmorHit), 1219 (playHurt)
    /// TS: apps/client/src/game/sound/engine.ts dòng 316–366 (envelope, noiseBurst, tone)
    /// </summary>
    public static class HitSynth
    {
        public const int SampleRate = 44100;

        /// <summary>Số loại tiếng (theo enum), cho bộ nhớ đệm clip.</summary>
        public const int KindCount = 12;

        /// <summary>Thời lượng mẫu ù tai (giây): bằng cú bắn đầu mạnh nhất (<see cref="HurtFeel.TinnitusSeconds"/> = 2 s).</summary>
        public const float TinnitusSeconds = 2f;

        /// <summary>Độ dài vùng đệm dựng tiếng (giây): chuông hạ-đầu 1,3 s + đuôi hồi âm 0,9 s, chừa dư.</summary>
        public const float BufferSeconds = 3.4f;

        /// <summary>Lượng hồi âm của tiếng xác nhận hạ thân. TS: guns.ts dòng 1168 (reverb 0.06).</summary>
        public const float KillReverb = 0.06f;

        /// <summary>Lượng hồi âm của tiếng xác nhận hạ trúng đầu. TS: guns.ts dòng 1168 (reverb 0.18).</summary>
        public const float KillHeadReverb = 0.18f;

        /// <summary>Lượng hồi âm của tiếng chuỗi hạ. TS: guns.ts dòng 1197 (reverb 0.22).</summary>
        public const float StreakReverb = 0.22f;

        /// <summary>Tiếng chuỗi hạ phát trễ chừng này sau tiếng xác nhận. TS: guns.ts dòng 1197 (delay 0.16).</summary>
        public const float StreakDelay = 0.16f;

        /// <summary>Số bậc chuỗi hạ (1–5). TS: killStreak.ts dòng 24 (CalloutTier).</summary>
        public const int StreakTierCount = 5;

        /// <summary>Độ to gốc của từng loại, bằng tham số `level` của voice() trong web.</summary>
        public static float LevelOf(HitSoundKind kind)
        {
            switch (kind)
            {
                case HitSoundKind.Body: return 0.5f;
                case HitSoundKind.Head: return 0.6f;
                case HitSoundKind.Kill: return 0.65f;
                case HitSoundKind.KillHead: return 0.75f;
                case HitSoundKind.Hurt: return 0.6f;
                case HitSoundKind.ArmorHit: return 0.45f;
                case HitSoundKind.ArmorMark: return 0.5f;
                case HitSoundKind.Friendly: return 0.35f;
                case HitSoundKind.KillMelee: return 0.6f;
                case HitSoundKind.HurtHead: return 0.85f;
                case HitSoundKind.Tinnitus: return 0.3f;
                case HitSoundKind.Heartbeat: return 0.8f;
                default: return 0.5f;
            }
        }

        public enum Wave { Sine, Triangle }

        public enum FilterType { LowPass, HighPass, BandPass }

        /// <summary>Dựng mẫu mono của một loại tiếng (đã nhân độ to gốc, đỉnh không vượt 1). Kết quả cố định theo seed.</summary>
        public static float[] Render(HitSoundKind kind, int seed = 7)
        {
            var rng = new System.Random(seed);
            // Dài nhất là chuông hạ-đầu ngân 1,25 s cộng đuôi hồi âm; chừa dư.
            float[] buf = new float[(int)(SampleRate * BufferSeconds)];
            int used = 0;

            switch (kind)
            {
                case HitSoundKind.Body:
                    used = Math.Max(used, MarkerBase(buf, rng));
                    // "Thock" thân: thụp ngắn 230 → 110 Hz dưới cái tích, cho cảm giác trúng thịt.
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 230f, 110f, 0.002f, 0.06f, 0.5f));
                    break;
                case HitSoundKind.Head:
                {
                    // "Tink" kim loại sắc, cao hơn thân: nhát nứt + chuông không hòa âm (tỉ lệ 1 : 2,76 : 5,4) ngân ~0,3 s.
                    const float f = 3100f;
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.HighPass, 6500f, 0f, 0.7f, false, 0.0005f, 0.012f, 0.55f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Triangle, 3600f, 0f, 0.0008f, 0.03f, 0.55f));
                    used = Math.Max(used, Osc(buf, 0.002f, Wave.Sine, f, 0f, 0.002f, 0.34f, 0.5f));
                    used = Math.Max(used, Osc(buf, 0.002f, Wave.Sine, f * 2.76f, 0f, 0.002f, 0.2f, 0.22f));
                    used = Math.Max(used, Osc(buf, 0.002f, Wave.Sine, f * 5.4f, 0f, 0.002f, 0.09f, 0.09f));
                    break;
                }
                case HitSoundKind.Kill:
                    // Nhiều lớp "đã tai": thụp trầm + bom thấp, nhát nứt, rồi hai tiếng ting/chuông nhỏ đi lên (quãng bốn).
                    used = Math.Max(used, KillThump(buf, rng, 0.85f, 0.22f, 0.45f, 0.12f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 90f, 38f, 0.004f, 0.38f, 0.6f));
                    used = Math.Max(used, Noise(buf, rng, 0.004f, FilterType.BandPass, 3200f, 0f, 2f, false, 0.001f, 0.02f, 0.35f));
                    used = Math.Max(used, Osc(buf, 0.01f, Wave.Triangle, 1046f, 0f, 0.005f, 0.22f, 0.3f));
                    used = Math.Max(used, Osc(buf, 0.01f, Wave.Sine, 1046f * 2.4f, 0f, 0.005f, 0.1f, 0.1f));
                    used = Math.Max(used, Osc(buf, 0.07f, Wave.Triangle, 1397f, 0f, 0.005f, 0.3f, 0.22f));
                    used = Math.Max(used, Osc(buf, 0.07f, Wave.Sine, 1397f * 2.76f, 0f, 0.003f, 0.14f, 0.07f));
                    used = AddReverb(buf, used, KillReverb);
                    break;
                case HitSoundKind.KillHead:
                {
                    used = Math.Max(used, KillThump(buf, rng, 0.85f, 0.22f, 0.45f, 0.12f));
                    // Chuông kim loại trong, sáng, ngân dài; một cặp lệch vài Hz cho tiếng "rung".
                    float f = 1975f * (0.99f + 0.02f * (float)rng.NextDouble());
                    used = Math.Max(used, Noise(buf, rng, 0.004f, FilterType.HighPass, 6500f, 0f, 0.7f, false, 0.001f, 0.012f, 0.55f));
                    used = Math.Max(used, Osc(buf, 0.004f, Wave.Sine, f, 0f, 0.002f, 1.25f, 0.5f));
                    used = Math.Max(used, Osc(buf, 0.004f, Wave.Sine, f + 4.5f, 0f, 0.002f, 1.05f, 0.28f));
                    used = Math.Max(used, Osc(buf, 0.004f, Wave.Sine, f * 2.76f, 0f, 0.001f, 0.55f, 0.22f));
                    used = Math.Max(used, Osc(buf, 0.004f, Wave.Sine, f * 5.4f, 0f, 0.001f, 0.22f, 0.1f));
                    used = Math.Max(used, Osc(buf, 0.004f, Wave.Sine, f * 8.93f, 0f, 0.001f, 0.09f, 0.05f));
                    used = Math.Max(used, Osc(buf, 0.07f, Wave.Sine, f * 1.5f, 0f, 0.002f, 0.6f, 0.16f));
                    // Lớp riêng của phát đầu: nhát nứt sọ (nhiễu băng giữa) + bom thấp dài hơn tiếng hạ thân.
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.BandPass, 2400f, 0f, 1.2f, false, 0.0005f, 0.03f, 0.6f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 80f, 32f, 0.004f, 0.5f, 0.55f));
                    used = AddReverb(buf, used, KillHeadReverb);
                    break;
                }
                case HitSoundKind.KillMelee:
                    // Nặng và khô: thụp thấp + nhát xé của lưỡi (nhiễu quét từ cao xuống), không chuông.
                    used = Math.Max(used, KillThump(buf, rng, 0.9f, 0.26f, 0.5f, 0.14f));
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.BandPass, 5200f, 900f, 1.4f, false, 0.001f, 0.09f, 0.5f));
                    used = Math.Max(used, Osc(buf, 0.03f, Wave.Sine, 140f, 55f, 0.004f, 0.3f, 0.5f));
                    break;
                case HitSoundKind.ArmorMark:
                {
                    const float f = 1750f; // keng đục: tam giác + hai thành phần không hòa âm + thụp
                    used = Math.Max(used, Osc(buf, 0f, Wave.Triangle, f, 0f, 0.001f, 0.1f, 0.6f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, f * 2.43f, 0f, 0.001f, 0.06f, 0.3f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, f * 4.1f, 0f, 0.001f, 0.035f, 0.15f));
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.HighPass, 4000f, 0f, 0.7f, false, 0.0005f, 0.02f, 0.4f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 160f, 80f, 0.003f, 0.07f, 0.45f));
                    break;
                }
                case HitSoundKind.Friendly:
                    // Hai nốt trầm đi xuống (kiểu "sai rồi"): không sáng, không chuông.
                    used = Math.Max(used, Osc(buf, 0f, Wave.Triangle, 240f, 190f, 0.004f, 0.11f, 0.55f));
                    used = Math.Max(used, Osc(buf, 0.09f, Wave.Triangle, 180f, 135f, 0.004f, 0.16f, 0.5f));
                    break;
                case HitSoundKind.HurtHead:
                {
                    // Ping kim loại sát tai (như đạn gõ mũ) + thụp đầu bị đập + nhát nứt.
                    const float f = 4300f;
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.HighPass, 5000f, 0f, 0.7f, false, 0.0004f, 0.02f, 0.8f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, f, 0f, 0.0008f, 0.55f, 0.55f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, f * 1.59f, 0f, 0.0008f, 0.32f, 0.3f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, f * 2.76f, 0f, 0.0008f, 0.18f, 0.16f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 110f, 36f, 0.003f, 0.2f, 1f));
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.LowPass, 900f, 250f, 0.7f, true, 0.003f, 0.1f, 0.9f));
                    break;
                }
                case HitSoundKind.Heartbeat:
                    // Hai cú thịch: thụp sin 70 → 40 Hz, cú sau nhỏ hơn, cách 0,17 s; nhiễu nâu lọc thấp cho "ướt".
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 70f, 40f, 0.01f, 0.14f, 1f));
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.LowPass, 160f, 0f, 0.7f, true, 0.01f, 0.08f, 0.5f));
                    used = Math.Max(used, Osc(buf, 0.17f, Wave.Sine, 62f, 38f, 0.01f, 0.16f, 0.7f));
                    used = Math.Max(used, Noise(buf, rng, 0.17f, FilterType.LowPass, 140f, 0f, 0.7f, true, 0.01f, 0.09f, 0.35f));
                    break;
                case HitSoundKind.Tinnitus:
                    used = Math.Max(used, TinnitusTone(buf, 6800f, 0.5f));
                    used = Math.Max(used, TinnitusTone(buf, 7140f, 0.35f)); // lệch 340 Hz: nghe "rè" như ù thật
                    used = Math.Max(used, TinnitusTone(buf, 3400f, 0.12f));
                    break;
                case HitSoundKind.Hurt:
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.LowPass, 1200f, 300f, 0.7f, true, 0.005f, 0.12f, 1f));
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.BandPass, 700f, 0f, 1.5f, false, 0.005f, 0.05f, 0.6f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 95f, 38f, 0.005f, 0.22f, 1f));
                    break;
                case HitSoundKind.ArmorHit:
                {
                    float f = 1275f;
                    used = Math.Max(used, Osc(buf, 0f, Wave.Triangle, f, 0f, 0.005f, 0.12f, 0.6f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, f * 2.43f, 0f, 0.005f, 0.07f, 0.3f));
                    used = Math.Max(used, Noise(buf, rng, 0f, FilterType.HighPass, 3500f, 0f, 0.7f, false, 0.001f, 0.03f, 0.6f));
                    used = Math.Max(used, Osc(buf, 0f, Wave.Sine, 130f, 60f, 0.005f, 0.08f, 0.5f));
                    break;
                }
            }

            return Finish(buf, used, LevelOf(kind));
        }

        // Dấu trúng cơ bản (thân / đầu): tích tam giác 2600 Hz + nhiễu cao.
        private static int MarkerBase(float[] buf, System.Random rng)
        {
            int a = Osc(buf, 0f, Wave.Triangle, 2600f, 0f, 0.001f, 0.03f, 0.6f);
            int b = Noise(buf, rng, 0f, FilterType.HighPass, 5000f, 0f, 0.7f, false, 0.001f, 0.015f, 0.4f);
            return Math.Max(a, b);
        }

        // Tông ù tai: sin thuần, độ to theo HurtFeel.TinnitusLevel trong TinnitusSeconds (vào nhanh 8 ms để không "tạch").
        private static int TinnitusTone(float[] buf, float freq, float peak)
        {
            int n = Math.Min(buf.Length, (int)(SampleRate * TinnitusSeconds));
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                phase += freq / SampleRate;
                phase -= Math.Floor(phase);
                float fadeIn = Mathf.Clamp01(t / 0.008f);
                buf[i] += Mathf.Sin((float)phase * 2f * Mathf.PI) * HurtFeel.TinnitusLevel(t, TinnitusSeconds) * fadeIn * peak;
            }

            return n;
        }

        // Thụp trầm "đòn đã kết thúc": sine 150 → 48 Hz cộng nhiễu nâu lọc thấp.
        private static int KillThump(float[] buf, System.Random rng, float peak, float decay, float noisePeak, float noiseDecay)
        {
            int a = Osc(buf, 0f, Wave.Sine, 150f, 48f, 0.005f, decay, peak);
            int b = Noise(buf, rng, 0f, FilterType.LowPass, 500f, 0f, 0.7f, true, 0.005f, noiseDecay, noisePeak);
            return Math.Max(a, b);
        }

        /// <summary>
        /// Tiếng nhấn cho thông báo chuỗi hạ (DOUBLE KILL...): chuỗi nốt chuông đi lên theo giai ngũ cung, bậc càng cao càng
        /// nhiều nốt, càng cao; bậc 4–5 thêm tiếng trống trầm và hợp âm ngân. Có hồi âm 0,22 và trễ 0,16 s (đã nướng vào đầu
        /// mẫu vì bus UI không hỗ trợ trễ). Bậc ngoài 1–5 được kẹp vào khoảng đó.
        /// TS: apps/client/src/game/sound/guns.ts dòng 1196–1218 (playStreakStinger)
        /// </summary>
        public static float[] RenderStreak(int tier, int seed = 7)
        {
            tier = Mathf.Clamp(tier, 1, StreakTierCount);
            float[] buf = new float[(int)(SampleRate * BufferSeconds)];
            var rng = new System.Random(seed + tier);
            int used = 0;
            float t0 = StreakDelay;
            // Âm giai ngũ cung (C D E G A) lên dần: nghe "thắng", không chói.
            float[] scale = { 523.25f, 587.33f, 659.25f, 783.99f, 880f, 1046.5f, 1174.66f, 1318.5f };
            int notes = Mathf.Clamp(tier + 1, 2, 6);
            int baseIdx = Mathf.Clamp(tier - 1, 0, 2);
            for (int i = 0; i < notes; i++)
            {
                float f = scale[baseIdx + i];
                float at = t0 + i * 0.065f;
                used = Math.Max(used, Osc(buf, at, Wave.Triangle, f, 0f, 0.005f, 0.28f, 0.3f));
                used = Math.Max(used, Osc(buf, at, Wave.Sine, f * 2.76f, 0f, 0.005f, 0.12f, 0.07f));
            }

            float end = t0 + notes * 0.065f;
            if (tier >= 4)
            {
                used = Math.Max(used, Osc(buf, t0, Wave.Sine, 110f, 42f, 0.005f, 0.45f, 0.9f));
                used = Math.Max(used, Noise(buf, rng, t0, FilterType.LowPass, 380f, 0f, 0.7f, true, 0.005f, 0.3f, 0.5f));
                // Hợp âm ngân cuối (nốt cuối + quãng ba + quãng năm).
                float top = scale[baseIdx + notes - 1];
                float[] mult = { 1f, 1.26f, 1.5f };
                for (int k = 0; k < mult.Length; k++)
                {
                    used = Math.Max(used, Osc(buf, end, Wave.Triangle, top * mult[k], 0f, 0.005f, 0.9f, 0.12f));
                }
            }

            used = AddReverb(buf, used, StreakReverb);
            return Finish(buf, used, StreakLevel);
        }

        /// <summary>Độ to gốc của tiếng chuỗi hạ. TS: guns.ts dòng 1197 (level 0.6).</summary>
        public const float StreakLevel = 0.6f;

        /// <summary>Thời gian vang của bộ hồi âm (giây, RT60). Đáp ứng xung của web dài 2,2 s tắt dần.</summary>
        public const float ReverbRt60 = 1.2f;

        /// <summary>
        /// Cộng hồi âm vào `buf` (từ mẫu 0 tới `used`) bằng bộ Schroeder rẻ (4 lọc lược song song + 2 lọc thông-tất), lượng
        /// `wet` (0–1) giống mức gửi (send) của web. Thay cho bộ ConvolverNode dùng chung của bản web: một lần dựng, không
        /// tốn gì lúc phát. Trả về độ dài mới (đã kéo dài theo đuôi, tối đa hết vùng đệm).
        /// TS: apps/client/src/game/sound/guns.ts dòng 40–75 (reverbSend), 209–213 (đường gửi)
        /// </summary>
        public static int AddReverb(float[] buf, int used, float wet)
        {
            if (wet <= 0f || used <= 0)
            {
                return used;
            }

            int tail = (int)(SampleRate * ReverbRt60 * 0.75f);
            int n = Math.Min(buf.Length, used + tail);
            float[] src = new float[n];
            Array.Copy(buf, src, Math.Min(used, n));

            float[] combMs = { 29.7f, 37.1f, 41.1f, 43.7f };
            float[] wetBuf = new float[n];
            for (int c = 0; c < combMs.Length; c++)
            {
                int d = Math.Max(1, (int)(combMs[c] * 0.001f * SampleRate));
                // Độ lợi hồi tiếp để mỗi lọc tắt 60 dB sau đúng RT60.
                float g = Mathf.Pow(10f, -3f * (d / (float)SampleRate) / ReverbRt60);
                float[] line = new float[d];
                int w = 0;
                for (int i = 0; i < n; i++)
                {
                    float y = line[w];
                    line[w] = src[i] + y * g;
                    w = w + 1 == d ? 0 : w + 1;
                    wetBuf[i] += y;
                }
            }

            AllPass(wetBuf, n, 0.005f, 0.5f);
            AllPass(wetBuf, n, 0.0017f, 0.5f);

            // Bó tròn đuôi (50 ms cuối) cho khỏi tiếng "tạch" khi cắt.
            int fade = Math.Min(n, SampleRate / 20);
            float gain = wet * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float f = i >= n - fade ? (n - i) / (float)fade : 1f;
                buf[i] += wetBuf[i] * gain * f;
            }

            return n;
        }

        private static void AllPass(float[] x, int n, float seconds, float g)
        {
            int d = Math.Max(1, (int)(seconds * SampleRate));
            float[] line = new float[d];
            int w = 0;
            for (int i = 0; i < n; i++)
            {
                float delayed = line[w];
                float v = x[i] + delayed * g;
                line[w] = v;
                x[i] = delayed - v * g;
                w = w + 1 == d ? 0 : w + 1;
            }
        }

        /// <summary>Đường bao của web: 0,0001 → peak (mũ) trong `attack`, rồi peak → 0,0001 (mũ) trong `decay`.</summary>
        public static float Envelope(float t, float attack, float decay, float peak)
        {
            const float floor = 0.0001f;
            float pk = Mathf.Max(0.0002f, peak);
            if (t < 0f) return 0f;
            if (t < attack)
            {
                float u = attack > 0f ? t / attack : 1f;
                return floor * Mathf.Pow(pk / floor, u);
            }

            float v = decay > 0f ? (t - attack) / decay : 1f;
            if (v >= 1f) return 0f;
            return pk * Mathf.Pow(floor / pk, v);
        }

        /// <summary>Thêm một nốt dao động tại thời điểm `at` (giây); trả về số mẫu đã dùng (chỉ số mẫu cuối + 1).</summary>
        public static int Osc(float[] buf, float at, Wave wave, float freq, float freqEnd, float attack, float decay, float peak)
        {
            int start = (int)(at * SampleRate);
            float total = attack + decay;
            int len = (int)((total + 0.05f) * SampleRate);
            int end = Math.Min(buf.Length, start + len);
            double phase = 0.0;
            for (int i = start; i < end; i++)
            {
                float t = (i - start) / (float)SampleRate;
                float f = freqEnd > 0f && total > 0f ? freq * Mathf.Pow(freqEnd / freq, Mathf.Min(1f, t / total)) : freq;
                phase += f / SampleRate;
                phase -= Math.Floor(phase);
                float p = (float)phase;
                // Tam giác chuẩn: 0 → 1 → -1 → 0 trong một chu kỳ.
                float s = wave == Wave.Sine
                    ? Mathf.Sin(p * 2f * Mathf.PI)
                    : (p < 0.25f ? 4f * p : (p < 0.75f ? 2f - 4f * p : 4f * p - 4f));

                buf[i] += s * Envelope(t, attack, decay, peak);
            }

            return end;
        }

        /// <summary>Thêm một đoạn nhiễu (trắng hoặc nâu) qua bộ lọc biquad (có thể quét tần số), có đường bao.</summary>
        public static int Noise(float[] buf, System.Random rng, float at, FilterType type, float freq, float freqEnd, float q, bool brown, float attack, float decay, float peak)
        {
            int start = (int)(at * SampleRate);
            float total = attack + decay;
            int len = (int)((total + 0.05f) * SampleRate);
            int end = Math.Min(buf.Length, start + len);
            var bq = new Biquad();
            bq.Set(type, freq, q);
            float brownState = 0f;
            for (int i = start; i < end; i++)
            {
                float t = (i - start) / (float)SampleRate;
                if (freqEnd > 0f && ((i - start) & 15) == 0 && total > 0f)
                {
                    bq.Set(type, freq * Mathf.Pow(freqEnd / freq, Mathf.Min(1f, t / total)), q);
                }

                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float x;
                if (brown)
                {
                    brownState = (brownState + 0.02f * w) / 1.02f;
                    x = brownState * 3.5f;
                }
                else
                {
                    x = w;
                }

                buf[i] += bq.Process(x) * Envelope(t, attack, decay, peak);
            }

            return end;
        }

        // Cắt đuôi, nhân độ to gốc; nếu đỉnh vượt 0,98 thì hạ cả đoạn xuống (không méo).
        private static float[] Finish(float[] buf, int used, float level)
        {
            int n = Math.Max(1, Math.Min(buf.Length, used));
            var outBuf = new float[n];
            float peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float v = buf[i] * level;
                outBuf[i] = v;
                float a = Mathf.Abs(v);
                if (a > peak) peak = a;
            }

            if (peak > 0.98f)
            {
                float k = 0.98f / peak;
                for (int i = 0; i < n; i++) outBuf[i] *= k;
            }

            return outBuf;
        }

        /// <summary>Biquad RBJ (lowpass / highpass: Q cố định 0,707; bandpass: Q tuyến tính, độ lợi đỉnh 0 dB).</summary>
        private struct Biquad
        {
            private float _b0, _b1, _b2, _a1, _a2, _z1, _z2;

            public void Set(FilterType type, float freq, float q)
            {
                float f = Mathf.Clamp(freq, 20f, SampleRate * 0.45f);
                float w0 = 2f * Mathf.PI * f / SampleRate;
                float cos = Mathf.Cos(w0);
                float sin = Mathf.Sin(w0);
                float qq = type == FilterType.BandPass ? Mathf.Max(0.1f, q) : 0.7071f;
                float alpha = sin / (2f * qq);
                float a0 = 1f + alpha;
                float b0, b1, b2;
                switch (type)
                {
                    case FilterType.LowPass:
                        b0 = (1f - cos) * 0.5f; b1 = 1f - cos; b2 = b0;
                        break;
                    case FilterType.HighPass:
                        b0 = (1f + cos) * 0.5f; b1 = -(1f + cos); b2 = b0;
                        break;
                    default:
                        b0 = alpha; b1 = 0f; b2 = -alpha;
                        break;
                }

                _b0 = b0 / a0;
                _b1 = b1 / a0;
                _b2 = b2 / a0;
                _a1 = -2f * cos / a0;
                _a2 = (1f - alpha) / a0;
            }

            public float Process(float x)
            {
                float y = _b0 * x + _z1;
                _z1 = _b1 * x - _a1 * y + _z2;
                _z2 = _b2 * x - _a2 * y;
                return y;
            }
        }
    }
}
