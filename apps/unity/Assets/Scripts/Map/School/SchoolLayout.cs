using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;

namespace TenTides.Map.School
{
    /// <summary>
    /// Đặt hình trường học lên đúng khối va chạm trong dữ liệu bản đồ. Chỗ đặt suy từ khối đế cột cờ (kích thước
    /// không trùng đâu khác) nên không phải chép toạ độ của content sang đây.
    /// </summary>
    public static class SchoolLayout
    {
        public static bool Place(Transform parent, BoxPlacement[] boxes, bool[] propPlaced, LoadedMap loaded,
            IReadOnlyDictionary<string, Material> surfaceMaterials)
        {
            if (boxes == null || !FindSite(boxes, out Vector3 origin, out float rot)) return false;
            var owned = new List<int>();
            AirfieldLayout.Match(boxes, origin.x, origin.z, rot, SchoolPlan.Boxes, owned, new List<int>(), origin.y);
            if (owned.Count == 0) return false;

            var holder = new GameObject("SchoolStructure").transform;
            holder.SetParent(parent, false);
            holder.localPosition = AirfieldMeshBuilder.ContentToUnity(origin.x, origin.y, origin.z);
            holder.localRotation = MapLoader.BoxRotation(AirfieldMeshBuilder.Box(0f, 0f, 0f, 1f, 1f, 1f, "brick", rot: rot));
            GameObject intact = SchoolBuilding.Build(holder, surfaceMaterials, loaded);
            holder.gameObject.AddComponent<AirfieldStructure>().Bind(loaded, boxes, owned, new List<int>(), intact, null);
            foreach (int i in owned) propPlaced[i] = true;
            return true;
        }

        /// <summary>Gốc (content) và góc quay của công trình trong dữ liệu bản đồ.</summary>
        public static bool FindSite(IReadOnlyList<BoxPlacement> boxes, out Vector3 origin, out float rot)
        {
            BoxPlacement anchor = null;
            foreach (SchoolPlan.Prop p in SchoolPlan.Props)
                if (p.Kind == SchoolPlan.PropKind.FlagBase) anchor = p.Box;
            foreach (BoxPlacement b in boxes)
            {
                if (b.mat != anchor.mat || Mathf.Abs(b.w - anchor.w) > 0.01f || Mathf.Abs(b.h - anchor.h) > 0.01f ||
                    Mathf.Abs(b.d - anchor.d) > 0.01f) continue;
                rot = b.rot - anchor.rot;
                float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
                origin = new Vector3(b.x - (anchor.x * c + anchor.z * s), b.y - anchor.y, b.z - (-anchor.x * s + anchor.z * c));
                return true;
            }
            origin = default;
            rot = 0f;
            return false;
        }
    }
}
