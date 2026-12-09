using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Settings
{
    /// <summary>
    /// Quy đổi âm lượng tuyến tính [0..1] sang dB (20 * log10) có ngưỡng tắt (-80 dB)
    /// và đồng bộ toàn bộ tham số exposed của TenTides.mixer từ GameSettingsData.
    /// </summary>
    public static class AudioMixerVolume
    {
        public const float MuteThreshold = 0.0001f;
        public const float MinDb = -80f;
        public const float MaxDb = 20f;

        public const float BaseVoiceGain = 0.9f;

        public const string MasterParam = "MasterVolume";
        public const string SfxParam = "SFXVolume";
        public const string WeaponsParam = "WeaponsVolume";
        public const string VoiceParam = "VoiceVolume";
        public const string AmbienceParam = "AmbienceVolume";
        public const string MusicParam = "MusicVolume";
        public const string UiParam = "UIVolume";

        public static float LinearToDb(float linear)
        {
            if (float.IsNaN(linear) || float.IsInfinity(linear) || linear <= MuteThreshold)
            {
                return MinDb;
            }

            return Mathf.Clamp(20f * Mathf.Log10(linear), MinDb, MaxDb);
        }

        public static float ComputeBusDb(float volume01, float baseGain = 1f, bool enabled = true)
        {
            if (!enabled)
            {
                return MinDb;
            }

            float linear = Mathf.Clamp01(volume01) * Mathf.Max(0f, baseGain);
            return LinearToDb(linear);
        }

        public static void ApplyToMixer(AudioMixer mixer, in GameSettingsData data)
        {
            if (mixer == null)
            {
                return;
            }

            mixer.SetFloat(MasterParam, ComputeBusDb(data.masterVolume, GameSettings.BaseMasterGain, !data.muted));
            mixer.SetFloat(SfxParam, ComputeBusDb(data.sfxVolume, GameSettings.BaseSfxGain));
            mixer.SetFloat(WeaponsParam, ComputeBusDb(data.sfxVolume, GameSettings.BaseSfxGain));
            mixer.SetFloat(VoiceParam, ComputeBusDb(data.sfxVolume, BaseVoiceGain));
            mixer.SetFloat(AmbienceParam, ComputeBusDb(data.ambienceVolume, GameSettings.BaseAmbienceGain));
            mixer.SetFloat(MusicParam, ComputeBusDb(data.musicVolume, GameSettings.BaseMusicGain, data.musicEnabled));
            mixer.SetFloat(UiParam, ComputeBusDb(data.uiVolume, GameSettings.BaseUiGain));
        }
    }
}
