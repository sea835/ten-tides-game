using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Character
{
    [Serializable]
    public struct WeaponPrefabEntry
    {
        public string id;
        public GameObject prefab;
    }

    /// <summary>
    /// Thông số hình học của súng (khớp apps/client/src/game/GunModel.tsx):
    /// gốc ở tay cầm phải, nòng theo +Z, trên là +Y, bên trái nhân vật là +X (toạ độ web).
    /// </summary>
    public readonly struct WeaponSpec
    {
        public readonly float SightHeight;
        public readonly float StockLength;
        public readonly Vector3 Support;
        public readonly bool IsPistol;
        public readonly bool IsShoulder;

        public WeaponSpec(float sightHeight, float stockLength, Vector3 support, bool isPistol = false, bool isShoulder = false)
        {
            SightHeight = sightHeight;
            StockLength = stockLength;
            Support = support;
            IsPistol = isPistol;
            IsShoulder = isShoulder;
        }
    }

    public static class WeaponMetrics
    {
        private static readonly WeaponSpec DefaultSpec = new WeaponSpec(0.172f, 0.34f, new Vector3(0f, 0.06f, 0.3f));

        private static readonly Dictionary<string, WeaponSpec> Specs = new Dictionary<string, WeaponSpec>(StringComparer.Ordinal)
        {
            ["p92"] = new WeaponSpec(0.094f, 0f, new Vector3(0.024f, -0.012f, 0.005f), isPistol: true),
            ["deagle"] = new WeaponSpec(0.108f, 0f, new Vector3(0.026f, -0.014f, 0.005f), isPistol: true),
            ["ump45"] = new WeaponSpec(0.165f, 0.31f, new Vector3(0f, 0.03f, 0.22f)),
            ["vector"] = new WeaponSpec(0.16f, 0.29f, new Vector3(0f, 0.025f, 0.21f)),
            ["m416"] = new WeaponSpec(0.172f, 0.34f, new Vector3(0f, 0.06f, 0.3f)),
            ["akm"] = new WeaponSpec(0.145f, 0.41f, new Vector3(0f, 0.055f, 0.29f)),
            ["scar"] = new WeaponSpec(0.178f, 0.34f, new Vector3(0f, 0.06f, 0.26f)),
            ["m249"] = new WeaponSpec(0.17f, 0.44f, new Vector3(0f, 0.06f, 0.3f)),
            ["s686"] = new WeaponSpec(0.117f, 0.37f, new Vector3(0f, 0.05f, 0.22f)),
            ["s1897"] = new WeaponSpec(0.124f, 0.4f, new Vector3(0f, 0.05f, 0.3f)),
            ["dp28"] = new WeaponSpec(0.19f, 0.42f, new Vector3(0f, 0.055f, 0.27f)),
            ["sks"] = new WeaponSpec(0.13f, 0.42f, new Vector3(0f, 0.05f, 0.2f)),
            ["kar98k"] = new WeaponSpec(0.13f, 0.45f, new Vector3(0f, 0.05f, 0.25f)),
            ["rpg7"] = new WeaponSpec(0.165f, 0.34f, new Vector3(0f, 0.03f, 0.2f), isShoulder: true),
            ["minigun"] = new WeaponSpec(0.2f, 0.2f, new Vector3(0f, 0.17f, 0.12f)),
            ["tow"] = new WeaponSpec(0.2f, 0.36f, new Vector3(0f, 0.03f, 0.24f), isShoulder: true),
            ["igla"] = new WeaponSpec(0.17f, 0.62f, new Vector3(0f, 0.03f, 0.26f), isShoulder: true),
            ["awm"] = new WeaponSpec(0.16f, 0.46f, new Vector3(0f, 0.04f, 0.25f)),
        };

        public static WeaponSpec GetSpec(string weaponId)
        {
            if (!string.IsNullOrEmpty(weaponId) && Specs.TryGetValue(weaponId, out WeaponSpec spec))
            {
                return spec;
            }
            return DefaultSpec;
        }

        public static float OpticHeight(string sight)
        {
            switch (sight)
            {
                case "reddot": return 0.024f;
                case "holo": return 0.028f;
                case "x2": return 0.032f;
                case "x4": return 0.036f;
                case "x8": return 0.04f;
                case "x15": return 0.044f;
                case "x20": return 0.048f;
                default: return 0.012f;
            }
        }

        public static float AimLineHeight(in WeaponSpec spec, string sight)
        {
            if (string.IsNullOrEmpty(sight))
            {
                return spec.SightHeight;
            }
            return (spec.SightHeight - 0.012f) + OpticHeight(sight);
        }

        public static Vector3 SupportOffset(in WeaponSpec spec, string atts)
        {
            Vector3 p = spec.Support;
            if (string.IsNullOrEmpty(atts))
            {
                return p;
            }

            if (ContainsToken(atts, "vgrip"))
            {
                p.y -= 0.075f;
            }
            else if (ContainsToken(atts, "agrip"))
            {
                p.y -= 0.035f;
                p.z -= 0.02f;
            }
            else if (ContainsToken(atts, "halfgrip"))
            {
                p.y -= 0.03f;
            }
            return p;
        }

        public static string ResolveFallbackPrefabId(string weaponId)
        {
            switch (weaponId)
            {
                case "p92":
                    return "deagle";
                case "akm":
                case "m249":
                case "dp28":
                case "rpg7":
                case "tow":
                case "igla":
                    return "m416";
                case "s686":
                case "s1897":
                    return "sks";
                case "kar98k":
                    return "awm";
                default:
                    return weaponId;
            }
        }

        private static bool ContainsToken(string csv, string token)
        {
            int idx = csv.IndexOf(token, StringComparison.Ordinal);
            while (idx >= 0)
            {
                bool leftOk = idx == 0 || csv[idx - 1] == ',';
                int end = idx + token.Length;
                bool rightOk = end == csv.Length || csv[end] == ',';
                if (leftOk && rightOk)
                {
                    return true;
                }
                idx = csv.IndexOf(token, idx + 1, StringComparison.Ordinal);
            }
            return false;
        }
    }
}
