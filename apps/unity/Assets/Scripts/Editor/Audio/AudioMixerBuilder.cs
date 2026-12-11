using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio.Editor
{
    /// <summary>
    /// Creates and configures Assets/Audio/TenTides.mixer with:
    /// Master -> [World -> (SFX, Weapons, AmbienceDuck -> Ambience, Voice, Reverb), Music, UI],
    /// exposed volume parameters, SFX Reverb return bus, World Lowpass, and 8 snapshots
    /// (Outdoor, Indoor, Tunnel, Outdoor_ADS, Indoor_ADS, Tunnel_ADS, Stunned, Underwater).
    /// Also syncs Assets/Audio/Resources/AudioSpatialConfig.asset.
    /// </summary>
    public static class AudioMixerBuilder
    {
        public const string MixerAssetPath = "Assets/Audio/TenTides.mixer";
        public const string SpatialConfigAssetPath = "Assets/Audio/Resources/AudioSpatialConfig.asset";

        // AUD-P0-FIX (D): compressor trên Master nới ra. Trước: Threshold −6 dB, Attack 10 ms, Release 120 ms: sấy 10 phát/s thì bộ nén
        // (đáp ứng 120 ms) chưa kịp nhả giữa hai phát nên mỗi phát sau bị ghìm hơn phát trước; tiếng nổ nhọn đầu nòng (vài ms đầu) bị hạ
        // trước khi qua attack 10 ms còn phần trầm kéo dài thì lọt → "bịt bịt bịt". Giờ chỉ nén những đỉnh sát trần (−2 dB), attack 15 ms
        // cho tiếng nổ đầu nòng đi qua nguyên vẹn, release 60 ms nhả hẳn trong khoảng giữa hai phát. Chặn đỉnh thật vẫn là
        // MasterLimiterFilter (−1 dBFS, nhìn trước 1,5 ms) trên AudioListener.
        public const float MasterCompThresholdDb = -2f;
        public const float MasterCompAttackMs = 15f;
        public const float MasterCompReleaseMs = 60f;
        public const float MasterCompMakeupDb = 0f;

        private static readonly (string GroupName, string ParamName)[] UserVolumeBuses =
        {
            ("SFX", AudioDefaults.SfxVolumeParam),
            ("Weapons", AudioDefaults.WeaponsVolumeParam),
            ("Ambience", AudioDefaults.AmbienceVolumeParam),
            ("Voice", AudioDefaults.VoiceVolumeParam),
            ("Music", AudioDefaults.MusicVolumeParam),
            ("UI", AudioDefaults.UiVolumeParam),
        };

        private struct SnapshotPreset
        {
            public AudioSnapshotKind Kind;
            public float WorldVolumeDb;
            public float WorldLowpassHz;
            public float AmbienceDuckDb;
            public float SfxSendDb;
            public float WeaponsSendDb;
            public float AmbienceSendDb;
            public float VoiceSendDb;
            public float ReverbReturnDb;
            public float RoomMb;
            public float RoomHfMb;
            public float DecayTime;
            public float DecayHfRatio;
            public float ReflectionsMb;
            public float ReflectDelay;
            public float ReverbMb;
            public float ReverbDelay;
            public float Diffusion;
            public float Density;
        }

        private static readonly SnapshotPreset[] Presets =
        {
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.Outdoor,
                WorldVolumeDb = 0f, WorldLowpassHz = 22000f, AmbienceDuckDb = 0f,
                SfxSendDb = -14f, WeaponsSendDb = -8f, AmbienceSendDb = -24f, VoiceSendDb = -18f, ReverbReturnDb = 0f,
                RoomMb = -900f, RoomHfMb = -600f, DecayTime = 1.10f, DecayHfRatio = 0.45f,
                ReflectionsMb = -1400f, ReflectDelay = 0.035f, ReverbMb = -800f, ReverbDelay = 0.050f,
                Diffusion = 85f, Density = 75f
            },
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.Indoor,
                WorldVolumeDb = 0f, WorldLowpassHz = 22000f, AmbienceDuckDb = -6f,
                SfxSendDb = -6f, WeaponsSendDb = -3f, AmbienceSendDb = -20f, VoiceSendDb = -6f, ReverbReturnDb = 0f,
                RoomMb = -300f, RoomHfMb = -800f, DecayTime = 0.65f, DecayHfRatio = 0.55f,
                ReflectionsMb = -200f, ReflectDelay = 0.008f, ReverbMb = -100f, ReverbDelay = 0.015f,
                Diffusion = 95f, Density = 90f
            },
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.Tunnel,
                WorldVolumeDb = 0f, WorldLowpassHz = 22000f, AmbienceDuckDb = -10f,
                SfxSendDb = -2f, WeaponsSendDb = 0f, AmbienceSendDb = -18f, VoiceSendDb = -2f, ReverbReturnDb = 0f,
                RoomMb = 0f, RoomHfMb = -500f, DecayTime = 1.85f, DecayHfRatio = 0.65f,
                ReflectionsMb = 200f, ReflectDelay = 0.015f, ReverbMb = 400f, ReverbDelay = 0.030f,
                Diffusion = 100f, Density = 100f
            },
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.OutdoorAds,
                WorldVolumeDb = 0f, WorldLowpassHz = 22000f, AmbienceDuckDb = -5.5f,
                SfxSendDb = -14f, WeaponsSendDb = -8f, AmbienceSendDb = -24f, VoiceSendDb = -18f, ReverbReturnDb = 0f,
                RoomMb = -900f, RoomHfMb = -600f, DecayTime = 1.10f, DecayHfRatio = 0.45f,
                ReflectionsMb = -1400f, ReflectDelay = 0.035f, ReverbMb = -800f, ReverbDelay = 0.050f,
                Diffusion = 85f, Density = 75f
            },
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.IndoorAds,
                WorldVolumeDb = 0f, WorldLowpassHz = 22000f, AmbienceDuckDb = -10.5f,
                SfxSendDb = -6f, WeaponsSendDb = -3f, AmbienceSendDb = -20f, VoiceSendDb = -6f, ReverbReturnDb = 0f,
                RoomMb = -300f, RoomHfMb = -800f, DecayTime = 0.65f, DecayHfRatio = 0.55f,
                ReflectionsMb = -200f, ReflectDelay = 0.008f, ReverbMb = -100f, ReverbDelay = 0.015f,
                Diffusion = 95f, Density = 90f
            },
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.TunnelAds,
                WorldVolumeDb = 0f, WorldLowpassHz = 22000f, AmbienceDuckDb = -14f,
                SfxSendDb = -2f, WeaponsSendDb = 0f, AmbienceSendDb = -18f, VoiceSendDb = -2f, ReverbReturnDb = 0f,
                RoomMb = 0f, RoomHfMb = -500f, DecayTime = 1.85f, DecayHfRatio = 0.65f,
                ReflectionsMb = 200f, ReflectDelay = 0.015f, ReverbMb = 400f, ReverbDelay = 0.030f,
                Diffusion = 100f, Density = 100f
            },
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.Stunned,
                WorldVolumeDb = -14f, WorldLowpassHz = 480f, AmbienceDuckDb = -12f,
                SfxSendDb = -8f, WeaponsSendDb = -6f, AmbienceSendDb = -24f, VoiceSendDb = -10f, ReverbReturnDb = -4f,
                RoomMb = -400f, RoomHfMb = -1800f, DecayTime = 1.40f, DecayHfRatio = 0.35f,
                ReflectionsMb = -600f, ReflectDelay = 0.020f, ReverbMb = -200f, ReverbDelay = 0.035f,
                Diffusion = 90f, Density = 85f
            },
            new SnapshotPreset
            {
                Kind = AudioSnapshotKind.Underwater,
                WorldVolumeDb = -6f, WorldLowpassHz = 380f, AmbienceDuckDb = -4f,
                SfxSendDb = -4f, WeaponsSendDb = -4f, AmbienceSendDb = -10f, VoiceSendDb = -6f, ReverbReturnDb = -2f,
                RoomMb = -200f, RoomHfMb = -2600f, DecayTime = 1.25f, DecayHfRatio = 0.25f,
                ReflectionsMb = -400f, ReflectDelay = 0.022f, ReverbMb = 100f, ReverbDelay = 0.040f,
                Diffusion = 100f, Density = 100f
            }
        };

        [MenuItem("TenTides/Audio/Create or Repair Mixer")]
        public static AudioMixer EnsureMixer()
        {
            Assembly editorAsm = typeof(UnityEditor.Editor).Assembly;
            Type controllerType = editorAsm.GetType("UnityEditor.Audio.AudioMixerController");
            Type groupType = editorAsm.GetType("UnityEditor.Audio.AudioMixerGroupController");
            Type effectType = editorAsm.GetType("UnityEditor.Audio.AudioMixerEffectController");
            Type snapshotType = editorAsm.GetType("UnityEditor.Audio.AudioMixerSnapshotController");
            Type groupPathType = editorAsm.GetType("UnityEditor.Audio.AudioGroupParameterPath");
            Type exposedParamType = editorAsm.GetType("UnityEditor.Audio.ExposedAudioParameter");

            if (controllerType == null || groupType == null || effectType == null || snapshotType == null || groupPathType == null || exposedParamType == null)
            {
                Debug.LogError("[AudioMixerBuilder] UnityEditor.Audio reflection types not found.");
                return null;
            }

            EnsureFolder("Assets", "Audio");
            EnsureFolder("Assets/Audio", "Resources");

            AudioMixer existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            object controller = existing;
            if (controller == null)
            {
                MethodInfo createMethod = controllerType.GetMethod("CreateMixerControllerAtPath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                controller = createMethod?.Invoke(null, new object[] { MixerAssetPath });
                if (controller == null)
                {
                    Debug.LogError($"[AudioMixerBuilder] Failed to create AudioMixer at {MixerAssetPath}");
                    return null;
                }
            }

            PropertyInfo masterGroupProp = controllerType.GetProperty("masterGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            object masterGroup = masterGroupProp?.GetValue(controller);
            if (masterGroup == null)
            {
                Debug.LogError("[AudioMixerBuilder] Mixer masterGroup is null.");
                return controller as AudioMixer;
            }

            MethodInfo getAllGroupsMethod = controllerType.GetMethod("GetAllAudioGroupsSlow", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo createGroupMethod = controllerType.GetMethod("CreateNewGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo addChildMethod = controllerType.GetMethod("AddChildToParent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo removeFromParentMethod = controllerType.GetMethod("RemoveGroupsFromParent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo findParentMethod = controllerType.GetMethod("FindParentGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            var groupByName = new Dictionary<string, object>(StringComparer.Ordinal);
            var existingGroups = (IList)getAllGroupsMethod?.Invoke(controller, null);
            if (existingGroups != null)
            {
                foreach (object g in existingGroups)
                {
                    if (g is UnityEngine.Object obj)
                    {
                        groupByName[obj.name] = g;
                    }
                }
            }

            object GetOrCreateGroup(string name, object desiredParent)
            {
                if (!groupByName.TryGetValue(name, out object g))
                {
                    g = createGroupMethod?.Invoke(controller, new object[] { name, false });
                    if (g != null)
                    {
                        addChildMethod?.Invoke(controller, new object[] { g, desiredParent });
                        groupByName[name] = g;
                    }
                }
                else if (desiredParent != null)
                {
                    object currentParent = findParentMethod?.Invoke(controller, new object[] { masterGroup, g });
                    if (!ReferenceEquals(currentParent, desiredParent))
                    {
                        Array arr = Array.CreateInstance(groupType, 1);
                        arr.SetValue(g, 0);
                        removeFromParentMethod?.Invoke(controller, new object[] { arr, false });
                        addChildMethod?.Invoke(controller, new object[] { g, desiredParent });
                    }
                }
                return g;
            }

            object worldGroup = GetOrCreateGroup(AudioDefaults.WorldGroupName, masterGroup);
            object sfxGroup = GetOrCreateGroup("SFX", worldGroup);
            object weaponsGroup = GetOrCreateGroup("Weapons", worldGroup);
            object ambDuckGroup = groupByName.ContainsKey("AmbienceDuck")
                ? groupByName["AmbienceDuck"]
                : (groupByName.ContainsKey("Duck_Ambience")
                    ? groupByName["Duck_Ambience"]
                    : GetOrCreateGroup(AudioDefaults.AmbienceDuckGroupName, worldGroup));
            if (ambDuckGroup is UnityEngine.Object duckObj && !string.Equals(duckObj.name, AudioDefaults.AmbienceDuckGroupName, StringComparison.Ordinal))
            {
                duckObj.name = AudioDefaults.AmbienceDuckGroupName;
                groupByName[AudioDefaults.AmbienceDuckGroupName] = ambDuckGroup;
            }
            object ambienceGroup = GetOrCreateGroup("Ambience", ambDuckGroup);
            object voiceGroup = GetOrCreateGroup("Voice", worldGroup);
            object reverbGroup = GetOrCreateGroup(AudioDefaults.ReverbGroupName, worldGroup);
            object musicGroup = GetOrCreateGroup("Music", masterGroup);
            object uiGroup = GetOrCreateGroup("UI", masterGroup);

            // Effects setup
            object masterComp = EnsureEffect(controller, controllerType, masterGroup, groupType, effectType, "Compressor", insertAtEnd: true);
            object worldLowpass = EnsureEffect(controller, controllerType, worldGroup, groupType, effectType, "Lowpass Simple", insertAtEnd: false);
            object reverbReceive = EnsureEffect(controller, controllerType, reverbGroup, groupType, effectType, "Receive", insertAtEnd: false);
            object sfxReverb = EnsureEffect(controller, controllerType, reverbGroup, groupType, effectType, "SFX Reverb", insertAtEnd: false);
            EnsureEffectBeforeAttenuation(reverbGroup, groupType, effectType, reverbReceive, sfxReverb);

            object sfxSend = EnsureSendEffect(controller, controllerType, sfxGroup, groupType, effectType, reverbReceive);
            object weaponsSend = EnsureSendEffect(controller, controllerType, weaponsGroup, groupType, effectType, reverbReceive);
            object ambSend = EnsureSendEffect(controller, controllerType, ambienceGroup, groupType, effectType, reverbReceive);
            object voiceSend = EnsureSendEffect(controller, controllerType, voiceGroup, groupType, effectType, reverbReceive);

            // Exposed volume parameters (user sliders only — snapshots must never override these groups' user Attenuation)
            var desiredExposed = new List<(object Group, string ParamName)>
            {
                (masterGroup, AudioDefaults.MasterVolumeParam)
            };
            foreach ((string grpName, string paramName) in UserVolumeBuses)
            {
                if (groupByName.TryGetValue(grpName, out object g))
                {
                    desiredExposed.Add((g, paramName));
                }
            }

            SyncExposedParameters(controller, controllerType, groupType, groupPathType, exposedParamType, desiredExposed);

            // Snapshots
            Dictionary<AudioSnapshotKind, AudioMixerSnapshot> snapshotAssets = EnsureSnapshots(
                controller, controllerType, snapshotType, groupType, effectType,
                masterGroup, masterComp,
                worldGroup, worldLowpass,
                ambDuckGroup, reverbGroup, sfxReverb,
                sfxSend, weaponsSend, ambSend, voiceSend);

            EditorUtility.SetDirty((UnityEngine.Object)controller);
            AssetDatabase.SaveAssets();

            AudioMixer mixerAsset = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            SyncSpatialConfig(mixerAsset, snapshotAssets);
            return mixerAsset;
        }

        public static AudioSpatialConfig SyncSpatialConfig(AudioMixer mixer, Dictionary<AudioSnapshotKind, AudioMixerSnapshot> snapshotMap = null)
        {
            EnsureFolder("Assets", "Audio");
            EnsureFolder("Assets/Audio", "Resources");

            if (mixer == null)
            {
                mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            }

            AudioSpatialConfig cfg = AssetDatabase.LoadAssetAtPath<AudioSpatialConfig>(SpatialConfigAssetPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<AudioSpatialConfig>();
                AssetDatabase.CreateAsset(cfg, SpatialConfigAssetPath);
            }

            cfg.mixer = mixer;
            var kinds = (AudioSnapshotKind[])Enum.GetValues(typeof(AudioSnapshotKind));
            var bindings = new SnapshotBinding[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                AudioSnapshotKind k = kinds[i];
                AudioMixerSnapshot s = null;
                if (snapshotMap != null && snapshotMap.TryGetValue(k, out AudioMixerSnapshot found))
                {
                    s = found;
                }
                else if (mixer != null)
                {
                    s = mixer.FindSnapshot(AudioDefaults.GetSnapshotName(k));
                }
                bindings[i] = new SnapshotBinding { kind = k, snapshot = s };
            }
            cfg.snapshots = bindings;
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            return cfg;
        }

        private static Dictionary<AudioSnapshotKind, AudioMixerSnapshot> EnsureSnapshots(
            object controller,
            Type controllerType,
            Type snapshotType,
            Type groupType,
            Type effectType,
            object masterGroup,
            object masterComp,
            object worldGroup,
            object worldLowpass,
            object ambDuckGroup,
            object reverbGroup,
            object sfxReverb,
            object sfxSend,
            object weaponsSend,
            object ambSend,
            object voiceSend)
        {
            PropertyInfo snapshotsProp = controllerType.GetProperty("snapshots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo startSnapshotProp = controllerType.GetProperty("startSnapshot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo targetSnapshotProp = controllerType.GetProperty("TargetSnapshot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo cloneMethod = controllerType.GetMethod("CloneNewSnapshotFromTarget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            var byName = new Dictionary<string, object>(StringComparer.Ordinal);
            Array existing = (Array)snapshotsProp?.GetValue(controller);
            if (existing != null)
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    object s = existing.GetValue(i);
                    if (s is UnityEngine.Object uo)
                    {
                        byName[uo.name] = s;
                    }
                }
            }

            // Rename default "Snapshot" -> "Outdoor" if present and "Outdoor" isn't
            if (!byName.ContainsKey(AudioDefaults.SnapshotOutdoor) && byName.TryGetValue("Snapshot", out object defSnap))
            {
                ((UnityEngine.Object)defSnap).name = AudioDefaults.SnapshotOutdoor;
                byName.Remove("Snapshot");
                byName[AudioDefaults.SnapshotOutdoor] = defSnap;
            }

            if (byName.TryGetValue(AudioDefaults.SnapshotOutdoor, out object outdoorSnap))
            {
                targetSnapshotProp?.SetValue(controller, outdoorSnap);
            }

            // Reuse any leftover "Outdoor - Copy*" snapshots before cloning new ones
            var reusableCopies = new Queue<object>();
            if (existing != null)
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    object s = existing.GetValue(i);
                    if (s is UnityEngine.Object uo && uo.name.StartsWith("Outdoor - Copy", StringComparison.Ordinal))
                    {
                        reusableCopies.Enqueue(s);
                    }
                }
            }

            foreach (SnapshotPreset preset in Presets)
            {
                string name = AudioDefaults.GetSnapshotName(preset.Kind);
                if (!byName.TryGetValue(name, out object snap))
                {
                    if (reusableCopies.Count > 0)
                    {
                        snap = reusableCopies.Dequeue();
                    }
                    else
                    {
                        cloneMethod?.Invoke(controller, new object[] { false });
                        Array afterClone = (Array)snapshotsProp?.GetValue(controller);
                        if (afterClone != null && afterClone.Length > 0)
                        {
                            snap = afterClone.GetValue(afterClone.Length - 1);
                        }
                    }

                    if (snap is UnityEngine.Object uo)
                    {
                        uo.name = name;
                    }
                    if (snap != null)
                    {
                        byName[name] = snap;
                    }
                }
            }

            MethodInfo setGroupVol = groupType.GetMethod("SetValueForVolume", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo setFxParam = effectType.GetMethod("SetValueForParameter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo setFxMix = effectType.GetMethod("SetValueForMixLevel", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            var result = new Dictionary<AudioSnapshotKind, AudioMixerSnapshot>();
            foreach (SnapshotPreset p in Presets)
            {
                string name = AudioDefaults.GetSnapshotName(p.Kind);
                if (!byName.TryGetValue(name, out object snap) || snap == null)
                {
                    continue;
                }

                // Master glue compressor
                if (masterComp != null)
                {
                    setFxParam?.Invoke(masterComp, new object[] { controller, snap, "Threshold", MasterCompThresholdDb });
                    setFxParam?.Invoke(masterComp, new object[] { controller, snap, "Attack", MasterCompAttackMs });
                    setFxParam?.Invoke(masterComp, new object[] { controller, snap, "Release", MasterCompReleaseMs });
                    setFxParam?.Invoke(masterComp, new object[] { controller, snap, "Make up gain", MasterCompMakeupDb });
                }

                // World bus & Lowpass
                setGroupVol?.Invoke(worldGroup, new object[] { controller, snap, p.WorldVolumeDb });
                if (worldLowpass != null)
                {
                    setFxParam?.Invoke(worldLowpass, new object[] { controller, snap, "Cutoff freq", p.WorldLowpassHz });
                }

                // Ambience duck
                setGroupVol?.Invoke(ambDuckGroup, new object[] { controller, snap, p.AmbienceDuckDb });

                // Reverb sends & return
                if (sfxSend != null) setFxMix?.Invoke(sfxSend, new object[] { controller, snap, p.SfxSendDb });
                if (weaponsSend != null) setFxMix?.Invoke(weaponsSend, new object[] { controller, snap, p.WeaponsSendDb });
                if (ambSend != null) setFxMix?.Invoke(ambSend, new object[] { controller, snap, p.AmbienceSendDb });
                if (voiceSend != null) setFxMix?.Invoke(voiceSend, new object[] { controller, snap, p.VoiceSendDb });
                setGroupVol?.Invoke(reverbGroup, new object[] { controller, snap, p.ReverbReturnDb });

                if (sfxReverb != null)
                {
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Dry Level", -10000f });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Room", p.RoomMb });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Room HF", p.RoomHfMb });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Decay Time", p.DecayTime });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Decay HF Ratio", p.DecayHfRatio });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Reflections", p.ReflectionsMb });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Reflect Delay", p.ReflectDelay });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Reverb", p.ReverbMb });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Reverb Delay", p.ReverbDelay });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Diffusion", p.Diffusion });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Density", p.Density });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "HF Reference", 5000f });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "Room LF", 0f });
                    setFxParam?.Invoke(sfxReverb, new object[] { controller, snap, "LF Reference", 250f });
                }

                EditorUtility.SetDirty((UnityEngine.Object)snap);
                if (snap is AudioMixerSnapshot ams)
                {
                    result[p.Kind] = ams;
                }
            }

            if (byName.TryGetValue(AudioDefaults.SnapshotOutdoor, out object defaultOutdoor))
            {
                startSnapshotProp?.SetValue(controller, defaultOutdoor);
                targetSnapshotProp?.SetValue(controller, defaultOutdoor);
            }

            return result;
        }

        private static object EnsureEffect(
            object controller,
            Type controllerType,
            object group,
            Type groupType,
            Type effectType,
            string effectName,
            bool insertAtEnd)
        {
            PropertyInfo effectsProp = groupType.GetProperty("effects", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Array existing = (Array)effectsProp?.GetValue(group);
            if (existing != null)
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    object fx = existing.GetValue(i);
                    string n = (string)effectType.GetProperty("effectName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(fx);
                    if (string.Equals(n, effectName, StringComparison.Ordinal))
                    {
                        return fx;
                    }
                }
            }

            object created = Activator.CreateInstance(effectType, effectName);
            effectType.GetMethod("PreallocateGUIDs", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(created, null);
            int idx = insertAtEnd && existing != null ? existing.Length : 0;
            groupType.GetMethod("InsertEffect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(group, new object[] { created, idx });
            controllerType.GetMethod("AddNewSubAsset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(controller, new object[] { created, false });
            return created;
        }

        private static void EnsureEffectBeforeAttenuation(object group, Type groupType, Type effectType, object receiveFx, object reverbFx)
        {
            PropertyInfo effectsProp = groupType.GetProperty("effects", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Array arr = (Array)effectsProp?.GetValue(group);
            if (arr == null || arr.Length < 2) return;

            object atten = null;
            MethodInfo isAtten = effectType.GetMethod("IsAttenuation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < arr.Length; i++)
            {
                object fx = arr.GetValue(i);
                if (isAtten != null && (bool)isAtten.Invoke(fx, null))
                {
                    atten = fx;
                    break;
                }
            }

            if (atten != null && receiveFx != null && reverbFx != null)
            {
                Array ordered = Array.CreateInstance(effectType, 3);
                ordered.SetValue(receiveFx, 0);
                ordered.SetValue(reverbFx, 1);
                ordered.SetValue(atten, 2);
                effectsProp.SetValue(group, ordered);
            }
        }

        private static object EnsureSendEffect(
            object controller,
            Type controllerType,
            object group,
            Type groupType,
            Type effectType,
            object receiveTarget)
        {
            object sendFx = EnsureEffect(controller, controllerType, group, groupType, effectType, "Send", insertAtEnd: true);
            if (sendFx != null && receiveTarget != null)
            {
                effectType.GetProperty("sendTarget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(sendFx, receiveTarget);
            }
            return sendFx;
        }

        private static void SyncExposedParameters(
            object controller,
            Type controllerType,
            Type groupType,
            Type groupPathType,
            Type exposedParamType,
            List<(object Group, string ParamName)> desiredExposed)
        {
            MethodInfo getVolumeGuidMethod = groupType.GetMethod("GetGUIDForVolume", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo addExposedMethod = controllerType.GetMethod("AddExposedParameter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo exposedParamsProp = controllerType.GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo guidField = exposedParamType.GetField("guid", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo nameField = exposedParamType.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            var guidToParamName = new Dictionary<GUID, string>();
            var existingGuidSet = new HashSet<GUID>();
            Array currentExposed = (Array)exposedParamsProp?.GetValue(controller);
            if (currentExposed != null)
            {
                for (int i = 0; i < currentExposed.Length; i++)
                {
                    object item = currentExposed.GetValue(i);
                    GUID g = (GUID)guidField.GetValue(item);
                    existingGuidSet.Add(g);
                }
            }

            foreach ((object grp, string paramName) in desiredExposed)
            {
                GUID volGuid = (GUID)getVolumeGuidMethod.Invoke(grp, null);
                guidToParamName[volGuid] = paramName;
                if (!existingGuidSet.Contains(volGuid))
                {
                    object paramPath = Activator.CreateInstance(groupPathType, grp, volGuid);
                    addExposedMethod?.Invoke(controller, new[] { paramPath });
                    existingGuidSet.Add(volGuid);
                }
            }

            Array updatedExposed = (Array)exposedParamsProp?.GetValue(controller);
            if (updatedExposed != null)
            {
                bool renamed = false;
                for (int i = 0; i < updatedExposed.Length; i++)
                {
                    object boxed = updatedExposed.GetValue(i);
                    GUID g = (GUID)guidField.GetValue(boxed);
                    if (guidToParamName.TryGetValue(g, out string targetName))
                    {
                        string currentName = (string)nameField.GetValue(boxed);
                        if (!string.Equals(currentName, targetName, StringComparison.Ordinal))
                        {
                            nameField.SetValue(boxed, targetName);
                            updatedExposed.SetValue(boxed, i);
                            renamed = true;
                        }
                    }
                }

                if (renamed)
                {
                    exposedParamsProp.SetValue(controller, updatedExposed);
                }
            }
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
