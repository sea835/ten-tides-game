using System;
using System.Collections.Generic;
using System.Linq;
using TenTides.Core.MapGen;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TenTides.Tests.Surfaces")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TenTides.Tests.EditMode.Buildings")]

namespace TenTides.Map
{
    /// <summary>
    /// Đồ vật thật thay khối có nhãn prop (thùng gỗ, thùng quân sự, phuy, rào): mô hình CC0 được co giãn và xếp bản sao
    /// cho khớp khối (port của apps/client/src/game/battle/propFit.ts). Chỉ là phần vẽ: va chạm, chặn đạn và phá huỷ
    /// vẫn theo BoxCollider và khối.
    /// </summary>
    public static class BoxProps
    {
        /// <summary>Méo tối đa khi co giãn mô hình (tỉ lệ co giãn lớn nhất / nhỏ nhất giữa các trục).</summary>
        public const float MaxSkew = 1.25f;

        /// <summary>Mô hình sau co giãn phải lấp ít nhất chừng này cỡ ô theo mỗi trục, không thì thêm bản sao.</summary>
        public const float MinFill = 0.85f;

        private const int MaxPerAxis = 3;
        private const int MaxCopies = 8;

        /// <summary>Một bản sao trong khối: tâm ô (so với tâm khối), co giãn (sx, sy, sz) trước khi quay, quay 90° quanh Y.</summary>
        public readonly struct Copy
        {
            public readonly Vector3 Offset;
            public readonly Vector3 Scale;
            public readonly bool Turn;

            public Copy(Vector3 offset, Vector3 scale, bool turn)
            {
                Offset = offset;
                Scale = scale;
                Turn = turn;
            }
        }

        // Các lưới nx×ny×nz thử theo thứ tự ít bản sao trước (OrderBy ổn định, như Array.sort của web).
        private static readonly List<Vector3Int> Grids = BuildGrids();

        private static List<Vector3Int> BuildGrids()
        {
            var list = new List<Vector3Int>();
            for (int nx = 1; nx <= MaxPerAxis; nx++)
                for (int ny = 1; ny <= MaxPerAxis; ny++)
                    for (int nz = 1; nz <= MaxPerAxis; nz++)
                        if (nx * ny * nz <= MaxCopies) list.Add(new Vector3Int(nx, ny, nz));
            return list.OrderBy(g => g.x * g.y * g.z).ToList();
        }

        /// <summary>
        /// Các bản sao mô hình (khung bao lo..hi theo toạ độ mô hình) cho khối w×h×d, gốc ở tâm khối chưa quay. Chọn lưới ít
        /// bản sao nhất mà méo ≤ maxSkew vẫn lấp ≥ MinFill ô theo mỗi trục. Không lưới nào được thì null (giữ khối).
        /// </summary>
        public static List<Copy> Fit(Vector3 lo, Vector3 hi, float w, float h, float d, float maxSkew = MaxSkew)
        {
            float mx = hi.x - lo.x;
            float my = hi.y - lo.y;
            float mz = hi.z - lo.z;
            if (!(mx > 1e-4f && my > 1e-4f && mz > 1e-4f && w > 0f && h > 0f && d > 0f)) return null;

            foreach (Vector3Int g in Grids)
            {
                float cw = w / g.x;
                float ch = h / g.y;
                float cd = d / g.z;
                bool turn = (mx >= mz) != (cw >= cd);

                // Tỉ lệ để lấp kín ô; co bớt trục nào vượt quá giới hạn méo (để hở chút trong ô).
                float rx = cw / (turn ? mz : mx);
                float ry = ch / my;
                float rz = cd / (turn ? mx : mz);
                float cap = Mathf.Min(rx, Mathf.Min(ry, rz)) * maxSkew;
                float sx = Mathf.Min(rx, cap);
                float sy = Mathf.Min(ry, cap);
                float sz = Mathf.Min(rz, cap);
                if (sx / rx < MinFill || sy / ry < MinFill || sz / rz < MinFill) continue;

                var scale = new Vector3(sx, sy, sz);
                var copies = new List<Copy>(g.x * g.y * g.z);
                for (int i = 0; i < g.x; i++)
                    for (int j = 0; j < g.y; j++)
                        for (int k = 0; k < g.z; k++)
                            copies.Add(new Copy(
                                new Vector3(-w / 2f + (i + 0.5f) * cw, -h / 2f + j * ch, -d / 2f + (k + 0.5f) * cd),
                                scale,
                                turn));
                return copies;
            }
            return null;
        }

        /// <summary>
        /// Dựng mô hình cho các khối có prop (phải có Assets/Prefabs/Props/&lt;prop&gt;.prefab). Mỗi khối một nhóm (đặt đúng
        /// vị trí, hướng khối), mỗi bản sao một Transform: pos = Offset + S·(R·t0), quay R, co S' (S đổi x↔z khi quay 90°).
        /// Trả về mảng đánh dấu khối nào đã thành mô hình.
        /// </summary>
        public static bool[] Place(Transform mapRoot, BoxPlacement[] boxes, LoadedMap loaded, IReadOnlyDictionary<string, GameObject> library = null)
        {
            var placed = new bool[boxes.Length];
            WarRelics.Dress(mapRoot, boxes, placed, loaded); // xác M24, bàn, dấu vết chiến tranh (Điện Biên)
            if (boxes.All(b => string.IsNullOrEmpty(b.prop))) return placed;

            // Đặt cạnh "Boxes" (không nằm trong đó) để renderer Boxes chỉ gồm chunk hộp.
            var root = new GameObject("Props").transform;
            root.SetParent(mapRoot, false);

            var crateMaterials = new Dictionary<Material, Material>();
            var prefabs = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            var bounds = new Dictionary<string, (Vector3 lo, Vector3 hi)>(StringComparer.Ordinal);

            for (int i = 0; i < boxes.Length; i++)
            {
                BoxPlacement b = boxes[i];
                if (string.IsNullOrEmpty(b.prop)) continue;

                if (!prefabs.TryGetValue(b.prop, out GameObject prefab))
                {
                    prefab = LoadPrefab(b.prop, library);
                    prefabs[b.prop] = prefab;
                    if (prefab != null) bounds[b.prop] = MeasureLocalBounds(prefab, root);
                }
                if (prefab == null) continue;

                (Vector3 lo, Vector3 hi) = bounds[b.prop];
                List<Copy> copies = Fit(lo, hi, b.w, b.h, b.d);
                if (copies == null) continue;

                var group = new GameObject($"Prop_{i}_{b.prop}").transform;
                group.SetParent(root, false);
                group.localPosition = new Vector3(-b.x, b.y, b.z);
                group.localRotation = MapLoader.BoxRotation(b);

                // Gốc mô hình: giữa theo ngang, đáy ở 0 (như `one` trong propFit.ts).
                var t0 = new Vector3(-(lo.x + hi.x) / 2f, -lo.y, -(lo.z + hi.z) / 2f);
                foreach (Copy c in copies)
                {
                    Quaternion turn = c.Turn ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
                    Vector3 scale = c.Turn ? new Vector3(c.Scale.z, c.Scale.y, c.Scale.x) : c.Scale;

                    GameObject inst = UnityEngine.Object.Instantiate(prefab, group, false);
                    inst.name = b.prop;
                    inst.transform.localPosition = c.Offset + Vector3.Scale(c.Scale, turn * t0);
                    inst.transform.localRotation = turn;
                    inst.transform.localScale = scale;
                    if (b.prop.StartsWith("crate", StringComparison.Ordinal)) WarRelics.BrightenCrate(inst, crateMaterials, loaded);
                }

                loaded.SetPropGroup(i, group.gameObject);
                placed[i] = true;
            }

            return placed;
        }

        /// <summary>Khung bao (theo toạ độ gốc của prefab) từ khung bao từng lưới mesh con, đo trên một bản sao tạm.</summary>
        private static (Vector3 lo, Vector3 hi) MeasureLocalBounds(GameObject prefab, Transform parent)
        {
            GameObject tmpl = UnityEngine.Object.Instantiate(prefab, parent, false);
            tmpl.SetActive(false);

            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (MeshFilter mf in tmpl.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = new Vector3(
                        (c & 1) == 0 ? mb.min.x : mb.max.x,
                        (c & 2) == 0 ? mb.min.y : mb.max.y,
                        (c & 4) == 0 ? mb.min.z : mb.max.z);
                    Vector3 p = tmpl.transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    lo = Vector3.Min(lo, p);
                    hi = Vector3.Max(hi, p);
                }
            }

            if (Application.isPlaying) UnityEngine.Object.Destroy(tmpl);
            else UnityEngine.Object.DestroyImmediate(tmpl);
            return (lo, hi);
        }

        private static GameObject LoadPrefab(string prop, IReadOnlyDictionary<string, GameObject> library)
        {
            if (library != null && library.TryGetValue(prop, out GameObject fromLibrary) && fromLibrary != null) return fromLibrary;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Props/{prop}.prefab");
#else
            return null;
#endif
        }
    }
}
