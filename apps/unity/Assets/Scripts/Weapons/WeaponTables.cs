using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;
using UnityEngine;

namespace TenTides.Weapons
{
    public sealed class AmmoDef
    {
        public string Id;
        public string Name;
        public int Pack;
        public int Price;
    }

    public sealed class GunManifestModel
    {
        public string Id;
        public string File;
        public Vector3 BoundsMin;
        public Vector3 BoundsMax;
        public Dictionary<string, Vector3> Anchors = new Dictionary<string, Vector3>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Nạp bảng vũ khí, phụ kiện, ống ngắm, đạn từ Assets/Data/Tables/*.json
    /// (và manifest.json của mô hình súng) vào WeaponCatalog/WeaponDef của TenTides.Core.
    /// Tự phân tích JSON không cần package ngoài.
    /// </summary>
    public sealed class WeaponTables
    {
        public WeaponCatalog Catalog { get; } = new WeaponCatalog();
        public Dictionary<string, AmmoDef> Ammo { get; } = new Dictionary<string, AmmoDef>(StringComparer.Ordinal);
        public Dictionary<string, GunManifestModel> ManifestModels { get; } = new Dictionary<string, GunManifestModel>(StringComparer.Ordinal);

        public static string DefaultTablesDir => Path.Combine(Application.dataPath, "Data", "Tables");
        public static string DefaultManifestPath => Path.Combine(Application.dataPath, "Models", "Guns", "manifest.json");

        public static WeaponTables LoadDefault()
        {
            string dir = DefaultTablesDir;
            string weaponsJson = File.ReadAllText(Path.Combine(dir, "weapons.json"));
            string attachmentsJson = File.ReadAllText(Path.Combine(dir, "attachments.json"));
            string sightsJson = File.ReadAllText(Path.Combine(dir, "sights.json"));
            string ammoJson = File.ReadAllText(Path.Combine(dir, "ammo.json"));
            string manifestJson = File.Exists(DefaultManifestPath) ? File.ReadAllText(DefaultManifestPath) : null;
            return LoadFromJson(weaponsJson, attachmentsJson, sightsJson, ammoJson, manifestJson);
        }

        public static WeaponTables LoadFromJson(
            string weaponsJson,
            string attachmentsJson,
            string sightsJson,
            string ammoJson,
            string manifestJson = null)
        {
            var tables = new WeaponTables();

            if (!string.IsNullOrEmpty(weaponsJson))
            {
                var root = MiniJson.Parse(weaponsJson) as Dictionary<string, object>;
                if (root != null)
                {
                    ParseWeaponArray(root, "weapons", tables.Catalog.Weapons);
                    ParseWeaponArray(root, "streakWeapons", tables.Catalog.Weapons);
                }
            }

            if (!string.IsNullOrEmpty(attachmentsJson))
            {
                var root = MiniJson.Parse(attachmentsJson) as Dictionary<string, object>;
                if (root != null)
                {
                    foreach (var kv in root)
                    {
                        if (kv.Value is Dictionary<string, object> obj)
                        {
                            AttachmentDef att = ParseAttachment(kv.Key, obj);
                            tables.Catalog.Attachments[att.Id] = att;
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(sightsJson))
            {
                var root = MiniJson.Parse(sightsJson) as Dictionary<string, object>;
                if (root != null)
                {
                    foreach (var kv in root)
                    {
                        if (kv.Value is Dictionary<string, object> obj)
                        {
                            SightDef sight = ParseSight(kv.Key, obj);
                            tables.Catalog.Sights[sight.Id] = sight;
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(ammoJson))
            {
                var root = MiniJson.Parse(ammoJson) as Dictionary<string, object>;
                if (root != null)
                {
                    foreach (var kv in root)
                    {
                        if (kv.Value is Dictionary<string, object> obj)
                        {
                            tables.Ammo[kv.Key] = new AmmoDef
                            {
                                Id = kv.Key,
                                Name = GetString(obj, "name", kv.Key),
                                Pack = GetInt(obj, "pack"),
                                Price = GetInt(obj, "price"),
                            };
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(manifestJson))
            {
                ParseManifest(manifestJson, tables.ManifestModels);
            }

            return tables;
        }

        private static void ParseWeaponArray(
            Dictionary<string, object> root,
            string key,
            Dictionary<string, WeaponDef> dest)
        {
            if (!root.TryGetValue(key, out object arrObj) || !(arrObj is List<object> arr))
            {
                return;
            }

            for (int i = 0; i < arr.Count; i++)
            {
                if (arr[i] is Dictionary<string, object> obj)
                {
                    WeaponDef def = ParseWeapon(obj);
                    if (!string.IsNullOrEmpty(def.Id))
                    {
                        dest[def.Id] = def;
                    }
                }
            }
        }

        private static WeaponDef ParseWeapon(Dictionary<string, object> obj)
        {
            var def = new WeaponDef
            {
                Id = GetString(obj, "id"),
                Name = GetString(obj, "name"),
                Class = GetString(obj, "class"),
                Ammo = GetString(obj, "ammo"),
                Mag = GetInt(obj, "mag"),
                ExtMag = GetInt(obj, "extMag"),
                Rpm = GetDouble(obj, "rpm"),
                Damage = GetDouble(obj, "damage"),
                Pellets = GetInt(obj, "pellets", 1),
                Range = GetDouble(obj, "range"),
                HipSpread = GetDouble(obj, "hipSpread"),
                AdsSpread = GetDouble(obj, "adsSpread"),
                Recoil = GetDouble(obj, "recoil"),
                RecoilSide = GetDouble(obj, "recoilSide"),
                Auto = GetBool(obj, "auto"),
                Reload = GetDouble(obj, "reload"),
                Zoom = GetDouble(obj, "zoom", 1.0),
                Velocity = GetDouble(obj, "velocity"),
                Speed = GetDouble(obj, "speed", 1.0),
                Price = GetInt(obj, "price"),
                Headshot = GetDouble(obj, "headshot", 2.2),
                Rare = GetBool(obj, "rare"),
                Shell = GetDouble(obj, "shell"),
                Pump = GetBool(obj, "pump"),
                Ads = GetNullableDouble(obj, "ads"),
            };

            if (obj.TryGetValue("explosive", out object expObj) && expObj is Dictionary<string, object> exp)
            {
                def.Explosive = new ExplosiveSpec
                {
                    Radius = GetDouble(exp, "radius"),
                    Damage = GetDouble(exp, "damage"),
                    Armor = GetDouble(exp, "armor"),
                };
            }

            if (obj.TryGetValue("boost", out object boostObj) && boostObj is Dictionary<string, object> boost)
            {
                def.Boost = new Boost(GetDouble(boost, "vmax"), GetDouble(boost, "accel"));
            }

            return def;
        }

        private static AttachmentDef ParseAttachment(string fallbackId, Dictionary<string, object> obj)
        {
            return new AttachmentDef
            {
                Id = GetString(obj, "id", fallbackId),
                Name = GetString(obj, "name"),
                Slot = GetString(obj, "slot"),
                Price = GetInt(obj, "price"),
                RecoilV = GetNullableDouble(obj, "recoilV"),
                RecoilH = GetNullableDouble(obj, "recoilH"),
                Spread = GetNullableDouble(obj, "spread"),
                MagBonus = GetNullableDouble(obj, "magBonus"),
                Reload = GetNullableDouble(obj, "reload"),
                Suppressed = GetBool(obj, "suppressed"),
                Flashless = GetBool(obj, "flashless"),
                ProneRecoil = GetNullableDouble(obj, "proneRecoil"),
                DualMag = GetBool(obj, "dualMag"),
            };
        }

        private static SightDef ParseSight(string fallbackId, Dictionary<string, object> obj)
        {
            return new SightDef
            {
                Id = GetString(obj, "id", fallbackId),
                Name = GetString(obj, "name"),
                Zoom = GetDouble(obj, "zoom", 1.0),
                Scope = GetBool(obj, "scope"),
                Price = GetInt(obj, "price"),
                Reticle = GetString(obj, "reticle"),
            };
        }

        private static void ParseManifest(string json, Dictionary<string, GunManifestModel> dest)
        {
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null || !root.TryGetValue("models", out object modelsObj) || !(modelsObj is Dictionary<string, object> models))
            {
                return;
            }

            foreach (var kv in models)
            {
                if (!(kv.Value is Dictionary<string, object> mObj))
                {
                    continue;
                }

                var entry = new GunManifestModel
                {
                    Id = kv.Key,
                    File = GetString(mObj, "file"),
                };

                if (mObj.TryGetValue("bounds", out object boundsObj) && boundsObj is List<object> bounds && bounds.Count >= 2)
                {
                    entry.BoundsMin = ParseVec3(bounds[0] as List<object>);
                    entry.BoundsMax = ParseVec3(bounds[1] as List<object>);
                }

                if (mObj.TryGetValue("anchors", out object anchorsObj) && anchorsObj is Dictionary<string, object> anchors)
                {
                    foreach (var akv in anchors)
                    {
                        if (akv.Value is List<object> vec)
                        {
                            entry.Anchors[akv.Key] = ParseVec3(vec);
                        }
                    }
                }

                dest[kv.Key] = entry;
            }
        }

        private static Vector3 ParseVec3(List<object> arr)
        {
            if (arr == null || arr.Count < 3)
            {
                return Vector3.zero;
            }
            return new Vector3(
                Convert.ToSingle(arr[0], CultureInfo.InvariantCulture),
                Convert.ToSingle(arr[1], CultureInfo.InvariantCulture),
                Convert.ToSingle(arr[2], CultureInfo.InvariantCulture));
        }

        private static string GetString(Dictionary<string, object> obj, string key, string fallback = "")
        {
            return obj.TryGetValue(key, out object v) && v is string s ? s : fallback;
        }

        private static int GetInt(Dictionary<string, object> obj, string key, int fallback = 0)
        {
            return obj.TryGetValue(key, out object v) && v != null && !(v is bool)
                ? Convert.ToInt32(v, CultureInfo.InvariantCulture)
                : fallback;
        }

        private static double GetDouble(Dictionary<string, object> obj, string key, double fallback = 0.0)
        {
            return obj.TryGetValue(key, out object v) && v != null && !(v is bool)
                ? Convert.ToDouble(v, CultureInfo.InvariantCulture)
                : fallback;
        }

        private static double? GetNullableDouble(Dictionary<string, object> obj, string key)
        {
            return obj.TryGetValue(key, out object v) && v != null && !(v is bool)
                ? Convert.ToDouble(v, CultureInfo.InvariantCulture)
                : (double?)null;
        }

        private static bool GetBool(Dictionary<string, object> obj, string key, bool fallback = false)
        {
            return obj.TryGetValue(key, out object v) && v is bool b ? b : fallback;
        }

        /// <summary>Trình phân tích JSON gọn nhẹ (không phụ thuộc ngoài).</summary>
        private sealed class MiniJson
        {
            private readonly string _src;
            private int _pos;

            private MiniJson(string src)
            {
                _src = src ?? "";
            }

            public static object Parse(string json)
            {
                var p = new MiniJson(json);
                return p.ParseValue();
            }

            private void SkipWhitespace()
            {
                while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos]))
                {
                    _pos++;
                }
            }

            private object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _src.Length)
                {
                    return null;
                }

                char c = _src[_pos];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't' && Match("true")) return true;
                if (c == 'f' && Match("false")) return false;
                if (c == 'n' && Match("null")) return null;
                return ParseNumber();
            }

            private bool Match(string literal)
            {
                if (_pos + literal.Length > _src.Length)
                {
                    return false;
                }
                for (int i = 0; i < literal.Length; i++)
                {
                    if (_src[_pos + i] != literal[i])
                    {
                        return false;
                    }
                }
                _pos += literal.Length;
                return true;
            }

            private Dictionary<string, object> ParseObject()
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++; // '{'
                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _src.Length) break;
                    if (_src[_pos] == '}') { _pos++; break; }
                    if (_src[_pos] == ',') { _pos++; continue; }

                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos < _src.Length && _src[_pos] == ':') _pos++;
                    object val = ParseValue();
                    if (key != null)
                    {
                        dict[key] = val;
                    }
                }
                return dict;
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _pos++; // '['
                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _src.Length) break;
                    if (_src[_pos] == ']') { _pos++; break; }
                    if (_src[_pos] == ',') { _pos++; continue; }
                    list.Add(ParseValue());
                }
                return list;
            }

            private string ParseString()
            {
                if (_pos >= _src.Length || _src[_pos] != '"')
                {
                    return "";
                }
                _pos++;
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"') break;
                    if (c == '\\' && _pos < _src.Length)
                    {
                        char esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 <= _src.Length &&
                                    ushort.TryParse(_src.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                                {
                                    sb.Append((char)code);
                                    _pos += 4;
                                }
                                break;
                            default: sb.Append(esc); break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return sb.ToString();
            }

            private double ParseNumber()
            {
                int start = _pos;
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
                if (_pos == start)
                {
                    return 0.0;
                }
                string sub = _src.Substring(start, _pos - start);
                return double.TryParse(sub, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }
        }
    }
}
