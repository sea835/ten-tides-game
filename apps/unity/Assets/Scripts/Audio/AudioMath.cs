using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Pure acoustic math: distance attenuation, lowpass cutoff, stereo panning, directional pseudo-HRTF cues,
    /// multi-wall occlusion filtering, speed-of-sound delay, environment classification, and snapshot selection.
    /// </summary>
    public static class AudioMath
    {
        public const float MinLowpassCutoffHz = 500f;
        public const float MinOccludedCutoffHz = 350f;
        public const float MaxLowpassCutoffHz = 17000f;
        public const float UnfilteredCutoffHz = 20000f;
        public const float LowpassDistanceScale = 60f;
        public const float DistantLowpassScale = 90f;
        public const float DistanceExponent = 1.7f;
        public const float MaxStereoPan = 0.85f;
        public const float MinPitchRandom = 0.96f;
        public const float MaxPitchRandom = 1.04f;
        public const float MinLoopRate = 0.25f;
        public const float MaxLoopRate = 4f;
        public const float MinMixerDb = -80f;
        public const float MaxMixerDb = 20f;

        public const float SpeedOfSound = 343f;
        public const float MaxSoundDelaySeconds = 1.6f;
        public const float HeadRadiusMeters = 0.0875f;
        public const float BehindCutoffAttenuation = 0.55f;
        public const float BelowCutoffAttenuation = 0.28f;
        public const float BehindGainAttenuation = 0.16f;
        public const float BelowGainAttenuation = 0.10f;
        public const float OcclusionGainPerWall = 0.55f;
        public const float MinOcclusionGain = 0.12f;
        public const float OcclusionCutoffPerWall = 0.28f;
        public const float MinOcclusionCutoffFactor = 0.05f;
        public const int MaxOcclusionWalls = 4;

        /// <summary>Horizontal-weighted distance matching Math.hypot(dx, dz, (at.y - listener.y) * 0.5).</summary>
        public static float Distance(Vector3 at, Vector3 listener)
        {
            float dx = at.x - listener.x;
            float dz = at.z - listener.z;
            float dy = (at.y - listener.y) * 0.5f;
            return Mathf.Sqrt(dx * dx + dz * dz + dy * dy);
        }

        /// <summary>True Euclidean 3D distance in meters (used for speed-of-sound delay and 3D direction).</summary>
        public static float Distance3D(Vector3 at, Vector3 listener)
        {
            float dx = at.x - listener.x;
            float dy = at.y - listener.y;
            float dz = at.z - listener.z;
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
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

        /// <summary>Long-range gunshot/explosion attenuation: pow(1 + d / refDist, -0.85) * (1 - (d / range)^3).</summary>
        public static float GunshotDistanceGain(float distance, float hearingRange, float refDistance = 32f)
        {
            if (hearingRange <= 0f || distance >= hearingRange)
            {
                return 0f;
            }

            if (distance <= 0f)
            {
                return 1f;
            }

            float t = distance / hearingRange;
            float spread = Mathf.Pow(1f + distance / Mathf.Max(1f, refDistance), -0.85f);
            return Mathf.Clamp01(spread * (1f - t * t * t));
        }

        /// <summary>Distance lowpass cutoff in Hz: max(500, 17000 * exp(-d / 60)).</summary>
        public static float LowpassCutoff(float distance)
        {
            float d = Mathf.Max(0f, distance);
            return Mathf.Max(MinLowpassCutoffHz, MaxLowpassCutoffHz * Mathf.Exp(-d / LowpassDistanceScale));
        }

        /// <summary>Distant gunshot air-absorption lowpass cutoff in Hz: clamp(17000 * exp(-d / 90), 380, 17000).</summary>
        public static float DistantGunCutoff(float distance)
        {
            float d = Mathf.Max(0f, distance);
            return Mathf.Clamp(MaxLowpassCutoffHz * Mathf.Exp(-d / DistantLowpassScale), 380f, MaxLowpassCutoffHz);
        }

        /// <summary>Speed-of-sound propagation delay in seconds (d / 343 m/s), clamped to maxDelaySeconds.</summary>
        public static float SpeedOfSoundDelay(float distance, float maxDelaySeconds = MaxSoundDelaySeconds)
        {
            if (distance <= 0f || maxDelaySeconds <= 0f)
            {
                return 0f;
            }

            return Mathf.Clamp(distance / SpeedOfSound, 0f, maxDelaySeconds);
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

        /// <summary>
        /// Projects normalized listener-to-source direction onto listener forward, right, and up axes.
        /// Returns false (all dots = 0) when source is within 0.25 m of listener.
        /// </summary>
        public static bool ComputeDirectionalDots(
            Vector3 sourcePos,
            Vector3 listenerPos,
            Vector3 listenerForward,
            Vector3 listenerRight,
            Vector3 listenerUp,
            out float frontDot,
            out float rightDot,
            out float upDot)
        {
            float dx = sourcePos.x - listenerPos.x;
            float dy = sourcePos.y - listenerPos.y;
            float dz = sourcePos.z - listenerPos.z;
            float sqr = dx * dx + dy * dy + dz * dz;
            if (sqr <= 0.0625f)
            {
                frontDot = 0f;
                rightDot = 0f;
                upDot = 0f;
                return false;
            }

            float invLen = 1f / Mathf.Sqrt(sqr);
            float nx = dx * invLen;
            float ny = dy * invLen;
            float nz = dz * invLen;

            frontDot = Mathf.Clamp(nx * listenerForward.x + ny * listenerForward.y + nz * listenerForward.z, -1f, 1f);
            rightDot = Mathf.Clamp(nx * listenerRight.x + ny * listenerRight.y + nz * listenerRight.z, -1f, 1f);
            upDot = Mathf.Clamp(nx * listenerUp.x + ny * listenerUp.y + nz * listenerUp.z, -1f, 1f);
            return true;
        }

        /// <summary>
        /// Directional pinna/torso lowpass factor in [0.32, 1.0]:
        /// attenuates high frequencies when source is behind (frontDot &lt; 0) or below (upDot &lt; 0).
        /// </summary>
        public static float DirectionalCutoffFactor(float frontDot, float upDot)
        {
            float factor = 1f;
            if (frontDot < 0f)
            {
                factor *= 1f + Mathf.Clamp(frontDot, -1f, 0f) * BehindCutoffAttenuation;
            }

            if (upDot < 0f)
            {
                factor *= 1f + Mathf.Clamp(upDot, -1f, 0f) * BelowCutoffAttenuation;
            }

            return Mathf.Clamp(factor, 0.32f, 1f);
        }

        /// <summary>
        /// Directional head-shadow gain factor in [0.75, 1.0]:
        /// subtly attenuates sources behind or below the listener.
        /// </summary>
        public static float DirectionalGainFactor(float frontDot, float upDot)
        {
            float factor = 1f;
            if (frontDot < 0f)
            {
                factor *= 1f + Mathf.Clamp(frontDot, -1f, 0f) * BehindGainAttenuation;
            }

            if (upDot < 0f)
            {
                factor *= 1f + Mathf.Clamp(upDot, -1f, 0f) * BelowGainAttenuation;
            }

            return Mathf.Clamp(factor, 0.75f, 1f);
        }

        /// <summary>Subtle lowpass resonance Q boost for elevated sources (pinna brightness cue above listener).</summary>
        public static float DirectionalResonanceQ(float upDot)
        {
            if (upDot <= 0.2f)
            {
                return 1f;
            }

            float t = Mathf.Clamp01((upDot - 0.2f) / 0.8f);
            return 1f + t * 0.35f;
        }

        /// <summary>
        /// Woodworth interaural time difference (ITD) in seconds for stereo headphone localization.
        /// Positive: source on the right (left ear delayed). Negative: source on the left (right ear delayed).
        /// </summary>
        public static float ComputeItdSeconds(float rightDot)
        {
            float clamped = Mathf.Clamp(rightDot, -1f, 1f);
            float absR = Mathf.Abs(clamped);
            if (absR < 1e-4f)
            {
                return 0f;
            }

            float itd = (HeadRadiusMeters / SpeedOfSound) * (Mathf.Asin(absR) + absR);
            return clamped >= 0f ? itd : -itd;
        }

        /// <summary>Dưới mức này (đơn vị tường) coi như không che: khỏi áp sàn lọc thấp vì nhiễu số.</summary>
        public const float OcclusionEpsilon = 0.02f;

        /// <summary>Gain multiplier for N obstructing walls between listener and source.</summary>
        public static float OcclusionGain(int wallCount) => OcclusionGain((float)wallCount);

        /// <summary>
        /// Hệ số gain cho độ mất che khuất `loss` (số thực, đơn vị tường: <see cref="OcclusionSample.Loss"/>). Liên tục: gỗ mỏng
        /// (0,45) chỉ giảm nhẹ, bê tông (≥ 1) giảm cả bức tường. Với số nguyên cho kết quả đúng bản đếm tường cũ.
        /// </summary>
        public static float OcclusionGain(float loss)
        {
            if (!(loss > OcclusionEpsilon))
            {
                return 1f;
            }

            float clamped = loss > MaxOcclusionWalls ? MaxOcclusionWalls : loss;
            return Mathf.Clamp(Mathf.Pow(OcclusionGainPerWall, clamped), MinOcclusionGain, 1f);
        }

        /// <summary>Lowpass cutoff multiplier for N obstructing walls between listener and source.</summary>
        public static float OcclusionCutoffFactor(int wallCount) => OcclusionCutoffFactor((float)wallCount);

        /// <summary>Hệ số cutoff lọc thấp cho độ mất che khuất `loss` (số thực, cùng quy ước <see cref="OcclusionGain(float)"/>).</summary>
        public static float OcclusionCutoffFactor(float loss)
        {
            if (!(loss > OcclusionEpsilon))
            {
                return 1f;
            }

            float clamped = loss > MaxOcclusionWalls ? MaxOcclusionWalls : loss;
            return Mathf.Clamp(Mathf.Pow(OcclusionCutoffPerWall, clamped), MinOcclusionCutoffFactor, 1f);
        }

        /// <summary>Combined lowpass cutoff from distance, directional elevation/front-back, and wall occlusion.</summary>
        public static float CombinedCutoffHz(float distance, float frontDot, float upDot, int wallCount, bool distantCurve = false)
            => CombinedCutoffHz(distance, frontDot, upDot, (float)wallCount, distantCurve);

        /// <summary>Như bản số tường nhưng nhận độ mất che khuất số thực (<see cref="OcclusionSample.Loss"/>).</summary>
        public static float CombinedCutoffHz(float distance, float frontDot, float upDot, float occlusionLoss, bool distantCurve = false)
        {
            float baseHz = distantCurve ? DistantGunCutoff(distance) : LowpassCutoff(distance);
            float dirFactor = DirectionalCutoffFactor(frontDot, upDot);
            float occFactor = OcclusionCutoffFactor(occlusionLoss);
            float minHz = occlusionLoss > OcclusionEpsilon ? MinOccludedCutoffHz : (distantCurve ? 380f : MinLowpassCutoffHz);
            return Mathf.Clamp(baseHz * dirFactor * occFactor, minHz, UnfilteredCutoffHz);
        }

        /// <summary>Classifies listener environment from upward roof raycast and 4 cardinal horizontal wall probes.</summary>
        public static AcousticEnvironment ClassifyListenerEnvironment(
            bool hasRoof,
            float roofDistance,
            int horizontalWallHits,
            bool hasOppositeWalls,
            float avgWallDistance)
        {
            if (!hasRoof)
            {
                return AcousticEnvironment.Outdoor;
            }

            bool lowCeiling = roofDistance > 0f && roofDistance <= 5.5f;
            bool corridorOrBunker = (hasOppositeWalls && avgWallDistance <= 7.5f)
                || (horizontalWallHits >= 3 && avgWallDistance <= 4.5f);
            if (lowCeiling && corridorOrBunker)
            {
                return AcousticEnvironment.Tunnel;
            }

            return AcousticEnvironment.Indoor;
        }

        /// <summary>Selects the active AudioMixerSnapshotKind by priority: Underwater > Stunned > (Env + ADS).</summary>
        public static AudioSnapshotKind SelectMixerSnapshot(
            AcousticEnvironment env,
            bool isAiming,
            bool isStunned,
            bool isUnderwater)
        {
            if (isUnderwater)
            {
                return AudioSnapshotKind.Underwater;
            }

            if (isStunned)
            {
                return AudioSnapshotKind.Stunned;
            }

            switch (env)
            {
                case AcousticEnvironment.Tunnel:
                    return isAiming ? AudioSnapshotKind.TunnelAds : AudioSnapshotKind.Tunnel;
                case AcousticEnvironment.Indoor:
                    return isAiming ? AudioSnapshotKind.IndoorAds : AudioSnapshotKind.Indoor;
                default:
                    return isAiming ? AudioSnapshotKind.OutdoorAds : AudioSnapshotKind.Outdoor;
            }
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
