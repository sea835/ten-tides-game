using System;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Lắng nghe NetClient.OnMapInfo để nạp bản đồ đúng với trạng thái phòng (mode, battleMode, warMap, worldSeed)
    /// trước khi LocalPlayerController spawn nhân vật.
    /// </summary>
    public class RoomMapLoader : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private NetClient netClient;

        [Header("Visual Materials (optional, keeps shaders in builds)")]
        [SerializeField] private Material terrainMaterial;
        [SerializeField] private Material waterMaterial;
        [SerializeField] private Material boxTemplateMaterial;
        [SerializeField] private Material flagPoleMaterial;
        [SerializeField] private Material flagBannerMaterial;
        [SerializeField] private GameObject treePrefab;

        private LoadedMap _currentMap;
        private string _loadedMapId;
        private uint _loadedSeed;

        public LoadedMap CurrentMap => _currentMap;

        private void Awake()
        {
            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }
        }

        private void OnEnable()
        {
            if (netClient == null)
            {
                netClient = FindFirstObjectByType<NetClient>();
            }

            if (netClient != null)
            {
                netClient.OnMapInfo += HandleMapInfo;
                if (netClient.HasMapInfo)
                {
                    HandleMapInfo(netClient.CurrentMapInfo);
                }
            }
        }

        private void OnDisable()
        {
            if (netClient != null)
            {
                netClient.OnMapInfo -= HandleMapInfo;
            }
        }

        private void OnDestroy()
        {
            UnloadCurrentMap();
        }

        public void UnloadCurrentMap()
        {
            _loadedMapId = null;
            _loadedSeed = 0;
            if (_currentMap != null)
            {
                _currentMap.Dispose();
                _currentMap = null;
            }
        }

        private void HandleMapInfo(NetClient.MapInfo info)
        {
            if (!MapCatalog.TryResolveFromState(info.Mode, info.BattleMode, info.WarMap, info.WorldSeed, out string mapId, out uint seed, out string reason))
            {
                UnloadCurrentMap();
                Debug.LogWarning($"[Map] {reason}");
                return;
            }

            if (_currentMap != null &&
                string.Equals(_loadedMapId, mapId, StringComparison.Ordinal) &&
                _loadedSeed == seed)
            {
                return;
            }

            UnloadCurrentMap();
            try
            {
                _currentMap = MapLoader.Load(mapId, seed, BuildVisualOptions());
                _loadedMapId = mapId;
                _loadedSeed = seed;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Map] Failed to load '{mapId}' (seed={seed}): {e.Message}");
            }
        }

        private MapVisualOptions BuildVisualOptions()
        {
            return new MapVisualOptions
            {
                TerrainMaterial = terrainMaterial,
                WaterMaterial = waterMaterial,
                BoxShader = boxTemplateMaterial != null ? boxTemplateMaterial.shader : null,
                FlagPoleMaterial = flagPoleMaterial,
                FlagBannerMaterial = flagBannerMaterial,
                TreePrefab = treePrefab,
            };
        }
    }
}
