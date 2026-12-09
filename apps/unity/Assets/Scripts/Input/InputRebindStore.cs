using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using TenTides.Localization;

namespace TenTides.Input
{
    public readonly struct BindingConflict
    {
        public readonly string ActionMapName;
        public readonly string ActionName;
        public readonly int BindingIndex;
        public readonly string EffectivePath;
        public readonly string DisplayName;

        public BindingConflict(string actionMapName, string actionName, int bindingIndex, string effectivePath, string displayName)
        {
            ActionMapName = actionMapName;
            ActionName = actionName;
            BindingIndex = bindingIndex;
            EffectivePath = effectivePath;
            DisplayName = displayName;
        }
    }

    /// <summary>
    /// Lưu/nạp override phím của TenTidesInput vào PlayerPrefs (JSON), đồng bộ tới mọi instance đang sống,
    /// hỗ trợ PerformInteractiveRebinding và phát hiện trùng phím.
    /// </summary>
    public static class InputRebindStore
    {
        public const string PlayerPrefsKey = "tentides.input.overrides";

        private static readonly List<WeakReference<TenTidesInput>> LiveInstances = new List<WeakReference<TenTidesInput>>();

        public static event Action<string> OverridesChanged;

        /// <summary>
        /// Nạp binding overrides từ PlayerPrefs vào instance TenTidesInput và đăng ký nhận cập nhật khi đổi phím trong trận.
        /// Gọi ngay sau mỗi chỗ tạo new TenTidesInput().
        /// </summary>
        public static void ApplySavedOverrides(TenTidesInput input)
        {
            ApplySavedOverrides(input, PlayerPrefsKey, trackLive: true);
        }

        public static void ApplySavedOverrides(TenTidesInput input, string prefsKey, bool trackLive = false)
        {
            if (input == null || input.asset == null)
            {
                return;
            }

            if (trackLive)
            {
                RegisterLiveInstance(input);
            }

            string json = !string.IsNullOrEmpty(prefsKey) ? PlayerPrefs.GetString(prefsKey, string.Empty) : string.Empty;
            ApplyJsonToAsset(input.asset, json);
        }

        public static void ApplyJsonToAsset(InputActionAsset asset, string json)
        {
            if (asset == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(json))
            {
                asset.RemoveAllBindingOverrides();
            }
            else
            {
                asset.LoadBindingOverridesFromJson(json, removeExisting: true);
            }
        }

        public static string SaveOverrides(InputActionAsset asset, string prefsKey = PlayerPrefsKey)
        {
            string json = asset != null ? asset.SaveBindingOverridesAsJson() : string.Empty;
            if (IsEmptyOverrideJson(json))
            {
                json = string.Empty;
            }

            if (!string.IsNullOrEmpty(prefsKey))
            {
                if (string.IsNullOrEmpty(json))
                {
                    PlayerPrefs.DeleteKey(prefsKey);
                }
                else
                {
                    PlayerPrefs.SetString(prefsKey, json);
                }
                PlayerPrefs.Save();
            }

            if (string.Equals(prefsKey, PlayerPrefsKey, StringComparison.Ordinal))
            {
                PropagateToLiveInstances(json, asset);
                OverridesChanged?.Invoke(json);
            }

            return json;
        }

        public static void ResetAllOverrides(InputActionAsset asset, string prefsKey = PlayerPrefsKey)
        {
            if (asset != null)
            {
                asset.RemoveAllBindingOverrides();
            }

            if (!string.IsNullOrEmpty(prefsKey))
            {
                PlayerPrefs.DeleteKey(prefsKey);
                PlayerPrefs.Save();
            }

            if (string.Equals(prefsKey, PlayerPrefsKey, StringComparison.Ordinal))
            {
                PropagateToLiveInstances(string.Empty, asset);
                OverridesChanged?.Invoke(string.Empty);
            }
        }

        public static void ResetBindingOverride(InputAction action, int bindingIndex, InputActionAsset asset, string prefsKey = PlayerPrefsKey)
        {
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
            {
                return;
            }

            action.RemoveBindingOverride(bindingIndex);
            SaveOverrides(asset != null ? asset : action.actionMap?.asset, prefsKey);
        }

        public static bool HasOverride(InputAction action, int bindingIndex)
        {
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
            {
                return false;
            }

            return !string.IsNullOrEmpty(action.bindings[bindingIndex].overridePath);
        }

        public static string NormalizeControlPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmed = path.Trim();
            if (!trimmed.StartsWith("<", StringComparison.Ordinal))
            {
                int slash = trimmed.IndexOf('/');
                if (slash > 0)
                {
                    trimmed = $"<{trimmed.Substring(0, slash)}>{trimmed.Substring(slash)}";
                }
            }

            return trimmed.ToLowerInvariant();
        }

        public static List<BindingConflict> FindConflicts(
            InputActionAsset asset,
            InputAction targetAction,
            int targetBindingIndex,
            string candidateEffectivePath,
            bool sameMapOnly = true)
        {
            var conflicts = new List<BindingConflict>();
            string normalizedTarget = NormalizeControlPath(candidateEffectivePath);
            if (asset == null || string.IsNullOrEmpty(normalizedTarget))
            {
                return conflicts;
            }

            InputActionMap targetMap = targetAction?.actionMap;
            var maps = asset.actionMaps;
            for (int m = 0; m < maps.Count; m++)
            {
                InputActionMap map = maps[m];
                if (sameMapOnly && targetMap != null && map != targetMap)
                {
                    continue;
                }

                var actions = map.actions;
                for (int a = 0; a < actions.Count; a++)
                {
                    InputAction act = actions[a];
                    var bindings = act.bindings;
                    for (int b = 0; b < bindings.Count; b++)
                    {
                        InputBinding binding = bindings[b];
                        if (binding.isComposite)
                        {
                            continue;
                        }

                        if (act == targetAction && b == targetBindingIndex)
                        {
                            continue;
                        }

                        string existingPath = NormalizeControlPath(binding.effectivePath);
                        if (string.Equals(existingPath, normalizedTarget, StringComparison.Ordinal))
                        {
                            conflicts.Add(new BindingConflict(
                                map.name,
                                act.name,
                                b,
                                binding.effectivePath,
                                FormatBindingDisplay(act, b)));
                        }
                    }
                }
            }

            return conflicts;
        }

        public static List<BindingConflict> FindConflictsForBinding(InputAction targetAction, int targetBindingIndex, bool sameMapOnly = true)
        {
            if (targetAction == null || targetBindingIndex < 0 || targetBindingIndex >= targetAction.bindings.Count)
            {
                return new List<BindingConflict>();
            }

            return FindConflicts(
                targetAction.actionMap?.asset,
                targetAction,
                targetBindingIndex,
                targetAction.bindings[targetBindingIndex].effectivePath,
                sameMapOnly);
        }

        public static string FormatBindingDisplay(InputAction action, int bindingIndex)
        {
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
            {
                return Loc.Tr("Chưa gán");
            }

            string effective = action.bindings[bindingIndex].effectivePath;
            if (string.IsNullOrEmpty(effective))
            {
                return Loc.Tr("Chưa gán");
            }

            string readable = InputControlPath.ToHumanReadableString(
                effective,
                InputControlPath.HumanReadableStringOptions.OmitDevice);

            if (string.IsNullOrWhiteSpace(readable))
            {
                readable = effective;
            }

            return readable switch
            {
                "Left Button" => Loc.Tr("Chuột trái"),
                "Right Button" => Loc.Tr("Chuột phải"),
                "Middle Button" => Loc.Tr("Chuột giữa"),
                "Forward" => Loc.Tr("Chuột phụ 1"),
                "Back" => Loc.Tr("Chuột phụ 2"),
                "Scroll/Y" => Loc.Tr("Cuộn chuột"),
                _ => readable
            };
        }

        public static InputActionRebindingExtensions.RebindingOperation StartInteractiveRebind(
            InputAction action,
            int bindingIndex,
            bool isGamepad,
            Action<string> onCompleted,
            Action onCanceled)
        {
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
            {
                onCanceled?.Invoke();
                return null;
            }

            bool wasEnabled = action.enabled;
            if (wasEnabled)
            {
                action.Disable();
            }

            var op = action.PerformInteractiveRebinding(bindingIndex)
                .WithCancelingThrough("<Keyboard>/escape")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Pointer>/position")
                .WithControlsExcluding("<Pointer>/delta")
                .WithControlsExcluding("<Mouse>/radius")
                .WithControlsExcluding("<Mouse>/pressure");

            if (action.type == InputActionType.Button)
            {
                op.WithControlsExcluding("<Mouse>/scroll");
            }

            if (isGamepad)
            {
                op.WithControlsHavingToMatchPath("<Gamepad>");
            }
            else
            {
                op.WithControlsExcluding("<Gamepad>");
            }

            op.OnMatchWaitForAnother(0.08f);

            op.OnComplete(operation =>
            {
                string newPath = action.bindings[bindingIndex].effectivePath;
                operation.Dispose();
                if (wasEnabled)
                {
                    action.Enable();
                }
                onCompleted?.Invoke(newPath);
            });

            op.OnCancel(operation =>
            {
                operation.Dispose();
                if (wasEnabled)
                {
                    action.Enable();
                }
                onCanceled?.Invoke();
            });

            op.Start();
            return op;
        }

        private static bool IsEmptyOverrideJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return true;
            }

            string compact = json.Replace(" ", string.Empty).Replace("\n", string.Empty).Replace("\r", string.Empty);
            return compact == "{}" || compact == "{\"bindings\":[]}";
        }

        private static void RegisterLiveInstance(TenTidesInput input)
        {
            for (int i = LiveInstances.Count - 1; i >= 0; i--)
            {
                if (!LiveInstances[i].TryGetTarget(out TenTidesInput existing) || existing == null || existing.asset == null)
                {
                    LiveInstances.RemoveAt(i);
                    continue;
                }

                if (ReferenceEquals(existing, input))
                {
                    return;
                }
            }

            LiveInstances.Add(new WeakReference<TenTidesInput>(input));
        }

        private static void PropagateToLiveInstances(string json, InputActionAsset sourceAsset)
        {
            for (int i = LiveInstances.Count - 1; i >= 0; i--)
            {
                if (!LiveInstances[i].TryGetTarget(out TenTidesInput instance) || instance == null || instance.asset == null)
                {
                    LiveInstances.RemoveAt(i);
                    continue;
                }

                if (!ReferenceEquals(instance.asset, sourceAsset))
                {
                    ApplyJsonToAsset(instance.asset, json);
                }
            }
        }
    }
}
