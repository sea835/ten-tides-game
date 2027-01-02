using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;

namespace TenTides.Map.School
{
    /// <summary>
    /// Trường học hai tầng bỏ hoang: tường vàng trát vữa bong lộ gạch, cửa chớp gỗ mở, bàn ghế xô lệch, bảng đen,
    /// giá sách đổ, mái ngói và dây leo. Sáu vật liệu = sáu draw call.
    /// </summary>
    public static class SchoolBuilding
    {
        public const int MaxTriangles = 22000;
        public const int MaxDrawCalls = 6;

        private sealed class Ctx
        {
            public AirfieldMeshBuilder B;
            public int Plaster, Concrete, Brick, Wood, Roof, Green;
            public System.Random Rng;
            public float R(float a, float b) => a + (float)Rng.NextDouble() * (b - a);
        }

        public static GameObject Build(
            Transform parent, IReadOnlyDictionary<string, Material> surfaceMaterials = null,
            LoadedMap loaded = null, bool withColliders = false)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            var c = new Ctx { B = new AirfieldMeshBuilder(MaxDrawCalls), Rng = new System.Random(1932) };
            c.Plaster = c.B.AddSlot(mats.Surface("plaster", SchoolPlan.WallTint));
            c.Concrete = c.B.AddSlot(mats.Surface("concrete", "#7d776a"));
            c.Brick = c.B.AddSlot(mats.Surface("brick"));
            c.Wood = c.B.AddSlot(mats.Surface("wood", SchoolPlan.DeskTint));
            c.Roof = c.B.AddSlot(mats.Surface("roof", "#55302a"));
            c.Green = c.B.AddSlot(mats.CreatePaintedSurface("SchoolGreen", "plaster", Texture2D.whiteTexture,
                new Color(0.27f, 0.33f, 0.24f), smoothness: 0.12f, metallic: 0f));

            Structure(c);
            foreach (SchoolPlan.Opening o in SchoolPlan.Openings) Joinery(c, o);
            foreach (SchoolPlan.Prop p in SchoolPlan.Props) Furniture(c, p);
            Rails(c);
            RoofDetails(c);
            Decay(c);
            RoofDamage(c);
            Rubble(c);

            GameObject go = c.B.Emit(parent, "School", loaded);
            if (withColliders) AirfieldMeshBuilder.CreateColliders(go.transform, SchoolPlan.Boxes);
            return go;
        }

        private static void Structure(Ctx c)
        {
            var props = new HashSet<BoxPlacement>();
            foreach (SchoolPlan.Prop p in SchoolPlan.Props) props.Add(p.Box);
            IReadOnlyList<BoxPlacement> boxes = SchoolPlan.Boxes;
            for (int i = 0; i < boxes.Count; i++)
            {
                BoxPlacement b = boxes[i];
                if (props.Contains(b) || b.mat == "metal") continue; // bàn ghế, lan can có hình riêng
                float seed = (i * 0.618034f) % 1f;
                // Tường va chạm là gạch nhưng mặt ngoài là vữa: phong hoá theo vữa (3), không theo gạch.
                if (b.mat == "brick") c.B.AddBox(c.Plaster, AirfieldMeshBuilder.ContentToUnity(b.x, b.y, b.z),
                    new Vector3(b.w, b.h, b.d), MapLoader.BoxRotation(b), 3, seed);
                else c.B.AddContentBox(b.mat == "roof" ? c.Roof : c.Concrete, b, seed);
            }
        }

        // Hộp theo toạ độ content, xoay tuỳ chọn (độ, theo Unity).
        private static void Cube(Ctx c, int slot, float x, float y, float z, float w, float h, float d, Quaternion rot = default)
        {
            if (rot == default) rot = Quaternion.identity;
            c.B.AddBox(slot, AirfieldMeshBuilder.ContentToUnity(x, y, z), new Vector3(w, h, d), rot, 0, c.R(0f, 1f));
        }

        // Toạ độ theo tường: u dọc tường, v là trục còn lại.
        private static void WallCube(Ctx c, int slot, bool alongX, float u, float y, float v, float len, float h, float thick)
        {
            if (alongX) Cube(c, slot, u, y, v, len, h, thick);
            else Cube(c, slot, v, y, u, thick, h, len);
        }

        private static void Joinery(Ctx c, SchoolPlan.Opening o)
        {
            float y0 = o.Floor + (o.Door ? 0f : SchoolPlan.SillHeight), y1 = o.Floor + SchoolPlan.OpeningTop;
            float ym = (y0 + y1) * 0.5f, h = y1 - y0, thick = SchoolPlan.Wall + 0.06f;
            // Khuôn cửa.
            foreach (int s in new[] { -1, 1 })
                WallCube(c, c.Wood, o.AlongX, o.Center + s * (o.Width / 2 - 0.04f), ym, o.At, 0.08f, h, thick);
            WallCube(c, c.Wood, o.AlongX, o.Center, y1 - 0.04f, o.At, o.Width - 0.16f, 0.08f, thick);
            if (o.Door) return;

            // Bậu cửa và cửa chớp mở áp vào mặt ngoài.
            WallCube(c, c.Concrete, o.AlongX, o.Center, y0 + 0.02f, o.At, o.Width + 0.1f, 0.05f, SchoolPlan.Wall + 0.14f);
            float v = o.At + o.Out * (SchoolPlan.Wall / 2 + 0.04f);
            float leaf = Mathf.Min(o.Width / 2, 0.85f);
            foreach (int s in new[] { -1, 1 })
            {
                if (c.Rng.Next(7) == 0) continue; // cánh đã rụng
                float u = o.Center + s * (o.Width / 2 + leaf / 2);
                float sag = c.Rng.Next(6) == 0 ? 0.12f : 0f;
                foreach (int e in new[] { -1, 1 })
                    WallCube(c, c.Green, o.AlongX, u + e * (leaf / 2 - 0.04f), ym - sag, v, 0.07f, h - 0.06f, 0.05f);
                Vector3 n = o.AlongX ? new Vector3(0f, 0f, o.Out) : new Vector3(o.Out, 0f, 0f);
                for (int k = 0; k < 6; k++)
                {
                    float y = y0 + 0.11f - sag + k * (h - 0.22f) / 5f;
                    Vector3 p = o.AlongX ? new Vector3(u, y, v) : new Vector3(v, y, u);
                    Decal(c, c.Green, p + n * 0.01f, n, leaf - 0.14f, 0.13f, 0, false);
                }
            }
        }

        private static void Furniture(Ctx c, SchoolPlan.Prop p)
        {
            BoxPlacement b = p.Box;
            float y0 = b.y - b.h / 2;
            switch (p.Kind)
            {
                case SchoolPlan.PropKind.Desk:
                {
                    bool turned = b.d > b.w;
                    float len = turned ? b.d : b.w;
                    // u dọc mặt bàn, v từ bàn tới ghế.
                    void Part(float u, float y, float v, float lu, float h, float lv) =>
                        Cube(c, c.Wood, b.x + (turned ? v : u), y0 + y, b.z + (turned ? u : v), turned ? lv : lu, h, turned ? lu : lv);
                    Part(0f, 0.73f, -0.17f, len, 0.06f, 0.5f);
                    Part(0f, 0.44f, 0.3f, len, 0.05f, 0.28f);
                    foreach (int s in new[] { -1, 1 })
                        Part(s * (len / 2 - 0.08f), 0.36f, 0f, 0.06f, 0.72f, 0.7f);
                    break;
                }
                case SchoolPlan.PropKind.DeskTipped:
                {
                    bool turned = b.d > b.w;
                    // Bàn lật: mặt bàn dựng đứng, chân chĩa ngang.
                    Cube(c, c.Wood, b.x, b.y, b.z, turned ? 0.07f : b.w, b.h, turned ? b.d : 0.07f);
                    foreach (int s in new[] { -1, 1 })
                    foreach (float h in new[] { 0.1f, 0.62f })
                        Cube(c, c.Wood, b.x + (turned ? 0.22f : s * (b.w / 2 - 0.08f)), y0 + h,
                            b.z + (turned ? s * (b.d / 2 - 0.08f) : 0.22f), turned ? 0.4f : 0.06f, 0.06f, turned ? 0.06f : 0.4f);
                    break;
                }
                case SchoolPlan.PropKind.Shelf:
                {
                    foreach (int s in new[] { -1, 1 })
                        Cube(c, c.Wood, b.x + s * (b.w / 2 - 0.03f), b.y, b.z, 0.06f, b.h, b.d);
                    Cube(c, c.Wood, b.x, b.y, b.z + b.d / 2 - 0.02f, b.w - 0.12f, b.h, 0.04f);
                    for (int k = 0; k < 4; k++)
                    {
                        float y = y0 + 0.05f + k * 0.6f;
                        Cube(c, c.Wood, b.x, y, b.z, b.w - 0.12f, 0.05f, b.d - 0.04f);
                        if (k == 3) break;
                        for (float x = -b.w / 2 + 0.16f; x < b.w / 2 - 0.16f; x += c.R(0.2f, 0.4f))
                        {
                            float bh = c.R(0.24f, 0.4f);
                            int slot = c.Rng.Next(3) == 0 ? c.Green : c.Rng.Next(2) == 0 ? c.Brick : c.Plaster;
                            Cube(c, slot, b.x + x, y + bh / 2, b.z - 0.04f, c.R(0.08f, 0.18f), bh, 0.26f,
                                Quaternion.Euler(0f, 0f, c.Rng.Next(5) == 0 ? c.R(-18f, 18f) : 0f));
                        }
                    }
                    // Sách rơi trước giá.
                    for (int k = 0; k < 8; k++)
                        Cube(c, k % 3 == 0 ? c.Green : k % 3 == 1 ? c.Brick : c.Plaster, b.x + c.R(-1.3f, 1.3f), y0 + 0.03f,
                            b.z - c.R(0.4f, 1.1f), 0.22f, 0.05f, 0.3f, Quaternion.Euler(0f, c.R(0f, 180f), 0f));
                    break;
                }
                case SchoolPlan.PropKind.Planter:
                {
                    const float t = 0.14f;
                    foreach (int s in new[] { -1, 1 })
                    {
                        Cube(c, c.Brick, b.x, b.y, b.z + s * (b.d - t) / 2, b.w, b.h, t);
                        Cube(c, c.Brick, b.x + s * (b.w - t) / 2, b.y, b.z, t, b.h, b.d - 2 * t);
                    }
                    Cube(c, c.Wood, b.x, y0 + b.h - 0.12f, b.z, b.w - 2 * t, 0.06f, b.d - 2 * t); // đất
                    for (int k = 0; k < 22; k++)
                        Leaf(c, new Vector3(b.x + c.R(-1.1f, 1.1f), y0 + b.h + c.R(-0.08f, 0.35f), b.z + c.R(-0.4f, 0.4f)), c.R(0.13f, 0.24f));
                    break;
                }
                case SchoolPlan.PropKind.FlagBase:
                    Cube(c, c.Concrete, b.x, y0 + 0.11f, b.z, b.w, 0.22f, b.d);
                    Cube(c, c.Concrete, b.x, y0 + 0.335f, b.z, b.w * 0.6f, 0.23f, b.d * 0.6f);
                    break;
                case SchoolPlan.PropKind.FlagPole:
                    c.B.AddCylinder(c.Concrete, AirfieldMeshBuilder.ContentToUnity(b.x, y0, b.z), 0.07f, 0.045f, b.h, 8, 0, 0.3f);
                    Cube(c, c.Concrete, b.x, y0 + b.h + 0.06f, b.z, 0.14f, 0.14f, 0.14f, Quaternion.Euler(45f, 45f, 0f));
                    break;
            }
        }

        private static void Rails(Ctx c)
        {
            foreach (BoxPlacement b in SchoolPlan.Boxes)
            {
                if (b.mat != "metal" || b.part != "wall") continue;
                c.B.AddContentBox(c.Green, b);
                bool alongX = b.w > b.d;
                float len = alongX ? b.w : b.d, floor = b.y - 1.01f;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 0.75f));
                var face = alongX ? Vector3.forward : Vector3.right;
                // Thanh giữa và song chỉ là hình: tấm phẳng hai mặt cho rẻ.
                foreach (int side in new[] { -1, 1 })
                {
                    Decal(c, c.Green, new Vector3(b.x, floor + 0.5f, b.z), face * side, len, 0.06f, 0, false);
                    for (int i = 0; i <= n; i++)
                    {
                        float u = -len / 2 + 0.03f + i * (len - 0.06f) / n;
                        Decal(c, c.Green, new Vector3(b.x + (alongX ? u : 0f), floor + 0.475f, b.z + (alongX ? 0f : u)),
                            face * side, 0.04f, 0.95f, 0, false);
                    }
                }
            }
        }

        private static void RoofDetails(Ctx c)
        {
            // Hàng ngói âm dương chạy theo dốc, vài chỗ tuột.
            foreach (BoxPlacement b in SchoolPlan.Boxes)
            {
                if (b.mat != "roof") continue;
                Quaternion rot = MapLoader.BoxRotation(b);
                Vector3 center = AirfieldMeshBuilder.ContentToUnity(b.x, b.y, b.z);
                for (float u = -b.w / 2 + 0.15f; u < b.w / 2; u += 0.65f)
                {
                    float cut = c.Rng.Next(9) == 0 ? c.R(0.3f, 1.4f) : 0f;
                    c.B.AddBox(c.Roof, center + rot * new Vector3(u, b.h / 2 + 0.035f, 0f),
                        new Vector3(0.13f, 0.07f, b.d - cut), rot, 0, c.R(0f, 1f));
                }
            }
            const float ridge = SchoolPlan.Ceiling + SchoolPlan.SlabThick + 1.8f + 0.18f;
            Cube(c, c.Roof, -0.1f, ridge, 13f, 39.8f, 0.2f, 0.34f);
            Cube(c, c.Roof, -15f, ridge, -2.55f, 0.34f, 0.2f, 31.1f);

            // Đầu hồi tam giác.
            const float eave = SchoolPlan.Ceiling + SchoolPlan.SlabThick, top = eave + 1.8f;
            foreach (float x in new[] { -19.475f, 19.275f })
                Tri(c, new Vector3(x, eave, 8.4f), new Vector3(x, top, 13f), new Vector3(x, eave, 17.6f));
            Tri(c, new Vector3(-19.6f, eave, -17.475f), new Vector3(-15f, top, -17.475f), new Vector3(-10.4f, eave, -17.475f));
        }

        // Ngói mất (lộ li tô tối), ngói tuột lệch và đám rêu trên mái.
        private static void RoofDamage(Ctx c)
        {
            foreach (BoxPlacement b in SchoolPlan.Boxes)
            {
                if (b.mat != "roof") continue;
                Quaternion rot = MapLoader.BoxRotation(b);
                Vector3 center = AirfieldMeshBuilder.ContentToUnity(b.x, b.y, b.z);
                int n = Mathf.RoundToInt(b.w / 2.6f);
                for (int i = 0; i < n * 3; i++)
                {
                    float w = c.R(0.35f, 1.1f), d = c.R(0.3f, 0.9f);
                    // Chừa mép để không lơ lửng ngoài mái.
                    var at = new Vector3(c.R(-0.5f, 0.5f) * (b.w - 1.5f), b.h / 2, c.R(-0.4f, 0.4f) * b.d);
                    Vector3 p = center + rot * at, r = rot * Vector3.right * w / 2, f = rot * Vector3.forward * d / 2;
                    int kind = i % 3;
                    if (kind == 2)
                    {
                        // Tấm ngói tuột, kê nghiêng trên hàng ngói.
                        c.B.AddBox(c.Roof, p + rot * Vector3.up * 0.1f, new Vector3(0.32f, 0.04f, 0.42f),
                            rot * Quaternion.Euler(c.R(-8f, 8f), c.R(-35f, 35f), c.R(-8f, 8f)), 0, c.R(0f, 1f));
                        continue;
                    }
                    Vector3 lift = rot * Vector3.up * (0.078f + i * 0.0004f);
                    // Lỗ mất ngói là tứ giác méo; rêu là tứ giác xoay thoi cho khỏi vuông vức.
                    if (kind == 0) c.B.AddQuad(c.Wood, p + lift - r - f, p + lift - r * c.R(0.5f, 1f) + f,
                        p + lift + r + f * c.R(0.5f, 1f), p + lift + r - f, 0, c.R(0f, 1f));
                    else c.B.AddQuad(c.Green, p + lift - r, p + lift + f * c.R(0.4f, 1.2f), p + lift + r * c.R(0.4f, 1.2f),
                        p + lift - f, 0, c.R(0f, 1f));
                }
            }
        }

        // Bàn ghế gãy (không cao quá 0,5 m nên không cần khối va chạm), giấy và gạch vụn trong lớp.
        private static void Rubble(Ctx c)
        {
            var rooms = new[]
            {
                new Rect(-13.2f, 12.1f, 8.6f, 5f), new Rect(-0.8f, 12.1f, 7.5f, 5f), new Rect(7.5f, 12.1f, 7.5f, 5f),
                new Rect(-19f, -12.8f, 4.8f, 9.8f), new Rect(-19f, 1.4f, 4.8f, 15.5f),
            };
            foreach (float floor in new[] { SchoolPlan.Floor0, SchoolPlan.Floor1 })
            foreach (Rect room in rooms)
            {
                Vector3 At(float y) => new Vector3(c.R(room.xMin, room.xMax), floor + y, c.R(room.yMin, room.yMax));
                for (int i = 0; i < 2; i++)
                {
                    Vector3 p = At(0f);
                    float yaw = c.R(0f, 360f);
                    Quaternion q = Quaternion.Euler(0f, yaw, 0f);
                    // Mặt bàn gãy gác nghiêng, một chân rời, một mảnh ghế.
                    Cube(c, c.Wood, p.x, p.y + 0.16f, p.z, 0.9f, 0.05f, 0.45f, q * Quaternion.Euler(0f, 0f, c.R(14f, 22f)));
                    Cube(c, c.Wood, p.x + c.R(-0.5f, 0.5f), p.y + 0.04f, p.z + c.R(-0.5f, 0.5f), 0.62f, 0.06f, 0.06f,
                        Quaternion.Euler(0f, c.R(0f, 180f), 0f));
                    Cube(c, c.Wood, p.x + c.R(-0.7f, 0.7f), p.y + 0.15f, p.z + c.R(-0.7f, 0.7f), 0.4f, 0.3f, 0.05f,
                        q * Quaternion.Euler(c.R(35f, 60f), 0f, 0f));
                }
                for (int i = 0; i < 12; i++)
                {
                    Vector3 p = At(0.006f + i * 0.0003f);
                    Vector3 s = AirfieldMeshBuilder.ContentToUnity(p.x, p.y, p.z);
                    Quaternion q = Quaternion.Euler(0f, c.R(0f, 360f), 0f);
                    Vector3 r = q * Vector3.right * 0.11f, f = q * Vector3.forward * 0.15f;
                    c.B.AddQuad(c.Plaster, s - r - f, s - r + f, s + r + f, s + r - f, 0, c.R(0f, 1f));
                }
                Vector3 heap = At(0f);
                for (int i = 0; i < 7; i++)
                    Cube(c, i % 3 == 0 ? c.Concrete : c.Brick, heap.x + c.R(-0.6f, 0.6f), floor + 0.04f, heap.z + c.R(-0.4f, 0.4f),
                        c.R(0.1f, 0.24f), 0.08f, c.R(0.06f, 0.12f), Quaternion.Euler(c.R(-20f, 20f), c.R(0f, 180f), c.R(-20f, 20f)));
            }
        }

        private static void Tri(Ctx c, Vector3 a, Vector3 b, Vector3 d)
        {
            Vector3 ua = AirfieldMeshBuilder.ContentToUnity(a.x, a.y, a.z);
            Vector3 ub = AirfieldMeshBuilder.ContentToUnity(b.x, b.y, b.z);
            Vector3 ud = AirfieldMeshBuilder.ContentToUnity(d.x, d.y, d.z);
            c.B.AddQuad(c.Plaster, ua, ub, Vector3.Lerp(ub, ud, 0.02f), ud, 3, 0.4f, doubleSided: true);
        }

        private static void Leaf(Ctx c, Vector3 content, float size)
        {
            Vector3 p = AirfieldMeshBuilder.ContentToUnity(content.x, content.y, content.z);
            Quaternion q = Quaternion.Euler(c.R(-60f, 60f), c.R(0f, 360f), c.R(-45f, 45f));
            Vector3 r = q * Vector3.right * size * 0.6f, u = q * Vector3.up * size;
            c.B.AddQuad(c.Green, p - u, p - r, p + u, p + r, 0, c.R(0f, 1f), doubleSided: true);
        }

        /// <summary>Mảng dán phẳng lên mặt tường, normal hướng ra (content).</summary>
        private static void Decal(Ctx c, int slot, Vector3 center, Vector3 normal, float w, float h, int kind, bool ragged)
        {
            Vector3 p = AirfieldMeshBuilder.ContentToUnity(center.x, center.y, center.z);
            Vector3 n = AirfieldMeshBuilder.ContentToUnity(normal.x, normal.y, normal.z);
            Vector3 up = Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up;
            Vector3 right = Vector3.Cross(up, -n);
            if (!ragged)
            {
                Vector3 r = right * w / 2, u = up * h / 2;
                c.B.AddQuad(slot, p - r - u, p - r + u, p + r + u, p + r - u, kind, c.R(0f, 1f));
                return;
            }
            var ring = new Vector3[9];
            for (int i = 0; i < ring.Length; i++)
            {
                float a = -i * Mathf.PI * 2f / ring.Length;
                ring[i] = p + (right * Mathf.Cos(a) * w + up * Mathf.Sin(a) * h) * 0.5f * c.R(0.55f, 1.15f);
            }
            for (int i = 0; i < ring.Length; i += 2)
                c.B.AddQuad(slot, p, ring[i], ring[(i + 1) % ring.Length], ring[(i + 2) % ring.Length], kind, c.R(0f, 1f));
        }

        private static void Decay(Ctx c)
        {
            // Vữa bong lộ gạch trên các mảng tường đặc đủ lớn.
            foreach (BoxPlacement b in SchoolPlan.Boxes)
            {
                if (b.part != "wall" || b.mat != "brick") continue;
                bool alongX = b.w > b.d;
                float len = alongX ? b.w : b.d;
                if (len < 0.9f || c.Rng.Next(b.h < 1f ? 5 : 2) != 0) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    if (c.Rng.Next(3) == 0) continue;
                    float w = Mathf.Min(c.R(0.6f, 1.6f), len * 0.75f), h = Mathf.Min(c.R(0.4f, 1.1f), b.h * 0.75f);
                    float u = c.R(-1f, 1f) * Mathf.Max(0f, len / 2 - w * 0.6f);
                    float y = b.y + c.R(-1f, 1f) * Mathf.Max(0f, b.h / 2 - h * 0.6f);
                    Vector3 n = alongX ? new Vector3(0f, 0f, side) : new Vector3(side, 0f, 0f);
                    Vector3 p = new Vector3(b.x + (alongX ? u : 0f), y, b.z + (alongX ? 0f : u)) + n * ((alongX ? b.d : b.w) / 2 + 0.006f);
                    Decal(c, c.Brick, p, n, w, h, 1, true);
                }
            }

            Blackboards(c);

            // Dây leo bò từ chân tường lên.
            Vine(c, new Vector3(-19.62f, 0f, -15.5f), Vector3.left, 6.4f);
            Vine(c, new Vector3(-19.62f, 0f, 6.4f), Vector3.left, 5.2f);
            Vine(c, new Vector3(-14.6f, 0f, 17.62f), Vector3.forward, 6.2f);
            Vine(c, new Vector3(16.4f, 0f, 17.62f), Vector3.forward, 5f);
            Vine(c, new Vector3(-17.8f, 0f, -17.62f), Vector3.back, 6.6f);
            Vine(c, new Vector3(0.2f, 0f, 8.38f), Vector3.back, 5.6f);
            Vine(c, new Vector3(19.25f, 0f, 8.38f), Vector3.back, 4.4f);
            Vine(c, new Vector3(-7f, 0f, -17.34f), Vector3.forward, 2.2f);
            Vine(c, new Vector3(13f, 0f, -17.34f), Vector3.forward, 2.2f);
            Vine(c, new Vector3(19.14f, 0f, 3f), Vector3.left, 2.2f);

            // Cụm cỏ mọc chân tường và mảnh vữa rơi (dán sát nền, không va chạm).
            for (int i = 0; i < 28; i++)
            {
                Vector3 p = i % 3 == 0 ? new Vector3(c.R(-9.8f, 18.8f), 0.03f, c.R(-17.2f, -16.6f))
                    : i % 3 == 1 ? new Vector3(c.R(18.5f, 19f), 0.03f, c.R(-16.5f, 8f))
                    : new Vector3(c.R(-9.8f, 18.8f), 0.03f, c.R(-17f, 8f));
                for (int k = 0; k < 5; k++)
                {
                    Vector3 q = p + new Vector3(c.R(-0.15f, 0.15f), 0f, c.R(-0.15f, 0.15f));
                    Vector3 foot = AirfieldMeshBuilder.ContentToUnity(q.x, q.y, q.z);
                    Vector3 side = Quaternion.Euler(0f, c.R(0f, 360f), 0f) * Vector3.right * 0.025f;
                    Vector3 tip = foot + new Vector3(c.R(-0.08f, 0.08f), c.R(0.1f, 0.24f), c.R(-0.08f, 0.08f));
                    c.B.AddQuad(c.Green, foot - side, tip, tip + side * 0.2f, foot + side, 0, 0.5f, doubleSided: true);
                }
            }
            for (int i = 0; i < 36; i++)
            {
                bool north = i % 2 == 0;
                var p = north
                    ? new Vector3(c.R(-19f, 19f), SchoolPlan.Floor0 + 0.02f, c.R(8.8f, 11.3f))
                    : new Vector3(c.R(-13.4f, -10.8f), SchoolPlan.Floor0 + 0.02f, c.R(-17f, 8f));
                Cube(c, i % 3 == 0 ? c.Brick : i % 3 == 1 ? c.Plaster : c.Wood, p.x, p.y, p.z, c.R(0.06f, 0.24f), 0.03f,
                    c.R(0.05f, 0.14f), Quaternion.Euler(0f, c.R(0f, 180f), 0f));
            }
        }

        private static void Blackboards(Ctx c)
        {
            // (x của vách, phía nhìn, tâm z)
            var walls = new[] { (-13.675f, 1f, 14.55f), (-1.2f, 1f, 14.55f), (7.1f, 1f, 14.55f) };
            foreach (float floor in new[] { SchoolPlan.Floor0, SchoolPlan.Floor1 })
            {
                foreach (var (x, side, z) in walls) Board(false, x, side, z, floor);
                Board(true, -13.2f, 1f, -16.5f, floor);
            }

            void Board(bool alongX, float at, float side, float center, float floor)
            {
                float v = at + side * (SchoolPlan.Wall / 2 + 0.02f), y = floor + 1.65f;
                WallCube(c, c.Green, alongX, center, y, v, 3.4f, 1.25f, 0.03f);
                foreach (int s in new[] { -1, 1 })
                {
                    WallCube(c, c.Wood, alongX, center, y + s * 0.66f, v, 3.54f, 0.07f, 0.06f);
                    WallCube(c, c.Wood, alongX, center + s * 1.74f, y, v, 0.07f, 1.25f, 0.06f);
                }
                WallCube(c, c.Wood, alongX, center, y - 0.72f, v + side * 0.04f, 3.4f, 0.04f, 0.12f);
                // Vài vệt phấn mờ còn sót.
                Vector3 n = alongX ? new Vector3(0f, 0f, side) : new Vector3(side, 0f, 0f);
                for (int row = 0; row < 3; row++)
                for (float u = -1.4f; u < c.R(-0.2f, 1.2f); u += c.R(0.25f, 0.5f))
                {
                    float w = v + side * 0.018f;
                    Vector3 p = alongX ? new Vector3(center + u, y + 0.35f - row * 0.27f, w) : new Vector3(w, y + 0.35f - row * 0.27f, center + u);
                    Decal(c, c.Concrete, p, n, c.R(0.06f, 0.18f), 0.025f, 0, false);
                }
            }
        }

        private static void Vine(Ctx c, Vector3 foot, Vector3 normal, float height)
        {
            Vector3 along = new Vector3(normal.z, 0f, normal.x);
            for (int stem = 0; stem < 2; stem++) // 2 thân
            {
                Vector3 p = foot + along * c.R(-0.4f, 0.4f) + normal * 0.02f;
                float top = height * c.R(0.55f, 1f);
                while (p.y < top)
                {
                    Vector3 next = p + Vector3.up * c.R(0.35f, 0.7f) + along * c.R(-0.35f, 0.35f);
                    Vector3 s0 = AirfieldMeshBuilder.ContentToUnity(p.x, p.y, p.z), s1 = AirfieldMeshBuilder.ContentToUnity(next.x, next.y, next.z);
                    Vector3 half = AirfieldMeshBuilder.ContentToUnity(along.x, along.y, along.z) * 0.018f;
                    c.B.AddQuad(c.Wood, s0 - half, s1 - half, s1 + half, s0 + half, 0, 0.2f, doubleSided: true);
                    float spread = 0.25f + 0.35f * (1f - p.y / height);
                    for (int k = 0; k < 4; k++)
                        Leaf(c, Vector3.Lerp(p, next, c.R(0f, 1f)) + along * c.R(-spread, spread) + normal * c.R(0.02f, 0.1f), c.R(0.1f, 0.18f));
                    p = next;
                }
            }
        }
    }
}
