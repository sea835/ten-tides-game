using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio.Editor
{
    /// <summary>
    /// Creates and configures Assets/Audio/TenTides.mixer with Master -> SFX, Ambience, Music, UI
    /// and exposes MasterVolume, SFXVolume, AmbienceVolume, MusicVolume, UIVolume (dB).
    /// </summary>
    public static class AudioMixerBuilder
    {
        public const string MixerAssetPath = "Assets/Audio/TenTides.mixer";

        private static readonly (string GroupName, string ParamName)[] ChildBuses =
        {
            ("SFX", AudioDefaults.SfxVolumeParam),
            ("Ambience", AudioDefaults.AmbienceVolumeParam),
            ("Music", AudioDefaults.MusicVolumeParam),
            ("UI", AudioDefaults.UiVolumeParam),
        };

        [MenuItem("TenTides/Audio/Create or Repair Mixer")]
        public static AudioMixer EnsureMixer()
        {
            Assembly editorAsm = typeof(UnityEditor.Editor).Assembly;
            Type controllerType = editorAsm.GetType("UnityEditor.Audio.AudioMixerController");
            Type groupType = editorAsm.GetType("UnityEditor.Audio.AudioMixerGroupController");
            Type groupPathType = editorAsm.GetType("UnityEditor.Audio.AudioGroupParameterPath");
            Type exposedParamType = editorAsm.GetType("UnityEditor.Audio.ExposedAudioParameter");

            if (controllerType == null || groupType == null || groupPathType == null || exposedParamType == null)
            {
                Debug.LogError("[AudioMixerBuilder] UnityEditor.Audio reflection types not found.");
                return null;
            }

            AudioMixer existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            object controller = existing;
            if (controller == null)
            {
                MethodInfo createMethod = controllerType.GetMethod(
                    "CreateMixerControllerAtPath",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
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
            MethodInfo getVolumeGuidMethod = groupType.GetMethod("GetGUIDForVolume", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo addExposedMethod = controllerType.GetMethod("AddExposedParameter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo exposedParamsProp = controllerType.GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo guidField = exposedParamType.GetField("guid", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo nameField = exposedParamType.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            var groupByName = new Dictionary<string, object>(StringComparer.Ordinal);
            var existingGroups = (System.Collections.IList)getAllGroupsMethod?.Invoke(controller, null);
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

            foreach ((string groupName, string _) in ChildBuses)
            {
                if (!groupByName.ContainsKey(groupName))
                {
                    object child = createGroupMethod?.Invoke(controller, new object[] { groupName, false });
                    if (child != null)
                    {
                        addChildMethod?.Invoke(controller, new object[] { child, masterGroup });
                        groupByName[groupName] = child;
                    }
                }
            }

            var desiredExposed = new List<(object Group, string ParamName)>
            {
                (masterGroup, AudioDefaults.MasterVolumeParam)
            };
            foreach ((string groupName, string paramName) in ChildBuses)
            {
                if (groupByName.TryGetValue(groupName, out object g))
                {
                    desiredExposed.Add((g, paramName));
                }
            }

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

            EditorUtility.SetDirty((UnityEngine.Object)controller);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
        }
    }
}
