using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    [Serializable]
    public struct SampleClipEntry
    {
        public string file;
        public AudioClip clip;
    }

    /// <summary>
    /// Generated/synced by AudioLibrarySync Editor script.
    /// Holds references to TenTides.mixer, sample_index.json, and all imported AudioClips under Assets/Audio/Sfx.
    /// </summary>
    [CreateAssetMenu(fileName = "SampleLibrary", menuName = "TenTides/Audio/Sample Library")]
    public sealed class SampleLibrary : ScriptableObject
    {
        public AudioMixer mixer;
        public TextAsset sampleIndexJson;
        public List<SampleClipEntry> clips = new List<SampleClipEntry>();

        public Dictionary<string, AudioClip> BuildLookup()
        {
            var map = new Dictionary<string, AudioClip>(clips != null ? clips.Count : 0, StringComparer.Ordinal);
            if (clips == null)
            {
                return map;
            }

            for (int i = 0; i < clips.Count; i++)
            {
                SampleClipEntry entry = clips[i];
                if (!string.IsNullOrEmpty(entry.file) && entry.clip != null)
                {
                    map[entry.file] = entry.clip;
                }
            }

            return map;
        }
    }
}
