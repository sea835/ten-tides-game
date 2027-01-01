using System;

namespace TenTides.Audio.Footsteps
{
    /// <summary>
    /// Quyết định một bước chân phát những lớp âm nào, to bao nhiêu, nghe được từ bao xa. Thuần số: không đụng AudioSource.
    /// Mốc từ web: RemotePlayers.tsx dòng 392–400 (tốc độ &gt; 6 là chạy, tối thiểu 0,5 m/s) và sound/guns.ts dòng 1495–1500
    /// (tầm nghe 45 m khi chạy, 25 m khi đi; độ to 0,42 / 0,24; đáp đất 30 m, 0,3 + 0,4·độ nặng). Bản Unity chia thêm ngồi,
    /// trườn, chạy thường và đặt tầm nghe 25–40 m theo kiểu (đề AUD-STEPS).
    /// </summary>
    public static class FootstepPlanner
    {
        /// <summary>Số lớp tối đa của một bước.</summary>
        public const int MaxLayers = 3;

        /// <summary>Dưới tốc độ này (m/s) không phát bước (web: <c>speed &lt; 0.5</c>).</summary>
        public const float MinSpeed = 0.5f;
        /// <summary>Trên tốc độ này (m/s) là chạy thường; dưới nó là đi (đi 1,4, chạy 5,5 theo Gait).</summary>
        public const float RunSpeed = 3f;
        /// <summary>Trên tốc độ này (m/s) là nước rút (web: <c>speed &gt; 6</c>).</summary>
        public const float SprintSpeed = 6f;

        /// <summary>Hệ số độ to theo người phát: địch nghe rõ nhất, đồng đội nhỏ hơn, bản thân nhỏ để không át tiếng địch.</summary>
        public static float RelationGain(FootstepRelation relation)
        {
            switch (relation)
            {
                case FootstepRelation.Self: return 0.3f;
                case FootstepRelation.Ally: return 0.34f;
                default: return 1f;
            }
        }

        /// <summary>Hệ số độ to theo bề mặt: kim loại, gỗ, bê tông vang hơn; tuyết, cỏ, cát nuốt tiếng.</summary>
        public static float SurfaceGain(FootstepSurface surface)
        {
            switch (surface)
            {
                case FootstepSurface.Metal: return 1.15f;
                case FootstepSurface.Wood: return 1.1f;
                case FootstepSurface.Concrete: return 1.05f;
                case FootstepSurface.Water: return 1f;
                case FootstepSurface.Dirt: return 0.9f;
                case FootstepSurface.Mud: return 0.96f;
                case FootstepSurface.Grass: return 0.85f;
                case FootstepSurface.Sand: return 0.85f;
                case FootstepSurface.Snow: return 0.8f;
                default: return 1f;
            }
        }

        /// <summary>Tầm nghe (m) của kiểu bước; đáp đất tăng theo <paramref name="hardness"/> (0–1).</summary>
        public static float HearingOf(FootstepKind kind, float hardness = 0f)
        {
            switch (kind)
            {
                case FootstepKind.Walk: return 28f;
                case FootstepKind.Run: return 34f;
                case FootstepKind.Sprint: return 40f;
                case FootstepKind.Crouch: return 25f;
                case FootstepKind.Prone: return 25f;
                case FootstepKind.Land: return 30f + 10f * Clamp01(hardness);
                default: return 28f;
            }
        }

        /// <summary>Kiểu bước từ tốc độ ngang (m/s) và tư thế.</summary>
        public static FootstepKind KindFor(float speed, bool crouching, bool prone)
        {
            if (prone) return FootstepKind.Prone;
            if (crouching) return FootstepKind.Crouch;
            if (speed > SprintSpeed) return FootstepKind.Sprint;
            if (speed > RunSpeed) return FootstepKind.Run;
            return FootstepKind.Walk;
        }

        /// <summary>
        /// Độ nặng (0–1) của cú đáp đất từ tốc độ rơi (m/s, dương). Cùng thang với web (RemotePlayers.tsx dòng 380:
        /// <c>min(1, (−minVy − 3.5) / 9)</c>), rơi chậm hơn 6 m/s thì không phát (dòng 380 điều kiện <c>minVy &lt; −6</c>).
        /// </summary>
        public static float LandHardness(float fallSpeed)
        {
            if (fallSpeed < 6f) return 0f;
            return Clamp01((fallSpeed - 3.5f) / 9f);
        }

        /// <summary>
        /// Điền các lớp âm vào <paramref name="buffer"/> (dài ≥ <see cref="MaxLayers"/>), trả về số lớp.
        /// <paramref name="footIndex"/> là số thứ tự bước (chẵn/lẻ): đồ nghề lách cách chỉ phát ở bước lẻ để bớt tiếng chồng.
        /// </summary>
        public static int Plan(FootstepKind kind, FootstepSurface surface, FootstepRelation relation, float hardness, int footIndex, FootstepLayer[] buffer)
        {
            if (buffer == null || buffer.Length < MaxLayers) throw new ArgumentException("buffer phải dài ít nhất MaxLayers", nameof(buffer));
            float h = Clamp01(hardness);
            float rel = RelationGain(relation);
            float sg = SurfaceGain(surface);
            float hearing = HearingOf(kind, h);
            VoicePriority prio = relation == FootstepRelation.Enemy ? VoicePriority.Vital : VoicePriority.Combat;
            string stepGroup = FootstepSurfaces.GroupOf(surface);
            bool odd = (footIndex & 1) != 0;
            bool gear = relation != FootstepRelation.Self;
            int n = 0;

            switch (kind)
            {
                case FootstepKind.Walk:
                    buffer[n++] = Layer(stepGroup, 0.26f * sg * rel, hearing, 1f, 0.06f, prio);
                    buffer[n++] = Layer("foley_cloth", 0.10f * rel, hearing, 1f, 0.08f, prio);
                    break;
                case FootstepKind.Run:
                    buffer[n++] = Layer(stepGroup, 0.36f * sg * rel, hearing, 1f, 0.06f, prio);
                    buffer[n++] = Layer("foley_cloth", 0.14f * rel, hearing, 1f, 0.08f, prio);
                    if (gear && odd && surface != FootstepSurface.Mud) buffer[n++] = Layer("foley_gear", 0.12f * rel, hearing, 1f, 0.08f, prio);
                    break;
                case FootstepKind.Sprint:
                    buffer[n++] = Layer(stepGroup, 0.48f * sg * rel, hearing, 1.04f, 0.06f, prio);
                    buffer[n++] = Layer("foley_cloth", 0.18f * rel, hearing, 1.04f, 0.08f, prio);
                    if (gear && odd && surface != FootstepSurface.Mud) buffer[n++] = Layer("foley_gear", 0.2f * rel, hearing, 1.04f, 0.08f, prio);
                    break;
                case FootstepKind.Crouch:
                    buffer[n++] = Layer(stepGroup, 0.13f * sg * rel, hearing, 0.94f, 0.05f, prio);
                    buffer[n++] = Layer("foley_cloth", 0.07f * rel, hearing, 0.95f, 0.08f, prio);
                    break;
                case FootstepKind.Prone:
                    // Trườn: vải và đồ nghề kéo lê là chính; bề mặt chỉ là lớp lót trầm (khuỷu, gối) nên rate thấp.
                    buffer[n++] = Layer("foley_crawl", 0.3f * rel, hearing, 1f, 0.08f, prio);
                    buffer[n++] = Layer(stepGroup, 0.07f * sg * rel, hearing, 0.8f, 0.06f, prio);
                    break;
                case FootstepKind.Land:
                    // TS: sound/guns.ts dòng 1528–1546: tiếng dậm trầm (0,3 + 0,4·độ nặng), đồ nghề va nhau (0,25 + 0,2·độ nặng).
                    buffer[n++] = Layer("land", (0.3f + 0.4f * h) * rel, hearing, 1f, 0.05f, prio);
                    buffer[n++] = Layer(stepGroup, (0.22f + 0.38f * h) * sg * rel, hearing, 0.8f, 0.05f, prio);
                    if (gear) buffer[n++] = Layer("foley_gear", (0.12f + 0.25f * h) * rel, hearing, 0.95f, 0.06f, prio);
                    break;
            }

            if (surface == FootstepSurface.Mud) n = AddMudSlosh(kind, rel, hearing, prio, buffer, n);
            return n;
        }

        // Bùn: thêm đúng MỘT lớp ngoài step_mud: đi là nước bùn sệt (step_water hạ cao độ), chạy/nước rút là "bụp" ướt
        // (impact_mud). Nhóm Footstep chỉ có 3 voice (VoiceBudget) nên một bước không được quá 3 lớp, đồ nghề nhường chỗ cho bùn.
        private static int AddMudSlosh(FootstepKind kind, float rel, float hearing, VoicePriority prio, FootstepLayer[] buffer, int n)
        {
            switch (kind)
            {
                case FootstepKind.Walk:
                    buffer[n++] = Layer("step_water", 0.05f * rel, hearing, 0.68f, 0.07f, prio);
                    break;
                case FootstepKind.Run:
                    buffer[n++] = Layer("impact_mud", 0.14f * rel, hearing, 0.9f, 0.08f, prio);
                    break;
                case FootstepKind.Sprint:
                    buffer[n++] = Layer("impact_mud", 0.24f * rel, hearing, 0.8f, 0.08f, prio);
                    break;
            }

            return n;
        }

        private static FootstepLayer Layer(string group, float volume, float hearing, float rate, float jitter, VoicePriority prio)
        {
            return new FootstepLayer { Group = group, Volume = volume, Hearing = hearing, Rate = rate, RateJitter = jitter, Priority = prio };
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
