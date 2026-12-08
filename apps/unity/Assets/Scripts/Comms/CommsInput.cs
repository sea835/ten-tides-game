using System;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TenTides.CommsView
{
    /// <summary>
    /// Đọc InputActionAsset riêng cho liên lạc, killcam, spectator và bảng điểm Tab
    /// (Assets/Scripts/Comms/Comms.inputactions). Tự nạp trong Editor hoặc fallback JSON.
    /// </summary>
    public sealed class CommsInput : IDisposable
    {
        public const string DefaultAssetPath = "Assets/Scripts/Comms/Comms.inputactions";

        public readonly InputActionAsset Asset;
        private readonly bool _ownsAsset;

        public readonly InputActionMap CommsMap;
        public readonly InputAction Ping;
        public readonly InputAction RadioWheel;
        public readonly InputAction Chat;
        public readonly InputAction ChatCancel;
        public readonly InputAction Scoreboard;
        public readonly InputAction CommsLook;

        public readonly InputActionMap SpectateMap;
        public readonly InputAction SkipKillcam;
        public readonly InputAction NextTarget;
        public readonly InputAction PrevTarget;
        public readonly InputAction FreeCamToggle;
        public readonly InputAction FlyMove;
        public readonly InputAction FlyFast;
        public readonly InputAction SpectateLook;

        public CommsInput(InputActionAsset asset = null)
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

            CommsMap = Asset.FindActionMap("Comms", throwIfNotFound: true);
            Ping = CommsMap.FindAction("Ping", throwIfNotFound: true);
            RadioWheel = CommsMap.FindAction("RadioWheel", throwIfNotFound: true);
            Chat = CommsMap.FindAction("Chat", throwIfNotFound: true);
            ChatCancel = CommsMap.FindAction("ChatCancel", throwIfNotFound: true);
            Scoreboard = CommsMap.FindAction("Scoreboard", throwIfNotFound: true);
            CommsLook = CommsMap.FindAction("Look", throwIfNotFound: true);

            SpectateMap = Asset.FindActionMap("Spectate", throwIfNotFound: true);
            SkipKillcam = SpectateMap.FindAction("SkipKillcam", throwIfNotFound: true);
            NextTarget = SpectateMap.FindAction("NextTarget", throwIfNotFound: true);
            PrevTarget = SpectateMap.FindAction("PrevTarget", throwIfNotFound: true);
            FreeCamToggle = SpectateMap.FindAction("FreeCamToggle", throwIfNotFound: true);
            FlyMove = SpectateMap.FindAction("FlyMove", throwIfNotFound: true);
            FlyFast = SpectateMap.FindAction("FlyFast", throwIfNotFound: true);
            SpectateLook = SpectateMap.FindAction("Look", throwIfNotFound: true);
        }

        public void EnableComms() => CommsMap.Enable();
        public void DisableComms() => CommsMap.Disable();
        public void EnableSpectate() => SpectateMap.Enable();
        public void DisableSpectate() => SpectateMap.Disable();

        public void EnableAll()
        {
            CommsMap.Enable();
            SpectateMap.Enable();
        }

        public void DisableAll()
        {
            CommsMap.Disable();
            SpectateMap.Disable();
        }

        public void Dispose()
        {
            if (!_ownsAsset || Asset == null)
            {
                return;
            }

            DisableAll();
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(Asset);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(Asset);
            }
        }

        private const string FallbackJson = @"{
            ""name"": ""Comms"",
            ""maps"": [
                {
                    ""name"": ""Comms"",
                    ""actions"": [
                        { ""name"": ""Ping"", ""type"": ""Button"" },
                        { ""name"": ""RadioWheel"", ""type"": ""Button"" },
                        { ""name"": ""Chat"", ""type"": ""Button"" },
                        { ""name"": ""ChatCancel"", ""type"": ""Button"" },
                        { ""name"": ""Scoreboard"", ""type"": ""Button"" },
                        { ""name"": ""Look"", ""type"": ""Value"", ""expectedControlType"": ""Vector2"" }
                    ],
                    ""bindings"": [
                        { ""path"": ""<Mouse>/middleButton"", ""action"": ""Ping"" },
                        { ""path"": ""<Keyboard>/backquote"", ""action"": ""RadioWheel"" },
                        { ""path"": ""<Keyboard>/enter"", ""action"": ""Chat"" },
                        { ""path"": ""<Keyboard>/numpadEnter"", ""action"": ""Chat"" },
                        { ""path"": ""<Keyboard>/escape"", ""action"": ""ChatCancel"" },
                        { ""path"": ""<Keyboard>/tab"", ""action"": ""Scoreboard"" },
                        { ""path"": ""<Pointer>/delta"", ""action"": ""Look"" }
                    ]
                },
                {
                    ""name"": ""Spectate"",
                    ""actions"": [
                        { ""name"": ""SkipKillcam"", ""type"": ""Button"" },
                        { ""name"": ""NextTarget"", ""type"": ""Button"" },
                        { ""name"": ""PrevTarget"", ""type"": ""Button"" },
                        { ""name"": ""FreeCamToggle"", ""type"": ""Button"" },
                        { ""name"": ""FlyMove"", ""type"": ""Value"", ""expectedControlType"": ""Vector2"" },
                        { ""name"": ""FlyFast"", ""type"": ""Button"" },
                        { ""name"": ""Look"", ""type"": ""Value"", ""expectedControlType"": ""Vector2"" }
                    ],
                    ""bindings"": [
                        { ""path"": ""<Keyboard>/space"", ""action"": ""SkipKillcam"" },
                        { ""path"": ""<Keyboard>/e"", ""action"": ""NextTarget"" },
                        { ""path"": ""<Mouse>/leftButton"", ""action"": ""NextTarget"" },
                        { ""path"": ""<Keyboard>/q"", ""action"": ""PrevTarget"" },
                        { ""path"": ""<Mouse>/rightButton"", ""action"": ""PrevTarget"" },
                        { ""path"": ""<Keyboard>/space"", ""action"": ""FreeCamToggle"" },
                        { ""name"": ""WASD"", ""path"": ""Dpad"", ""action"": ""FlyMove"", ""isComposite"": true },
                        { ""name"": ""up"", ""path"": ""<Keyboard>/w"", ""action"": ""FlyMove"", ""isPartOfComposite"": true },
                        { ""name"": ""down"", ""path"": ""<Keyboard>/s"", ""action"": ""FlyMove"", ""isPartOfComposite"": true },
                        { ""name"": ""left"", ""path"": ""<Keyboard>/a"", ""action"": ""FlyMove"", ""isPartOfComposite"": true },
                        { ""name"": ""right"", ""path"": ""<Keyboard>/d"", ""action"": ""FlyMove"", ""isPartOfComposite"": true },
                        { ""path"": ""<Keyboard>/leftShift"", ""action"": ""FlyFast"" },
                        { ""path"": ""<Keyboard>/rightShift"", ""action"": ""FlyFast"" },
                        { ""path"": ""<Pointer>/delta"", ""action"": ""Look"" }
                    ]
                }
            ]
        }";
    }
}
