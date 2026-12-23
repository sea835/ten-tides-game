// Cảm giác trúng / hạ / bị trúng (W23 hitfx): chọn loại tiếng và dấu, nhịp pop của dấu trúng, chuỗi hạ, cường độ giật camera,
// đường cong ù tai, nhịp tim lúc máu thấp. Thuần số (không UnityEngine) để test ở CoreTests~; mọi tham số chỉnh là hằng số.
using System;

namespace TenTides.Core.Combat
{
    /// <summary>Loại phản hồi khi MÌNH bắn trúng: quyết định tiếng và dấu trúng.</summary>
    public enum HitCue { Body, Head, Armor, Friendly, Kill, KillHead, KillMelee }

    public static class HitFeel
    {
        // ---- chọn loại
        /// <summary>
        /// Đồng đội (`friendly`) luôn ra <see cref="HitCue.Friendly"/>: không phát tiếng "sướng". Hạ gục: dao/gần thắng đầu, đầu thắng thân.
        /// Trúng giáp (kể cả mũ) ra <see cref="HitCue.Armor"/>.
        /// </summary>
        public static HitCue Classify(string kind, bool head, bool armor, bool friendly, bool melee)
        {
            if (friendly) return HitCue.Friendly;
            if (kind == "kill") return melee ? HitCue.KillMelee : head ? HitCue.KillHead : HitCue.Kill;
            if (armor) return HitCue.Armor;
            return kind == "head" ? HitCue.Head : HitCue.Body;
        }

        public static bool IsKill(HitCue c) => c == HitCue.Kill || c == HitCue.KillHead || c == HitCue.KillMelee;

        /// <summary>Hạ gục luôn kêu; dấu thường nghỉ ngắn để bắn nhanh không lặp gắt (độ trễ vẫn 0: phát ngay nếu qua nghỉ).</summary>
        public static double CooldownMs(HitCue c)
        {
            switch (c)
            {
                case HitCue.Head: return 50.0;
                case HitCue.Armor: return 80.0;
                case HitCue.Friendly: return 250.0;
                case HitCue.Body: return 70.0;
                default: return 0.0;
            }
        }

        /// <summary>Bắn dồn dập (cách nhau dưới <see cref="RapidWindowMs"/>) thì nhỏ dần xuống <see cref="RapidMinGain"/> cho đỡ gắt.</summary>
        public const double RapidWindowMs = 220.0;
        public const float RapidMinGain = 0.6f;

        public static float RapidGain(double sinceLastMs)
        {
            if (sinceLastMs >= RapidWindowMs) return 1f;
            float u = (float)(Math.Max(0.0, sinceLastMs) / RapidWindowMs);
            return RapidMinGain + (1f - RapidMinGain) * u;
        }

        // ---- chuỗi hạ
        /// <summary>Hai mạng cách nhau không quá chừng này (ms) thì tính chuỗi (bằng KillStreak.ChainWindow).</summary>
        public const double ChainWindowMs = 4000.0;

        /// <summary>Bậc âm/banner theo số mạng trong chuỗi: 1 mạng = 0, 2 = 1, 3 = 2, 4 = 3, 5+ = 4.</summary>
        public static int KillTier(int chain) => chain <= 1 ? 0 : Math.Min(4, chain - 1);

        /// <summary>Hạ càng liên tiếp tiếng càng cao (mỗi bậc +6%) và to hơn (tối đa +20%).</summary>
        public static float KillRate(int chain) => 1f + 0.06f * KillTier(chain);

        public static float KillGain(int chain) => 1f + 0.05f * KillTier(chain);

        // ---- dấu trúng
        public const float PopSeconds = 0.09f;
        public const float PopPeakAt = 0.03f;
        public const float PopPeakScale = 1.25f;

        /// <summary>Nảy nhẹ 1,0 → 1,25 → 1,0 trong ~90 ms (đỉnh ở 30 ms).</summary>
        public static float MarkerScale(float ageSec)
        {
            if (ageSec <= 0f || ageSec >= PopSeconds) return 1f;
            float u = ageSec < PopPeakAt
                ? ageSec / PopPeakAt
                : 1f - (ageSec - PopPeakAt) / (PopSeconds - PopPeakAt);
            return 1f + (PopPeakScale - 1f) * Smooth(u);
        }

        /// <summary>Nét dày theo sát thương: +0,025 px mỗi điểm, tối đa gấp rưỡi.</summary>
        public static float MarkerLineWidth(float baseWidth, int damage)
        {
            float k = 1f + Math.Min(0.5f, Math.Max(0, damage) * 0.005f);
            return baseWidth * k;
        }

        public const float KillPopSeconds = 0.24f;

        /// <summary>Dấu hạ gục: bật từ nhỏ vọt lên 1,5 lần rồi lắng về 1, vừa xoay 60° về 0.</summary>
        public static void KillPose(float ageSec, out float scale, out float rotDeg)
        {
            if (ageSec >= KillPopSeconds) { scale = 1f; rotDeg = 0f; return; }
            float a = Math.Max(0f, ageSec);
            const float up = 0.06f;
            if (a < up)
            {
                scale = 0.55f + (1.5f - 0.55f) * Smooth(a / up);
            }
            else
            {
                float u = (a - up) / (KillPopSeconds - up);
                scale = 1.5f - 0.5f * Smooth(u);
            }

            float r = 1f - a / KillPopSeconds;
            rotDeg = 60f * r * r * r;
        }

        private static float Smooth(float u)
        {
            u = u < 0f ? 0f : u > 1f ? 1f : u;
            return u * u * (3f - 2f * u);
        }
    }

    /// <summary>Đếm chuỗi hạ liên hoàn của mình (cùng cửa sổ 4 s với KillStreak) để tiếng/banner leo thang.</summary>
    public sealed class KillChain
    {
        private double _last = double.NegativeInfinity;

        public int Count { get; private set; }

        /// <summary>Ghi một (hoặc n) mạng vừa hạ lúc nowMs; trả số mạng trong chuỗi.</summary>
        public int Register(double nowMs, int n = 1)
        {
            if (n <= 0) return Count;
            Count = nowMs - _last <= HitFeel.ChainWindowMs ? Count + n : n;
            _last = nowMs;
            return Count;
        }

        public void Reset()
        {
            Count = 0;
            _last = double.NegativeInfinity;
        }
    }

    /// <summary>
    /// Kênh báo "mình vừa bị trúng" cho các hệ không tham chiếu nhau (CameraDirector phát, AudioEngine nghe) để âm giật mình
    /// có sát thương mà không phải sửa AudioDirector. Chỉ luồng chính. Bên nghe tự gỡ khi bị huỷ.
    /// </summary>
    public static class HurtBus
    {
        /// <summary>(sát thương, giáp đỡ, trúng đầu theo server; null = không biết thì đoán theo sát thương).</summary>
        public static event Action<float, bool, bool?> Hurt;

        public static void Raise(float amount, bool armor, bool? head = null) => Hurt?.Invoke(amount, armor, head);
    }

    /// <summary>Cảm giác khi MÌNH bị trúng đạn.</summary>
    public static class HurtFeel
    {
        // Tin hurt cũ/không có cờ "đầu" thì đoán từ sát thương một phát (đầu ≈ gấp đôi thân; mũ giảm bớt).
        public const float HeadDamageUnarmored = 55f;
        public const float HeadDamageArmored = 35f;

        public static bool IsHeadHit(float amount, bool armor, bool? explicitHead = null)
        {
            if (explicitHead.HasValue) return explicitHead.Value;
            return amount >= (armor ? HeadDamageArmored : HeadDamageUnarmored);
        }

        /// <summary>Cường độ 0–1: đầu từ 0,7 trở lên; thân tối đa 0,6 (cú đẩy nhỏ hơn hẳn).</summary>
        public static float Intensity(float amount, bool head)
        {
            float a = Math.Max(0f, amount);
            return head ? Math.Min(1f, 0.7f + a / 300f) : Math.Min(0.6f, Math.Max(0.1f, a / 100f));
        }

        public const float KickRecoverSeconds = 0.25f;

        /// <summary>Góc giật đầu (độ): đầu 3–5°, thân 0,5–1,8°.</summary>
        public static float CameraKickDeg(float intensity, bool head)
        {
            float i = Math.Max(0f, Math.Min(1f, intensity));
            if (head) return 3f + 2f * Math.Min(1f, Math.Max(0f, (i - 0.7f) / 0.3f));
            return 0.5f + 1.3f * (i / 0.6f);
        }

        /// <summary>Chớp viền (giây): đầu 80 ms, thân 50 ms.</summary>
        public static float FlashSeconds(bool head) => head ? 0.08f : 0.05f;

        /// <summary>Thời gian bí tiếng thế giới + ù tai: đầu 1–2 s theo cường độ; thân chỉ khi nặng (≥ 0,5) và ngắn 0,5 s.</summary>
        public static float TinnitusSeconds(float intensity, bool head)
        {
            if (head) return 1f + Math.Max(0f, Math.Min(1f, (intensity - 0.7f) / 0.3f));
            return intensity >= 0.5f ? 0.5f : 0f;
        }

        /// <summary>Độ to tiếng ù tai theo thời gian: giữ 25% đầu rồi tắt dần mượt về 0 (đã nướng vào mẫu).</summary>
        public static float TinnitusLevel(float t, float dur)
        {
            if (dur <= 0f || t < 0f) return 0f;
            float hold = dur * 0.25f;
            if (t <= hold) return 1f;
            float u = (t - hold) / (dur - hold);
            if (u >= 1f) return 0f;
            float k = 1f - u;
            return k * k;
        }

        // ---- máu thấp
        public const float LowHp = 30f;

        /// <summary>Chu kỳ nhịp tim (s): 66 bpm lúc 30 máu → 130 bpm lúc ≤ 5.</summary>
        public static float HeartbeatPeriod(float hp)
        {
            float t = Math.Max(0f, Math.Min(1f, (LowHp - hp) / (LowHp - 5f)));
            return 60f / (66f + 64f * t);
        }

        /// <summary>Xung "thịch-thịch": hai nhịp trong một chu kỳ (phase 0–1), đỉnh 1 ở nhịp đầu, 0,6 ở nhịp sau.</summary>
        public static float HeartbeatPulse(float phase)
        {
            float p = phase - (float)Math.Floor(phase);
            return Math.Max(Bump(p, 0f, 0.07f), 0.6f * Bump(p, 0.30f, 0.07f));
        }

        private static float Bump(float p, float c, float w)
        {
            float d = (p - c) / w;
            return (float)Math.Exp(-d * d);
        }
    }

    /// <summary>
    /// Giới hạn tần suất "giật mình": cú đầu cách cú đầu trước ≥ 1,2 s mới giật đủ; trong 6 s sau cú đầu thì giật chỉ 60%.
    /// Cú thân cách ≥ 120 ms. Bị từ chối thì trả <see cref="Shock.None"/> (người gọi hạ xuống thân nếu muốn).
    /// </summary>
    public sealed class HurtShockGate
    {
        public enum Shock { None, Body, Head }

        public const double HeadMinGapMs = 1200.0;
        public const double HeadRepeatWindowMs = 6000.0;
        public const float HeadRepeatScale = 0.6f;
        public const double BodyMinGapMs = 120.0;

        private double _lastHead = double.NegativeInfinity;
        private double _lastAny = double.NegativeInfinity;

        public Shock Allow(double nowMs, bool head, out float scale)
        {
            scale = 1f;
            if (head && nowMs - _lastHead >= HeadMinGapMs)
            {
                if (nowMs - _lastHead < HeadRepeatWindowMs) scale = HeadRepeatScale;
                _lastHead = nowMs;
                _lastAny = nowMs;
                return Shock.Head;
            }

            if (nowMs - _lastAny < BodyMinGapMs) return Shock.None;
            _lastAny = nowMs;
            if (head) scale = HeadRepeatScale; // đầu bị chặn nhịp: vẫn là một cú đẩy, nhỏ hơn
            return Shock.Body;
        }

        public void Reset()
        {
            _lastHead = double.NegativeInfinity;
            _lastAny = double.NegativeInfinity;
        }
    }
}
