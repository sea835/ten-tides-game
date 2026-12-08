using System;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TenTides.AirView
{
    /// <summary>
    /// Lớp đọc InputActionAsset riêng cho trực thăng, phòng không AA và chi viện trên không (Assets/Scripts/Air/Air.inputactions).
    /// Hỗ trợ gán asset từ Inspector, tự nạp trong Editor, hoặc fallback JSON khi kiểm thử EditMode.
    /// </summary>
    public sealed class AirInput : IDisposable
    {
        public const string DefaultAssetPath = "Assets/Scripts/Air/Air.inputactions";

        public readonly InputActionAsset Asset;
        private readonly bool _ownsAsset;

        public readonly InputActionMap HeliMap;
        public readonly InputAction HeliPitch;
        public readonly InputAction HeliYaw;
        public readonly InputAction HeliStrafe;
        public readonly InputAction HeliLift;
        public readonly InputAction HeliLook;
        public readonly InputAction HeliFire;
        public readonly InputAction HeliZoom;
        public readonly InputAction HeliFlare;
        public readonly InputAction HeliCameraToggle;
        public readonly InputAction HeliFreeLook;
        public readonly InputAction HeliEnter;
        public readonly InputAction HeliExit;
        public readonly InputAction HeliSeat1;
        public readonly InputAction HeliSeat2;
        public readonly InputAction HeliSeat3;
        public readonly InputAction HeliSeat4;

        public readonly InputActionMap AaMap;
        public readonly InputAction AaAimLock;
        public readonly InputAction AaFire;
        public readonly InputAction AaEnterExit;

        public readonly InputActionMap StreakMap;
        public readonly InputAction StreakToggleMenu;
        public readonly InputAction StreakCallUav;
        public readonly InputAction StreakCallArtillery;
        public readonly InputAction StreakCallAirdrop;
        public readonly InputAction StreakCancel;

        public AirInput(InputActionAsset asset = null)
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

            HeliMap = Asset.FindActionMap("Heli", throwIfNotFound: true);
            HeliPitch = HeliMap.FindAction("Pitch", throwIfNotFound: true);
            HeliYaw = HeliMap.FindAction("Yaw", throwIfNotFound: true);
            HeliStrafe = HeliMap.FindAction("Strafe", throwIfNotFound: true);
            HeliLift = HeliMap.FindAction("Lift", throwIfNotFound: true);
            HeliLook = HeliMap.FindAction("Look", throwIfNotFound: true);
            HeliFire = HeliMap.FindAction("Fire", throwIfNotFound: true);
            HeliZoom = HeliMap.FindAction("Zoom", throwIfNotFound: true);
            HeliFlare = HeliMap.FindAction("Flare", throwIfNotFound: true);
            HeliCameraToggle = HeliMap.FindAction("CameraToggle", throwIfNotFound: true);
            HeliFreeLook = HeliMap.FindAction("FreeLook", throwIfNotFound: true);
            HeliEnter = HeliMap.FindAction("Enter", throwIfNotFound: true);
            HeliExit = HeliMap.FindAction("Exit", throwIfNotFound: true);
            HeliSeat1 = HeliMap.FindAction("Seat1", throwIfNotFound: true);
            HeliSeat2 = HeliMap.FindAction("Seat2", throwIfNotFound: true);
            HeliSeat3 = HeliMap.FindAction("Seat3", throwIfNotFound: true);
            HeliSeat4 = HeliMap.FindAction("Seat4", throwIfNotFound: true);

            AaMap = Asset.FindActionMap("AirDefense", throwIfNotFound: true);
            AaAimLock = AaMap.FindAction("AimLock", throwIfNotFound: true);
            AaFire = AaMap.FindAction("Fire", throwIfNotFound: true);
            AaEnterExit = AaMap.FindAction("EnterExit", throwIfNotFound: true);

            StreakMap = Asset.FindActionMap("AirStreak", throwIfNotFound: true);
            StreakToggleMenu = StreakMap.FindAction("ToggleMenu", throwIfNotFound: true);
            StreakCallUav = StreakMap.FindAction("CallUav", throwIfNotFound: true);
            StreakCallArtillery = StreakMap.FindAction("CallArtillery", throwIfNotFound: true);
            StreakCallAirdrop = StreakMap.FindAction("CallAirdrop", throwIfNotFound: true);
            StreakCancel = StreakMap.FindAction("Cancel", throwIfNotFound: true);
        }

        public void EnableAll()
        {
            HeliMap.Enable();
            AaMap.Enable();
            StreakMap.Enable();
        }

        public void DisableAll()
        {
            HeliMap.Disable();
            AaMap.Disable();
            StreakMap.Disable();
        }

        public void Dispose()
        {
            DisableAll();
            if (_ownsAsset && Asset != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(Asset);
                else UnityEngine.Object.DestroyImmediate(Asset);
            }
        }

        private const string FallbackJson = @"{
            ""name"": ""Air"",
            ""maps"": [
                {
                    ""name"": ""Heli"",
                    ""actions"": [
                        { ""name"": ""Pitch"", ""type"": ""Value"", ""expectedControlType"": ""Axis"" },
                        { ""name"": ""Yaw"", ""type"": ""Value"", ""expectedControlType"": ""Axis"" },
                        { ""name"": ""Strafe"", ""type"": ""Value"", ""expectedControlType"": ""Axis"" },
                        { ""name"": ""Lift"", ""type"": ""Value"", ""expectedControlType"": ""Axis"" },
                        { ""name"": ""Look"", ""type"": ""Value"", ""expectedControlType"": ""Vector2"" },
                        { ""name"": ""Fire"", ""type"": ""Button"" },
                        { ""name"": ""Zoom"", ""type"": ""Button"" },
                        { ""name"": ""Flare"", ""type"": ""Button"" },
                        { ""name"": ""CameraToggle"", ""type"": ""Button"" },
                        { ""name"": ""FreeLook"", ""type"": ""Button"" },
                        { ""name"": ""Enter"", ""type"": ""Button"" },
                        { ""name"": ""Exit"", ""type"": ""Button"" },
                        { ""name"": ""Seat1"", ""type"": ""Button"" },
                        { ""name"": ""Seat2"", ""type"": ""Button"" },
                        { ""name"": ""Seat3"", ""type"": ""Button"" },
                        { ""name"": ""Seat4"", ""type"": ""Button"" }
                    ],
                    ""bindings"": [
                        { ""name"": ""WS"", ""path"": ""1DAxis"", ""action"": ""Pitch"", ""isComposite"": true },
                        { ""name"": ""positive"", ""path"": ""<Keyboard>/w"", ""action"": ""Pitch"", ""isPartOfComposite"": true },
                        { ""name"": ""negative"", ""path"": ""<Keyboard>/s"", ""action"": ""Pitch"", ""isPartOfComposite"": true },
                        { ""name"": ""AD"", ""path"": ""1DAxis"", ""action"": ""Yaw"", ""isComposite"": true },
                        { ""name"": ""positive"", ""path"": ""<Keyboard>/d"", ""action"": ""Yaw"", ""isPartOfComposite"": true },
                        { ""name"": ""negative"", ""path"": ""<Keyboard>/a"", ""action"": ""Yaw"", ""isPartOfComposite"": true },
                        { ""name"": ""QE"", ""path"": ""1DAxis"", ""action"": ""Strafe"", ""isComposite"": true },
                        { ""name"": ""positive"", ""path"": ""<Keyboard>/e"", ""action"": ""Strafe"", ""isPartOfComposite"": true },
                        { ""name"": ""negative"", ""path"": ""<Keyboard>/q"", ""action"": ""Strafe"", ""isPartOfComposite"": true },
                        { ""name"": ""SpaceShift"", ""path"": ""1DAxis"", ""action"": ""Lift"", ""isComposite"": true },
                        { ""name"": ""positive"", ""path"": ""<Keyboard>/space"", ""action"": ""Lift"", ""isPartOfComposite"": true },
                        { ""name"": ""negative"", ""path"": ""<Keyboard>/leftShift"", ""action"": ""Lift"", ""isPartOfComposite"": true },
                        { ""name"": ""SpaceCtrl"", ""path"": ""1DAxis"", ""action"": ""Lift"", ""isComposite"": true },
                        { ""name"": ""positive"", ""path"": ""<Keyboard>/space"", ""action"": ""Lift"", ""isPartOfComposite"": true },
                        { ""name"": ""negative"", ""path"": ""<Keyboard>/leftCtrl"", ""action"": ""Lift"", ""isPartOfComposite"": true },
                        { ""path"": ""<Mouse>/delta"", ""action"": ""Look"" },
                        { ""path"": ""<Mouse>/leftButton"", ""action"": ""Fire"" },
                        { ""path"": ""<Mouse>/rightButton"", ""action"": ""Zoom"" },
                        { ""path"": ""<Keyboard>/x"", ""action"": ""Flare"" },
                        { ""path"": ""<Keyboard>/c"", ""action"": ""CameraToggle"" },
                        { ""path"": ""<Keyboard>/leftAlt"", ""action"": ""FreeLook"" },
                        { ""path"": ""<Keyboard>/rightAlt"", ""action"": ""FreeLook"" },
                        { ""path"": ""<Keyboard>/e"", ""action"": ""Enter"" },
                        { ""path"": ""<Keyboard>/f"", ""action"": ""Enter"" },
                        { ""path"": ""<Keyboard>/f"", ""action"": ""Exit"" },
                        { ""path"": ""<Keyboard>/1"", ""action"": ""Seat1"" },
                        { ""path"": ""<Keyboard>/2"", ""action"": ""Seat2"" },
                        { ""path"": ""<Keyboard>/3"", ""action"": ""Seat3"" },
                        { ""path"": ""<Keyboard>/4"", ""action"": ""Seat4"" }
                    ]
                },
                {
                    ""name"": ""AirDefense"",
                    ""actions"": [
                        { ""name"": ""AimLock"", ""type"": ""Button"" },
                        { ""name"": ""Fire"", ""type"": ""Button"" },
                        { ""name"": ""EnterExit"", ""type"": ""Button"" }
                    ],
                    ""bindings"": [
                        { ""path"": ""<Mouse>/rightButton"", ""action"": ""AimLock"" },
                        { ""path"": ""<Mouse>/leftButton"", ""action"": ""Fire"" },
                        { ""path"": ""<Keyboard>/f"", ""action"": ""EnterExit"" },
                        { ""path"": ""<Keyboard>/e"", ""action"": ""EnterExit"" }
                    ]
                },
                {
                    ""name"": ""AirStreak"",
                    ""actions"": [
                        { ""name"": ""ToggleMenu"", ""type"": ""Button"" },
                        { ""name"": ""CallUav"", ""type"": ""Button"" },
                        { ""name"": ""CallArtillery"", ""type"": ""Button"" },
                        { ""name"": ""CallAirdrop"", ""type"": ""Button"" },
                        { ""name"": ""Cancel"", ""type"": ""Button"" }
                    ],
                    ""bindings"": [
                        { ""path"": ""<Keyboard>/k"", ""action"": ""ToggleMenu"" },
                        { ""path"": ""<Keyboard>/1"", ""action"": ""CallUav"" },
                        { ""path"": ""<Keyboard>/2"", ""action"": ""CallArtillery"" },
                        { ""path"": ""<Keyboard>/3"", ""action"": ""CallAirdrop"" },
                        { ""path"": ""<Keyboard>/escape"", ""action"": ""Cancel"" }
                    ]
                }
            ]
        }";
    }
}
