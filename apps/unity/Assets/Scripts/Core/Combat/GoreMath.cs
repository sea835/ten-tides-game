// Số liệu máu me (W24 gore): tầm văng, cỡ vệt, vũng loang, giọt rỉ, vệt máu mép màn hình. Thuần số (không UnityEngine) để test ở CoreTests~.
using System;

namespace TenTides.Core.Combat
{
    public static class GoreMath
    {
        // ---- ngân sách decal máu (không cấp phát mỗi khung; cũ nhất mất trước)
        public const int SplatterSlots = 80;
        public const int PuddleSlots = 16;
        /// <summary>Vệt máu nhỏ giọt lần theo người bị thương (W30); vòng riêng để không đẩy mất vệt văng.</summary>
        public const int TrailSlots = 64;
        public const int MaxDecals = SplatterSlots + PuddleSlots + TrailSlots; // 160

        // ---- văng lên bề mặt
        public const float BodyReachMax = 2.5f;
        public const float HeadReachMax = 3.5f;

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Smooth(float u) { u = Clamp01(u); return u * u * (3f - 2f * u); }

        /// <summary>Tầm raycast tìm bề mặt phía sau nạn nhân (m): thân ≤ 2,5; đầu / đạn mạnh (tỉa) văng xa hơn, ≤ 3,5.</summary>
        public static float Reach(bool head, int damage)
        {
            float d = Clamp01(damage / 100f);
            return head ? 2.6f + 0.9f * d : 1.6f + 0.9f * d;
        }

        /// <summary>Cỡ vệt máu (m): to dần theo sát thương, đầu ×1,45.</summary>
        public static float SplatterSize(bool head, int damage)
        {
            float s = 1.65f + 0.5f * Clamp01(damage / 100f); // cạnh ô gồm cả giọt bắn xa; lõi chỉ ~15%
            return head ? s * 1.35f : s;
        }

        /// <summary>Tỉ lệ kéo dài của vệt theo độ sượt của đạn với bề mặt: vuông góc = 1, sượt = 1,7 (hình giọt kéo dọc hướng đạn).</summary>
        public static float Stretch(float absDotDirNormal) => 1f + 0.7f * (1f - Clamp01(absDotDirNormal));

        /// <summary>Số vệt nhỏ trên đất dưới chân nạn nhân: 1, thêm 1 khi đòn nặng (≥ 40) hoặc đầu.</summary>
        public static int FloorSpots(bool head, int damage) => head || damage >= 40 ? 2 : 1;

        public const float DripSeconds = 3.5f;

        // ---- vũng dưới xác
        public const float PuddleGrowSeconds = 5f;
        public const float PuddleLifeSeconds = 14f;
        public const float PuddleFadeSeconds = 4f;
        public const float PuddleDrySeconds = 9f;
        public const float SplatterDrySeconds = 10f;

        /// <summary>Bán kính vũng theo tuổi: nở nhanh lúc đầu rồi chậm dần (ease-out lập phương), xong sau <see cref="PuddleGrowSeconds"/>.</summary>
        public static float PuddleRadius(float finalRadius, float age)
        {
            float u = Clamp01(age / PuddleGrowSeconds);
            float e = 1f - (1f - u) * (1f - u) * (1f - u);
            return finalRadius * (0.08f + 0.92f * e);
        }

        /// <summary>Độ đậm vũng: đầy tới lúc sắp hết đời rồi mờ trong <see cref="PuddleFadeSeconds"/> cuối.</summary>
        public static float PuddleOpacity(float age)
        {
            float left = PuddleLifeSeconds - age;
            return left >= PuddleFadeSeconds ? 1f : Smooth(left / PuddleFadeSeconds);
        }

        /// <summary>Vết bám lâu: nhạt nhẹ theo tuổi (1 → 0,55 trong 90 s) để cảnh không đỏ dần quá mức.</summary>
        public static float StainOpacity(float age) => 1f - 0.45f * Clamp01(age / 90f);

        /// <summary>Bán kính cuối của vũng (m): 0,55–0,8 theo hạt giống 0–1.</summary>
        public static float PuddleFinalRadius(float r01) => 0.55f + 0.25f * Clamp01(r01);

        // ---- vệt giọt theo mức chảy máu 0–3 (bit 10–11 của PlayerState.wounds)
        public const float TrailLifeSeconds = 60f;
        /// <summary>Đứng yên thì không chồng giọt: phải đi chừng này (m) hoặc chờ <see cref="TrailStillSeconds"/>.</summary>
        public const float TrailStep = 0.35f;
        /// <summary>Cạnh hộp decal của một giọt (mét); giọt chính trong ảnh chỉ rộng 13–25 % cạnh này, tức ≈ 5–15 cm.</summary>
        public static float TrailSize(float r01, int level) => 0.32f + 0.1f * r01 + 0.06f * level;
        public const float TrailStillSeconds = 3f;

        /// <summary>Giây giữa hai giọt; mức 0 = không nhỏ.</summary>
        public static float TrailInterval(int level) => level <= 0 ? float.PositiveInfinity : level == 1 ? 1.6f : level == 2 ? 0.9f : 0.45f;

        /// <summary>Mức nhỏ giọt thật: garô chặn chi; thân còn chảy thì vẫn nhỏ.</summary>
        public static int DripLevel(int bits) =>
            (bits & WoundState.Bits.Tourniquet) != 0 && (bits & WoundState.Bits.Torso) == 0 ? 0 : WoundState.BleedLevel(bits);

        // ---- nổ
        public static float BlastRadius(string kind)
        {
            switch (kind)
            {
                case "shell": return 8f;
                case "frag": return 5.5f;
                case "mine": return 4.5f;
                default: return 0f;
            }
        }

        /// <summary>Cường độ phun máu 0–1 theo khoảng cách tới tâm nổ (0 ngoài bán kính, ngưỡng 0,25 trở xuống coi như không trúng).</summary>
        public static float BlastStrength(float dist, float radius) => radius <= 0f ? 0f : Clamp01(1f - dist / radius);

        // ---- máu ở mép màn hình của mình
        /// <summary>0 khi máu ≥ 60%, 1 khi ≤ 15%.</summary>
        public static float Lowness(float hp, float maxHp)
        {
            if (maxHp <= 0f) return 0f;
            return 1f - Smooth((hp / maxHp - 0.15f) / 0.45f);
        }

        /// <summary>Độ đậm đỉnh của một vệt mép màn hình: theo sát thương, đầu mạnh hơn, và đậm hơn khi máu thấp.</summary>
        public static float EdgePeak(float amount, bool head, float lowness)
        {
            float b = 0.85f + 0.15f * Clamp01(amount / 100f) + (head ? 0.15f : 0f);
            return Clamp01(b * (0.90f + 0.35f * Clamp01(lowness)));
        }

        /// <summary>Sống bao lâu (s): 2,2 s khi khoẻ, tới 6,7 s khi gần chết.</summary>
        public static float EdgeLife(float lowness) => 2.2f + 4.5f * Clamp01(lowness);

        /// <summary>Đường cong theo tuổi: vọt vào trong 0,06 s, giữ 35% đời, rồi tan mượt.</summary>
        public static float EdgeCurve(float age, float life)
        {
            if (life <= 0f || age < 0f || age >= life) return 0f;
            if (age < 0.06f) return Smooth(age / 0.06f);
            float u = age / life;
            return u <= 0.35f ? 1f : 1f - Smooth((u - 0.35f) / 0.65f);
        }

        /// <summary>Hồi máu thì vệt nhạt theo: hệ số 0,85 khi khoẻ → 1 khi gần chết (áp trực tiếp mỗi khung).</summary>
        public static float EdgeRecover(float lowness) => 0.85f + 0.15f * Clamp01(lowness);

        /// <summary>Vị trí tâm vệt trên viền màn hình (% của HUD): hướng bị bắn (độ, 0 = phía trước, theo kim đồng hồ) chiếu lên hình vuông.</summary>
        public static void EdgeAnchor(float rotDeg, out float xPct, out float yPct)
        {
            double r = rotDeg * Math.PI / 180.0;
            float sx = (float)Math.Sin(r), sy = -(float)Math.Cos(r);
            float m = Math.Max(Math.Abs(sx), Math.Abs(sy));
            if (m < 1e-4f) { sx = 0f; sy = 1f; m = 1f; }
            xPct = 50f + 50f * sx / m;
            yPct = 50f + 50f * sy / m;
        }
    }
}
