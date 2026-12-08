using System;
using System.Collections;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.GadgetsView
{
    public readonly struct GadgetSlotInfo
    {
        public readonly string Slot;
        public readonly string Id;
        public readonly int Left;
        public readonly GadgetDef Def;

        public GadgetSlotInfo(string slot, string id, int left, GadgetDef def)
        {
            Slot = slot;
            Id = id;
            Left = left;
            Def = def;
        }
    }

    public struct DeployPreview
    {
        public bool Active;
        public bool Valid;
        public string Kind;
        public double X;
        public double Y;
        public double Z;
        public double RotY;
    }

    public struct SnapPreviewResult
    {
        public bool Valid;
        public SnapPiece Piece;
        public double X;
        public double Y;
        public double Z;
        public double RotY;
    }

    /// <summary>
    /// Hàm thuần cho hệ khí tài lớp lính (P2.6): đọc ô khí tài theo lớp, tìm xe sửa được,
    /// đánh dấu địch bằng ống nhòm (Spot), đâm dao (Melee), xem trước vị trí đặt bằng Core Deploy/Snap/Mines.
    /// </summary>
    public static class GadgetUtils
    {
        public const string GadgetKeyLabel = GadgetConst.KeyLabel;
        public const double HeliMaxHp = 1000.0;
        public const double HeliHalfX = 1.15;
        public const double HeliHalfZ = 3.3;

        private static readonly string[] TeamPalette =
        {
            "#e4572e", "#29335c", "#f3a712", "#669bbc", "#8a4fff", "#2a9d8f", "#d1495b", "#6a994e"
        };

        public static bool IsGadgetsEnabled(string battleMode) => GadgetGate.Enabled(battleMode);

        public static string HeldGadget(IslandState state, PlayerState me)
        {
            if (state == null || me == null || me.kit == null || me.gear == null || !IsGadgetsEnabled(state.battleMode))
            {
                return "";
            }
            string slot = me.kit.active;
            return slot == "gadget1" || slot == "gadget2" ? ClassCatalog.GadgetIn(me.gear.cls, slot) : "";
        }

        public static void CollectGadgetSlots(IslandState state, PlayerState me, List<GadgetSlotInfo> outSlots)
        {
            outSlots.Clear();
            if (state == null || me == null || me.gear == null || !IsGadgetsEnabled(state.battleMode))
            {
                return;
            }
            string cls = me.gear.cls;
            if (!ClassCatalog.IsSoldierClass(cls))
            {
                return;
            }
            ClassDef cdef = ClassCatalog.Get(cls);
            if (cdef?.Gadgets == null) return;

            for (int k = 0; k < cdef.Gadgets.Length; k++)
            {
                string id = cdef.Gadgets[k];
                GadgetDef gdef = GadgetCatalog.Get(id);
                if (gdef == null) continue;
                string slot = k == 0 ? "gadget1" : "gadget2";
                int left = gdef.Charges > 0 ? (k == 0 ? me.gear.n1 : me.gear.n2) : -1;
                outSlots.Add(new GadgetSlotInfo(slot, id, left, gdef));
            }
        }

        public static int RemainingChargesForSlot(PlayerState me, string slot)
        {
            if (me?.gear == null) return 0;
            string id = ClassCatalog.GadgetIn(me.gear.cls, slot);
            if (string.IsNullOrEmpty(id)) return 0;
            GadgetDef def = GadgetCatalog.Get(id);
            if (def == null) return 0;
            return def.Charges > 0 ? (slot == "gadget1" ? me.gear.n1 : me.gear.n2) : -1;
        }

        public static void GetVehicleRepairSpecs(string kind, out double maxHp, out double halfX, out double halfZ)
        {
            if (kind == "heli")
            {
                maxHp = HeliMaxHp;
                halfX = HeliHalfX;
                halfZ = HeliHalfZ;
                return;
            }
            VehicleSpecInfo spec = VehicleSpecs.Of(kind);
            maxHp = spec.Hp;
            halfX = spec.Half[0];
            halfZ = spec.Half[2];
        }

        /// <summary>Xe phe mình (hoặc xe trống chưa có phe) còn hư trong tầm mỏ lết (client gadgets.ts:48-68).</summary>
        public static string FindRepairTarget(IslandState state, double px, double py, double pz, string myTeam)
        {
            if (state?.vehicles == null) return "";
            string best = "";
            double bestD = GadgetConst.RepairReach + 0.6;
            foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
            {
                VehicleState v = kv.Value;
                if (v == null || v.hp <= 0) continue;
                if (!string.IsNullOrEmpty(v.team) && v.team != myTeam) continue;

                GetVehicleRepairSpecs(v.kind, out double maxHp, out double halfX, out double halfZ);
                if (v.hp >= maxHp) continue;

                double d = Repair.Distance(px, pz, v.x, v.z, v.rotY, halfX, halfZ);
                if (d < bestD && Math.Abs(py - v.y) < 3.0)
                {
                    bestD = d;
                    best = kv.Key;
                }
            }
            return best;
        }

        /// <summary>
        /// Tìm địch hoặc xe địch dọc tia ngắm ống nhòm (comms.ts enemyAlong + Core Spot.CanSee/TargetOk).
        /// Với xe trả về "v:&lt;vid&gt;" (được server spot chấp nhận cả khi có hay không có người lái).
        /// </summary>
        public static string FindSpotTarget(
            IslandState state,
            string myId,
            string myTeam,
            V3 camPos,
            V3 camDir,
            V3 eyePos,
            List<Spot.Sphere> scratchSpheres,
            Func<V3, V3, double, bool> blocked = null)
        {
            if (state == null || scratchSpheres == null) return "";
            scratchSpheres.Clear();

            if (state.players != null)
            {
                foreach (KeyValuePair<string, PlayerState> kv in state.players)
                {
                    string id = kv.Key;
                    PlayerState p = kv.Value;
                    if (p == null) continue;
                    bool self = id == myId;
                    bool hostile = Spot.Hostile(myTeam, p.team);
                    if (!Spot.PlayerTargetOk(self, p.alive, hostile)) continue;

                    double cy = p.y + (p.prone ? 0.35 : p.crouching ? 0.8 : 1.0);
                    double r = p.prone ? 0.7 : 0.75;
                    scratchSpheres.Add(new Spot.Sphere(id, new V3(p.x, cy, p.z), r));
                }
            }

            if (state.vehicles != null)
            {
                foreach (KeyValuePair<string, VehicleState> kv in state.vehicles)
                {
                    VehicleState v = kv.Value;
                    if (v == null) continue;
                    bool hasDriver = !string.IsNullOrEmpty(v.driver);
                    if (hasDriver && v.driver == myId) continue;

                    bool driverHostile = false;
                    if (hasDriver && state.players != null && state.players.TryGetValue(v.driver, out PlayerState drv) && drv != null)
                    {
                        driverHostile = Spot.Hostile(myTeam, drv.team);
                    }
                    if (!Spot.VehicleTargetOk(v.hp, hasDriver, driverHostile, v.team, myTeam)) continue;

                    scratchSpheres.Add(new Spot.Sphere("v:" + kv.Key, new V3(v.x, v.y + 1.3, v.z), 3.0));
                }
            }

            string target = Spot.EnemyAlong(scratchSpheres, camPos, camDir, GadgetConst.SpotRange);
            if (string.IsNullOrEmpty(target) || blocked == null)
            {
                return target;
            }

            V3 aimPoint;
            if (target.StartsWith("v:", StringComparison.Ordinal))
            {
                string vid = target.Substring(2);
                if (!state.vehicles.TryGetValue(vid, out VehicleState v) || v == null) return "";
                aimPoint = new V3(v.x, v.y + Spot.VehicleSpotY, v.z);
            }
            else
            {
                if (!state.players.TryGetValue(target, out PlayerState p) || p == null) return "";
                aimPoint = new V3(p.x, Spot.TargetY(p.y, p.prone, p.crouching), p.z);
            }

            return Spot.CanSee(eyePos, aimPoint, GadgetConst.SpotRange, blocked) ? target : "";
        }

        /// <summary>Chọn địch gần nhất phía trước mặt trong tầm dao (Core Melee.ClientPick).</summary>
        public static string FindMeleeTarget(
            IslandState state,
            string myId,
            string myTeam,
            V3 localFeet,
            double viewYawWeb,
            List<Melee.Body> scratchBodies)
        {
            if (state?.players == null || scratchBodies == null) return "";
            scratchBodies.Clear();
            foreach (KeyValuePair<string, PlayerState> kv in state.players)
            {
                string id = kv.Key;
                PlayerState p = kv.Value;
                if (p == null || !p.alive || id == myId) continue;
                bool enemy = Spot.Hostile(myTeam, p.team);
                scratchBodies.Add(new Melee.Body(id, p.x, p.y, p.z, enemy));
            }
            double fx = -Math.Sin(viewYawWeb);
            double fz = -Math.Cos(viewYawWeb);
            return Melee.ClientPick(scratchBodies, localFeet, fx, fz);
        }

        /// <summary>Xem trước bờ bao cát đúng luật đặt trên server (Core Deploy.Sandbag.Plan).</summary>
        public static DeployPreview ComputeSandbagPreview(
            double px,
            double py,
            double pz,
            double rotY,
            BoxIndex index,
            Func<double, double, double, double> floorBelow,
            IReadOnlyList<Sandbag.Body> people,
            IReadOnlyList<(double X, double Z)> vehicles)
        {
            BoxIndex safeIndex = index ?? Boxes.BuildIndex(Array.Empty<BattleBox>());
            SandbagPlan plan = TenTides.Core.Gadgets.Sandbag.Plan(px, py, pz, rotY, safeIndex, floorBelow, people, vehicles);
            if (plan.Ok)
            {
                return new DeployPreview
                {
                    Active = true,
                    Valid = true,
                    Kind = "sandbag",
                    X = plan.X,
                    Y = plan.Ground,
                    Z = plan.Z,
                    RotY = rotY,
                };
            }

            double fx = Math.Sin(rotY);
            double fz = Math.Cos(rotY);
            double x = px + fx * GadgetConst.SandbagAhead;
            double z = pz + fz * GadgetConst.SandbagAhead;
            double ground = floorBelow(x, py + 1.2, z);
            return new DeployPreview
            {
                Active = true,
                Valid = false,
                Kind = "sandbag",
                X = x,
                Y = ground,
                Z = z,
                RotY = rotY,
            };
        }

        /// <summary>Xem trước mảnh công trình bám lưới 3 m (Core Snap.Piece + Snap.Offset + Snap.Base + Snap.Y).</summary>
        public static SnapPreviewResult ComputeSnapPreview(
            string kind,
            double worldX,
            double worldZ,
            double level,
            double rotY,
            double campX,
            double campZ,
            Func<double, double, double> heightAt)
        {
            SnapPiece piece = Snap.Piece(kind, worldX - campX, worldZ - campZ, level, rotY);
            (double dx, double dz, double rot) = Snap.Offset(piece);
            double baseH = Snap.Base(heightAt, campX, campZ, piece);
            double y = Snap.Y(baseH, piece.Level);
            return new SnapPreviewResult
            {
                Valid = true,
                Piece = piece,
                X = campX + dx,
                Y = y,
                Z = campZ + dz,
                RotY = rot,
            };
        }

        /// <summary>Xem trước hộp tiếp đạn dưới chân (server gadgets.ts placeBox:324-329 + Core Deploy.Floor.Below).</summary>
        public static DeployPreview ComputeAmmoBoxPreview(
            double px,
            double py,
            double pz,
            double rotY,
            BoxIndex index,
            Func<double, double, double> heightAt)
        {
            BoxIndex safeIndex = index ?? Boxes.BuildIndex(Array.Empty<BattleBox>());
            double y = Floor.Below(safeIndex, heightAt, px, py + 0.6, pz);
            bool ok = Math.Abs(y - py) <= 1.0;
            return new DeployPreview
            {
                Active = true,
                Valid = ok,
                Kind = "ammobox",
                X = px,
                Y = y,
                Z = pz,
                RotY = rotY,
            };
        }

        /// <summary>Xem trước mìn chống tăng dưới chân (Core Throwing.Mines.MineY).</summary>
        public static DeployPreview ComputeAtMinePreview(
            double px,
            double py,
            double pz,
            BoxIndex index,
            Func<double, double, double> heightAt)
        {
            BoxIndex safeIndex = index ?? Boxes.BuildIndex(Array.Empty<BattleBox>());
            double? floor = Mines.MineY(px, py, pz, (x, yTop, z) => Floor.Below(safeIndex, heightAt, x, yTop, z));
            return new DeployPreview
            {
                Active = true,
                Valid = floor.HasValue,
                Kind = "atmine",
                X = px,
                Y = floor ?? py,
                Z = pz,
                RotY = 0.0,
            };
        }

        /// <summary>
        /// Bao cát và hộp đạn mọi người đều thấy; mìn chỉ hiện với chủ mìn hoặc đồng đội (như web).
        /// </summary>
        public static bool IsTrapVisibleToLocal(TrapState trap, string myId, string myTeam)
        {
            if (trap == null) return false;
            if (trap.defId == "sandbag" || trap.defId == "ammobox")
            {
                return true;
            }
            if (trap.defId == "atmine" || trap.defId == "mine")
            {
                if (!string.IsNullOrEmpty(myId) && trap.owner == myId) return true;
                if (!string.IsNullOrEmpty(myTeam) && trap.team == myTeam) return true;
                return false;
            }
            return false;
        }

        /// <summary>Đang đứng trong tầm hộp tiếp đạn phe mình (GadgetHud.tsx:74-75).</summary>
        public static bool IsReceivingAmmoSupply(IslandState state, PlayerState me, double px, double py, double pz)
        {
            if (state?.traps == null || me == null || string.IsNullOrEmpty(me.team)) return false;
            foreach (TrapState t in state.traps.Values)
            {
                if (t == null || t.defId != "ammobox" || t.team != me.team) continue;
                if (JsMath.Hypot(t.x - px, t.z - pz) <= GadgetConst.AmmoBoxRadius && Math.Abs(t.y - py) < 2.0)
                {
                    return true;
                }
            }
            return false;
        }

        public static int SandbagWearStage(byte hp)
        {
            return hp >= 99 ? 0 : hp > 66 ? 1 : hp > 33 ? 2 : 3;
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

        public static BoxIndex BuildBoxIndex(LoadedMap loadedMap)
        {
            if (loadedMap?.Placements?.boxes == null || loadedMap.Placements.boxes.Length == 0)
            {
                return Boxes.BuildIndex(Array.Empty<BattleBox>());
            }

            BoxPlacement[] src = loadedMap.Placements.boxes;
            var list = new List<BattleBox>(src.Length);
            for (int i = 0; i < src.Length; i++)
            {
                BoxPlacement b = src[i];
                if (!Enum.TryParse<BoxMat>(b.mat, true, out BoxMat mat))
                {
                    mat = BoxMat.Concrete;
                }
                list.Add(new BattleBox
                {
                    X = b.x,
                    Y = b.y,
                    Z = b.z,
                    W = b.w,
                    H = b.h,
                    D = b.d,
                    Rot = b.rot,
                    Pitch = b.pitch,
                    Mat = mat,
                    Solid = b.solid,
                });
            }
            return Boxes.BuildIndex(list);
        }

        public static ITerrain ResolveTerrain(LoadedMap loadedMap, string fallbackMapId = "frontier")
        {
            string mapId = loadedMap != null && !string.IsNullOrEmpty(loadedMap.MapId) ? loadedMap.MapId : fallbackMapId;
            if (string.Equals(mapId, "island", StringComparison.OrdinalIgnoreCase))
            {
                return new WarTerrain(IslandMap.SiteHeight);
            }
            try
            {
                if (!string.IsNullOrEmpty(mapId) && !string.Equals(mapId, "naval", StringComparison.OrdinalIgnoreCase))
                {
                    return WarMaps.TerrainOf(mapId.Trim().ToLowerInvariant());
                }
            }
            catch
            {
            }
            if (loadedMap?.Terrain != null)
            {
                return new UnityTerrainAdapter(loadedMap.Terrain);
            }
            return new FlatTerrainFallback();
        }

        private sealed class UnityTerrainAdapter : ITerrain
        {
            private readonly Terrain _terrain;
            public UnityTerrainAdapter(Terrain terrain) { _terrain = terrain; }
            public double HeightAt(double x, double z)
            {
                if (_terrain == null) return 0.0;
                return _terrain.SampleHeight(new Vector3((float)-x, 0f, (float)z)) + _terrain.transform.position.y;
            }
        }

        /// <summary>
        /// Đọc payload "myMines" từ Room.OnMessage&lt;object&gt; (vì NetClient đăng ký "myMines" bằng object).
        /// </summary>
        public static void ParseMyMines(object raw, List<MyMinesPayload> dest)
        {
            dest.Clear();
            if (raw == null) return;

            if (raw is MyMinesPayload[] typedArr)
            {
                for (int i = 0; i < typedArr.Length; i++)
                {
                    if (typedArr[i] != null) dest.Add(typedArr[i]);
                }
                return;
            }

            if (raw is IEnumerable<MyMinesPayload> typedSeq)
            {
                foreach (MyMinesPayload item in typedSeq)
                {
                    if (item != null) dest.Add(item);
                }
                return;
            }

            if (raw is IList list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is MyMinesPayload mp)
                    {
                        dest.Add(mp);
                        continue;
                    }
                    if (list[i] is IDictionary dict)
                    {
                        var parsed = new MyMinesPayload
                        {
                            x = ReadDouble(dict["x"]),
                            y = ReadDouble(dict["y"]),
                            z = ReadDouble(dict["z"]),
                            at = ReadNullableBool(dict["at"]),
                        };
                        dest.Add(parsed);
                    }
                }
            }
        }

        private static double ReadDouble(object v)
        {
            if (v == null) return 0.0;
            try { return Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return 0.0; }
        }

        private static bool? ReadNullableBool(object v)
        {
            if (v == null) return null;
            try { return Convert.ToBoolean(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        private sealed class FlatTerrainFallback : ITerrain
        {
            public double HeightAt(double x, double z) => 0.0;
        }
    }
}
