using System;

namespace TenTides.Audio
{
    /// <summary>Audio mixer buses matching apps/client/src/game/sound/engine.ts.</summary>
    public enum Bus
    {
        Sfx,
        Ambience,
        Music,
        Ui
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

    /// <summary>Default volumes, base bus gains, and mixer parameter names from engine.ts / samples.ts.</summary>
    public static class AudioDefaults
    {
        public const float DefaultHearing = 70f;
        public const float DefaultLoopHearing = 120f;

        public const float DefaultMasterVolume = 0.7f;
        public const float DefaultSfxVolume = 0.85f;
        public const float DefaultAmbienceVolume = 0.7f;
        public const float DefaultMusicVolume = 0.6f;

        public const float BaseMaster = 0.8f;
        public const float BaseSfx = 1.0f;
        public const float BaseAmbience = 0.4f;
        public const float BaseMusic = 0.32f;
        public const float BaseUi = 0.5f;

        public const string MixerResourcePath = "TenTides";
        public const string SampleLibraryResourcePath = "SampleLibrary";

        public const string MasterVolumeParam = "MasterVolume";
        public const string SfxVolumeParam = "SFXVolume";
        public const string AmbienceVolumeParam = "AmbienceVolume";
        public const string MusicVolumeParam = "MusicVolume";
        public const string UiVolumeParam = "UIVolume";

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
                case Bus.Ambience: return AmbienceVolumeParam;
                case Bus.Music: return MusicVolumeParam;
                case Bus.Ui: return UiVolumeParam;
                default: return SfxVolumeParam;
            }
        }

        public static string ToBusString(Bus bus)
        {
            switch (bus)
            {
                case Bus.Sfx: return "sfx";
                case Bus.Ambience: return "ambience";
                case Bus.Music: return "music";
                case Bus.Ui: return "ui";
                default: return "sfx";
            }
        }
    }
}
