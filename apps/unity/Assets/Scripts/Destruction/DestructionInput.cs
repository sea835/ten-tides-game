using System;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TenTides.DestructionView
{
    /// <summary>
    /// Đọc InputActionAsset riêng cho chi viện chiến thuật (Assets/Scripts/Destruction/Destruction.inputactions).
    /// Hỗ trợ gán asset từ Inspector, tự nạp trong Editor, hoặc fallback JSON khi chạy EditMode test.
    /// </summary>
    public sealed class DestructionInput : IDisposable
    {
        public const string DefaultAssetPath = "Assets/Scripts/Destruction/Destruction.inputactions";

        public readonly InputActionAsset Asset;
        private readonly bool _ownsAsset;

        public readonly InputActionMap StreakMap;
        public readonly InputAction ToggleMenu;
        public readonly InputAction Call1;
        public readonly InputAction Call2;
        public readonly InputAction Call3;
        public readonly InputAction Confirm;
        public readonly InputAction PickToggle;
        public readonly InputAction Cancel;

        public DestructionInput(InputActionAsset asset = null)
        {
            if (asset != null)
            {
                Asset = UnityEngine.Object.Instantiate(asset);
                _ownsAsset = true;
            }
            else
            {
                InputActionAsset loaded = null;
#if UNITY_EDITOR
                loaded = AssetDatabase.LoadAssetAtPath<InputActionAsset>(DefaultAssetPath);
#endif
                if (loaded != null)
                {
                    Asset = UnityEngine.Object.Instantiate(loaded);
                    _ownsAsset = true;
                }
                else
                {
                    Asset = InputActionAsset.FromJson(FallbackJson);
                    _ownsAsset = true;
                }
            }

            StreakMap = Asset.FindActionMap("Streak", throwIfNotFound: true);
            ToggleMenu = StreakMap.FindAction("ToggleMenu", throwIfNotFound: true);
            Call1 = StreakMap.FindAction("Call1", throwIfNotFound: true);
            Call2 = StreakMap.FindAction("Call2", throwIfNotFound: true);
            Call3 = StreakMap.FindAction("Call3", throwIfNotFound: true);
            Confirm = StreakMap.FindAction("Confirm", throwIfNotFound: true);
            PickToggle = StreakMap.FindAction("PickToggle", throwIfNotFound: true);
            Cancel = StreakMap.FindAction("Cancel", throwIfNotFound: true);
        }

        public void Enable() => StreakMap.Enable();

        public void Disable() => StreakMap.Disable();

        public void Dispose()
        {
            Disable();
            if (_ownsAsset && Asset != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(Asset);
                else UnityEngine.Object.DestroyImmediate(Asset);
            }
        }

        private const string FallbackJson = @"{
            ""name"": ""Destruction"",
            ""maps"": [
                {
                    ""name"": ""Streak"",
                    ""actions"": [
                        { ""name"": ""ToggleMenu"", ""type"": ""Button"" },
                        { ""name"": ""Call1"", ""type"": ""Button"" },
                        { ""name"": ""Call2"", ""type"": ""Button"" },
                        { ""name"": ""Call3"", ""type"": ""Button"" },
                        { ""name"": ""Confirm"", ""type"": ""Button"" },
                        { ""name"": ""PickToggle"", ""type"": ""Button"" },
                        { ""name"": ""Cancel"", ""type"": ""Button"" }
                    ],
                    ""bindings"": [
                        { ""path"": ""<Keyboard>/k"", ""action"": ""ToggleMenu"" },
                        { ""path"": ""<Keyboard>/1"", ""action"": ""Call1"" },
                        { ""path"": ""<Keyboard>/2"", ""action"": ""Call2"" },
                        { ""path"": ""<Keyboard>/3"", ""action"": ""Call3"" },
                        { ""path"": ""<Keyboard>/enter"", ""action"": ""Confirm"" },
                        { ""path"": ""<Mouse>/leftButton"", ""action"": ""Confirm"" },
                        { ""path"": ""<Keyboard>/tab"", ""action"": ""PickToggle"" },
                        { ""path"": ""<Keyboard>/escape"", ""action"": ""Cancel"" }
                    ]
                }
            ]
        }";
    }
}
