using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Distance attenuation, lowpass cutoff, stereo panning, pitch, and dB conversion matching engine.ts / samples.ts.</summary>
    public static class AudioMath
    {
        public const float MinLowpassCutoffHz = 500f;
        public const float MaxLowpassCutoffHz = 17000f;
        public const float UnfilteredCutoffHz = 20000f;
        public const float LowpassDistanceScale = 60f;
        public const float DistanceExponent = 1.7f;
        public const float MaxStereoPan = 0.85f;
        public const float MinPitchRandom = 0.96f;
        public const float MaxPitchRandom = 1.04f;
        public const float MinLoopRate = 0.25f;
        public const float MaxLoopRate = 4f;
        public const float MinMixerDb = -80f;
        public const float MaxMixerDb = 20f;

        /// <summary>Horizontal-weighted distance matching Math.hypot(dx, dz, (at.y - listener.y) * 0.5).</summary>
        public static float Distance(Vector3 at, Vector3 listener)
        {
            float dx = at.x - listener.x;
            float dz = at.z - listener.z;
            float dy = (at.y - listener.y) * 0.5f;
            return Mathf.Sqrt(dx * dx + dz * dz + dy * dy);
        }

        /// <summary>Distance gain: d >= hearing ? 0 : pow(1 - d / hearing, 1.7).</summary>
        public static float DistanceGain(float distance, float hearing)
        {
            if (hearing <= 0f || distance >= hearing)
            {
                return 0f;
            }

            if (distance <= 0f)
            {
                return 1f;
            }

            return Mathf.Pow(1f - distance / hearing, DistanceExponent);
        }

        /// <summary>Distance lowpass cutoff in Hz: max(500, 17000 * exp(-d / 60)).</summary>
        public static float LowpassCutoff(float distance)
        {
            float d = Mathf.Max(0f, distance);
            return Mathf.Max(MinLowpassCutoffHz, MaxLowpassCutoffHz * Mathf.Exp(-d / LowpassDistanceScale));
        }

        /// <summary>Stereo pan in [-0.85, 0.85] relative to listener position and right axis.</summary>
        public static float StereoPan(Vector3 at, Vector3 listenerPos, Vector3 listenerRight)
        {
            float dx = at.x - listenerPos.x;
            float dz = at.z - listenerPos.z;
            float dy = (at.y - listenerPos.y) * 0.5f;
            float d = Mathf.Sqrt(dx * dx + dz * dz + dy * dy);
            if (d <= 0.5f)
            {
                return 0f;
            }

            float rx = listenerRight.x;
            float rz = listenerRight.z;
            float rLen = Mathf.Sqrt(rx * rx + rz * rz);
            if (rLen > 1e-4f)
            {
                rx /= rLen;
                rz /= rLen;
            }

            float pan = ((dx * rx + dz * rz) / d) * MaxStereoPan;
            return Mathf.Clamp(pan, -MaxStereoPan, MaxStereoPan);
        }

        /// <summary>Stereo pan using yaw in radians matching ((dx * cos(yaw) - dz * sin(yaw)) / d) * 0.85.</summary>
        public static float StereoPanByYaw(float dx, float dz, float distance, float yawRadians)
        {
            if (distance <= 0.5f)
            {
                return 0f;
            }

            float pan = ((dx * Mathf.Cos(yawRadians) - dz * Mathf.Sin(yawRadians)) / distance) * MaxStereoPan;
            return Mathf.Clamp(pan, -MaxStereoPan, MaxStereoPan);
        }

        /// <summary>Random playback pitch in [0.96, 1.04] matching playSample in samples.ts.</summary>
        public static float RandomPitch(System.Random rng = null)
        {
            float t = rng != null ? (float)rng.NextDouble() : Random.value;
            return MinPitchRandom + t * (MaxPitchRandom - MinPitchRandom);
        }

        /// <summary>Converts linear gain [0..N] to decibels for AudioMixer.SetFloat.</summary>
        public static float LinearToDb(float linear)
        {
            if (linear <= 0.0001f)
            {
                return MinMixerDb;
            }

            return Mathf.Clamp(20f * Mathf.Log10(linear), MinMixerDb, MaxMixerDb);
        }
    }
}
