using System;

namespace TenTides.Audio.Ambience
{
    /// <summary>
    /// Hệ số nền âm riêng của một bản đồ (B-AUD-10). 1 = mức của đảo bản web (Soundscape.tsx dòng 528–575); 0 = tắt lớp.
    /// Tốc độ sự kiện tính theo lần mỗi giây ở mức đầy (1).
    /// </summary>
    public sealed class AmbienceProfile
    {
        public string MapId = "frontier";
        /// <summary>Gió (amb_wind).</summary>
        public float Wind = 1f;
        /// <summary>Biển nền luôn có dù ở xa bờ (web: 0,12 trên đảo); bản đồ trong đất liền = 0.</summary>
        public float OceanBase;
        /// <summary>Biển gần bờ (amb_ocean) theo ShoreField.</summary>
        public float Ocean = 1f;
        /// <summary>Sóng vỗ bờ (amb_surf).</summary>
        public float Surf = 1f;
        /// <summary>Nền ban ngày: chim, lá (amb_jungle).</summary>
        public float DayBed = 1f;
        /// <summary>Côn trùng đêm (amb_night).</summary>
        public float Insects = 1f;
        /// <summary>Chim hót lẻ (one_bird_*), mạnh nhất lúc rạng sáng.</summary>
        public float Birds = 1f;
        /// <summary>Hải âu (one_gull_*) gần bờ biển.</summary>
        public float Gulls;
        /// <summary>Lửa cháy xa của thành phố đổ nát (amb_fire, rất nhỏ, không định vị).</summary>
        public float DistantFire;
        /// <summary>Số loạt chiến trường xa mỗi giây khi trận đang đánh (0 = không có).</summary>
        public float BattleRate;
        /// <summary>Tỉ lệ loạt là pháo (explosion_far); phần còn lại chia cho súng trường và súng máy.</summary>
        public float Artillery = 0.3f;
        /// <summary>Tỉ lệ loạt là súng máy (gun_distant liên thanh).</summary>
        public float MachineGun = 0.35f;

        public AmbienceProfile Clone() => (AmbienceProfile)MemberwiseClone();
    }

    /// <summary>Bảng hồ sơ theo mapId (MapCatalog.SupportedMaps); không biết thì theo biome.</summary>
    public static class AmbienceProfiles
    {
        /// <summary>Mọi mapId có hồ sơ riêng (cũng là danh sách cho AudioLab).</summary>
        public static readonly string[] MapIds = { "frontier", "dienbien", "normandy", "verdun", "stalingrad", "alamein", "phadin", "island", "naval" };

        public static AmbienceProfile For(string mapId, string biome = null)
        {
            string id = string.IsNullOrWhiteSpace(mapId) ? "" : mapId.Trim().ToLowerInvariant();
            switch (id)
            {
                case "frontier":
                    // Đồi, sông, thị trấn, nhà máy bên bờ biển: đủ thứ ở mức vừa.
                    return new AmbienceProfile { MapId = id, Wind = 1f, Ocean = 0.7f, Surf = 0.7f, DayBed = 0.6f, Insects = 0.9f, Birds = 1f, Gulls = 0.4f, BattleRate = 1f / 14f, Artillery = 0.3f, MachineGun = 0.35f };
                case "dienbien":
                    // Lòng chảo rừng rậm, sông cạn: rừng và côn trùng dày, pháo vây liên tục.
                    return new AmbienceProfile { MapId = id, Wind = 0.7f, Ocean = 0.3f, Surf = 0f, DayBed = 1.3f, Insects = 1.4f, Birds = 0.7f, BattleRate = 1f / 10f, Artillery = 0.55f, MachineGun = 0.25f };
                case "normandy":
                    // Bãi Omaha: biển, sóng vỗ, hải âu, gió biển, pháo hạm và súng máy.
                    return new AmbienceProfile { MapId = id, Wind = 1.25f, OceanBase = 0.05f, Ocean = 1.2f, Surf = 1.2f, DayBed = 0.35f, Insects = 0.6f, Birds = 0.5f, Gulls = 1f, BattleRate = 1f / 8f, Artillery = 0.45f, MachineGun = 0.4f };
                case "verdun":
                    // Đất chết sau pháo: không chim, ít côn trùng, gió lạnh, pháo dày nhất.
                    return new AmbienceProfile { MapId = id, Wind = 1.15f, Ocean = 0.2f, Surf = 0f, DayBed = 0f, Insects = 0.3f, Birds = 0.1f, BattleRate = 1f / 7f, Artillery = 0.7f, MachineGun = 0.2f };
                case "stalingrad":
                    // Thành phố tuyết đổ nát: gió mạnh, lửa cháy xa, không côn trùng, đánh nhau từng nhà.
                    return new AmbienceProfile { MapId = id, Wind = 1.4f, Ocean = 0.4f, Surf = 0.2f, DayBed = 0f, Insects = 0f, Birds = 0.15f, DistantFire = 1f, BattleRate = 1f / 8f, Artillery = 0.4f, MachineGun = 0.4f };
                case "alamein":
                    // Sa mạc ven biển: gió cát, côn trùng đêm thưa, pháo và pháo tăng xa.
                    return new AmbienceProfile { MapId = id, Wind = 1.5f, Ocean = 0.8f, Surf = 0.8f, DayBed = 0f, Insects = 0.45f, Birds = 0.1f, Gulls = 0.3f, BattleRate = 1f / 12f, Artillery = 0.6f, MachineGun = 0.2f };
                case "phadin":
                    // Sống núi đá vôi: gió đèo, rừng thưa, chim núi.
                    return new AmbienceProfile { MapId = id, Wind = 1.35f, Ocean = 0.3f, Surf = 0f, DayBed = 0.8f, Insects = 1f, Birds = 1.1f, BattleRate = 1f / 15f, Artillery = 0.4f, MachineGun = 0.3f };
                case "island":
                    // Đảo của bản web (mức 1); sinh tồn solo/squad: không giả tiếng chiến trường (người chơi nghe tiếng súng thật).
                    return new AmbienceProfile { MapId = id, Wind = 1f, OceanBase = 0.12f, Ocean = 1f, Surf = 1f, DayBed = 1f, Insects = 1f, Birds = 1f, Gulls = 0.6f, BattleRate = 0f };
                case "naval":
                    // Hải chiến: biển khơi to, gió biển, hải âu gần đảo, pháo hạm rất xa thưa.
                    return new AmbienceProfile { MapId = id, Wind = 1.3f, OceanBase = 0.3f, Ocean = 1.2f, Surf = 0.8f, DayBed = 0.4f, Insects = 0.4f, Birds = 0.3f, Gulls = 1f, BattleRate = 1f / 25f, Artillery = 0.8f, MachineGun = 0.1f };
            }

            return ForBiome(id, biome);
        }

        /// <summary>Hồ sơ mặc định theo biome (map chưa có hồ sơ riêng).</summary>
        public static AmbienceProfile ForBiome(string mapId, string biome)
        {
            var p = new AmbienceProfile { MapId = string.IsNullOrEmpty(mapId) ? "unknown" : mapId, BattleRate = 0f };
            switch ((biome ?? "").ToLowerInvariant())
            {
                case "desert": p.Wind = 1.5f; p.DayBed = 0f; p.Insects = 0.45f; p.Birds = 0.1f; break;
                case "snow": p.Wind = 1.4f; p.DayBed = 0f; p.Insects = 0f; p.Birds = 0.15f; break;
                case "jungle": p.Wind = 0.7f; p.DayBed = 1.3f; p.Insects = 1.4f; p.Birds = 0.7f; break;
                case "mud": p.Wind = 1.15f; p.DayBed = 0f; p.Insects = 0.3f; p.Birds = 0.1f; break;
                default: p.DayBed = 0.6f; break;
            }

            return p;
        }

        /// <summary>Đúng mapId có hồ sơ riêng.</summary>
        public static bool HasProfile(string mapId) => Array.IndexOf(MapIds, (mapId ?? "").Trim().ToLowerInvariant()) >= 0;
    }
}
