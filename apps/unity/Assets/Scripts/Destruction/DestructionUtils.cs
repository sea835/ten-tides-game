using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Destruction;
using TenTides.Core.MapGen;
using TenTides.Map;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.DestructionView
{
    public sealed class FlatTerrain : ITerrain
    {
        public double HeightAt(double x, double z) => 0.0;
    }

    /// <summary>
    /// Hàm tiện ích dùng chung cho hệ phá huỷ, mảnh vỡ, airdrop và killstreak.
    /// </summary>
    public static class DestructionUtils
    {
        private static readonly Dictionary<string, Color> DebrisColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "brick",     Hex("#9a4a36") },
            { "plaster",   Hex("#cfc6b6") },
            { "concrete",  Hex("#9c978e") },
            { "stone",     Hex("#8d877c") },
            { "wood",      Hex("#7a5a38") },
            { "sandbag",   Hex("#a8966b") },
            { "sign",      Hex("#b8261f") },
            { "fence",     Hex("#8a8a8a") },
            { "roof",      Hex("#8c4a3a") },
            { "metal",     Hex("#6d7378") },
            { "container", Hex("#3f6878") },
            { "hull",      Hex("#6e1f1a") },
            { "rust",      Hex("#6e4a32") },
        };

        public static readonly Color DefaultDirtColor = Hex("#4a3a2a");

        public static Color DebrisColorOf(string matKey)
        {
            if (!string.IsNullOrEmpty(matKey) && DebrisColors.TryGetValue(matKey, out Color c))
            {
                return c;
            }
            return Hex("#9c978e");
        }

        public static string QualityKey(GraphicsQuality q)
        {
            switch (q)
            {
                case GraphicsQuality.High: return "high";
                case GraphicsQuality.Low: return "low";
                default: return "medium";
            }
        }

        public static string SideOf(IslandState state, string playerId)
        {
            if (state?.players != null && !string.IsNullOrEmpty(playerId) && state.players.TryGetValue(playerId, out PlayerState p) && p != null && !string.IsNullOrEmpty(p.team))
            {
                return p.team;
            }
            return playerId ?? "";
        }

        public static int UavSecondsLeft(IslandState state, string playerId)
        {
            if (state?.traps == null) return 0;
            string side = SideOf(state, playerId);
            int best = 0;
            foreach (TrapState t in state.traps.Values)
            {
                if (t != null && t.defId == "uav" && t.team == side && t.hp > best)
                {
                    best = t.hp;
                }
            }
            return best;
        }

        public static string PointKindLabel(string kind)
        {
            switch (kind)
            {
                case "kill": return "Hạ gục";
                case "headshot": return "Hạ gục bằng phát vào đầu";
                case "capture": return "Chiếm cứ điểm";
                case "resupply": return "Tiếp tế đạn";
                case "repair": return "Sửa xe";
                case "revive": return "Hồi sinh đồng đội";
                case "vehicle": return "Phá huỷ xe địch";
                default: return kind ?? "";
            }
        }

        public static string StreakName(StreakKind kind)
        {
            switch (kind)
            {
                case StreakKind.Uav: return "UAV Trinh Sát";
                case StreakKind.Artillery: return "Mưa Pháo Kích";
                default: return "Hòm Tiếp Tế Siêu Cấp";
            }
        }

        public static string StreakDesc(StreakKind kind)
        {
            switch (kind)
            {
                case StreakKind.Uav: return "Cả đội thấy mọi kẻ địch trên bản đồ nhỏ trong 20 giây.";
                case StreakKind.Artillery: return "Chấm toạ độ: 5 loạt đạn pháo dội xuống quanh khói đỏ.";
                default: return "Thả dù giáp Juggernaut + Minigun hoặc tên lửa TOW dẫn đường.";
            }
        }

        public static ITerrain ResolveTerrain(LoadedMap loadedMap, string fallbackMapId = "frontier")
        {
            string mapId = loadedMap != null && !string.IsNullOrEmpty(loadedMap.MapId) ? loadedMap.MapId : fallbackMapId;
            if (string.Equals(mapId, "island", StringComparison.OrdinalIgnoreCase))
            {
                return new WarTerrain(IslandMap.SiteHeight);
            }
            if (string.IsNullOrEmpty(mapId) || string.Equals(mapId, "naval", StringComparison.OrdinalIgnoreCase))
            {
                return new FlatTerrain();
            }
            try
            {
                return WarMaps.TerrainOf(mapId.Trim().ToLowerInvariant());
            }
            catch
            {
                return new FlatTerrain();
            }
        }

        public static BoxIndex BuildBoxIndex(LoadedMap loadedMap)
        {
            if (loadedMap?.Placements != null)
            {
                MapLayout layout = MapScatter.BuildLayout(loadedMap.Placements);
                return Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));
            }
            return Boxes.BuildIndex(Array.Empty<BattleBox>());
        }

        public static Material CreateUrpMaterial(Color color, float smoothness, float metallic, bool transparent = false, bool doubleSided = false)
        {
            Shader shader = transparent
                ? (Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
                : (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            var mat = new Material(shader)
            {
                enableInstancing = true,
            };
            mat.SetColor("_BaseColor", color);
            if (!transparent)
            {
                mat.SetFloat("_Smoothness", smoothness);
                mat.SetFloat("_Metallic", metallic);
            }
            if (doubleSided)
            {
                mat.SetFloat("_Cull", 0f);
            }
            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            return mat;
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.gray;
        }
    }
}
