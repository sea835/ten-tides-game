using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Danh mục các bản đồ đã xuất (7 war map + island + naval) và logic ánh xạ trạng thái phòng Colyseus sang mapId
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

        public static readonly string[] SupportedMaps =
        {
            "frontier",
            "dienbien",
            "normandy",
            "verdun",
            "stalingrad",
            "alamein",
            "phadin",
            "island",
            "naval",
        };

        private static readonly HashSet<string> SupportedWarSet =
            new HashSet<string>(SupportedWarMaps, StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> SupportedSet =
            new HashSet<string>(SupportedMaps, StringComparer.OrdinalIgnoreCase);

        public static bool IsSupportedWarMap(string mapId)
        {
            return !string.IsNullOrWhiteSpace(mapId) && SupportedWarSet.Contains(mapId.Trim());
        }

        public static bool IsSupportedMap(string mapId)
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
        /// Trả về island cho solo/squad, naval cho naval, warMap cho war; story (chưa xuất) trả false kèm cảnh báo rõ.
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
                unsupportedReason = $"Unsupported room mode '{mode}' (seed={seed}): story mode terrain is not exported yet; only 'battle' mode maps (war, solo, squad, naval) are supported.";
                return false;
            }

            string effectiveBattleMode = string.IsNullOrWhiteSpace(battleMode)
                ? "solo"
                : battleMode.Trim().ToLowerInvariant();

            if (string.Equals(effectiveBattleMode, "war", StringComparison.Ordinal))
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

            if (string.Equals(effectiveBattleMode, "solo", StringComparison.Ordinal) ||
                string.Equals(effectiveBattleMode, "squad", StringComparison.Ordinal))
            {
                mapId = "island";
                unsupportedReason = null;
                return true;
            }

            if (string.Equals(effectiveBattleMode, "naval", StringComparison.Ordinal))
            {
                mapId = "naval";
                unsupportedReason = null;
                return true;
            }

            mapId = null;
            unsupportedReason =
                $"Unsupported battleMode '{effectiveBattleMode}' (warMap='{warMap}', seed={seed}). " +
                "Supported battleModes: war, solo, squad, naval.";
            return false;
        }
    }
}
