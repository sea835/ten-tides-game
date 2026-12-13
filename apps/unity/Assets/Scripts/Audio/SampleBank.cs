using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace TenTides.Audio
{
    [Serializable]
    public sealed class SampleIndexEntry
    {
        public string file;
        public int id;
    }

    public readonly struct SampleVariant
    {
        public readonly string File;
        public readonly int Id;
        public readonly AudioClip Clip;

        public SampleVariant(string file, int id, AudioClip clip)
        {
            File = file;
            Id = id;
            Clip = clip;
        }
    }

    /// <summary>
    /// Loads sample_index.json, maps group -> AudioClip variants, filters by Freesound id,
    /// and selects randomly without immediate repeats (matching samples.ts).
    /// </summary>
    public sealed class SampleBank
    {
        private sealed class GroupState
        {
            public readonly List<SampleVariant> Entries;
            public int LastIndex = -1;

            public GroupState(List<SampleVariant> entries)
            {
                Entries = entries;
            }
        }

        private readonly Dictionary<string, GroupState> _groups = new Dictionary<string, GroupState>(StringComparer.Ordinal);
        private readonly List<int> _readyScratch = new List<int>(32);
        private readonly List<int> _choiceScratch = new List<int>(32);
        private readonly System.Random _rng;
        private readonly Dictionary<(string, int), int> _lastByKey = new Dictionary<(string, int), int>();
        // AUD-P0-FIX: clip → nhóm mẫu (nhóm đầu tiên chứa clip) để xếp voice vào nhóm ngân sách khi không có cờ chuỗi.
        private readonly Dictionary<AudioClip, string> _groupOfClip = new Dictionary<AudioClip, string>();

        /// <summary>
        /// AUD-FIX: khoá nguồn cho luật "không lặp mẫu vừa phát" (0: dùng chung cả nhóm như web). Trước đây LastIndex là của cả
        /// nhóm nên 40 bot cùng rút gun_556 làm súng mình lặp lại đúng mẫu vừa bắn (19/30 phát liền trùng trong bàn đo).
        /// </summary>
        public int RepeatKey { get; set; }

        public int GroupCount => _groups.Count;
        public IEnumerable<string> GroupNames => _groups.Keys;

        public SampleBank(System.Random rng = null)
        {
            _rng = rng ?? new System.Random();
        }

        public bool LoadFromResources(string resourcePath = AudioDefaults.SampleLibraryResourcePath)
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(resourcePath);
            return LoadFromLibrary(library);
        }

        public bool LoadFromLibrary(SampleLibrary library)
        {
            if (library == null || library.sampleIndexJson == null)
            {
                _groups.Clear();
                return false;
            }

            Dictionary<string, AudioClip> lookup = library.BuildLookup();
            return Load(library.sampleIndexJson.text, file => lookup.TryGetValue(file, out AudioClip clip) ? clip : null);
        }

        public static Dictionary<string, List<SampleIndexEntry>> ParseIndex(string indexJson)
        {
            if (string.IsNullOrEmpty(indexJson))
            {
                return null;
            }

            return JsonConvert.DeserializeObject<Dictionary<string, List<SampleIndexEntry>>>(indexJson);
        }

        public bool Load(string indexJson, Func<string, AudioClip> clipResolver)
        {
            _groups.Clear();
            _groupOfClip.Clear();
            Dictionary<string, List<SampleIndexEntry>> parsed = ParseIndex(indexJson);
            if (parsed == null)
            {
                return false;
            }

            foreach (KeyValuePair<string, List<SampleIndexEntry>> kv in parsed)
            {
                var variants = new List<SampleVariant>(kv.Value != null ? kv.Value.Count : 0);
                if (kv.Value != null)
                {
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        SampleIndexEntry item = kv.Value[i];
                        if (item == null || string.IsNullOrEmpty(item.file))
                        {
                            continue;
                        }

                        AudioClip clip = clipResolver != null ? clipResolver(item.file) : null;
                        variants.Add(new SampleVariant(item.file, item.id, clip));
                        if (clip != null && !_groupOfClip.ContainsKey(clip)) _groupOfClip[clip] = kv.Key;
                    }
                }

                _groups[kv.Key] = new GroupState(variants);
            }

            return _groups.Count > 0;
        }

        /// <summary>AUD-P0-FIX: tên nhóm mẫu của clip (null nếu clip không thuộc bộ mẫu, vd clip sinh lúc chạy).</summary>
        public string GroupOf(AudioClip clip)
        {
            return clip != null && _groupOfClip.TryGetValue(clip, out string g) ? g : null;
        }

        public bool HasGroup(string group)
        {
            return !string.IsNullOrEmpty(group) && _groups.ContainsKey(group);
        }

        public IReadOnlyList<SampleVariant> GetGroupEntries(string group)
        {
            if (string.IsNullOrEmpty(group) || !_groups.TryGetValue(group, out GroupState state))
            {
                return Array.Empty<SampleVariant>();
            }

            return state.Entries;
        }

        /// <summary>
        /// Picks a random loaded AudioClip from the group, avoiding repeating the previous clip
        /// when more than one candidate is available. If ids is non-null, only variants matching one of ids are eligible.
        /// </summary>
        public AudioClip Pick(string group, IReadOnlyList<int> ids = null)
        {
            if (string.IsNullOrEmpty(group) || !_groups.TryGetValue(group, out GroupState state))
            {
                return null;
            }

            _readyScratch.Clear();
            List<SampleVariant> entries = state.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                SampleVariant v = entries[i];
                if (v.Clip != null && (ids == null || ContainsId(ids, v.Id)))
                {
                    _readyScratch.Add(i);
                }
            }

            if (_readyScratch.Count == 0)
            {
                return null;
            }

            List<int> pool;
            int key = RepeatKey;
            int last = state.LastIndex;
            if (key != 0 && !_lastByKey.TryGetValue((group, key), out last)) last = -1;
            if (_readyScratch.Count > 1)
            {
                _choiceScratch.Clear();
                for (int i = 0; i < _readyScratch.Count; i++)
                {
                    int idx = _readyScratch[i];
                    if (idx != last)
                    {
                        _choiceScratch.Add(idx);
                    }
                }

                pool = _choiceScratch.Count > 0 ? _choiceScratch : _readyScratch;
            }
            else
            {
                pool = _readyScratch;
            }

            int picked = pool[_rng.Next(pool.Count)];
            state.LastIndex = picked;
            if (key != 0)
            {
                if (_lastByKey.Count >= 1024) _lastByKey.Clear();
                _lastByKey[(group, key)] = picked;
            }
            return entries[picked].Clip;
        }

        /// <summary>
        /// AUD-OVERHAUL: clip có tên `clipName` (tên tệp không đuôi) trong nhóm, không ngẫu nhiên. Không có thì null.
        /// </summary>
        public AudioClip PickNamed(string group, string clipName)
        {
            if (string.IsNullOrEmpty(group) || string.IsNullOrEmpty(clipName) || !_groups.TryGetValue(group, out GroupState state))
            {
                return null;
            }

            List<SampleVariant> entries = state.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                SampleVariant v = entries[i];
                if (v.Clip != null && string.Equals(v.Clip.name, clipName, StringComparison.Ordinal)) return v.Clip;
            }

            return null;
        }

        /// <summary>AUD-OVERHAUL: đoạn thứ `index` (theo thứ tự sample_index.json) của nhóm; ngoài khoảng thì đoạn đầu có clip.</summary>
        public AudioClip PickIndex(string group, int index)
        {
            if (string.IsNullOrEmpty(group) || !_groups.TryGetValue(group, out GroupState state))
            {
                return null;
            }

            List<SampleVariant> entries = state.Entries;
            if (index >= 0 && index < entries.Count && entries[index].Clip != null) return entries[index].Clip;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Clip != null) return entries[i].Clip;
            }

            return null;
        }

        private static bool ContainsId(IReadOnlyList<int> ids, int id)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
