using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;

namespace TenTides.Map.Lab
{
    /// <summary>
    /// Đặt hình khu nghiên cứu lên đúng khối va chạm trong dữ liệu bản đồ. Không cần biết trước toạ độ: khối nền 40 × 24
    /// là dấu nhận dạng, từ nó suy ra tâm, hướng và cao độ sân.
    /// </summary>
    public static class LabLayout
    {
        /// <summary>Bảng Boxes đặt tại (x, y, z) nội dung, quay rot (cùng phép quay như place() bên content).</summary>
        public static BoxPlacement[] Placed(float x, float y, float z, float rot)
        {
            float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
            var list = new BoxPlacement[LabBoxes.Boxes.Count];
            for (int i = 0; i < list.Length; i++)
            {
                BoxPlacement t = LabBoxes.Boxes[i];
                list[i] = AirfieldMeshBuilder.Box(x + t.x * c + t.z * s, y + t.y, z - t.x * s + t.z * c,
                    t.w, t.h, t.d, t.mat, t.tint, rot + t.rot, part: t.part);
            }
            return list;
        }

        /// <summary>Dựng hình nếu bản đồ có khu nghiên cứu, đánh dấu propPlaced cho khối đã có hình. Null nếu không có.</summary>
        /// <param name="surfaceMaterials">options?.BoxMaterials: bản build chỉ có vân qua bảng này.</param>
        public static LabStructure Place(Transform parent, BoxPlacement[] boxes, bool[] propPlaced, LoadedMap loaded,
            IReadOnlyDictionary<string, Material> surfaceMaterials)
        {
            if (boxes == null) return null;
            BoxPlacement sign = LabBoxes.Boxes[0];
            BoxPlacement found = null;
            foreach (BoxPlacement b in boxes)
            {
                if (b.part == sign.part && Near(b.w, sign.w) && Near(b.h, sign.h) && Near(b.d, sign.d)) { found = b; break; }
            }
            if (found == null) return null;

            float rot = found.rot - sign.rot, groundY = found.y - sign.y;
            var owned = new List<int>();
            foreach (BoxPlacement w in Placed(found.x, groundY, found.z, rot))
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    BoxPlacement b = boxes[i];
                    if (Near(b.x, w.x) && Near(b.y, w.y) && Near(b.z, w.z) && Near(b.w, w.w) && Near(b.h, w.h) && Near(b.d, w.d) && !owned.Contains(i))
                    {
                        owned.Add(i);
                        break;
                    }
                }
            }

            var holder = new GameObject("LabStructure").transform;
            holder.SetParent(parent, false);
            holder.localPosition = AirfieldMeshBuilder.ContentToUnity(found.x, groundY, found.z);
            holder.localRotation = MapLoader.BoxRotation(AirfieldMeshBuilder.Box(0f, 0f, 0f, 1f, 1f, 1f, "metal", rot: rot));

            var state = holder.gameObject.AddComponent<LabStructure>();
            GameObject building = LabBuilding.Build(holder, state, loaded, surfaceMaterials);
            // Khối vỡ thì tam giác của nó biến mất (dùng lại cơ chế của công trình sân bay).
            holder.gameObject.AddComponent<AirfieldStructure>().Bind(loaded, boxes, owned, new List<int>(), building, null);
            state.BindScene(loaded, surfaceMaterials);
            if (propPlaced != null) foreach (int i in owned) propPlaced[i] = true;
            return state;
        }

        private static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.06f;
    }
}
