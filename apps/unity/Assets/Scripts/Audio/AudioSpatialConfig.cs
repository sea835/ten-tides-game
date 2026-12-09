using System;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    [Serializable]
    public struct SnapshotBinding
    {
        public AudioSnapshotKind kind;
        public AudioMixerSnapshot snapshot;
    }

    /// <summary>
    /// Runtime-serialized spatial audio configuration (build-safe without AssetDatabase).
    /// Holds AudioMixer, Snapshot references, occlusion raycast budget, and reverb/snapshot blend times.
    /// </summary>
    [CreateAssetMenu(fileName = "AudioSpatialConfig", menuName = "TenTides/Audio/Spatial Config")]
    public sealed class AudioSpatialConfig : ScriptableObject
    {
        [Header("Mixer & Snapshots")]
        public AudioMixer mixer;
        public SnapshotBinding[] snapshots = Array.Empty<SnapshotBinding>();

        [Header("Occlusion & Environment Budgets")]
        [Range(1, 32)] public int maxRaycastsPerFrame = 16;
        [Range(0.05f, 1f)] public float environmentProbeInterval = 0.15f;
        [Range(1f, 30f)] public float roofProbeDistance = 14f;
        [Range(2f, 25f)] public float wallProbeDistance = 12f;

        [Header("Snapshot Transition Times (s)")]
        [Range(0.02f, 2f)] public float environmentBlendSeconds = 0.30f;
        [Range(0.02f, 1f)] public float adsBlendSeconds = 0.10f;
        [Range(0.02f, 1f)] public float stunEnterBlendSeconds = 0.06f;
        [Range(0.05f, 2f)] public float stunExitBlendSeconds = 0.80f;
        [Range(0.02f, 1f)] public float underwaterBlendSeconds = 0.10f;

        [Header("Spatial Tuning")]
        public bool enableDirectionalItd = true;
        [Range(10f, 120f)] public float itdMaxDistance = 55f;
        public bool enableDistantSpeedOfSound = true;

        public AudioMixerSnapshot FindSnapshot(AudioSnapshotKind kind)
        {
            if (snapshots != null)
            {
                for (int i = 0; i < snapshots.Length; i++)
                {
                    if (snapshots[i].kind == kind && snapshots[i].snapshot != null)
                    {
                        return snapshots[i].snapshot;
                    }
                }
            }

            if (mixer != null)
            {
                return mixer.FindSnapshot(AudioDefaults.GetSnapshotName(kind));
            }

            return null;
        }
    }
}
