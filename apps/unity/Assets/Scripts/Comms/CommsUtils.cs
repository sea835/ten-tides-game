using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Comms;
using TenTides.Core.MapGen;
using TenTides.Core.Weapons;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Weapons;
using UnityEngine;
using TenTides.Localization;

namespace TenTides.CommsView
{
    /// <summary>
    /// Tiện ích chuyển đổi toạ độ Unity/Web, dựng CommsState / ReplayPlayer từ IslandState,
    /// và tra tên vũ khí / vật phẩm dưới đất khớp với bản web.
    /// </summary>
    public static class CommsUtils
    {
        private static readonly Dictionary<string, string> SpecialWeapons = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["zone"] = "vùng độc",
            ["mine"] = "mìn",
            ["frag"] = "lựu đạn",
            ["knife"] = "dao", // Loc.Tr ở WeaponLabel
            ["tank"] = "pháo xe tăng",
            ["fueltank"] = "bồn nhiên liệu",
            ["jetbomb"] = "bom máy bay",
            ["jetmissile"] = "tên lửa máy bay",
            ["jetcannon"] = "pháo máy bay",
            ["collapse"] = "nhà sập",
            ["artillery"] = "mưa pháo",
        };

        private static readonly Dictionary<string, string> StaticItemLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["jugg"] = "Giáp Juggernaut",
            ["frag"] = "Lựu đạn",
            ["smoke"] = "Bom khói",
            ["flash"] = "Bom choáng",
            ["mine"] = "Mìn",
            ["bandage"] = "Băng gạc",
            ["medkit"] = "Hộp cứu thương",
        };

        private static readonly string[] ArmorNames = { "Áo giáp cấp 1", "Áo giáp cấp 2", "Áo giáp cấp 3" };
        private static readonly string[] HelmetNames = { "Mũ cấp 1", "Mũ cấp 2", "Mũ cấp 3" };

        private static WeaponTables s_cachedTables;

        public static WeaponTables DefaultTables
        {
            get
            {
                if (s_cachedTables == null)
                {
                    try
                    {
                        s_cachedTables = WeaponTables.LoadDefault();
                    }
                    catch
                    {
                        s_cachedTables = new WeaponTables();
                    }
                }
                return s_cachedTables;
            }
        }

        public static V3 UnityToWebV3(Vector3 u) => new V3(-u.x, u.y, u.z);

        public static Vector3 WebToUnityV3(in V3 w) => new Vector3((float)-w.X, (float)w.Y, (float)w.Z);

        public static V3 UnityDirToWebV3(Vector3 dir) => new V3(-dir.x, dir.y, dir.z);

        public static float UnityYawDegFromWebRotY(double rotYRad) => (float)(-rotYRad * Mathf.Rad2Deg);

        /// <summary>Đưa góc nhìn Unity (độ) sang (yaw, pitch) radian dùng bởi Core Spectate.FreeCamStep.</summary>
        public static void UnityLookToWebSpectateAngles(float unityYawDeg, float unityPitchDeg, out double yawRad, out double pitchRad)
        {
            yawRad = Math.PI - unityYawDeg * Mathf.Deg2Rad;
            pitchRad = unityPitchDeg * Mathf.Deg2Rad;
        }

        public static bool IsFightingPhase(string phase) => phase == "prep" || phase == "battle";

        public static string ResolveLocalId(NetClient netClient, IslandState state, string overrideId = null)
        {
            if (!string.IsNullOrEmpty(overrideId)) return overrideId;
            if (netClient != null && !string.IsNullOrEmpty(netClient.MyPlayerId)) return netClient.MyPlayerId;
            string session = netClient?.Room?.SessionId;
            if (state?.players != null && !string.IsNullOrEmpty(session))
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    if (kv.Value != null && kv.Value.sessionId == session) return kv.Key;
                }
            }
            return "";
        }

        /// <summary>Hàm độ cao đất tại toạ độ Web (x, z) từ LoadedMap hoặc Terrain giải tích.</summary>
        public static Func<double, double, double> BuildHeightLookup(RoomMapLoader mapLoader)
        {
            LoadedMap map = mapLoader != null ? mapLoader.CurrentMap : null;
            if (map == null) return (_, _) => 0.0;

            Terrain terrain = map.Terrain;
            if (terrain != null)
            {
                return (wx, wz) =>
                {
                    Vector3 up = new Vector3((float)-wx, 0f, (float)wz);
                    return terrain.SampleHeight(up) + terrain.transform.position.y;
                };
            }

            if (!string.IsNullOrEmpty(map.MapId))
            {
                try
                {
                    ITerrain analytic = WarMaps.TerrainOf(map.MapId);
                    if (analytic != null) return analytic.HeightAt;
                }
                catch
                {
                    // Bản đồ solo/naval không thuộc WarMaps.
                }
            }

            return (_, _) => 0.0;
        }

        public static double ResolveMapHalf(RoomMapLoader mapLoader)
        {
            LoadedMap map = mapLoader != null ? mapLoader.CurrentMap : null;
            if (map != null && map.Meta != null && map.Meta.half > 0f)
            {
                return map.Meta.half;
            }
            return CommsRules.MapHalf;
        }

        public static CommsState BuildCommsState(IslandState state, CommsState dest = null)
        {
            var s = dest ?? new CommsState();
            s.Players.Clear();
            s.Vehicles.Clear();
            s.GroundItems.Clear();
            s.Flags.Clear();

            if (state == null)
            {
                s.Phase = "lobby";
                s.BattleMode = "solo";
                return s;
            }

            s.Phase = state.phase ?? "lobby";
            s.BattleMode = state.battleMode ?? "solo";

            if (state.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    PlayerState p = kv.Value;
                    if (p == null) continue;
                    s.Players.Add(new CommsPlayer
                    {
                        Id = kv.Key,
                        Name = p.name ?? "",
                        Team = p.team ?? "",
                        Role = p.role ?? "",
                        Vehicle = p.vehicle ?? "",
                        Bot = p.bot,
                        Alive = p.alive,
                        Prone = p.prone,
                        Crouch = p.crouching,
                        X = p.x,
                        Y = p.y,
                        Z = p.z,
                    });
                }
            }

            if (state.vehicles != null)
            {
                foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
                {
                    VehicleState v = kv.Value;
                    if (v == null) continue;
                    s.Vehicles.Add(new CommsVehicle
                    {
                        Id = kv.Key,
                        Driver = v.driver ?? "",
                        Team = v.team ?? "",
                        Hp = v.hp,
                        X = v.x,
                        Y = v.y,
                        Z = v.z,
                    });
                }
            }

            if (state.groundItems != null)
            {
                foreach (KeyValuePair<string, GroundItemState> kv in state.groundItems)
                {
                    GroundItemState g = kv.Value;
                    if (g == null) continue;
                    s.GroundItems.Add(new GroundItem
                    {
                        Key = kv.Key,
                        ItemId = g.itemId ?? "",
                        X = g.x,
                        Y = g.y,
                        Z = g.z,
                    });
                }
            }

            if (state.flags != null)
            {
                foreach (KeyValuePair<string, FlagState> kv in state.flags)
                {
                    FlagState f = kv.Value;
                    if (f == null) continue;
                    s.Flags.Add(new FlagPoint
                    {
                        Id = kv.Key,
                        X = f.x,
                        Z = f.z,
                    });
                }
            }

            return s;
        }

        public static void BuildReplayPlayers(IslandState state, List<ReplayPlayer> dest)
        {
            // Dùng lại các ReplayPlayer đã có trong dest (KillcamBuffer.Record chỉ chép số và tham chiếu chuỗi, không giữ đối tượng):
            // trước đây mỗi khung `new ReplayPlayer` cho từng lính = 31 lần cấp phát/khung ở trận 31 lính (wave-l perf-gfx, GcSweep).
            int n = 0;
            if (state?.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    PlayerState p = kv.Value;
                    if (p == null) continue;
                    ReplayPlayer r;
                    if (n < dest.Count) r = dest[n];
                    else
                    {
                        r = new ReplayPlayer();
                        dest.Add(r);
                    }
                    n++;
                    KitState k = p.kit;
                    r.Id = kv.Key;
                    r.X = p.x;
                    r.Y = p.y;
                    r.Z = p.z;
                    r.RotY = p.rotY;
                    r.AimPitch = p.aimPitch;
                    r.Lean = p.lean;
                    r.Shots = p.shots;
                    r.Crouching = p.crouching;
                    r.Prone = p.prone;
                    r.Aiming = p.aiming;
                    r.Moving = p.moving;
                    r.Alive = p.alive;
                    r.Vehicle = p.vehicle ?? "";
                    r.Color = p.color ?? "#ffffff";
                    r.KitActive = k != null ? (k.active ?? "") : "";
                    r.Primary1 = k != null ? (k.primary1 ?? "") : "";
                    r.Primary2 = k != null ? (k.primary2 ?? "") : "";
                    r.Pistol = k != null ? (k.pistol ?? "") : "";
                    r.Outfit = k != null ? (k.outfit ?? "") : "";
                }
            }

            if (dest.Count > n) dest.RemoveRange(n, dest.Count - n);
        }

        /// <summary>Tên tiếng Việt của vật phẩm dưới đất, khớp packages/content/src/battleItems.ts (lootLabel).</summary>
        public static string LootLabel(string id, WeaponTables tables = null)
        {
            if (string.IsNullOrEmpty(id)) return "";
            WeaponTables tbl = tables ?? DefaultTables;
            if (tbl != null && tbl.Catalog.Weapons.TryGetValue(id, out WeaponDef w) && !string.IsNullOrEmpty(w.Name))
            {
                return Loc.Tr(w.Name);
            }
            if (StaticItemLabels.TryGetValue(id, out string fixedName))
            {
                return Loc.Tr(fixedName);
            }

            int colon = id.IndexOf(':');
            if (colon > 0)
            {
                string kind = id.Substring(0, colon);
                string arg = id.Substring(colon + 1);
                if (kind == "ammo" && tbl != null && tbl.Ammo.TryGetValue(arg, out AmmoDef ammo)) return Loc.Tr(ammo.Name);
                if (kind == "armor" && int.TryParse(arg, out int al) && al >= 1 && al <= ArmorNames.Length) return Loc.Tr(ArmorNames[al - 1]);
                if (kind == "helmet" && int.TryParse(arg, out int hl) && hl >= 1 && hl <= HelmetNames.Length) return Loc.Tr(HelmetNames[hl - 1]);
                if (kind == "money") return arg + "$";
                if (kind == "sight" && tbl != null && tbl.Catalog.Sights.TryGetValue(arg, out SightDef sight)) return Loc.Tr(sight.Name);
                if (kind == "att" && tbl != null && tbl.Catalog.Attachments.TryGetValue(arg, out AttachmentDef att)) return Loc.Tr(att.Name);
            }

            return id;
        }

        /// <summary>
        /// Chữ của một dấu ping ở ngôn ngữ hiện tại (PingRules.PingText là Core nên trả tiếng Việt; dấu đồ ghép theo mẫu "Ở đây có {0}!").
        /// CommsWorld nên gọi hàm này thay cho PingRules.PingText.
        /// </summary>
        public static string PingDisplayText(string kind, string item, WeaponTables tables = null)
        {
            if (kind == "loot" && !string.IsNullOrEmpty(item)) return Loc.Tr("Ở đây có {0}!", LootLabel(item, tables));
            return CommsRules.PingLabel.TryGetValue(kind ?? "", out string text) ? Loc.Tr(text) : (kind ?? "");
        }

        public static string WeaponLabel(string weaponId, WeaponTables tables = null)
        {
            if (string.IsNullOrEmpty(weaponId)) return "";
            if (SpecialWeapons.TryGetValue(weaponId, out string special)) return Loc.Tr(special);
            WeaponTables tbl = tables ?? DefaultTables;
            if (tbl != null && tbl.Catalog.Weapons.TryGetValue(weaponId, out WeaponDef def) && !string.IsNullOrEmpty(def.Name))
            {
                return Loc.Tr(def.Name);
            }
            return weaponId;
        }

        public static string ActiveWeaponLabel(PlayerState player, WeaponTables tables = null)
        {
            if (player?.kit == null) return "";
            string slot = player.kit.active ?? "";
            string weaponId = slot == "primary1" ? player.kit.primary1
                : slot == "primary2" ? player.kit.primary2
                : slot == "pistol" ? player.kit.pistol
                : "";
            if (!string.IsNullOrEmpty(weaponId)) return WeaponLabel(weaponId, tables);
            if (slot == "") return Loc.Tr("Dao");
            if (slot == "frag") return Loc.Tr("Lựu đạn");
            return slot;
        }
    }
}
