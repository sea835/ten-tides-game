using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Danh mục 7 bản đồ chiến trường đã xuất và logic ánh xạ trạng thái phòng Colyseus sang mapId
    /// khớp với client web (apps/client/src/game/world.ts + packages/content/src/warMaps.ts).
    /// </summary>
    public static class MapCatalog
    {
        public static readonly string[] SupportedWarMaps =
        {
            "frontier",
            "dienbien",
            "normandy",
            "verdun",
            "stalingrad",
            "alamein",
            "phadin",
        };

        private static readonly HashSet<string> SupportedSet =
            new HashSet<string>(SupportedWarMaps, StringComparer.OrdinalIgnoreCase);

        public static bool IsSupportedWarMap(string mapId)
        {
            return !string.IsNullOrWhiteSpace(mapId) && SupportedSet.Contains(mapId.Trim());
        }

        public static string NormalizeWarMapId(string mapId)
        {
            return IsSupportedWarMap(mapId) ? mapId.Trim().ToLowerInvariant() : "frontier";
        }

        /// <summary>
        /// Trả về thư mục chứa height.r16, meta.json, placements.json (ưu tiên StreamingAssets để chạy được trong bản build).
        /// </summary>
        public static string GetMapDirectory(string mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId))
            {
                return "";
            }

            string folderName = $"{mapId.Trim().ToLowerInvariant()}_1";
            return Path.Combine(Application.streamingAssetsPath, "Maps", folderName);
        }

        /// <summary>
        /// Quy đổi trạng thái phòng (mode, battleMode, warMap, worldSeed) sang bản đồ được hỗ trợ.
        /// Nếu phòng đang ở solo/squad/naval/story (chưa xuất dữ liệu địa hình), trả về false kèm lý do rõ ràng.
        /// </summary>
        public static bool TryResolveFromState(
            string mode,
            string battleMode,
            string warMap,
            uint worldSeed,
            out string mapId,
            out uint seed,
            out string unsupportedReason)
        {
            seed = worldSeed == 0 ? 1u : worldSeed;

            if (!string.Equals(mode, "battle", StringComparison.Ordinal))
            {
                mapId = null;
                unsupportedReason = $"Unsupported room mode '{mode}' (seed={seed}); only Battleground 'war' maps are exported.";
                return false;
            }

            if (string.Equals(battleMode, "war", StringComparison.Ordinal))
            {
                string candidate = string.IsNullOrWhiteSpace(warMap) ? "frontier" : warMap.Trim().ToLowerInvariant();
                if (!IsSupportedWarMap(candidate))
                {
                    mapId = null;
                    unsupportedReason = $"Unsupported warMap '{warMap}' (seed={seed}). Supported: {string.Join(", ", SupportedWarMaps)}.";
                    return false;
                }

                mapId = candidate;
                unsupportedReason = null;
                return true;
            }

            mapId = null;
            string effectiveBattleMode = string.IsNullOrWhiteSpace(battleMode) ? "solo" : battleMode;
            unsupportedReason =
                $"Unsupported battleMode '{effectiveBattleMode}' (warMap='{warMap}', seed={seed}): " +
                "web client uses battleMap/navalMap here, while only the 7 'war' maps are exported.";
            return false;
        }
    }
}
