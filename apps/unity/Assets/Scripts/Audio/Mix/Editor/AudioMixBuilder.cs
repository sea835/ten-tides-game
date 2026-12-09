// Dựng phần trộn mới trong Assets/Audio/TenTides.mixer (B-AUD-12, B-AUD-13b), chạy SAU AudioMixerBuilder.EnsureMixer (mixer gốc):
//  - 6 snapshot mới: Hilltop, Forest, Urban và bản ADS của chúng (nhân bản từ Outdoor / Outdoor_ADS rồi chỉnh vang);
//  - ducking sidechain nhẹ: hiệu ứng Duck Volume trên nhóm EnvDuck (nền môi trường), nhận tín hiệu từ Send của Weapons và SFX:
//    súng / nổ gần to thì nền lùi xuống vài dB rồi hồi lại.
// Chạy: menu TenTides/Audio/Build Mix (AUD-MIX) hoặc unity_exec.sh … TenTides.Audio.Mix.Editor.AudioMixBuilder.Build.
// Gọi lại nhiều lần không sao (tìm theo tên trước khi tạo).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio.Mix.Editor
{
    public static class AudioMixBuilder
    {
        public const string MixerPath = "Assets/Audio/TenTides.mixer";
        public const string DuckEffectName = "Duck Volume";

        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        /// <summary>Thông số vang của một snapshot môi trường (cùng ý nghĩa với SnapshotPreset của AudioMixerBuilder).</summary>
        private sealed class EnvPreset
        {
            public MixEnv Env;
            public float AmbienceDuckDb;
            public float SfxSendDb, WeaponsSendDb, AmbienceSendDb, VoiceSendDb;
            public float RoomMb, RoomHfMb, DecayTime, DecayHfRatio, ReflectionsMb, ReflectDelay, ReverbMb, ReverbDelay, Diffusion, Density;
        }

        /// <summary>
        /// Chọn theo ENV_SHAPE của K6 (acoustics.ts dòng 142–152) so với Outdoor: đỉnh đồi vang ×0,35, tan nhanh; rừng vang ×1,25,
        /// mất cao tần (cắt 2,6 kHz), khuếch tán dày; phố phản xạ sớm mạnh, ít khuếch tán (nghe rời từng tiếng dội), đuôi sáng.
        /// </summary>
        private static readonly EnvPreset[] Presets =
        {
            new EnvPreset
            {
                Env = MixEnv.Hilltop, AmbienceDuckDb = 0f,
                SfxSendDb = -20f, WeaponsSendDb = -16f, AmbienceSendDb = -30f, VoiceSendDb = -24f,
                RoomMb = -1600f, RoomHfMb = -900f, DecayTime = 0.55f, DecayHfRatio = 0.40f,
                ReflectionsMb = -3000f, ReflectDelay = 0.060f, ReverbMb = -1600f, ReverbDelay = 0.080f, Diffusion = 70f, Density = 50f,
            },
            new EnvPreset
            {
                Env = MixEnv.Forest, AmbienceDuckDb = 0f,
                SfxSendDb = -12f, WeaponsSendDb = -5f, AmbienceSendDb = -20f, VoiceSendDb = -16f,
                RoomMb = -700f, RoomHfMb = -2400f, DecayTime = 1.60f, DecayHfRatio = 0.30f,
                ReflectionsMb = -1500f, ReflectDelay = 0.030f, ReverbMb = -500f, ReverbDelay = 0.045f, Diffusion = 100f, Density = 100f,
            },
            new EnvPreset
            {
                Env = MixEnv.Urban, AmbienceDuckDb = -2f,
                SfxSendDb = -10f, WeaponsSendDb = -6f, AmbienceSendDb = -22f, VoiceSendDb = -12f,
                RoomMb = -500f, RoomHfMb = -350f, DecayTime = 1.45f, DecayHfRatio = 0.75f,
                ReflectionsMb = -400f, ReflectDelay = 0.045f, ReverbMb = -600f, ReverbDelay = 0.060f, Diffusion = 55f, Density = 70f,
            },
        };

        /// <summary>Ngắm (ADS): nền môi trường lùi thêm chừng này dB (như Outdoor_ADS so với Outdoor ở AudioMixerBuilder).</summary>
        public const float AdsExtraDuckDb = -5.5f;

        // Ducking sidechain: nhẹ (tỉ lệ 2,5:1 trên ngưỡng −24 dB, gối 10 dB), bắt nhanh 15 ms, nhả chậm 450 ms.
        // Đơn vị theo MixerEffectDefinitions của Unity 6000.3: Ratio là tỉ lệ (0,2–10), Attack/Release Time là giây, Sidechain Mix 0–1.
        public const float DuckThresholdDb = -24f;
        public const float DuckRatio = 2.5f;
        public const float DuckAttackSeconds = 0.015f;
        public const float DuckReleaseSeconds = 0.45f;
        public const float DuckKneeDb = 10f;
        public const float WeaponsSidechainDb = 0f;
        public const float SfxSidechainDb = -4f;

        [MenuItem("TenTides/Audio/Build Mix (AUD-MIX)")]
        public static void Build()
        {
            global::TenTides.Audio.Editor.AudioMixerBuilder.EnsureMixer();
            var c = new Ctx();
            if (!c.Load()) return;

            object envDuck = c.Group(AudioDefaults.AmbienceDuckGroupName);
            object weapons = c.Group("Weapons");
            object sfx = c.Group("SFX");
            object world = c.Group(AudioDefaults.WorldGroupName);
            object reverbGroup = c.Group(AudioDefaults.ReverbGroupName);
            object ambience = c.Group("Ambience");
            object voice = c.Group("Voice");
            if (envDuck == null || weapons == null || sfx == null || world == null || reverbGroup == null || ambience == null || voice == null)
            {
                Debug.LogError("[AudioMixBuilder] Thiếu nhóm trong mixer — chạy AudioMixerBuilder trước.");
                return;
            }

            object lowpass = c.FindEffect(world, "Lowpass Simple");
            object sfxReverb = c.FindEffect(reverbGroup, "SFX Reverb");
            object receive = c.FindEffect(reverbGroup, "Receive");
            object sfxSend = c.FindSendTo(sfx, receive);
            object weaponsSend = c.FindSendTo(weapons, receive);
            object ambSend = c.FindSendTo(ambience, receive);
            object voiceSend = c.FindSendTo(voice, receive);

            // 1. Snapshot mới.
            object outdoor = c.Snapshot(MixSnapshotNames.Normal[(int)MixEnv.Open]);
            object outdoorAds = c.Snapshot(MixSnapshotNames.Ads[(int)MixEnv.Open]);
            if (outdoor == null || outdoorAds == null)
            {
                Debug.LogError("[AudioMixBuilder] Thiếu snapshot Outdoor / Outdoor_ADS.");
                return;
            }
            foreach (EnvPreset p in Presets)
            {
                for (int ads = 0; ads < 2; ads++)
                {
                    string name = ads == 0 ? MixSnapshotNames.Normal[(int)p.Env] : MixSnapshotNames.Ads[(int)p.Env];
                    object snap = c.Snapshot(name) ?? c.CloneSnapshot(ads == 0 ? outdoor : outdoorAds, name);
                    if (snap == null)
                    {
                        Debug.LogError("[AudioMixBuilder] Không tạo được snapshot " + name);
                        continue;
                    }
                    c.SetVolume(envDuck, snap, p.AmbienceDuckDb + (ads == 1 ? AdsExtraDuckDb : 0f));
                    c.SetVolume(world, snap, 0f);
                    if (lowpass != null) c.SetParam(lowpass, snap, "Cutoff freq", 22000f);
                    c.SetVolume(reverbGroup, snap, 0f);
                    if (sfxSend != null) c.SetMix(sfxSend, snap, p.SfxSendDb);
                    if (weaponsSend != null) c.SetMix(weaponsSend, snap, p.WeaponsSendDb);
                    if (ambSend != null) c.SetMix(ambSend, snap, p.AmbienceSendDb);
                    if (voiceSend != null) c.SetMix(voiceSend, snap, p.VoiceSendDb);
                    if (sfxReverb != null)
                    {
                        c.SetParam(sfxReverb, snap, "Dry Level", -10000f);
                        c.SetParam(sfxReverb, snap, "Room", p.RoomMb);
                        c.SetParam(sfxReverb, snap, "Room HF", p.RoomHfMb);
                        c.SetParam(sfxReverb, snap, "Decay Time", p.DecayTime);
                        c.SetParam(sfxReverb, snap, "Decay HF Ratio", p.DecayHfRatio);
                        c.SetParam(sfxReverb, snap, "Reflections", p.ReflectionsMb);
                        c.SetParam(sfxReverb, snap, "Reflect Delay", p.ReflectDelay);
                        c.SetParam(sfxReverb, snap, "Reverb", p.ReverbMb);
                        c.SetParam(sfxReverb, snap, "Reverb Delay", p.ReverbDelay);
                        c.SetParam(sfxReverb, snap, "Diffusion", p.Diffusion);
                        c.SetParam(sfxReverb, snap, "Density", p.Density);
                        c.SetParam(sfxReverb, snap, "HF Reference", 5000f);
                        c.SetParam(sfxReverb, snap, "Room LF", 0f);
                        c.SetParam(sfxReverb, snap, "LF Reference", 250f);
                    }
                    EditorUtility.SetDirty((UnityEngine.Object)snap);
                }
            }

            // 2. Ducking sidechain trên EnvDuck, nhận từ Weapons và SFX.
            object duck = c.FindEffect(envDuck, DuckEffectName) ?? c.CreateEffect(envDuck, DuckEffectName, 0);
            object wSide = c.FindSendTo(weapons, duck) ?? c.CreateSend(weapons, duck);
            object sSide = c.FindSendTo(sfx, duck) ?? c.CreateSend(sfx, duck);
            foreach (object snap in c.AllSnapshots())
            {
                if (duck != null)
                {
                    c.SetParam(duck, snap, "Threshold", DuckThresholdDb);
                    c.SetParam(duck, snap, "Ratio", DuckRatio);
                    c.SetParam(duck, snap, "Attack Time", DuckAttackSeconds);
                    c.SetParam(duck, snap, "Release Time", DuckReleaseSeconds);
                    c.SetParam(duck, snap, "Make-up Gain", 0f);
                    c.SetParam(duck, snap, "Knee", DuckKneeDb);
                    c.SetParam(duck, snap, "Sidechain Mix", 1f);
                }
                if (wSide != null) c.SetMix(wSide, snap, WeaponsSidechainDb);
                if (sSide != null) c.SetMix(sSide, snap, SfxSidechainDb);
                EditorUtility.SetDirty((UnityEngine.Object)snap);
            }

            // Snapshot bắt đầu vẫn là Outdoor.
            c.SetStartSnapshot(outdoor);
            EditorUtility.SetDirty((UnityEngine.Object)c.Controller);
            AssetDatabase.SaveAssets();
            Debug.Log("[AudioMixBuilder] OK: " + c.AllSnapshots().Count + " snapshot, duck=" + (duck != null) + ", sidechain W/S=" + (wSide != null) + "/" + (sSide != null));
        }

        /// <summary>In tên + khoảng giá trị tham số của các hiệu ứng dùng ở đây (để kiểm tên tham số đúng với bản Unity).</summary>
        public static void Dump()
        {
            Assembly asm = typeof(UnityEditor.Editor).Assembly;
            Type defs = asm.GetType("UnityEditor.Audio.MixerEffectDefinitions");
            MethodInfo get = defs?.GetMethod("GetEffectParameters", All);
            var sb = new StringBuilder();
            foreach (string fx in new[] { DuckEffectName, "Compressor", "SFX Reverb", "Lowpass Simple", "Send" })
            {
                sb.Append(fx).Append(":\n");
                if (get?.Invoke(null, new object[] { fx }) is Array ps)
                {
                    foreach (object p in ps)
                    {
                        Type t = p.GetType();
                        sb.Append("  ").Append(t.GetField("name", All)?.GetValue(p)).Append(" [")
                          .Append(t.GetField("minRange", All)?.GetValue(p)).Append(", ").Append(t.GetField("maxRange", All)?.GetValue(p))
                          .Append("] def ").Append(t.GetField("defaultValue", All)?.GetValue(p)).Append(' ').Append(t.GetField("unit", All)?.GetValue(p)).Append('\n');
                    }
                }
            }
            var c = new Ctx();
            if (c.Load())
            {
                sb.Append("Snapshots:");
                foreach (object s in c.AllSnapshots()) sb.Append(' ').Append(((UnityEngine.Object)s).name);
                sb.Append('\n');
                foreach (string g in new[] { "Master", "World", "SFX", "Weapons", AudioDefaults.AmbienceDuckGroupName, "Ambience", "Voice", "Reverb", "Music", "UI" })
                {
                    object grp = c.Group(g);
                    sb.Append("Group ").Append(g).Append(':');
                    if (grp != null) foreach (object fx in c.Effects(grp)) sb.Append(' ').Append(c.EffectName(fx));
                    sb.Append('\n');
                }
            }
            Debug.Log("[AudioMixBuilder] Dump\n" + sb);
        }

        /// <summary>Bọc các API nội bộ UnityEditor.Audio (phản chiếu, như AudioMixerBuilder).</summary>
        private sealed class Ctx
        {
            private Type _controllerType, _groupType, _effectType;
            public object Controller;
            private readonly Dictionary<string, object> _groups = new Dictionary<string, object>(StringComparer.Ordinal);

            public bool Load()
            {
                Assembly asm = typeof(UnityEditor.Editor).Assembly;
                _controllerType = asm.GetType("UnityEditor.Audio.AudioMixerController");
                _groupType = asm.GetType("UnityEditor.Audio.AudioMixerGroupController");
                _effectType = asm.GetType("UnityEditor.Audio.AudioMixerEffectController");
                Controller = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
                if (Controller == null || _controllerType == null || _groupType == null || _effectType == null)
                {
                    Debug.LogError("[AudioMixBuilder] Không mở được mixer " + MixerPath);
                    return false;
                }
                _groups.Clear();
                if (_controllerType.GetMethod("GetAllAudioGroupsSlow", All)?.Invoke(Controller, null) is IList list)
                {
                    foreach (object g in list) if (g is UnityEngine.Object o) _groups[o.name] = g;
                }
                return true;
            }

            public object Group(string name) => _groups.TryGetValue(name, out object g) ? g : null;

            public Array Effects(object group) => (Array)_groupType.GetProperty("effects", All)?.GetValue(group) ?? Array.Empty<object>();

            public string EffectName(object fx) => (string)_effectType.GetProperty("effectName", All)?.GetValue(fx);

            public object FindEffect(object group, string name)
            {
                foreach (object fx in Effects(group)) if (EffectName(fx) == name) return fx;
                return null;
            }

            public object SendTarget(object fx) => _effectType.GetProperty("sendTarget", All)?.GetValue(fx);

            public object FindSendTo(object group, object target)
            {
                if (target == null) return null;
                foreach (object fx in Effects(group))
                {
                    if (EffectName(fx) == "Send" && ReferenceEquals(SendTarget(fx), target)) return fx;
                }
                return null;
            }

            public object CreateEffect(object group, string name, int index)
            {
                object created = Activator.CreateInstance(_effectType, name);
                _effectType.GetMethod("PreallocateGUIDs", All)?.Invoke(created, null);
                int idx = index < 0 ? Effects(group).Length : index;
                _groupType.GetMethod("InsertEffect", All)?.Invoke(group, new object[] { created, idx });
                _controllerType.GetMethod("AddNewSubAsset", All)?.Invoke(Controller, new object[] { created, false });
                return created;
            }

            /// <summary>Send mới ở cuối chuỗi hiệu ứng (sau Attenuation: theo âm lượng người chơi).</summary>
            public object CreateSend(object group, object target)
            {
                object send = CreateEffect(group, "Send", -1);
                _effectType.GetProperty("sendTarget", All)?.SetValue(send, target);
                return send;
            }

            public List<object> AllSnapshots()
            {
                var list = new List<object>();
                if (_controllerType.GetProperty("snapshots", All)?.GetValue(Controller) is Array arr)
                {
                    foreach (object s in arr) if (s != null) list.Add(s);
                }
                return list;
            }

            public object Snapshot(string name)
            {
                foreach (object s in AllSnapshots()) if (((UnityEngine.Object)s).name == name) return s;
                return null;
            }

            public object CloneSnapshot(object from, string name)
            {
                _controllerType.GetProperty("TargetSnapshot", All)?.SetValue(Controller, from);
                _controllerType.GetMethod("CloneNewSnapshotFromTarget", All)?.Invoke(Controller, new object[] { false });
                List<object> all = AllSnapshots();
                if (all.Count == 0) return null;
                object snap = all[all.Count - 1];
                ((UnityEngine.Object)snap).name = name;
                return snap;
            }

            public void SetStartSnapshot(object snap)
            {
                _controllerType.GetProperty("startSnapshot", All)?.SetValue(Controller, snap);
                _controllerType.GetProperty("TargetSnapshot", All)?.SetValue(Controller, snap);
            }

            public void SetVolume(object group, object snap, float db) =>
                _groupType.GetMethod("SetValueForVolume", All)?.Invoke(group, new[] { Controller, snap, (object)db });

            public void SetParam(object fx, object snap, string param, float value) =>
                _effectType.GetMethod("SetValueForParameter", All)?.Invoke(fx, new[] { Controller, snap, param, (object)value });

            public void SetMix(object fx, object snap, float db) =>
                _effectType.GetMethod("SetValueForMixLevel", All)?.Invoke(fx, new[] { Controller, snap, (object)db });
        }
    }
}
