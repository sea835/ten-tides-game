namespace TenTides.Audio
{
    /// <summary>
    /// Tên nhóm mẫu trong sample_index.json dùng cho phương tiện và hoả lực nặng (B-AUD-4, B-AUD-5).
    /// Nhóm tổng hợp mới: scripts/audio/vehicles.mjs → Assets/Audio/Sfx/vehicles. Nhóm ghi âm thật: A-SFX / Freesound CC0.
    /// </summary>
    public static class VehicleSoundGroups
    {
        // Lớp tổng hợp (vòng lặp liền mạch, tách idle / rev).
        public const string TankIdle = "eng_tank_idle";
        public const string TankRev = "eng_tank_rev";
        public const string TankTracks = "eng_track";
        public const string JeepIdle = "eng_jeep_idle";
        public const string JeepRev = "eng_jeep_rev";
        public const string BoatIdle = "eng_boat_idle";
        public const string BoatRev = "eng_boat_rev";
        // W23: lớp giữa (idle → mid → rev trượt theo cùng một tần số nổ ảo), lớp phụ theo tốc độ/quay, nhả ga.
        public const string TankMid = "eng_tank_mid";
        public const string JeepMid = "eng_jeep_mid";
        public const string BoatMid = "eng_boat_mid";
        public const string TrackSqueal = "eng_track_squeal";
        public const string JeepRoad = "eng_jeep_road";
        public const string BoatWash = "eng_boat_wash";
        public const string EnginePop = "eng_pop";
        public const string HeliBlade = "eng_heli_blade";
        public const string HeliTurbine = "eng_heli_turbine";

        // Tiếng ngắn.
        public const string CrashLight = "veh_crash_light";
        public const string CrashHeavy = "veh_crash_heavy";
        public const string CannonBreech = "veh_cannon_breech";

        // Mẫu ghi âm thật dùng làm vòng đơn cho xa (TS: sampleLoop("eng_*") ở motors.ts / guns.ts / air.ts / naval.ts).
        public const string TankReal = "eng_tank";
        public const string JeepReal = "eng_jeep";
        public const string BoatReal = "eng_boat";
        public const string HeliReal = "eng_heli";
        public const string ShipReal = "eng_ship";
        public const string PlaneReal = "eng_plane";

        // Hoả lực.
        public const string Cannon = "gun_cannon";
        public const string ThumpHeavy = "gun_thump_heavy";
        public const string TailOpenHeavy = "gun_tail_open_heavy";
        public const string TailIndoor = "gun_tail_indoor";
        public const string Whistle = "whistle_incoming";
        public const string Flare = "flare";
        public const string Siren = "siren";
        public const string MissileLaunch = "missile_launch";
        public const string LauncherFire = "launcher_fire";
        public const string Ricochet = "ricochet";
        public const string ImpactMetal = "impact_metal";
        public const string HitArmor = "hit_armor";
        public const string ImpactWater = "impact_water";

        // Còi cảnh báo (TS: air.ts playLockBeep / playCockpitWarning).
        public const string LockSeek = "lock_seek";
        public const string LockLocked = "lock_locked";
        public const string WarnAimed = "cockpit_warn_aimed";
        public const string WarnLocked = "cockpit_warn_locked";
        public const string WarnMissile = "cockpit_warn_missile";

        // id mẫu cố định của bản web (cùng ids ở guns.ts / mortar.ts / air.ts / motors.ts).
        public static readonly int[] CannonIds = { 486026, 239137 };
        public static readonly int[] MortarIds = { 161970 };
        public static readonly int[] FlareIds = { 450836 };
        public static readonly int[] TankRealIds = { 438121, 675211 };
        public static readonly int[] JeepRealIds = { 573177 };
        public static readonly int[] BoatRealIds = { 529873 };
        public static readonly int[] HeliRealIds = { 348991 };
    }
}
