using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Weapons
{
    [Serializable]
    public struct PrefabAssetEntry
    {
        public string id;
        public GameObject prefab;
    }

    [Serializable]
    public struct MaterialAssetEntry
    {
        public string id;
        public Material material;
    }

    /// <summary>
    /// Kho tài nguyên vũ khí (TextAsset JSON + Prefab GLB súng/ống ngắm/tay + vật liệu PBR gear:*) dùng được cả trong Editor và bản build.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponDatabase", menuName = "TenTides/Weapon Database")]
    public sealed class WeaponDatabase : ScriptableObject
    {
        [Header("Data Tables (Assets/Data/Tables + manifest)")]
        public TextAsset weaponsJson;
        public TextAsset attachmentsJson;
        public TextAsset sightsJson;
        public TextAsset ammoJson;
        public TextAsset manifestJson;

        [Header("Models / Prefabs")]
        public GameObject soldierArmsPrefab;
        public List<PrefabAssetEntry> gunPrefabs = new List<PrefabAssetEntry>();
        public List<PrefabAssetEntry> sightPrefabs = new List<PrefabAssetEntry>();
        public List<PrefabAssetEntry> muzzlePrefabs = new List<PrefabAssetEntry>();

        [Header("PBR Gear Materials (Assets/Materials/Guns)")]
        public List<MaterialAssetEntry> gearMaterials = new List<MaterialAssetEntry>();

        [Header("FX Materials")]
        public Material muzzleFlashMaterial;
        public Material tracerMaterial;
        public Material bulletHoleMaterial;
        public Material bloodMaterial;
        public Material casingMaterial;
        public Material reticleMaterial;
        public Material proceduralGunMaterial;

        private WeaponTables _tables;
        private Dictionary<string, GameObject> _gunMap;
        private Dictionary<string, GameObject> _sightMap;
        private Dictionary<string, GameObject> _muzzleMap;
        private Dictionary<string, Material> _gearMap;

        public WeaponTables Tables
        {
            get
            {
                if (_tables == null)
                {
                    if (weaponsJson != null && attachmentsJson != null && sightsJson != null && ammoJson != null)
                    {
                        _tables = WeaponTables.LoadFromJson(
                            weaponsJson.text,
                            attachmentsJson.text,
                            sightsJson.text,
                            ammoJson.text,
                            manifestJson != null ? manifestJson.text : null);
                    }
                    else
                    {
                        _tables = WeaponTables.LoadDefault();
                    }
                }
                return _tables;
            }
        }

        public GameObject GetGunPrefab(string weaponId)
        {
            EnsureMaps();
            return !string.IsNullOrEmpty(weaponId) && _gunMap.TryGetValue(weaponId, out GameObject go) ? go : null;
        }

        public GameObject GetSightPrefab(string sightId)
        {
            EnsureMaps();
            return !string.IsNullOrEmpty(sightId) && _sightMap.TryGetValue(sightId, out GameObject go) ? go : null;
        }

        public GameObject GetMuzzlePrefab(string attId)
        {
            EnsureMaps();
            return !string.IsNullOrEmpty(attId) && _muzzleMap.TryGetValue(attId, out GameObject go) ? go : null;
        }

        public Material GetGearMaterial(string gearKey)
        {
            EnsureMaps();
            if (string.IsNullOrEmpty(gearKey)) return null;
            string key = gearKey.StartsWith("gear:", StringComparison.OrdinalIgnoreCase)
                ? gearKey.Substring(5).Trim().ToLowerInvariant()
                : gearKey.Trim().ToLowerInvariant();
            if (key == "polymer") key = "poly";
            return _gearMap.TryGetValue(key, out Material mat) ? mat : null;
        }

        private void EnsureMaps()
        {
            if (_gunMap != null && _gearMap != null)
            {
                return;
            }

            _gunMap = BuildMap(gunPrefabs);
            _sightMap = BuildMap(sightPrefabs);
            _muzzleMap = BuildMap(muzzlePrefabs);
            _gearMap = BuildMaterialMap(gearMaterials);
        }

        private static Dictionary<string, Material> BuildMaterialMap(List<MaterialAssetEntry> entries)
        {
            var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            if (entries == null) return map;
            for (int i = 0; i < entries.Count; i++)
            {
                if (!string.IsNullOrEmpty(entries[i].id) && entries[i].material != null)
                {
                    map[entries[i].id.Trim().ToLowerInvariant()] = entries[i].material;
                }
            }
            return map;
        }

        private static Dictionary<string, GameObject> BuildMap(List<PrefabAssetEntry> entries)
        {
            var map = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            if (entries == null)
            {
                return map;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (!string.IsNullOrEmpty(entries[i].id) && entries[i].prefab != null)
                {
                    map[entries[i].id] = entries[i].prefab;
                }
            }
            return map;
        }
    }
}
