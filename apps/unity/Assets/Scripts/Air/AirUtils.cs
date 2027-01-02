using System;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.AirView
{
    public sealed class FlatAirTerrain : ITerrain
    {
        public double HeightAt(double x, double z) => 0.0;
    }

    /// <summary>
    /// Hàm tiện ích dùng chung cho hệ trực thăng, phòng không AA và chi viện trên không.
    /// </summary>
    public static class AirUtils
    {
        private static readonly string[] TeamPalette =
        {
            "#e4572e", "#29335c", "#f3a712", "#669bbc", "#8a4fff", "#2a9d8f", "#d1495b", "#6a994e"
        };

        public static bool IsHeliKind(string kind) => kind == "heli";

        public static bool IsAaKind(string kind) => kind == "aa" || kind == "aa_nest";

        public static bool IsJetKind(string kind) => kind == "jet";

        public static bool IsAirVehicleKind(string kind) => IsHeliKind(kind) || IsAaKind(kind) || IsJetKind(kind);

        public static double WrapAngle(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        public static Vector3 WebToUnityLocal(double lx, double ly, double lz) => new Vector3((float)-lx, (float)ly, (float)lz);

        public static Quaternion WebHeliRotation(double rotYRad, double tiltRad, double rollRad)
        {
            // Unity: X dương là chúc mũi (+tilt), Y âm là quay trái (-rotY), Z âm là nghiêng phải (-roll).
            return Quaternion.Euler(
                (float)(tiltRad * Mathf.Rad2Deg),
                (float)(-rotYRad * Mathf.Rad2Deg),
                (float)(-rollRad * Mathf.Rad2Deg));
        }

        public static Color TeamColor(string team)
        {
            if (string.IsNullOrEmpty(team)) return new Color(0.604f, 0.604f, 0.541f, 1f);
            if (team == "blue") return new Color(0.184f, 0.420f, 1f, 1f);
            if (team == "red") return new Color(0.878f, 0.200f, 0.169f, 1f);

            uint h = 0;
            for (int i = 0; i < team.Length; i++)
            {
                h = unchecked(h * 31u + team[i]);
            }

            string hex = TeamPalette[h % (uint)TeamPalette.Length];
            return ColorUtility.TryParseHtmlString(hex, out Color parsed) ? parsed : Color.gray;
        }

        // Khoá ghế dựng sẵn 0..31 để tránh seatIndex.ToString() cấp phát chuỗi mỗi khung; giữ riêng vì AirView không tham chiếu VehiclesView và ngoài vùng sửa không có nơi dùng chung.
        private static readonly string[] SeatKeys =
        {
            "0", "1", "2", "3", "4", "5", "6", "7",
            "8", "9", "10", "11", "12", "13", "14", "15",
            "16", "17", "18", "19", "20", "21", "22", "23",
            "24", "25", "26", "27", "28", "29", "30", "31",
        };

        /// <summary>Mã người ngồi ghế seatIndex (ghế 0 là phi công/lái); trả rỗng nếu trống.</summary>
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

        public static string GetHeldWeaponId(PlayerState p)
        {
            KitState k = p?.kit;
            if (k == null) return "";
            switch (k.active)
            {
                case "primary1": return k.primary1 ?? "";
                case "primary2": return k.primary2 ?? "";
                case "pistol": return k.pistol ?? "";
                default: return "";
            }
        }

        public static string SideOf(IslandState s, string playerId)
        {
            if (s?.players != null && !string.IsNullOrEmpty(playerId) && s.players.TryGetValue(playerId, out PlayerState p) && p != null && !string.IsNullOrEmpty(p.team))
            {
                return p.team;
            }
            return playerId ?? "";
        }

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
                return new FlatAirTerrain();
            }

            try
            {
                return WarMaps.TerrainOf(mapId.Trim().ToLowerInvariant());
            }
            catch
            {
                return new FlatAirTerrain();
            }
        }
    }
}
