using System;

namespace TenTides.Audio
{
    /// <summary>Audio mixer buses matching engine.ts plus spatial SFX/Weapons/Voice routing.</summary>
    public enum Bus
    {
        Sfx,
        Ambience,
        Music,
        Ui,
        Weapons,
        Voice
    }

    /// <summary>User-configurable volume keys matching VolumeKey in engine.ts.</summary>
    public enum VolumeKey
    {
        Master,
        Sfx,
        Ambience,
        Music
    }

    /// <summary>Voice priority (smaller number = higher importance), matching voices.ts.</summary>
    public enum VoicePriority
    {
        Self = 0,
        Vital = 1,
        Combat = 2,
        Distant = 3
    }

    /// <summary>Listener acoustic environment detected by roof/wall raycasts.</summary>
    public enum AcousticEnvironment
    {
        Outdoor = 0,
        Indoor = 1,
        Tunnel = 2
    }

    /// <summary>Mixer snapshot state selected from environment and player status.</summary>
    public enum AudioSnapshotKind
    {
        Outdoor = 0,
        Indoor = 1,
        Tunnel = 2,
        OutdoorAds = 3,
        IndoorAds = 4,
        TunnelAds = 5,
        Stunned = 6,
        Underwater = 7
    }

    /// <summary>Default volumes, base bus gains, mixer parameter names, and snapshot names.</summary>
    public static class AudioDefaults
    {
        public const float DefaultHearing = 70f;
        public const float DefaultLoopHearing = 120f;
        public const float DefaultGunshotHearing = 420f;
        public const float DefaultExplosionHearing = 480f;
        public const float DistantGunshotThreshold = 150f;
        public const float DistantExplosionThreshold = 120f;

        public const float DefaultMasterVolume = 0.7f;
        public const float DefaultSfxVolume = 0.85f;
        public const float DefaultAmbienceVolume = 0.7f;
        public const float DefaultMusicVolume = 0.6f;

        public const float BaseMaster = 0.8f;
        public const float BaseSfx = 1.0f;
        public const float BaseWeapons = 1.0f;
        public const float BaseVoice = 0.9f;
        public const float BaseAmbience = 0.4f;
        public const float BaseMusic = 0.32f;
        public const float BaseUi = 0.5f;

        public const string MixerResourcePath = "TenTides";
        public const string SampleLibraryResourcePath = "SampleLibrary";
        public const string SpatialConfigResourcePath = "AudioSpatialConfig";

        public const string MasterVolumeParam = "MasterVolume";
        public const string SfxVolumeParam = "SFXVolume";
        public const string WeaponsVolumeParam = "WeaponsVolume";
        public const string AmbienceVolumeParam = "AmbienceVolume";
        public const string VoiceVolumeParam = "VoiceVolume";
        public const string MusicVolumeParam = "MusicVolume";
        public const string UiVolumeParam = "UIVolume";

        public const string WorldGroupName = "World";
        public const string AmbienceDuckGroupName = "EnvDuck";
        public const string ReverbGroupName = "Reverb";

        public const string SnapshotOutdoor = "Outdoor";
        public const string SnapshotIndoor = "Indoor";
        public const string SnapshotTunnel = "Tunnel";
        public const string SnapshotOutdoorAds = "Outdoor_ADS";
        public const string SnapshotIndoorAds = "Indoor_ADS";
        public const string SnapshotTunnelAds = "Tunnel_ADS";
        public const string SnapshotStunned = "Stunned";
        public const string SnapshotUnderwater = "Underwater";

        public static float GetDefaultVolume(VolumeKey key)
        {
            switch (key)
            {
                case VolumeKey.Master: return DefaultMasterVolume;
                case VolumeKey.Sfx: return DefaultSfxVolume;
                case VolumeKey.Ambience: return DefaultAmbienceVolume;
                case VolumeKey.Music: return DefaultMusicVolume;
                default: return 1f;
            }
        }

        public static float GetBaseMultiplier(Bus bus)
        {
            switch (bus)
            {
                case Bus.Sfx: return BaseSfx;
                case Bus.Weapons: return BaseWeapons;
                case Bus.Voice: return BaseVoice;
                case Bus.Ambience: return BaseAmbience;
                case Bus.Music: return BaseMusic;
                case Bus.Ui: return BaseUi;
                default: return 1f;
            }
        }

        public static string GetMixerGroupName(Bus bus)
        {
            switch (bus)
            {
                case Bus.Sfx: return "SFX";
                case Bus.Weapons: return "Weapons";
                case Bus.Voice: return "Voice";
                case Bus.Ambience: return "Ambience";
                case Bus.Music: return "Music";
                case Bus.Ui: return "UI";
                default: return "SFX";
            }
        }

        public static string GetVolumeParamName(Bus bus)
        {
            switch (bus)
            {
                case Bus.Sfx: return SfxVolumeParam;
                case Bus.Weapons: return WeaponsVolumeParam;
                case Bus.Voice: return VoiceVolumeParam;
                case Bus.Ambience: return AmbienceVolumeParam;
                case Bus.Music: return MusicVolumeParam;
                case Bus.Ui: return UiVolumeParam;
                default: return SfxVolumeParam;
            }
        }

        public static string GetSnapshotName(AudioSnapshotKind kind)
        {
            switch (kind)
            {
                case AudioSnapshotKind.Outdoor: return SnapshotOutdoor;
                case AudioSnapshotKind.Indoor: return SnapshotIndoor;
                case AudioSnapshotKind.Tunnel: return SnapshotTunnel;
                case AudioSnapshotKind.OutdoorAds: return SnapshotOutdoorAds;
                case AudioSnapshotKind.IndoorAds: return SnapshotIndoorAds;
                case AudioSnapshotKind.TunnelAds: return SnapshotTunnelAds;
                case AudioSnapshotKind.Stunned: return SnapshotStunned;
                case AudioSnapshotKind.Underwater: return SnapshotUnderwater;
                default: return SnapshotOutdoor;
            }
        }

        public static string ToBusString(Bus bus)
        {
            switch (bus)
            {
                case Bus.Sfx: return "sfx";
                case Bus.Weapons: return "weapons";
                case Bus.Voice: return "voice";
                case Bus.Ambience: return "ambience";
                case Bus.Music: return "music";
                case Bus.Ui: return "ui";
                default: return "sfx";
            }
        }
    }
}
