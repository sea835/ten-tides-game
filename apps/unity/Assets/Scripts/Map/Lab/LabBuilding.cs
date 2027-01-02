using System.Collections.Generic;
using TenTides.Map.Airfield;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map.Lab
{
    /// <summary>
    /// Hình khu nghiên cứu: 7 draw call cho nhà (vỏ, khung, kính, đèn; gạch men, sàn, máy móc) + 1 cho máy phát.
    /// Lưới tầng trệt sẫm đi khi mất điện (tầng trệt kín nhưng ánh sáng môi trường vẫn lọt).
    /// </summary>
    public static class LabBuilding
    {
        public const int MaxTriangles = 26000;
        public const int MaxDrawCalls = 8;

        private const float C = LabBoxes.CeilingY, U = LabBoxes.UpperY, Top = LabBoxes.RoofY;

        private sealed class B
        {
            public AirfieldMeshBuilder Out = new AirfieldMeshBuilder(), In = new AirfieldMeshBuilder();
            public int Shell, Frame, Glass, Lamp, Tile, Floor, Metal;

            public void Cube(AirfieldMeshBuilder m, int slot, float x, float y, float z, float w, float h, float d, int kind = 0) =>
                m.AddBox(slot, new Vector3(-x, y, z), new Vector3(w, h, d), Quaternion.identity, kind,
                    Mathf.Repeat(x * 0.37f + z * 0.61f + y, 1f));

            public void S(float x, float y, float z, float w, float h, float d) => Cube(Out, Shell, x, y, z, w, h, d, 2);
            public void F(float x, float y, float z, float w, float h, float d) => Cube(Out, Frame, x, y, z, w, h, d, 7);
            public void G(float x, float y, float z, float w, float h, float d) => Cube(Out, Glass, x, y, z, w, h, d);
            public void T(float x, float y, float z, float w, float h, float d) => Cube(In, Tile, x, y, z, w, h, d);
            public void Fl(float x, float y, float z, float w, float h, float d) => Cube(In, Floor, x, y, z, w, h, d, 2);
            public void M(float x, float y, float z, float w, float h, float d) => Cube(In, Metal, x, y, z, w, h, d, 7);

            public void L(LabLamp lamp, float x, float y, float z, float w, float h, float d) =>
                Out.AddBoxConstUV(Lamp, new Vector3(-x, y, z), new Vector3(w, h, d), Quaternion.identity,
                    new Vector2(((int)lamp + 0.5f) / 8f, 0.125f), 0, 0f);

            /// <summary>Tuyết: lấy texel trắng ở góc vân tường ngoài.</summary>
            public void Snow(float x, float y, float z, float w, float h, float d) =>
                Out.AddBoxConstUV(Shell, new Vector3(-x, y, z), new Vector3(w, h, d), Quaternion.identity, new Vector2(0.992f, 0.992f), 0, 0f);

            /// <summary>Màn hình quay mặt về hướng (nx, nz) nội dung; kind: 0..5 trong bảng màn hình.</summary>
            public void Screen(int kind, float x, float y, float z, float w, float h, float nx, float nz)
            {
                var n = new Vector3(-nx, 0f, nz);
                Vector3 r = Vector3.Cross(Vector3.up, -n) * (w * 0.5f), up = Vector3.up * (h * 0.5f);
                var c = new Vector3(-x, y, z);
                float u = (kind % 2) * 0.5f, v = 0.25f + (kind / 2) * 0.25f, e = 0.004f;
                Out.AddQuadUV(Lamp, c - r - up, c - r + up, c + r + up, c + r - up,
                    new Vector2(u + e, v + e), new Vector2(u + e, v + 0.25f - e), new Vector2(u + 0.5f - e, v + 0.25f - e),
                    new Vector2(u + 0.5f - e, v + e), 0, 0f);
            }

            public void Tank(float x, float y, float z, float r, float h)
            {
                var at = new Vector3(-x, y, z);
                Out.AddCylinder(Glass, at, r, r, h, 14, 0, 0.3f, capBot: false);
                In.AddCylinder(Metal, at + Vector3.down * 0.1f, r + 0.05f, r + 0.05f, 0.12f, 14, 7, 0.5f);
                In.AddCylinder(Metal, at + Vector3.up * h, r + 0.05f, r + 0.05f, 0.12f, 14, 7, 0.5f);
            }
        }

        /// <summary>Dựng hình (không gồm máy phát). <paramref name="state"/> nhận vật liệu để bật tắt điện.</summary>
        internal static GameObject Build(Transform parent, LabStructure state, LoadedMap loaded,
            IReadOnlyDictionary<string, Material> surfaceMaterials)
        {
            var mats = new AirfieldMaterials(AirfieldMaterials.Wrap(surfaceMaterials), loaded);
            var root = new GameObject("LabBuilding");
            root.layer = parent != null ? parent.gameObject.layer : 0;
            if (parent != null) root.transform.SetParent(parent, false);

            Material Painted(string key, string baseMat, Texture2D map, Color color, float smoothness, float metallic, float metres)
            {
                Material m = mats.CreatePaintedSurface("lab" + key, baseMat, map, color, smoothness, metallic,
                    macroStrength: 0.05f, dirtStrength: 0.25f, streakStrength: 0.08f, edgeWear: 0f);
                m.SetTextureScale("_BaseMap", Vector2.one * (MapLoader.SurfaceTileMeters / metres)); // vật liệu gốc có tiling riêng
                return m;
            }
            Material tile = Painted("Tile", "plaster", LabTextures.Tile(loaded), new Color(0.84f, 0.86f, 0.85f), 0.38f, 0f, 4f);
            Material facade = Painted("Facade", "plaster", LabTextures.Facade(loaded), new Color(0.9f, 0.9f, 0.9f), 0.12f, 0f, 8f);
            Material paint = Painted("Paint", "metal", LabTextures.Paint2m(loaded), new Color(0.72f, 0.76f, 0.78f), 0.22f, 0.1f, 2f);
            var floor = new Material(mats.Surface("concrete", "#646b70")) { name = "Lab_Floor" };
            floor.SetFloat("_TT_PuddleAccept", 0f); // trong nhà: mưa không đọng vũng
            loaded?.TrackAsset(floor);
            Material metal = mats.Surface("metal", "#5b656d");
            Material lamps = mats.EmissivePalette("labLamps", null, Color.white);

            var b = new B();
            b.Shell = b.Out.AddSlot(facade);
            b.Frame = b.Out.AddSlot(paint);
            b.Glass = b.Out.AddSlot(mats.Glass());
            b.Lamp = b.Out.AddSlot(lamps);
            b.Tile = b.In.AddSlot(tile);
            b.Floor = b.In.AddSlot(floor);
            b.Metal = b.In.AddSlot(metal);

            Shell(b);
            Facade(b);
            Corridors(b);
            Bay(b);
            Rooms(b);
            Upper(b);
            Props(b);
            Clutter(b);

            GameObject shell = b.Out.Emit(root.transform, "LabShell", loaded, root.layer);
            GameObject inside = b.In.Emit(root.transform, "LabInterior", loaded, root.layer);
            if (state != null) state.BindMaterials(lamps, shell.GetComponent<MeshRenderer>(), inside.GetComponent<MeshRenderer>(), loaded);
            return root;
        }

        /// <summary>Vẽ các khối va chạm theo vật liệu; nền, trần, ốp gạch tường ngoài.</summary>
        private static void Shell(B b)
        {
            var boxes = LabBoxes.Boxes;
            for (int i = 0; i < boxes.Count; i++)
            {
                BoxPlacement x = boxes[i];
                float y0 = x.y - x.h * 0.5f;
                switch (LabBoxes.Vis(i))
                {
                    case LabVis.Outer:
                    case LabVis.Shell: b.S(x.x, x.y, x.z, x.w, x.h, x.d); break;
                    case LabVis.Tile: b.T(x.x, x.y, x.z, x.w, x.h, x.d); break;
                    case LabVis.Metal:
                        b.M(x.x, x.y, x.z, x.w, x.h, x.d);
                        break;
                }
                if (x.part == "floor")
                {
                    b.S(x.x, x.y, x.z, x.w, x.h, x.d);
                    b.Fl(x.x, C - 0.006f, x.z, x.w - 0.02f, 0.01f, x.d - 0.02f); // trần tầng trệt
                    b.F(x.x, U + 0.004f, x.z, x.w, 0.008f, x.d);                 // sàn tầng trên sơn bẩn
                }
                // Ốp gạch mặt trong tường ngoài tầng trệt.
                if (LabBoxes.Vis(i) == LabVis.Outer && y0 < C - 0.1f)
                {
                    if (x.w > x.d) b.T(x.x, x.y, x.z - Mathf.Sign(x.z) * (x.d * 0.5f + 0.006f), Mathf.Min(x.w, 39.2f), x.h, 0.012f);
                    else b.T(x.x - Mathf.Sign(x.x) * (x.w * 0.5f + 0.006f), x.y, x.z, 0.012f, x.h, x.d);
                }
            }
            b.Fl(0f, -0.13f, 0f, 40f, 0.3f, 24f); // cao hơn đất 2 cm để khỏi chớp
            b.F(0f, Top - 0.006f, 0f, 39.2f, 0.01f, 23.2f);  // trần sơn tầng trên
            b.Snow(0f, Top + 0.305f, 0f, 39.6f, 0.01f, 23.6f); // mái phủ tuyết
        }

        private static void Facade(B b)
        {
            // Chân tường, gờ tầng, mũ mái.
            foreach (float s in new[] { -1f, 1f })
            {
                if (s < 0)
                {
                    b.F(-16.55f, 0.25f, -12.04f, 6.9f, 0.5f, 0.08f);
                    b.F(-5.8f, 0.25f, -12.04f, 8.6f, 0.5f, 0.08f);
                    b.F(10.75f, 0.25f, -12.04f, 18.5f, 0.5f, 0.08f);
                }
                else
                {
                    b.F(-4.95f, 0.25f, 12.04f, 30.1f, 0.5f, 0.08f);
                    b.F(16.55f, 0.25f, 12.04f, 6.9f, 0.5f, 0.08f);
                }
                b.F(s * 20.04f, 0.25f, 0f, 0.08f, 0.5f, 24f);
                b.S(0f, 3.45f, s * 12.07f, 40.3f, 0.22f, 0.12f);
                b.S(s * 20.07f, 3.45f, 0f, 0.12f, 0.22f, 24.3f);
                b.S(0f, 7.55f, s * 11.9f, 40.2f, 0.5f, 0.2f);
                b.S(s * 19.9f, 7.55f, 0f, 0.2f, 0.5f, 23.6f);
                b.F(0f, 7.83f, s * 11.9f, 40.3f, 0.07f, 0.28f);
                b.F(s * 19.9f, 7.83f, 0f, 0.28f, 0.07f, 23.6f);
            }

            // Kính và song cửa tầng trên.
            foreach (float s in new[] { -1f, 1f })
            {
                float z = s * 11.8f;
                foreach ((float a, float c) in new[] { (-19f, -12.5f), (-11.5f, -4.5f), (-3.5f, 3.5f), (4.5f, 11.5f), (12.5f, 19f) })
                {
                    // Mặt +z chừa cửa ra cầu thang ngoài.
                    if (s > 0 && a < -10f && c > -8f) { Window(b, a, -9.6f, z, true); Window(b, -6.4f, c, z, true); }
                    else Window(b, a, c, z, true);
                }
                foreach ((float a, float c) in new[] { (-10.6f, -4.5f), (-3.5f, 3.5f), (4.5f, 10.6f) }) Window(b, a, c, s * 19.8f, false);
            }

            // Khung cửa, cánh trượt đã mở (chỉ hình), mái hiên.
            Entrance(b, -11.6f, -1f);
            Entrance(b, 0f, -1f);
            Entrance(b, 11.6f, 1f);

            // Cửa tầng trên + tay vịn cầu thang ngoài.
            b.F(-9.22f, 4.75f, 11.8f, 0.08f, 2.3f, 0.46f);
            b.F(-6.78f, 4.75f, 11.8f, 0.08f, 2.3f, 0.46f);
            b.F(-8f, 5.94f, 11.8f, 2.4f, 0.08f, 0.46f);
            foreach (float y in new[] { 4.55f, 4.05f })
            {
                b.F(-8f, y, 14.12f, 2.4f, 0.07f, 0.07f);
                b.F(-9.12f, y, 13f, 0.07f, 0.07f, 2.1f);
            }
            for (int i = 0; i <= 4; i++) b.F(-9.12f + i * 0.59f, 4.1f, 14.12f, 0.06f, 1f, 0.06f);
            var lo = new Vector3(2f, 1.3f, 14.14f);
            var hi = new Vector3(6.8f, 4.9f, 14.14f);
            b.Out.AddBeam(b.Frame, lo, hi, 0.07f, 0.07f, 7, 0.2f);
            for (int i = 0; i < 12; i += 2)
            {
                b.F(-2.2f - i * 0.4f, (i + 1) * 0.3f + 0.5f, 14.14f, 0.05f, 1f, 0.05f);
                b.F(-2.2f - i * 0.4f, (i + 1) * 0.3f + 0.01f, 13.1f, 0.38f, 0.02f, 2.2f); // mũi bậc
            }
            foreach (float x in new[] { -9f, -7f }) b.F(x, 1.65f, 14f, 0.14f, 3.3f, 0.14f);

            Damage(b);

            // Thiết bị trên mái.
            foreach ((float x, float z) in new[] { (-12f, -4f), (-8f, -4f), (10f, 5f) })
            {
                b.F(x, 7.75f, z, 2.2f, 0.9f, 1.6f);
                b.S(x, 8.25f, z, 2.4f, 0.1f, 1.8f);
            }
            b.F(14f, 8.4f, -6f, 0.7f, 2.2f, 0.7f);
        }

        /// <summary>Đường ống, điều hoà, cửa gió, tuyết, mái hiên cửa chính, biển hình khối.</summary>
        private static void Damage(B b)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                // Ống thoát nước, ống dọc tường bên.
                foreach (float x in new[] { -17.6f, -6.5f, 6.5f, 17.6f })
                {
                    b.Out.AddCylinder(b.Frame, new Vector3(-x, 0.1f, s * 12.14f), 0.08f, 0.08f, 7.4f, 8, 7, 0.4f);
                    b.F(x, 7.55f, s * 12.12f, 0.24f, 0.24f, 0.22f);
                    for (float y = 1f; y < 7f; y += 2.2f) b.F(x, y, s * 12.08f, 0.22f, 0.06f, 0.16f);
                }
                foreach (float y in new[] { 2.75f, 3.0f })
                    b.Out.AddBeam(b.Frame, new Vector3(-s * 20.14f, y, -11.5f), new Vector3(-s * 20.14f, y, 11.5f), 0.11f, 0.11f, 7, 0.3f);
                for (float z = -10f; z <= 10f; z += 4f) b.F(s * 20.07f, 2.87f, z, 0.16f, 0.42f, 0.07f);

                // Cục điều hoà trên trụ giữa hai ô kính.
                foreach (float x in new[] { -12f, 4f, 12f })
                {
                    float at = x * s;
                    b.F(at, 5.05f, s * 12.18f, 0.9f, 0.6f, 0.34f);
                    b.L(LabLamp.Dark, at - 0.16f, 5.05f, s * 12.36f, 0.42f, 0.42f, 0.015f);
                    b.F(at - 0.16f, 5.05f, s * 12.37f, 0.46f, 0.035f, 0.01f);
                    b.F(at - 0.16f, 5.05f, s * 12.37f, 0.035f, 0.46f, 0.01f);
                    b.Snow(at, 5.38f, s * 12.18f, 0.94f, 0.07f, 0.38f);
                }
                // Tuyết trên gờ tầng và mũ tường.
                b.Snow(0f, 3.6f, s * 12.07f, 40.3f, 0.07f, 0.13f);
                b.Snow(0f, 7.9f, s * 11.9f, 40.3f, 0.07f, 0.3f);
                b.Snow(s * 19.9f, 7.9f, 0f, 0.3f, 0.07f, 23.5f);

                // Cửa hút gió sát đất.
                foreach (float x in new[] { -15f, 8f })
                {
                    float at = x * -s;
                    b.L(LabLamp.Dark, at, 1.3f, s * 12.012f, 1.3f, 0.7f, 0.012f);
                    for (int i = 0; i < 5; i++) b.F(at, 1.04f + i * 0.13f, s * 12.04f, 1.36f, 0.05f, 0.06f);
                }
            }

            // Mái hiên lớn cửa chính, hai cột.
            b.S(0f, 3.08f, -13.15f, 5.6f, 0.16f, 2.3f);
            b.Snow(0f, 3.2f, -13.15f, 5.5f, 0.08f, 2.2f);
            b.F(0f, 2.98f, -14.28f, 5.7f, 0.14f, 0.08f);
            foreach (float x in new[] { -2.4f, 2.4f })
            {
                b.F(x, 1.5f, -14.1f, 0.2f, 3f, 0.2f);
                b.F(x, 0.08f, -14.1f, 0.34f, 0.16f, 0.34f);
            }
            // Biển hiệu chỉ có hình khối.
            b.F(0f, 3.62f, -14.2f, 3f, 0.72f, 0.1f);
            b.Snow(0f, 4.02f, -14.2f, 3.04f, 0.08f, 0.16f);
            b.L(LabLamp.Cyan, -1.05f, 3.62f, -14.26f, 0.42f, 0.42f, 0.012f);
            b.L(LabLamp.Dark, -1.05f, 3.62f, -14.27f, 0.2f, 0.2f, 0.012f);
            for (int i = 0; i < 3; i++) b.Snow(0.3f, 3.79f - i * 0.17f, -14.25f, 1.7f - i * 0.45f, 0.07f, 0.012f);
        }

        /// <summary>Ô kính giữa hai trụ, a..c là toạ độ dọc tường, at là tim tường.</summary>
        private static void Window(B b, float a, float c, float at, bool alongX)
        {
            void Bar(bool glass, float along, float y, float len, float h, float t)
            {
                float x = alongX ? along : at, z = alongX ? at : along;
                float w = alongX ? len : t, d = alongX ? t : len;
                if (glass) b.G(x, y, z, w, h, d); else b.F(x, y, z, w, h, d);
            }
            float mid = (a + c) * 0.5f, width = c - a;
            Bar(false, mid, 4.52f, width, 0.07f, 0.48f);
            Bar(false, mid, 5.88f, width, 0.07f, 0.48f);
            int n = Mathf.Max(1, Mathf.RoundToInt(width / 1.6f));
            float step = (width - 0.06f) / n;
            for (int i = 0; i <= n; i++) Bar(false, a + 0.03f + i * step, 5.2f, 0.06f, 1.4f, 0.12f);
            for (int i = 0; i < n; i++)
            {
                float l = a + 0.03f + i * step, r = l + step;
                if (Mathf.Abs(Mathf.RoundToInt(a * 3f + at) + i * 5) % 7 != 0) { Bar(true, (l + r) * 0.5f, 5.2f, step, 1.4f, 0.03f); continue; }
                // Ô vỡ: chỉ còn mảnh răng cưa bám khung.
                Vector3 V(float along, float y) => alongX ? new Vector3(-along, y, at) : new Vector3(-at, y, along);
                b.Out.AddQuad(b.Glass, V(l, 4.5f), V(l, 5.35f), V(l + step * 0.18f, 4.95f), V(l + step * 0.55f, 4.5f), 0, 0f, true);
                b.Out.AddQuad(b.Glass, V(r - step * 0.5f, 5.9f), V(r, 5.9f), V(r, 5.25f), V(r - step * 0.22f, 5.55f), 0, 0f, true);
            }
            if (Mathf.Abs(at) > 11f)
            {
                float edge = at + Mathf.Sign(at) * 0.26f;
                b.Snow(alongX ? mid : edge, 4.58f, alongX ? edge : mid, alongX ? width : 0.14f, 0.06f, alongX ? 0.14f : width);
            }
        }

        private static void Entrance(B b, float x, float side)
        {
            float z = side * 11.8f, face = side * 12.08f;
            foreach (float s in new[] { -1f, 1f })
            {
                b.F(x + s * 1.54f, 1.3f, z, 0.09f, 2.6f, 0.52f);
                b.F(x + s * 2.25f, 1.28f, face, 1.35f, 2.5f, 0.07f);     // cánh trượt ép vào tường
                b.G(x + s * 2.25f, 1.7f, face + side * 0.04f, 0.5f, 0.8f, 0.012f);
            }
            b.F(x, 2.66f, z, 3.2f, 0.12f, 0.52f);
            b.F(x, 2.62f, face, 5.9f, 0.1f, 0.16f);
            if (x != 0f) // cửa chính có mái hiên lớn riêng
            {
                b.S(x, 3.02f, side * 12.55f, 4f, 0.14f, 1.1f);
                b.Snow(x, 3.13f, side * 12.55f, 3.9f, 0.08f, 1f);
            }
            b.L(LabLamp.White, x, 2.94f, side * 12.55f, 1.4f, 0.03f, 0.22f);
            b.L(LabLamp.Green, x + 1.9f, 1.5f, face + side * 0.05f, 0.1f, 0.16f, 0.03f);
            b.L(LabLamp.Red, x, 2.8f, z - side * 0.27f, 0.5f, 0.1f, 0.04f); // đèn thoát hiểm phía trong
        }

        private static void Corridors(B b)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * 11.6f;
                // Ống, máng cáp có thanh đỡ.
                b.M(x - 1.25f, 3.08f, 0f, 0.16f, 0.16f, 23.1f);
                b.M(x - 0.98f, 3.12f, 0f, 0.09f, 0.09f, 23.1f);
                b.M(x + 0.72f, 3.04f, 0f, 0.05f, 0.08f, 23.1f);
                b.M(x + 1.18f, 3.04f, 0f, 0.05f, 0.08f, 23.1f);
                for (float z = -11.2f; z < 11.5f; z += 0.9f) b.M(x + 0.95f, 3.02f, z, 0.46f, 0.025f, 0.08f);
                for (float z = -10.5f; z < 11.5f; z += 3f)
                {
                    b.M(x - 1.14f, 3.23f, z, 0.5f, 0.05f, 0.08f);
                    b.M(x + 0.95f, 3.19f, z, 0.04f, 0.22f, 0.04f);
                }
                for (float z = -9.5f; z < 11f; z += 4.6f) b.L(LabLamp.White, x - 0.15f, 3.27f, z, 0.3f, 0.04f, 1.5f);
                // Vạch khẩn: đèn đỏ thấp hai bên để mất điện vẫn lần được lối đi.
                for (float z = -10f; z < 11f; z += 4f)
                {
                    b.L(LabLamp.Red, x - 1.58f, 0.22f, z, 0.03f, 0.05f, 0.45f);
                    b.L(LabLamp.Red, x + 1.58f, 0.22f, z + 2f, 0.03f, 0.05f, 0.45f);
                }
                // Dải dẫn đường trên sàn.
                b.M(x, 0.024f, 0f, 0.08f, 0.01f, 22.8f);
            }
            // Khung thép quanh các cửa trong.
            foreach ((float x, float z, float w) in new[]
                     {
                         (-13.35f, -7f, 2.4f), (-13.35f, 7f, 2.4f), (13.35f, -3.8f, 2.4f), (13.35f, 7f, 2.4f),
                         (-9.85f, -7.8f, 2.4f), (-9.85f, -3f, 3f), (-9.85f, 9f, 2.4f), (9.85f, -8.8f, 2.4f), (9.85f, 3f, 3f),
                         (-6.15f, -3f, 3f), (6.15f, 3f, 3f),
                     })
            {
                b.M(x, 1.3f, z - w * 0.5f, 0.36f, 2.6f, 0.07f);
                b.M(x, 1.3f, z + w * 0.5f, 0.36f, 2.6f, 0.07f);
                b.M(x, 2.62f, z, 0.36f, 0.08f, w + 0.07f);
                b.L(LabLamp.Red, x, 2.74f, z, 0.38f, 0.06f, 0.3f);
            }
            // Lối vào giữa.
            b.L(LabLamp.White, 0f, 3.27f, -8.8f, 0.3f, 0.04f, 1.8f);
            b.M(0f, 0.024f, -8.9f, 0.08f, 0.01f, 5.2f);
            foreach (float s in new[] { -1f, 1f })
            {
                b.L(LabLamp.Red, s * 1.47f, 0.22f, -8f, 0.03f, 0.05f, 0.45f);
                b.M(s * 1.4f, 3.05f, -8.9f, 0.1f, 0.1f, 5.3f);
            }
        }

        private static void Bay(B b)
        {
            // Sàn đánh dấu chỗ cờ.
            foreach (float s in new[] { -1f, 1f })
            {
                b.M(s * 2.4f, 0.025f, 0f, 0.14f, 0.012f, 4.94f);
                b.M(0f, 0.025f, s * 2.4f, 4.66f, 0.012f, 0.14f);
            }

            // Hai cụm máy: bệ tủ, ba ống kính đựng mẫu, nắp thiết bị (lấp đúng khối 1,4 × 2,2 × 5,2).
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * 4.4f;
                b.M(x, 0.45f, 0f, 1.4f, 0.9f, 5.2f);
                b.M(x, 2.05f, 0f, 1.4f, 0.3f, 5.2f);
                foreach (float z in new[] { -2.5f, -0.85f, 0.85f, 2.5f }) b.M(x, 1.45f, z, 1.3f, 1.1f, 0.18f);
                foreach (float z in new[] { -1.68f, 0f, 1.68f })
                {
                    b.Tank(x, 1f, z, 0.48f, 0.8f);
                    b.L(LabLamp.Cyan, x, 1.01f, z, 0.5f, 0.06f, 0.5f);
                    b.Screen(z < -1f ? 1 : z > 1f ? (s < 0 ? 4 : 0) : 2, x - s * 0.712f, 0.62f, z, 0.64f, 0.34f, -s, 0f);
                    b.L(LabLamp.Green, x - s * 0.71f, 0.3f, z + 0.5f, 0.02f, 0.06f, 0.12f);
                }
            }

            // Dầm cầu trục và tay gắp treo (trên tầm đầu), ống đứng ở góc.
            foreach (float z in new[] { -2.2f, 2.2f }) b.M(0f, 6.5f, z, 12.5f, 0.3f, 0.2f);
            b.M(0.8f, 6.3f, 0f, 0.35f, 0.2f, 4.6f);
            b.M(0.8f, 5.6f, 0f, 0.18f, 1.2f, 0.18f);
            b.M(0.8f, 4.95f, 0f, 0.5f, 0.24f, 0.5f);
            b.M(0.62f, 4.7f, 0f, 0.07f, 0.34f, 0.12f);
            b.M(0.98f, 4.7f, 0f, 0.07f, 0.34f, 0.12f);
            foreach (float x in new[] { -5.75f, 5.75f })
                foreach (float z in new[] { -5.75f, 5.75f })
                {
                    b.M(x, 3.5f, z, 0.22f, 7f, 0.22f);
                    b.M(x, 3.5f, z - Mathf.Sign(z) * 0.32f, 0.1f, 7f, 0.1f);
                }
            foreach (float y in new[] { 3.05f, 6.7f })
                foreach (float s in new[] { -1f, 1f })
                {
                    b.M(s * 5.86f, y, 0f, 0.1f, 0.14f, 11.4f);
                    b.M(0f, y, s * 5.86f, 11.4f, 0.14f, 0.1f);
                }

            // Màn hình lớn trên tường nam và đèn trần cao.
            b.M(0f, 2.1f, 5.95f, 4.4f, 1.6f, 0.08f);
            for (int i = 0; i < 3; i++) b.Screen(i * 2, -1.45f + i * 1.45f, 2.1f, 5.9f, 1.32f, 1.38f, 0f, -1f);
            foreach (float x in new[] { -3f, 3f })
                foreach (float z in new[] { -3f, 3f }) b.L(LabLamp.White, x, 6.96f, z, 1.4f, 0.05f, 1.4f);
            foreach (float s in new[] { -1f, 1f })
            {
                b.L(LabLamp.Red, s * 5.96f, 2.75f, -s * 0.5f, 0.05f, 0.14f, 0.6f);
                b.L(LabLamp.Red, s * 2.5f, 0.22f, -5.96f, 0.45f, 0.05f, 0.03f);
                b.L(LabLamp.Red, s * 2.5f, 0.22f, 5.96f, 0.45f, 0.05f, 0.03f);
            }
        }

        private static void Rooms(B b)
        {
            // Tủ máy chủ: thân, khe máy, đèn trạng thái.
            foreach (float z in new[] { -9.8f, -4f, -1.8f })
            {
                b.M(-17f, 1.1f, z, 3.6f, 2.2f, 0.8f);
                foreach (float s in new[] { -1f, 1f })
                    for (int i = 0; i < 5; i++)
                    {
                        float x = -18.44f + i * 0.72f;
                        b.M(x, 1.1f, z + s * 0.41f, 0.62f, 1.96f, 0.02f);
                        for (int j = 0; j < 4; j++)
                            b.L((i + j) % 3 == 0 ? LabLamp.Cyan : LabLamp.Green, x - 0.18f + (i * j % 3) * 0.12f,
                                0.4f + j * 0.46f, z + s * 0.425f, 0.07f, 0.03f, 0.01f);
                    }
            }
            // Phòng lạnh: tủ đông cửa kính, dàn lạnh trần.
            foreach (float z in new[] { 2f, 4.2f, 10f })
            {
                b.M(-17f, 1f, z, 3.6f, 2f, 0.7f);
                for (int i = 0; i < 4; i++)
                {
                    b.G(-18.35f + i * 0.9f, 1.05f, z - 0.37f, 0.8f, 1.6f, 0.02f);
                    b.M(-18.35f + i * 0.9f + 0.3f, 1.05f, z - 0.4f, 0.04f, 0.5f, 0.04f);
                }
                b.L(LabLamp.Cyan, -17f, 1.93f, z - 0.36f, 3.4f, 0.04f, 0.01f);
            }
            b.M(-19.2f, 2.8f, 6f, 0.7f, 0.6f, 2.4f);

            // Phòng điều khiển: kính quan sát, bàn, màn hình.
            b.G(4f, 1.7f, -6.15f, 3f, 1.4f, 0.03f);
            foreach (float x in new[] { 2.53f, 4f, 5.47f }) b.M(x, 1.7f, -6.15f, 0.06f, 1.4f, 0.12f);
            b.M(4f, 1f, -6.15f, 3f, 0.06f, 0.4f);
            b.M(4f, 2.4f, -6.15f, 3f, 0.06f, 0.4f);
            b.M(4f, 0.46f, -6.9f, 3f, 0.92f, 0.7f);
            b.M(4f, 0.96f, -6.9f, 3.1f, 0.08f, 0.8f);
            foreach (float x in new[] { 2.9f, 4f, 5.1f })
            {
                b.M(x, 1.3f, -6.72f, 0.82f, 0.5f, 0.05f);
                b.Screen(x < 3f ? 1 : x < 5f ? 0 : 4, x, 1.3f, -6.75f, 0.74f, 0.42f, 0f, -1f);
                b.M(x, 1.012f, -7.08f, 0.5f, 0.02f, 0.16f);
            }
            b.M(7.6f, 0.95f, -11f, 2.4f, 1.9f, 0.7f);
            for (int i = 0; i < 3; i++) b.Screen(i == 1 ? 5 : 3 - i, 6.85f + i * 0.75f, 1.4f, -10.643f, 0.64f, 0.46f, 0f, 1f);

            // Tủ nấp góc hành lang, mặt tủ quay ra giữa lối.
            foreach ((float x, float z) in LabBoxes.Cover)
            {
                float face = x + (Mathf.Abs(x) > 11.6f ? -1f : 1f) * Mathf.Sign(x) * 0.31f;
                b.M(x, 0.6f, z, 0.6f, 1.2f, 1.2f);
                b.M(face, 0.6f, z, 0.02f, 1.1f, 0.03f);
                b.L(LabLamp.Green, face, 1.05f, z + 0.3f, 0.02f, 0.05f, 0.1f);
            }

            foreach ((float x, float z) in new[] { (-16.5f, -7f), (-16.5f, 7f), (16.5f, -9f), (16.5f, 6f), (-5f, 9f), (4f, 9f), (5.8f, -8.8f), (-6f, -8f) })
                b.L(LabLamp.White, x, 3.27f, z, 1.6f, 0.04f, 0.3f);
            foreach ((float x, float z) in new[] { (-19.55f, -7f), (-19.55f, 7f), (19.55f, 6f) })
                b.L(LabLamp.Red, x, 2.6f, z, 0.05f, 0.14f, 0.5f);
        }

        private static void Upper(B b)
        {
            // Lan can kính quanh thông tầng.
            foreach (float s in new[] { -1f, 1f })
            {
                b.G(s * 6.1f, 4.1f, 0f, 0.03f, 0.95f, 12f);
                b.G(0f, 4.1f, s * 6.1f, 12f, 0.95f, 0.03f);
                b.F(s * 6.1f, 4.66f, 0f, 0.12f, 0.08f, 12.3f);
                b.F(0f, 4.66f, s * 6.1f, 12.3f, 0.08f, 0.12f);
                for (float t = -4.5f; t <= 4.5f; t += 1.5f)
                {
                    b.F(s * 6.1f, 4.13f, t, 0.06f, 1.06f, 0.06f);
                    b.F(t, 4.13f, s * 6.1f, 0.06f, 1.06f, 0.06f);
                }
            }
            // Quầy tiếp đón.
            b.F(0f, U + 0.52f, 9f, 3.4f, 1.04f, 0.8f);
            b.S(0f, U + 1.07f, 9f, 3.6f, 0.06f, 0.95f);
            foreach (float x in new[] { -16f, -9f, 0f, 9f, 16f })
                foreach (float z in new[] { -9f, 9f }) b.L(LabLamp.White, x, Top - 0.03f, z, 2f, 0.05f, 0.3f);
        }

        /// <summary>Đồ đạc có va chạm (bảng <see cref="LabBoxes.Props"/>). Tầng trệt dùng lưới sẫm được, tầng trên lưới ngoài.</summary>
        private static void Props(B b)
        {
            int n = 0;
            foreach (var p in LabBoxes.Props)
            {
                n++;
                bool up = p.y > 1f;
                float h = LabBoxes.PropHeight(p.kind), y = p.y;
                void Body(float x, float py, float z, float w, float ph, float d)
                {
                    if (up) b.F(x, py, z, w, ph, d); else b.M(x, py, z, w, ph, d);
                }
                void Legs(float top)
                {
                    foreach (float sx in new[] { -1f, 1f })
                        foreach (float sz in new[] { -1f, 1f })
                            Body(p.x + sx * (p.w * 0.5f - 0.05f), y + top * 0.5f, p.z + sz * (p.d * 0.5f - 0.05f), 0.06f, top, 0.06f);
                }
                switch (p.kind)
                {
                    case LabProp.Bench:
                        Legs(0.88f);
                        Body(p.x, y + 0.3f, p.z, p.w - 0.15f, 0.04f, p.d - 0.15f);
                        Body(p.x - p.w * 0.28f, y + 0.6f, p.z, p.w * 0.36f, 0.52f, p.d - 0.1f);
                        b.T(p.x, y + 0.92f, p.z, p.w, 0.06f, p.d);
                        for (int i = 0; i < 4; i++)
                        {
                            float x = p.x - p.w * 0.3f + i * p.w * 0.17f, z = p.z + (i % 2 - 0.5f) * 0.3f;
                            b.G(x, y + 1.06f + i % 2 * 0.05f, z, 0.14f, 0.22f + i % 2 * 0.1f, 0.14f);
                            b.M(x, y + 1.2f + i % 2 * 0.1f, z, 0.06f, 0.07f, 0.06f);
                        }
                        b.M(p.x + p.w * 0.36f, y + 1.09f, p.z, 0.34f, 0.28f, 0.3f);
                        b.Screen(n % 4, p.x + p.w * 0.36f, y + 1.09f, p.z - 0.153f, 0.28f, 0.2f, 0f, -1f);
                        break;
                    case LabProp.Cabinet:
                        b.M(p.x, y + 0.3f, p.z, p.w, 0.6f, p.d);
                        b.M(p.x, y + h - 0.05f, p.z, p.w, 0.1f, p.d);
                        foreach (float sx in new[] { -1f, 0f, 1f })
                            foreach (float sz in new[] { -1f, 1f })
                                b.M(p.x + sx * (p.w * 0.5f - 0.04f), y + 1.25f, p.z + sz * (p.d * 0.5f - 0.04f), 0.06f, 1.3f, 0.06f);
                        b.G(p.x, y + 1.25f, p.z, p.w - 0.06f, 1.3f, p.d - 0.06f);
                        for (int i = 0; i < 2; i++)
                        {
                            float sy = y + 0.98f + i * 0.46f;
                            b.M(p.x, sy, p.z, p.w - 0.12f, 0.03f, p.d - 0.12f);
                            for (int k = 0; k < 4; k++)
                            {
                                float t = -0.36f + k * 0.24f;
                                bool wide = p.w >= p.d;
                                b.T(p.x + (wide ? t * p.w : 0f), sy + 0.1f, p.z + (wide ? 0f : t * p.d), 0.14f, 0.16f + (k + i) % 3 * 0.05f, 0.14f);
                            }
                        }
                        break;
                    case LabProp.Cart:
                        Legs(0.86f);
                        foreach (float sy in new[] { 0.28f, 0.86f }) Body(p.x, y + sy, p.z, p.w, 0.04f, p.d);
                        foreach (float sx in new[] { -1f, 1f })
                            foreach (float sz in new[] { -1f, 1f })
                                Body(p.x + sx * (p.w * 0.5f - 0.05f), y + 0.05f, p.z + sz * (p.d * 0.5f - 0.05f), 0.1f, 0.1f, 0.1f);
                        Body(p.x - p.w * 0.15f, y + 0.4f, p.z, p.w * 0.45f, 0.2f, p.d * 0.6f);
                        b.T(p.x + p.w * 0.12f, y + 0.91f, p.z, p.w * 0.35f, 0.07f, p.d * 0.4f);
                        break;
                    case LabProp.Crate:
                        Body(p.x, y + 0.32f, p.z, p.w, 0.64f, p.d);
                        Body(p.x - 0.1f, y + 0.87f, p.z + 0.06f, p.w * 0.66f, 0.46f, p.d * 0.7f);
                        foreach (float sx in new[] { -0.32f, 0.32f }) b.F(p.x + sx * p.w, y + 0.32f, p.z, 0.08f, 0.66f, p.d + 0.02f);
                        break;
                    case LabProp.Desk:
                        Legs(0.74f);
                        b.F(p.x, y + 0.77f, p.z, p.w, 0.06f, p.d);
                        b.F(p.x - p.w * 0.3f, y + 0.5f, p.z, p.w * 0.3f, 0.48f, p.d - 0.1f);
                        b.F(p.x + 0.2f, y + 1.08f, p.z + 0.15f, 0.7f, 0.44f, 0.05f);
                        b.F(p.x + 0.2f, y + 0.84f, p.z + 0.15f, 0.08f, 0.1f, 0.08f);
                        b.Screen(n % 6, p.x + 0.2f, y + 1.08f, p.z + 0.12f, 0.64f, 0.38f, 0f, -1f);
                        b.F(p.x + 0.2f, y + 0.81f, p.z - 0.2f, 0.46f, 0.02f, 0.16f);
                        b.Snow(p.x + 0.75f, y + 0.805f, p.z - 0.1f, 0.22f, 0.008f, 0.3f); // tờ giấy
                        break;
                    case LabProp.Divider:
                        bool longX = p.w > p.d;
                        b.F(p.x, y + 0.66f, p.z, p.w, 1.08f, p.d);
                        b.S(p.x, y + 1.2f, p.z, p.w + 0.05f, 0.05f, p.d + 0.05f);
                        foreach (float s in new[] { -0.45f, 0.45f })
                            b.F(p.x + (longX ? s * p.w : 0f), y + 0.06f, p.z + (longX ? 0f : s * p.d), longX ? 0.1f : 0.5f, 0.12f, longX ? 0.5f : 0.1f);
                        break;
                    default: // tủ hồ sơ: các ngăn có tay nắm
                        Body(p.x, y + h * 0.5f, p.z, p.w, h, p.d);
                        bool alongX = p.w >= p.d;
                        int cols = Mathf.RoundToInt(Mathf.Max(p.w, p.d) / 0.6f);
                        float face = alongX ? -Mathf.Sign(p.z) : -Mathf.Sign(p.x); // quay vào giữa nhà
                        if (!up && p.z > -7f && p.z < -6f) face = -1f;             // tủ tựa tường giữa nhà quay vào sảnh
                        for (int c = 0; c < cols; c++)
                            for (int r = 0; r < 3; r++)
                            {
                                float t = (c + 0.5f) / cols - 0.5f, py = y + 0.28f + r * 0.44f;
                                float x = alongX ? p.x + t * p.w : p.x + face * (p.w * 0.5f + 0.012f);
                                float z = alongX ? p.z + face * (p.d * 0.5f + 0.012f) : p.z + t * p.d;
                                b.L(LabLamp.Dark, x, py + 0.2f, z, alongX ? p.w / cols - 0.05f : 0.008f, 0.012f, alongX ? 0.008f : p.d / cols - 0.05f);
                                b.F(x, py + 0.08f, z, alongX ? 0.18f : 0.03f, 0.035f, alongX ? 0.03f : 0.18f);
                            }
                        break;
                }
            }
        }

        /// <summary>Đồ thấp hoặc trên đầu (không va chạm): ghế đổ, giấy vương, ống gió có ty treo, dây điện rủ.</summary>
        private static void Clutter(B b)
        {
            var random = new System.Random(7);
            float R(float a, float c) => a + (float)random.NextDouble() * (c - a);
            void Paper(float x0, float x1, float z0, float z1, float y, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    var at = new Vector3(-R(x0, x1), y + 0.028f + i * 0.0004f, R(z0, z1));
                    var turn = Quaternion.Euler(0f, R(0f, 180f), 0f);
                    var size = new Vector3(0.21f, 0.004f, 0.3f);
                    if (y > 1f) b.Out.AddBoxConstUV(b.Shell, at, size, turn, new Vector2(0.992f, 0.992f), 0, 0f);
                    else b.In.AddBox(b.Tile, at, size, turn, 0, 0.5f);
                }
            }
            Paper(-9f, 8f, 6.6f, 11f, 0f, 16);
            Paper(2f, 9f, -10.4f, -7.6f, 0f, 9);
            Paper(-8f, -2f, -8.8f, -6.8f, 0f, 7);
            Paper(-12.8f, -10.4f, -11f, 11f, 0f, 10);
            Paper(14f, 18f, 2f, 11f, 0f, 8);
            Paper(-18f, -14f, -8f, -5f, 0f, 5);
            Paper(-18f, -8f, -8f, 8f, U, 14);
            Paper(8f, 18f, -8f, 8f, U, 14);

            // Ghế đổ: mặt ngồi, lưng, bốn chân nằm nghiêng.
            foreach ((float x, float y, float z, float yaw) in new[]
                     {
                         (-2f, 0f, 10.4f, 30f), (4.6f, 0f, -8.6f, 120f), (16.4f, 0f, 5f, -50f), (-7.5f, 0f, 7.4f, 200f),
                         (-15f, U, -7.6f, 70f), (15f, U, 1.8f, -20f), (6.6f, U, 7.8f, 150f),
                     })
            {
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var at = new Vector3(-x, y, z);
                void Piece(Vector3 offset, Vector3 size)
                {
                    if (y > 1f) b.Out.AddBox(b.Frame, at + rot * offset, size, rot, 7, 0.3f);
                    else b.In.AddBox(b.Metal, at + rot * offset, size, rot, 7, 0.3f);
                }
                Piece(new Vector3(0f, 0.25f, 0f), new Vector3(0.46f, 0.44f, 0.05f));
                Piece(new Vector3(0f, 0.04f, -0.26f), new Vector3(0.44f, 0.05f, 0.44f));
                foreach (float sx in new[] { -0.2f, 0.2f })
                {
                    Piece(new Vector3(sx, 0.06f, 0.24f), new Vector3(0.04f, 0.04f, 0.46f));
                    Piece(new Vector3(sx, 0.44f, 0.24f), new Vector3(0.04f, 0.04f, 0.46f));
                }
            }

            // Ống gió vuông dọc các phòng, có gờ nối và ty treo.
            foreach ((float x0, float z0, float x1, float z1) in new[]
                     {
                         (-18.6f, -11.4f, -18.6f, -0.4f), (-14.4f, 0.4f, -14.4f, 11.4f), (-9.4f, 7.2f, 9.4f, 7.2f),
                         (2f, -9.4f, 9.4f, -9.4f), (-9.4f, -7.4f, -2f, -7.4f), (14.6f, -11.4f, 14.6f, -0.4f), (16f, 0.4f, 16f, 11.4f),
                     })
            {
                bool alongX = Mathf.Abs(x1 - x0) > 0.1f;
                float len = alongX ? x1 - x0 : z1 - z0;
                b.M((x0 + x1) * 0.5f, 2.96f, (z0 + z1) * 0.5f, alongX ? len : 0.5f, 0.28f, alongX ? 0.5f : len);
                for (float t = 0.5f; t < len; t += 1.8f)
                {
                    float x = alongX ? x0 + t : x0, z = alongX ? z0 : z0 + t;
                    b.M(x, 2.96f, z, alongX ? 0.06f : 0.58f, 0.34f, alongX ? 0.58f : 0.06f);
                    foreach (float s in new[] { -0.27f, 0.27f })
                        b.M(x + (alongX ? 0f : s), 3.12f, z + (alongX ? s : 0f), 0.025f, 0.36f, 0.025f);
                }
                b.L(LabLamp.Dark, x0 + (alongX ? len * 0.6f : 0f), 2.815f, z0 + (alongX ? 0f : len * 0.6f), 0.4f, 0.012f, 0.4f);
            }

            // Dây điện rủ từ trần.
            foreach ((float x, float z) in new[] { (-11f, -4.5f), (12.2f, 7.4f), (-6f, 8f), (3f, 7.6f), (-16f, 3f), (15.5f, -6f), (4.4f, -8f), (6.5f, -8f) })
            {
                var p = new Vector3(-x, C, z);
                for (int i = 1; i <= 4; i++)
                {
                    var q = new Vector3(-x + Mathf.Sin(i * 1.3f) * 0.14f, C - i * 0.17f, z + i * 0.06f);
                    b.In.AddBeam(b.Metal, p, q, 0.025f, 0.025f, 7, 0.2f);
                    p = q;
                }
                b.L(LabLamp.Dark, -p.x, p.y - 0.03f, p.z, 0.07f, 0.09f, 0.07f);
            }
        }
    }
}
