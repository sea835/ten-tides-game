using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio.Editor
{
    /// <summary>
    /// Automatically applies import settings to Assets/Audio/Sfx/*.mp3:
    /// - ir_* keeps stereo (forceToMono = false), DecompressOnLoad
    /// - amb_* forces mono, Streaming
    /// - eng_* forces mono, CompressedInMemory
    /// - All other SFX (gun_, impact_, step_, mech_, shell_, etc.) force mono, DecompressOnLoad
    /// Also triggers SampleLibrary sync when audio assets change.
    /// </summary>
    public sealed class AudioSfxPostprocessor : AssetPostprocessor
    {
        public const string SfxFolder = "Assets/Audio/Sfx/";
        public const string SampleIndexPath = "Assets/Audio/sample_index.json";

        private static bool _syncQueued;

        public static bool IsSfxAudioPath(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath)
                && assetPath.StartsWith(SfxFolder, StringComparison.OrdinalIgnoreCase);
        }

        public static void ComputeImportPolicy(string fileNameWithoutExtension, out bool forceToMono, out AudioClipLoadType loadType)
        {
            string name = fileNameWithoutExtension ?? string.Empty;
            bool isIr = name.StartsWith("ir_", StringComparison.OrdinalIgnoreCase);
            bool isAmb = name.StartsWith("amb_", StringComparison.OrdinalIgnoreCase);
            bool isEng = name.StartsWith("eng_", StringComparison.OrdinalIgnoreCase);

            forceToMono = !isIr;
            if (isAmb)
            {
                loadType = AudioClipLoadType.Streaming;
            }
            else if (isEng)
            {
                loadType = AudioClipLoadType.CompressedInMemory;
            }
            else
            {
                loadType = AudioClipLoadType.DecompressOnLoad;
            }
        }

        private void OnPreprocessAudio()
        {
            if (!IsSfxAudioPath(assetPath))
            {
                return;
            }

            var importer = assetImporter as AudioImporter;
            if (importer == null)
            {
                return;
            }

            string fileName = Path.GetFileNameWithoutExtension(assetPath);
            ComputeImportPolicy(fileName, out bool forceToMono, out AudioClipLoadType loadType);

            importer.forceToMono = forceToMono;

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = loadType;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.7f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = loadType != AudioClipLoadType.Streaming;
            importer.defaultSampleSettings = settings;
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (AudioLibrarySync.IsSyncing || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            if (!TouchesAudioAssets(importedAssets)
                && !TouchesAudioAssets(deletedAssets)
                && !TouchesAudioAssets(movedAssets)
                && !TouchesAudioAssets(movedFromAssetPaths))
            {
                return;
            }

            if (!_syncQueued)
            {
                _syncQueued = true;
                EditorApplication.delayCall += () =>
                {
                    _syncQueued = false;
                    if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    {
                        AudioLibrarySync.SyncLibrary();
                    }
                };
            }
        }

        private static bool TouchesAudioAssets(string[] paths)
        {
            if (paths == null)
            {
                return false;
            }

            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (IsSfxAudioPath(p) || string.Equals(p, SampleIndexPath, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public static class AudioLibrarySync
    {
        public const string ResourcesFolder = "Assets/Audio/Resources";
        public const string LibraryAssetPath = "Assets/Audio/Resources/SampleLibrary.asset";

        internal static bool IsSyncing { get; private set; }

        [MenuItem("TenTides/Audio/Sync Audio Assets (Mixer + Library)")]
        public static void SyncAll()
        {
            AudioMixerBuilder.EnsureMixer();
            SyncLibrary();
        }

        [MenuItem("TenTides/Audio/Reimport All SFX")]
        public static void ReimportAllSfx()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio/Sfx" });
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            SyncAll();
            Debug.Log($"[AudioLibrarySync] Reimported {guids.Length} SFX clips.");
        }

        public static SampleLibrary SyncLibrary()
        {
            if (IsSyncing)
            {
                return AssetDatabase.LoadAssetAtPath<SampleLibrary>(LibraryAssetPath);
            }

            IsSyncing = true;
            try
            {
                EnsureFolder("Assets/Audio", "Resources");

                SampleLibrary library = AssetDatabase.LoadAssetAtPath<SampleLibrary>(LibraryAssetPath);
                bool created = false;
                if (library == null)
                {
                    library = ScriptableObject.CreateInstance<SampleLibrary>();
                    AssetDatabase.CreateAsset(library, LibraryAssetPath);
                    created = true;
                }

                AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerBuilder.MixerAssetPath);
                if (mixer == null)
                {
                    mixer = AudioMixerBuilder.EnsureMixer();
                }

                TextAsset indexAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(AudioSfxPostprocessor.SampleIndexPath);

                var entries = new List<SampleClipEntry>();
                if (AssetDatabase.IsValidFolder("Assets/Audio/Sfx"))
                {
                    string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio/Sfx" });
                    for (int i = 0; i < guids.Length; i++)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                        if (clip != null)
                        {
                            entries.Add(new SampleClipEntry
                            {
                                file = Path.GetFileName(path),
                                clip = clip
                            });
                        }
                    }

                    entries.Sort((a, b) => string.CompareOrdinal(a.file, b.file));
                }

                bool changed = created
                    || library.mixer != mixer
                    || library.sampleIndexJson != indexAsset
                    || !ClipsMatch(library.clips, entries);

                if (changed)
                {
                    library.mixer = mixer;
                    library.sampleIndexJson = indexAsset;
                    library.clips = entries;
                    EditorUtility.SetDirty(library);
                    AssetDatabase.SaveAssets();
                }

                return library;
            }
            finally
            {
                IsSyncing = false;
            }
        }

        private static bool ClipsMatch(List<SampleClipEntry> a, List<SampleClipEntry> b)
        {
            if (a == null || b == null || a.Count != b.Count)
            {
                return false;
            }

            for (int i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i].file, b[i].file, StringComparison.Ordinal) || a[i].clip != b[i].clip)
                {
                    return false;
                }
            }

            return true;
        }

        private static void EnsureFolder(string parent, string child)
        {
            string combined = $"{parent}/{child}";
            if (!AssetDatabase.IsValidFolder(combined))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }
    }
}
