using System;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.Net.Schema;
using UnityEngine;
using TenTides.Localization;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Mặt đất phẳng mặc định (y = 0) khi chưa có LoadedMap.
    /// </summary>
    public sealed class FlatTerrain : ITerrain
    {
        public double HeightAt(double x, double z) => 0.0;
    }

    /// <summary>
    /// Hàm tiện ích dùng chung cho hệ xe mặt đất, thuyền và ụ súng: đổi hệ toạ độ, màu đội, tên ghế, VehicleMap.
    /// </summary>
    public static class VehicleUtils
    {
        private static readonly string[] TeamPalette =
        {
            "#e4572e", "#29335c", "#f3a712", "#669bbc", "#8a4fff", "#2a9d8f", "#d1495b", "#6a994e"
        };

        public static Vector3 WebToUnityLocal(double lx, double ly, double lz)
        {
            return new Vector3((float)-lx, (float)ly, (float)lz);
        }

        public static bool IsEmplacement(string kind)
        {
            return kind == "hmg_nest" || kind == "mortar";
        }

        public static bool IsBoat(string kind)
        {
            return kind == "boat" || kind == "rhib";
        }

        public static bool IsSupportedKind(string kind)
        {
            return kind != "heli" && kind != "jet";
        }

        public static string NormalizeKind(string kind)
        {
            switch (kind)
            {
                case "jeep":
                case "boat":
                case "rhib":
                case "hmg_nest":
                case "mortar":
                case "tank":
                    return kind;
                default:
                    return "tank";
            }
        }

        public static Color TeamColor(string team)
        {
            if (string.IsNullOrEmpty(team))
            {
                return new Color(0.604f, 0.604f, 0.541f, 1f); // #9a9a8a
            }
            if (team == "blue")
            {
                return new Color(0.184f, 0.420f, 1f, 1f); // #2f6bff
            }
            if (team == "red")
            {
                return new Color(0.878f, 0.200f, 0.169f, 1f); // #e0332b
            }

            uint h = 0;
            for (int i = 0; i < team.Length; i++)
            {
                h = unchecked(h * 31u + team[i]);
            }

            string hex = TeamPalette[h % (uint)TeamPalette.Length];
            return ColorUtility.TryParseHtmlString(hex, out Color parsed) ? parsed : Color.gray;
        }

        public static string DisplayName(string kind)
        {
            switch (NormalizeKind(kind))
            {
                case "jeep": return Loc.Tr("Xe trinh sát");
                case "boat": return Loc.Tr("Thuyền tuần tra");
                case "rhib": return Loc.Tr("Xuồng cao tốc");
                case "hmg_nest": return Loc.Tr("Ổ đại liên");
                case "mortar": return Loc.Tr("Cối 82mm");
                default: return Loc.Tr("Xe tăng");
            }
        }

        public static string[] SeatNames(string kind)
        {
            switch (NormalizeKind(kind))
            {
                case "jeep": return new[] { Loc.Tr("Lái xe"), Loc.Tr("Phụ xe"), Loc.Tr("Xạ thủ"), Loc.Tr("Ghế sau") };
                case "boat": return new[] { Loc.Tr("Lái thuyền"), Loc.Tr("Xạ thủ mũi"), Loc.Tr("Mạn phải"), Loc.Tr("Mạn trái"), Loc.Tr("Khoang sau") };
                case "rhib": return new[] { Loc.Tr("Lái xuồng"), Loc.Tr("Xạ thủ mũi"), Loc.Tr("Mạn phải"), Loc.Tr("Mạn trái") };
                case "hmg_nest": return new[] { Loc.Tr("Xạ thủ đại liên") };
                case "mortar": return new[] { Loc.Tr("Pháo thủ cối") };
                default: return new[] { Loc.Tr("Chỉ huy & Pháo thủ") };
            }
        }

        public static string EnterPrompt(string kind, int seatIndex)
        {
            switch (NormalizeKind(kind))
            {
                case "hmg_nest": return Loc.Tr("Vào ổ đại liên");
                case "mortar": return Loc.Tr("Vào vị trí cối 82mm");
                case "tank": return Loc.Tr("Lên xe tăng");
                default:
                    string[] names = SeatNames(kind);
                    string seatName = seatIndex >= 0 && seatIndex < names.Length ? names[seatIndex] : "";
                    return string.IsNullOrEmpty(seatName) ? DisplayName(kind) : Loc.Tr("Lên {0} · {1}", DisplayName(kind).ToLowerInvariant(), seatName);
            }
        }

        // Khoá ghế dựng sẵn 0..31 để tránh seatIndex.ToString() cấp phát chuỗi mỗi khung; giữ riêng vì AirView không tham chiếu VehiclesView và VehicleWorld.SeatKeys là private (0..15, thiếu kiểm âm).
        private static readonly string[] SeatKeys =
        {
            "0", "1", "2", "3", "4", "5", "6", "7",
            "8", "9", "10", "11", "12", "13", "14", "15",
            "16", "17", "18", "19", "20", "21", "22", "23",
            "24", "25", "26", "27", "28", "29", "30", "31",
        };

        /// <summary>Mã người ngồi ghế seatIndex (ghế 0 là lái xe); trả rỗng nếu trống.</summary>
        public static string GetOccupant(VehicleState v, int seatIndex)
        {
            if (v == null) return "";
            if (seatIndex == 0) return v.driver ?? "";
            if (v.seats == null) return "";
            string key = (uint)seatIndex < (uint)SeatKeys.Length ? SeatKeys[seatIndex] : seatIndex.ToString();
            return v.seats.TryGetValue(key, out string id) ? id ?? "" : "";
        }

        public static int FindPlayerSeat(VehicleState v, string playerId)
        {
            if (v == null || string.IsNullOrEmpty(playerId)) return -1;
            if (v.driver == playerId) return 0;
            if (v.seats != null)
            {
                foreach (var kv in v.seats)
                {
                    if (kv.Value == playerId && int.TryParse(kv.Key, out int idx))
                    {
                        return idx;
                    }
                }
            }
            return -1;
        }

        /// <summary>
        /// Tạo VehicleMap với ITerrain giải tích từ WarMaps.TerrainOf / IslandWorld và BoxIndex từ LoadedMap.
        /// </summary>
        public static VehicleMap BuildVehicleMap(LoadedMap loadedMap, string fallbackMapId = "frontier")
        {
            string mapId = loadedMap != null && !string.IsNullOrEmpty(loadedMap.MapId)
                ? loadedMap.MapId
                : fallbackMapId;

            ITerrain terrain = ResolveTerrain(mapId);
            BoxIndex index;
            if (loadedMap?.Placements != null)
            {
                MapLayout layout = MapScatter.BuildLayout(loadedMap.Placements);
                index = Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));
            }
            else
            {
                index = Boxes.BuildIndex(Array.Empty<BattleBox>());
            }

            double half = loadedMap?.Meta != null && loadedMap.Meta.half > 0f ? loadedMap.Meta.half : 240.0;
            return new VehicleMap(terrain, index, half);
        }

        public static ITerrain ResolveTerrain(string mapId)
        {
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
    }
}
