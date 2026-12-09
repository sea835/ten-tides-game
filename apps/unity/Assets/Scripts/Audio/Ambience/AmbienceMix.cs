using UnityEngine;

namespace TenTides.Audio.Ambience
{
    /// <summary>Trạng thái quanh người nghe mà nền âm cần (đọc từ Atmosphere, bản đồ, lưới môi trường; test tự cấp).</summary>
    public struct AmbienceInputs
    {
        /// <summary>Giây chạy (cho nhịp sóng, gió giật).</summary>
        public float Time;
        /// <summary>Giờ trong ngày 0–1 (IslandState.clock; mặt trời lặn ở 0,82).</summary>
        public float Clock;
        public float Night, Dusk, Day;
        public float Rain, Storm, Snow, Dust;
        /// <summary>Độ cao người nghe so với mực nước (m).</summary>
        public float Altitude;
        /// <summary>0 = ngoài trời, 1 = trong nhà (đã làm mượt).</summary>
        public float Indoor;
        /// <summary>Trong hầm/đường hầm (AcousticEnvironment.Tunnel).</summary>
        public bool Bunker;
        /// <summary>0–1 mức rừng quanh (AcousticGrid: Forest = 1).</summary>
        public float Forest;
        /// <summary>0–1 mức phố (AcousticGrid: Urban = 1).</summary>
        public float Urban;
        /// <summary>0–1 đứng trên đỉnh đồi trống (AcousticGrid: Hilltop = 1).</summary>
        public float Hilltop;
        /// <summary>Khoảng cách có dấu tới mép nước (ShoreField.Inland): dương trên đất, âm dưới nước.</summary>
        public float Inland;
        public bool Underwater;
        /// <summary>Chế độ trận (battle / war): nền nhỏ hơn để nghe rõ bước chân, tiếng súng (web: bed 0,55).</summary>
        public bool Battle;
        /// <summary>Sảnh chờ / chuẩn bị: mưa nhỏ hẳn, chưa có chiến trường xa.</summary>
        public bool Waiting;
        /// <summary>0–1 gần đám cháy (xác xe đang cháy).</summary>
        public float FireNear;
    }

    /// <summary>Mức từng lớp nền (âm lượng tuyến tính trước bus Ambience) và tần số cắt lọc thấp, cùng tốc độ sự kiện lẻ.</summary>
    public struct AmbienceLevels
    {
        public float Wind, WindCutoff;
        public float Rain, RainCutoff;
        public float Ocean, OceanCutoff;
        public float Surf;
        public float DayBed;
        public float Night;
        public float Fire;
        public float DistantFire;
        public float RoomTone;
        /// <summary>Tốc độ chim hót lẻ (lần/giây).</summary>
        public float BirdRate;
        public float GullRate;
        public float DripRate;
        /// <summary>Tốc độ loạt chiến trường xa (lần/giây).</summary>
        public float BattleRate;

        /// <summary>Tổng năng lượng nền (dùng cho sàn "không chết").</summary>
        public float BedSum => Wind + Rain + Ocean + Surf + DayBed + Night + Fire + DistantFire + RoomTone;
    }

    /// <summary>
    /// Công thức trộn nền âm (B-AUD-10). Gốc là Soundscape.tsx của bản web; thêm hồ sơ theo bản đồ, mưa trên mái khi ở
    /// trong nhà (giữ một phần, lọc thấp), gió lọt vào nhà, tiếng phòng, và sàn tối thiểu để im lặng không "chết".
    /// </summary>
    public static class AmbienceMix
    {
        /// <summary>Tổng nền tối thiểu (trên cạn): thiếu thì bù bằng gió/tiếng phòng.</summary>
        public const float MinBed = 0.035f;
        public const float Open = 22000f;
        /// <summary>Tần số cắt của mưa nghe qua mái (B-AUD-10: "trong nhà lọc thấp như mưa trên mái").</summary>
        public const float RoofRainCutoff = 800f;
        public const float IndoorWindCutoff = 420f;

        /// <summary>Hệ số gió theo thời tiết, khớp cỏ/mưa ở AtmosphereController (dòng 416).</summary>
        public static float WindStrength(float rain, float storm, float snow) => 1f + 0.8f * rain + 2.2f * storm + 0.4f * snow;

        /// <summary>
        /// Rạng sáng 0–1: nửa buổi sáng, mặt trời còn thấp (dusk cao, day thấp) — lúc chim hót nhiều nhất. Cuối đêm
        /// (clock &gt; 0,95) bắt đầu ấm dần.
        /// </summary>
        public static float Dawn(float clock, float dusk, float day)
        {
            float c = Mathf.Repeat(clock, 1f);
            if (c < 0.41f) return Mathf.Clamp01(dusk * (1f - 0.7f * day));
            if (c > 0.95f) return Mathf.Clamp01((c - 0.95f) / 0.05f) * 0.6f;
            return 0f;
        }

        public static AmbienceLevels Compute(AmbienceProfile p, in AmbienceInputs s)
        {
            if (p == null) p = AmbienceProfiles.For(null);
            var o = new AmbienceLevels();
            float indoor = Mathf.Clamp01(s.Indoor);
            float outdoors = 1f - indoor;
            float rain = Mathf.Clamp01(s.Rain);
            float storm = Mathf.Clamp01(s.Storm);
            float night = Mathf.Clamp01(s.Night);
            float day = Mathf.Clamp01(s.Day);
            float bed = s.Battle ? 0.55f : 1f;
            float t = s.Time;

            // TS: sound/Soundscape.tsx dòng 586–595 (biển, sóng vỗ).
            float nearSea = Mathf.Clamp01(1f - s.Inland / 70f);
            float waves = 0.65f + 0.35f * Mathf.Sin(t * 0.55f) * Mathf.Sin(t * 0.23f + 1f);
            o.Ocean = (p.OceanBase + 0.45f * nearSea * p.Ocean) * outdoors * bed * (s.Underwater ? 1.4f : 1f);
            o.OceanCutoff = s.Underwater ? 500f : Mathf.Lerp(Open, 600f, indoor);
            float shore = Mathf.Clamp01(1f - Mathf.Abs(s.Inland) / 25f);
            o.Surf = 0.3f * shore * waves * outdoors * bed * (1f + storm) * p.Surf;

            // TS: dòng 596–598 (gió theo độ cao và sức gió). Đỉnh đồi lộng hơn, rừng/phố chắn bớt; cát bụi thổi thêm.
            float height = Mathf.Clamp01(s.Altitude / 30f);
            float strength = WindStrength(rain, storm, Mathf.Clamp01(s.Snow));
            float gust = 0.8f + 0.2f * Mathf.Sin(t * 0.31f) * Mathf.Sin(t * 0.137f + 2f);
            float shelter = (1f - 0.25f * Mathf.Clamp01(s.Forest)) * (1f - 0.15f * Mathf.Clamp01(s.Urban)) * (1f + 0.35f * Mathf.Clamp01(s.Hilltop));
            float windOut = (0.04f + 0.1f * height + 0.08f * (strength - 1f) + 0.05f * Mathf.Clamp01(s.Dust)) * shelter * gust * bed * p.Wind;
            // Trong nhà gió còn lọt qua khe như tiếng ù trầm.
            o.Wind = windOut * (outdoors + 0.3f * indoor);
            o.WindCutoff = Mathf.Lerp(Open, IndoorWindCutoff, indoor);

            // TS: dòng 599–601 (mưa). Web gần như tắt trong nhà (0,12); ở đây giữ 0,4 nhưng lọc thấp như mưa trên mái.
            float rainMul = (s.Battle ? 0.8f : 1f) * (s.Waiting ? 0.35f : 1f);
            o.Rain = 0.13f * rain * (outdoors + 0.4f * indoor) * rainMul;
            o.RainCutoff = Mathf.Lerp(Open, RoofRainCutoff, indoor);

            // TS: dòng 616–619 (côn trùng đêm, chim ngày).
            bool onLand = s.Inland > 5f && !s.Underwater;
            o.Night = 0.22f * night * outdoors * (1f - rain) * (onLand ? 1f : 0.2f) * bed * p.Insects;
            o.DayBed = 0.2f * (1f - night) * outdoors * (1f - rain) * (1f - storm) * (onLand ? 1f : 0.3f) * bed * p.DayBed
                * (1f + 0.5f * Mathf.Clamp01(s.Forest));

            // TS: dòng 604–606 (lửa trại) → lửa xác xe; lửa xa của thành phố cháy chỉ là lớp mờ.
            o.Fire = 0.35f * Mathf.Clamp01(s.FireNear);
            o.DistantFire = 0.03f * p.DistantFire * outdoors * (1f - 0.6f * rain) * bed;

            // Tiếng phòng: không khí trong nhà/hầm.
            o.RoomTone = s.Underwater ? 0f : 0.03f * indoor * (s.Bunker ? 1.4f : 1f);

            // Sàn: im lặng không "chết" (trên cạn); thiếu thì bù vào gió (ngoài trời) hoặc tiếng phòng (trong nhà).
            if (!s.Underwater)
            {
                float deficit = MinBed - o.BedSum;
                if (deficit > 0f)
                {
                    o.Wind += deficit * outdoors;
                    o.RoomTone += deficit * indoor;
                }
            }

            // Sự kiện lẻ. TS: dòng 620–648 (chim 1,5–6,5 s một lần khi đủ mức; dế; giọt nước).
            float calm = outdoors * (1f - rain) * (1f - storm) * (onLand ? 1f : 0.3f);
            float dawn = Dawn(s.Clock, s.Dusk, day);
            o.BirdRate = p.Birds * calm * (0.8f * dawn + 0.18f * day * (1f - dawn)) * (1f + 0.4f * Mathf.Clamp01(s.Forest));
            o.GullRate = p.Gulls * nearSea * Mathf.Max(day, 0.5f * dawn) * outdoors * (1f - storm) * 0.12f;
            o.DripRate = indoor > 0.3f && (rain > 0.15f || s.Bunker) ? 0.5f * indoor : 0f;
            o.BattleRate = s.Battle && !s.Waiting ? p.BattleRate : 0f;
            return o;
        }
    }
}
