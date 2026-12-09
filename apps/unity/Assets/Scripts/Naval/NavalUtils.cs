using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.MapGen;
using TenTides.Core.Naval;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.InputSystem;
using TenTides.Localization;

namespace TenTides.NavalView
{
    /// <summary>
    /// Hàm tiện ích chung cho hải chiến: quy đổi hệ toạ độ web ↔ Unity (Ux = -x, Yaw = -rotY),
    /// màu phe, nạp InputActionAsset riêng Naval.inputactions, và địa hình giải tích NavalMap.
    /// </summary>
    public static class NavalUtils
    {
        public const string InputAssetPath = "Assets/Scripts/Naval/Naval.inputactions";
        public static readonly double[] TelegraphSteps = { -1.0, -0.5, 0.0, 0.25, 0.5, 0.75, 1.0 };

        public static Vector3 WebToUnityPos(double x, double y, double z)
        {
            return new Vector3((float)-x, (float)y, (float)z);
        }

        public static Vector3 WebToUnityPos(V3 v)
        {
            return new Vector3((float)-v.X, (float)v.Y, (float)v.Z);
        }

        public static V3 UnityToWebPos(Vector3 p)
        {
            return new V3(-p.x, p.y, p.z);
        }

        public static Quaternion WebToUnityRot(double rotYRad)
        {
            return Quaternion.Euler(0f, (float)(-rotYRad * Mathf.Rad2Deg), 0f);
        }

        public static double WrapAngle(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        public static Color TeamColor(string team)
        {
            if (team == "blue") return new Color(0.184f, 0.420f, 1.0f, 1f); // #2f6bff
            if (team == "red") return new Color(0.878f, 0.200f, 0.169f, 1f);  // #e0332b
            return new Color(0.8f, 0.8f, 0.8f, 1f);
        }

        public static string TeamSideName(string team)
        {
            if (team == "blue") return Loc.Tr("Hạm đội Xanh");
            if (team == "red") return Loc.Tr("Hạm đội Đỏ");
            return string.IsNullOrEmpty(team) ? Loc.Tr("Trung lập") : team;
        }

        /// <summary>Tên bộ phận tàu ở ngôn ngữ hiện tại ("Phòng không 1" là chuỗi ghép trong Core nên dịch theo mẫu).</summary>
        public static string PartName(ShipPart part)
        {
            if (part == null) return "";
            string id = part.Id ?? "";
            if (id.Length > 2 && id.StartsWith("aa", StringComparison.Ordinal) && char.IsDigit(id[2])) return Loc.Tr("Phòng không {0}", id.Substring(2));
            return Loc.Tr(part.Name);
        }

        /// <summary>Tốc độ hải lý/giờ (cùng công thức NavalDeck.Knots, nhưng đơn vị theo ngôn ngữ).</summary>
        public static string Knots(double ms) => Loc.Tr("{0} hl/g", JsMath.Round(Math.Abs(ms) * 1.944));

        public static string WeaponDisplayName(string weaponId)
        {
            switch (weaponId)
            {
                case "bbGun": return Loc.Tr("Pháo chính");
                case "ddGun": return Loc.Tr("Pháo");
                case "aa": return Loc.Tr("Phòng không");
                case "torpedo": return Loc.Tr("Ngư lôi");
                case "gtorpedo": return Loc.Tr("Ngư lôi dẫn đường");
                case "missile": return Loc.Tr("Tên lửa");
                case "depth": return Loc.Tr("Bom chìm");
                case "decoy": return Loc.Tr("Mồi nhử");
                default: return weaponId ?? "";
            }
        }

        public static bool TryParseShipSeat(string vehicleField, out string shipId, out int station)
        {
            shipId = "";
            station = -1;
            if (string.IsNullOrEmpty(vehicleField) || !vehicleField.StartsWith("ship:", StringComparison.Ordinal))
            {
                return false;
            }

            string[] parts = vehicleField.Split(':');
            if (parts.Length < 3 || string.IsNullOrEmpty(parts[1]))
            {
                return false;
            }

            shipId = parts[1];
            station = int.TryParse(parts[2], out int st) ? st : 0;
            return true;
        }

        public static string NormalizeShipClass(string clsId)
        {
            switch (clsId)
            {
                case "battleship":
                case "destroyer":
                case "cruiser":
                case "carrier":
                case "submarine":
                    return clsId;
                default:
                    return "battleship";
            }
        }

        public static ShipState FindOwnShip(NavalState naval, string myTeam)
        {
            if (naval?.ships == null || string.IsNullOrEmpty(myTeam)) return null;
            if (naval.ships.TryGetValue(myTeam, out ShipState s) && s != null) return s;
            foreach (KeyValuePair<string, ShipState> kv in naval.ships)
            {
                if (kv.Value != null && kv.Value.team == myTeam) return kv.Value;
            }
            return null;
        }

        public static ShipState FindEnemyShip(NavalState naval, string myTeam)
        {
            if (naval?.ships == null) return null;
            foreach (KeyValuePair<string, ShipState> kv in naval.ships)
            {
                if (kv.Value != null && kv.Value.team != myTeam) return kv.Value;
            }
            return null;
        }

        public static ITerrain NavalTerrain { get; } = new AnalyticalNavalTerrain();

        private sealed class AnalyticalNavalTerrain : ITerrain
        {
            public double HeightAt(double x, double z) => NavalMap.Height(x, z);
        }
    }

    /// <summary>
    /// Bao bọc Naval.inputactions (không đụng TenTides.inputactions chung).
    /// Tải asset từ Editor nếu có, hoặc dựng từ JSON chuẩn khi chạy standalone/headless.
    /// </summary>
    public sealed class NavalInputWrapper : IDisposable
    {
        public readonly InputActionAsset Asset;
        public readonly bool OwnsAsset;
        public readonly InputActionMap NavalMap;

        public readonly InputAction StationInteract;
        public readonly InputAction ThrottleStepUp;
        public readonly InputAction ThrottleStepDown;
        public readonly InputAction StopEngine;
        public readonly InputAction Rudder;
        public readonly InputAction DiveToggle;
        public readonly InputAction DepthShallower;
        public readonly InputAction DepthDeeper;
        public readonly InputAction Fire;
        public readonly InputAction AltFire;
        public readonly InputAction Look;
        public readonly InputAction Ord1;
        public readonly InputAction Ord2;
        public readonly InputAction Ord3;
        public readonly InputAction Ord4;

        public NavalInputWrapper(InputActionAsset customAsset = null)
        {
            if (customAsset != null)
            {
                Asset = customAsset;
                OwnsAsset = false;
            }
            else
            {
#if UNITY_EDITOR
                var loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<InputActionAsset>(NavalUtils.InputAssetPath);
                if (loaded != null)
                {
                    Asset = UnityEngine.Object.Instantiate(loaded);
                    OwnsAsset = true;
                }
                else
#endif
                {
                    Asset = InputActionAsset.FromJson(FallbackJson);
                    OwnsAsset = true;
                }
            }

            NavalMap = Asset.FindActionMap("Naval", throwIfNotFound: true);
            StationInteract = NavalMap.FindAction("StationInteract", true);
            ThrottleStepUp = NavalMap.FindAction("ThrottleStepUp", true);
            ThrottleStepDown = NavalMap.FindAction("ThrottleStepDown", true);
            StopEngine = NavalMap.FindAction("StopEngine", true);
            Rudder = NavalMap.FindAction("Rudder", true);
            DiveToggle = NavalMap.FindAction("DiveToggle", true);
            DepthShallower = NavalMap.FindAction("DepthShallower", true);
            DepthDeeper = NavalMap.FindAction("DepthDeeper", true);
            Fire = NavalMap.FindAction("Fire", true);
            AltFire = NavalMap.FindAction("AltFire", true);
            Look = NavalMap.FindAction("Look", true);
            Ord1 = NavalMap.FindAction("Ord1", true);
            Ord2 = NavalMap.FindAction("Ord2", true);
            Ord3 = NavalMap.FindAction("Ord3", true);
            Ord4 = NavalMap.FindAction("Ord4", true);
        }

        public void Enable() => NavalMap?.Enable();
        public void Disable() => NavalMap?.Disable();

        public void Dispose()
        {
            if (OwnsAsset && Asset != null)
            {
                NavalMap?.Disable();
                if (Application.isPlaying) UnityEngine.Object.Destroy(Asset);
                else UnityEngine.Object.DestroyImmediate(Asset);
            }
        }

        private const string FallbackJson = @"{
            ""name"": ""TenTidesNaval"",
            ""maps"": [{
                ""name"": ""Naval"",
                ""actions"": [
                    { ""name"": ""StationInteract"", ""type"": ""Button"" },
                    { ""name"": ""ThrottleStepUp"", ""type"": ""Button"" },
                    { ""name"": ""ThrottleStepDown"", ""type"": ""Button"" },
                    { ""name"": ""StopEngine"", ""type"": ""Button"" },
                    { ""name"": ""Rudder"", ""type"": ""Value"", ""expectedControlType"": ""Axis"" },
                    { ""name"": ""DiveToggle"", ""type"": ""Button"" },
                    { ""name"": ""DepthShallower"", ""type"": ""Button"" },
                    { ""name"": ""DepthDeeper"", ""type"": ""Button"" },
                    { ""name"": ""Fire"", ""type"": ""Button"" },
                    { ""name"": ""AltFire"", ""type"": ""Button"" },
                    { ""name"": ""Look"", ""type"": ""Value"", ""expectedControlType"": ""Vector2"" },
                    { ""name"": ""Ord1"", ""type"": ""Button"" },
                    { ""name"": ""Ord2"", ""type"": ""Button"" },
                    { ""name"": ""Ord3"", ""type"": ""Button"" },
                    { ""name"": ""Ord4"", ""type"": ""Button"" }
                ],
                ""bindings"": [
                    { ""path"": ""<Keyboard>/f"", ""action"": ""StationInteract"" },
                    { ""path"": ""<Keyboard>/w"", ""action"": ""ThrottleStepUp"" },
                    { ""path"": ""<Keyboard>/upArrow"", ""action"": ""ThrottleStepUp"" },
                    { ""path"": ""<Keyboard>/s"", ""action"": ""ThrottleStepDown"" },
                    { ""path"": ""<Keyboard>/downArrow"", ""action"": ""ThrottleStepDown"" },
                    { ""path"": ""<Keyboard>/x"", ""action"": ""StopEngine"" },
                    { ""name"": ""AD"", ""path"": ""1DAxis"", ""action"": ""Rudder"", ""isComposite"": true },
                    { ""name"": ""negative"", ""path"": ""<Keyboard>/a"", ""action"": ""Rudder"", ""isPartOfComposite"": true },
                    { ""name"": ""positive"", ""path"": ""<Keyboard>/d"", ""action"": ""Rudder"", ""isPartOfComposite"": true },
                    { ""path"": ""<Keyboard>/c"", ""action"": ""DiveToggle"" },
                    { ""path"": ""<Keyboard>/q"", ""action"": ""DepthShallower"" },
                    { ""path"": ""<Keyboard>/e"", ""action"": ""DepthDeeper"" },
                    { ""path"": ""<Mouse>/leftButton"", ""action"": ""Fire"" },
                    { ""path"": ""<Mouse>/rightButton"", ""action"": ""AltFire"" },
                    { ""path"": ""<Mouse>/delta"", ""action"": ""Look"" },
                    { ""path"": ""<Keyboard>/1"", ""action"": ""Ord1"" },
                    { ""path"": ""<Keyboard>/2"", ""action"": ""Ord2"" },
                    { ""path"": ""<Keyboard>/3"", ""action"": ""Ord3"" },
                    { ""path"": ""<Keyboard>/4"", ""action"": ""Ord4"" }
                ]
            }]
        }";
    }
}
