using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Map.Airfield
{
    /// <summary>
    /// Đặt công trình sân bay Mường Thanh lên đúng khối va chạm đã sinh từ bảng Boxes của chính các lớp này
    /// (warDienBien.ts buildAirfield); khối trơn của chúng không vẽ nữa, va chạm và phá huỷ giữ nguyên.
    /// </summary>
    public static class AirfieldLayout
    {
        public const float GroundY = 2f;
        private const float RunwayX = 120f; // Unity x (web -120)

        private static readonly (string name, float x, float z, float rot, Func<IReadOnlyList<BoxPlacement>> table)[] Items =
        {
            ("Hangar", -148f, 4f, Mathf.PI / 2f, () => AirfieldHangar.Boxes),
            ("ControlTower", -150f, -56f, -Mathf.PI / 2f, () => AirfieldControlTower.Boxes),
            ("FuelTank", -146f, -72f, 0f, () => AirfieldFuelTank.Boxes),
            ("BombCart", -130f, -4f, 0f, () => AirfieldBombCart.Boxes),
            ("CockpitLadder", -131f, 10f, 0f, () => AirfieldCockpitLadder.Boxes),
            ("CrateStack", -136f, -48f, 0f, () => AirfieldCrateStack.Boxes),
            ("Extinguisher", -135f, 12f, 0f, () => AirfieldExtinguisher.Boxes),
        };

        /// <summary>Dựng hình và đánh dấu propPlaced cho khối đã có hình. Trả số công trình đặt được.</summary>
        public static int Place(Transform parent, string mapId, BoxPlacement[] boxes, bool[] propPlaced, LoadedMap loaded,
            IReadOnlyDictionary<string, Material> surfaceMaterials = null)
        {
            if (mapId != "dienbien" || boxes == null) return 0;
            var root = new GameObject("AirfieldStructures").transform;
            root.SetParent(parent, false);
            int placed = 0;
            foreach (var item in Items)
            {
                var owned = new List<int>();
                var tankTop = new List<int>();
                Match(boxes, item.x, item.z, item.rot, item.table(), owned, tankTop);
                if (owned.Count == 0) continue; // dữ liệu không có công trình này: giữ khối trơn

                var holder = new GameObject("Airfield" + item.name).transform;
                holder.SetParent(root, false);
                holder.localPosition = AirfieldMeshBuilder.ContentToUnity(item.x, GroundY, item.z);
                holder.localRotation = MapLoader.BoxRotation(AirfieldMeshBuilder.Box(0f, 0f, 0f, 1f, 1f, 1f, "metal", rot: item.rot));
                GameObject intact = Build(item.name, holder, surfaceMaterials, loaded);
                GameObject wreck = null;
                if (item.name == "FuelTank")
                {
                    wreck = AirfieldFuelTank.Build(holder, true, surfaceMaterials, loaded);
                    wreck.SetActive(false);
                }

                holder.gameObject.AddComponent<AirfieldStructure>().Bind(loaded, boxes, owned, tankTop, intact, wreck);
                foreach (int i in owned) propPlaced[i] = true;
                placed++;
            }
            Lights(root, surfaceMaterials, loaded);
            return placed;
        }

        private static GameObject Build(string name, Transform holder, IReadOnlyDictionary<string, Material> mats, LoadedMap loaded)
        {
            switch (name)
            {
                case "Hangar": return AirfieldHangar.Build(holder, mats, loaded);
                case "ControlTower": return AirfieldControlTower.Build(holder, mats, loaded);
                case "FuelTank": return AirfieldFuelTank.Build(holder, false, mats, loaded);
                case "BombCart": return AirfieldBombCart.Build(holder, mats, loaded);
                case "CockpitLadder": return AirfieldCockpitLadder.Build(holder, mats, loaded);
                case "CrateStack": return AirfieldCrateStack.Build(holder, mats, loaded);
                default: return AirfieldExtinguisher.Build(holder, mats, loaded);
            }
        }

        /// <summary>Tìm trong placements các khối sinh từ bảng (cùng phép quay như place() bên content).</summary>
        internal static void Match(BoxPlacement[] boxes, float x, float z, float rot, IReadOnlyList<BoxPlacement> table, List<int> owned, List<int> tankTop, float groundY = GroundY)
        {
            float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
            foreach (BoxPlacement t in table)
            {
                float wx = x + t.x * c + t.z * s, wz = z - t.x * s + t.z * c;
                // Thân bồn (cao 5 m) được content tách thành khúc dưới 3,2 m và khúc trên vỡ được.
                bool tank = t.h >= AirfieldFuelTank.TankHeight && t.part == "wall" && t.mat == "metal" && Mathf.Approximately(t.w, 4.86f);
                for (int i = 0; i < boxes.Length; i++)
                {
                    BoxPlacement b = boxes[i];
                    if (Mathf.Abs(b.x - wx) > 0.06f || Mathf.Abs(b.z - wz) > 0.06f || Mathf.Abs(b.w - t.w) > 0.06f || Mathf.Abs(b.d - t.d) > 0.06f) continue;
                    if (tank)
                    {
                        if (Mathf.Abs(Mathf.DeltaAngle(b.rot * Mathf.Rad2Deg, (rot + t.rot) * Mathf.Rad2Deg)) > 1f) continue;
                        if (b.h < 2f) tankTop.Add(i);
                    }
                    else if (Mathf.Abs(b.y - groundY - t.y) > 0.06f || Mathf.Abs(b.h - t.h) > 0.06f) continue;
                    if (!owned.Contains(i)) owned.Add(i);
                }
            }
        }

        /// <summary>Đèn mép x = đường băng ±14, đèn đầu/cuối băng chừa ±7 m, cột gió ngoài mép (không va chạm).</summary>
        private static void Lights(Transform root, IReadOnlyDictionary<string, Material> mats, LoadedMap loaded)
        {
            var edge = new List<Vector3>();
            for (float z = -80f; z <= 100f; z += 20f)
            {
                edge.Add(new Vector3(RunwayX - 14f, GroundY, z));
                edge.Add(new Vector3(RunwayX + 14f, GroundY, z));
            }
            var ends = new List<(Vector3, Quaternion)>();
            foreach (float dx in new[] { -11f, -8f, 8f, 11f })
            {
                ends.Add((new Vector3(RunwayX + dx, GroundY, -80f), Quaternion.Euler(0f, 180f, 0f)));
                ends.Add((new Vector3(RunwayX + dx, GroundY, 100f), Quaternion.identity));
            }
            AirfieldRunwayLights.BuildLightingCluster(root, edge, ends, mats, loaded);
            AirfieldRunwayLights.BuildWindsock(root, mats, loaded).transform.localPosition = new Vector3(RunwayX + 18f, GroundY, 92f);
        }
    }
}
