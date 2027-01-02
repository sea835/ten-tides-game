using System.Collections.Generic;
using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Lưới thủ tục cho mỏm cụt và phần chi rơi (W30). Mỗi mỏm / chi là MỘT renderer: submesh vải (vật liệu quân phục, shader vết thương)
    /// + submesh <see cref="SoldierWoundMaterials.Gore"/> (thịt, garô, que; URP Lit nên máu thấm không phủ lên dây). Lưới dựng một lần, dùng chung.
    /// </summary>
    public static class SoldierStump
    {
        private const int Sides = 10;
        private static readonly Dictionary<int, Mesh> s_tubes = new Dictionary<int, Mesh>();
        private static readonly Dictionary<int, Mesh> s_severed = new Dictionary<int, Mesh>();
        private static readonly Mesh[] s_stumps = new Mesh[16]; // chi × máu × garô

        /// <summary>Ống theo trục +Y từ 0 tới length, mặt cắt (submesh 1) ở đầu length.</summary>
        public static Mesh Tube(float r0, float r1, float length)
        {
            int key = (Mathf.RoundToInt(r0 * 1000f) << 20) | (Mathf.RoundToInt(r1 * 1000f) << 10) | Mathf.RoundToInt(length * 100f);
            if (s_tubes.TryGetValue(key, out Mesh m) && m != null) return m;
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var side = new List<int>();
            var cap = new List<int>();
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i <= Sides; i++)
                {
                    float a = i * Mathf.PI * 2f / Sides;
                    float r = ring == 0 ? r0 : r1;
                    float jag = ring == 0 ? 0f : ((i % Sides) % 3) * 0.009f - 0.009f;
                    v.Add(new Vector3(Mathf.Cos(a) * r, ring * length + jag, Mathf.Sin(a) * r));
                    // Một mảng nhỏ của texture quân phục là đủ hoạ tiết.
                    uv.Add(new Vector2(0.3f + 0.12f * i / Sides, 0.3f + ring * length * 0.4f));
                }
            for (int i = 0; i < Sides; i++)
            {
                int a = i, b = i + 1, c = i + Sides + 1, d = i + Sides + 2;
                side.AddRange(new[] { a, c, b, b, c, d });
            }
            AddCap(v, uv, cap, Sides + 1, length + r1 * 0.25f, false);
            AddCap(v, uv, cap, 0, 0f, true);
            m = new Mesh { name = "SoldierStump", hideFlags = HideFlags.DontSave, subMeshCount = 2 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(side, 0);
            m.SetTriangles(cap, 1);
            m.RecalculateNormals();
            m.RecalculateTangents();
            s_tubes[key] = m;
            return m;
        }

        private static void AddCap(List<Vector3> v, List<Vector2> uv, List<int> tris, int ringStart, float centerY, bool flip)
        {
            int first = v.Count;
            for (int i = 0; i <= Sides; i++) { v.Add(v[ringStart + i]); uv.Add(Vector2.zero); } // đỉnh riêng: cạnh sắc
            int center = v.Count;
            v.Add(new Vector3(0f, centerY, 0f));
            uv.Add(Vector2.zero);
            for (int i = 0; i < Sides; i++)
            {
                tris.Add(center);
                tris.Add(first + (flip ? i : i + 1));
                tris.Add(first + (flip ? i + 1 : i));
            }
        }

        /// <summary>
        /// Ống quần / tay áo rách: hở, hai mặt, mép dưới răng cưa sâu không đều (hơi loe). Trục +Y, đầu rách ở <paramref name="length"/>.
        /// </summary>
        private static Mesh Ragged(float r, float length)
        {
            int key = -((Mathf.RoundToInt(r * 1000f) << 10) | Mathf.RoundToInt(length * 100f));
            if (s_tubes.TryGetValue(key, out Mesh m) && m != null) return m;
            const int n = 16;
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            for (int face = 0; face < 2; face++) // đỉnh riêng cho mặt trong để pháp tuyến đúng
            {
                int first = v.Count;
                for (int ring = 0; ring < 2; ring++)
                    for (int i = 0; i <= n; i++)
                    {
                        int k = i % n;
                        float a = k * Mathf.PI * 2f / n;
                        float tooth = (k % 2 == 0 ? 0.012f : -0.028f) + 0.018f * Mathf.Sin(k * 2.3f + 1f);
                        float rad = ring == 0 ? r : r * (1.02f + 0.1f * Mathf.Sin(k * 1.7f));
                        v.Add(new Vector3(Mathf.Cos(a) * rad, ring * (length + tooth), Mathf.Sin(a) * rad));
                        uv.Add(new Vector2(0.3f + 0.12f * i / n, 0.3f + ring * length * 0.4f));
                    }
                for (int i = 0; i < n; i++)
                {
                    int a = first + i, b = a + 1, c = a + n + 1, d = c + 1;
                    if (face == 0) tris.AddRange(new[] { a, c, b, b, c, d });
                    else tris.AddRange(new[] { a, b, c, b, d, c });
                }
            }
            m = new Mesh { name = "SoldierStumpCloth", hideFlags = HideFlags.DontSave };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            s_tubes[key] = m;
            return m;
        }

        /// <summary>Mặt tròn xoay quanh trục +Y; mỗi đoạn của biên dạng một màu trong bảng <see cref="SoldierWoundMaterials.Gore"/>.</summary>
        private static Mesh Lathe(params (float y, float r, int color)[] profile)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            for (int s = 1; s < profile.Length; s++)
            {
                int first = v.Count;
                Vector2 texel = SoldierWoundMaterials.Texel(profile[s].color);
                for (int ring = 0; ring < 2; ring++)
                    for (int i = 0; i <= Sides; i++)
                    {
                        float a = i * Mathf.PI * 2f / Sides;
                        (float y, float r, int _) = profile[s - 1 + ring];
                        v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                        uv.Add(texel);
                    }
                for (int i = 0; i < Sides; i++)
                {
                    int a = first + i, b = a + 1, c = a + Sides + 1, d = c + 1;
                    tris.AddRange(new[] { a, c, b, b, c, d });
                }
            }
            var m = new Mesh { hideFlags = HideFlags.DontSave };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            return m;
        }

        /// <summary>Gom các mảnh theo vật liệu thành đúng một submesh mỗi nhóm.</summary>
        private static Mesh Merge(string name, params List<CombineInstance>[] groups)
        {
            var parts = new List<CombineInstance>();
            foreach (List<CombineInstance> g in groups)
            {
                if (g.Count == 0) continue;
                var part = new Mesh { hideFlags = HideFlags.DontSave };
                part.CombineMeshes(g.ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = part });
            }
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.CombineMeshes(parts.ToArray(), false, false);
            foreach (CombineInstance p in parts) Free(p.mesh);
            return m;
        }

        private static void Free(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        private static CombineInstance Piece(Mesh mesh, Vector3 pos, Quaternion rot, int submesh = 0) =>
            new CombineInstance { mesh = mesh, subMeshIndex = submesh, transform = Matrix4x4.TRS(pos, rot, Vector3.one) };

        /// <summary>Bản sao của lưới ống tô một màu của bảng gore (bản gốc còn dùng cho vải).</summary>
        private static Mesh Painted(Mesh source, int color, List<Mesh> temp)
        {
            Mesh m = Object.Instantiate(source);
            var uv = new Vector2[m.vertexCount];
            for (int i = 0; i < uv.Length; i++) uv[i] = SoldierWoundMaterials.Texel(color);
            m.uv = uv;
            temp.Add(m);
            return m;
        }

        private static Mesh StumpMesh(int limb, bool bloody, bool tourniquet)
        {
            int key = limb | (bloody ? 4 : 0) | (tourniquet ? 8 : 0);
            if (s_stumps[key] != null) return s_stumps[key];
            bool arm = limb < 2;
            float r = arm ? 0.054f : 0.078f;
            var temp = new List<Mesh>();
            var cloth = new List<CombineInstance> { Piece(Ragged(r, 0.09f), new Vector3(0f, -0.08f, 0f), Quaternion.identity) };
            var gore = new List<CombineInstance>();
            Mesh flesh = Tube(r * 0.86f, r * 0.55f, 0.07f);
            for (int sm = 0; sm < 2; sm++)
                if (bloody) gore.Add(Piece(Painted(flesh, SoldierWoundMaterials.FleshColor, temp), new Vector3(0f, -0.035f, 0f), Quaternion.identity, sm));
                else cloth.Add(Piece(flesh, new Vector3(0f, -0.035f, 0f), Quaternion.identity, sm));

            if (tourniquet)
            {
                // Tay: tay áo phồng tới ~8 cm quanh xương (lệch ra trước, vào trong ~1,5 cm) và băng tay phe chiếm từ 12 cm
                // trên khuỷu, nên dây to hơn vải, lệch tâm theo tay áo và nằm giữa khuỷu với băng tay. Đùi: 12–15 cm trên gối.
                float band = arm ? 0.086f : 0.102f, y = arm ? -0.088f : -0.155f;
                // Chi buông xuống nên trục x của mỏm ngược với phải của lính: +x là phía ngoài của tay / chân trái.
                float outer = limb % 2 == 0 ? 1f : -1f;
                Vector3 centre = arm ? new Vector3(-outer * 0.01f, y, 0.015f) : new Vector3(0f, y, 0f);
                // Nylon đen, hai mép viền cát: đọc được cả trên quân phục xanh sẫm, vải sa mạc sáng lẫn vải thấm máu.
                int black = SoldierWoundMaterials.StrapColor, edge = SoldierWoundMaterials.EdgeColor;
                Mesh strap = Lathe((0f, band * 0.6f, black), (0f, band, black), (0.009f, band + 0.004f, edge), (0.033f, band + 0.004f, black),
                    (0.042f, band, edge), (0.042f, band * 0.6f, black));
                temp.Add(strap);
                gore.Add(Piece(strap, centre, Quaternion.identity));

                // Que xoắn ở mặt trước-ngoài, chốt đỏ hai đầu.
                var radial = new Vector3(outer * 0.6f, 0f, 0.8f);
                var along = new Vector3(outer * 0.8f, 0.35f, -0.6f).normalized;
                int metal = SoldierWoundMaterials.RodColor, red = SoldierWoundMaterials.TipColor;
                Mesh rod = Lathe((0f, 0f, red), (0f, 0.015f, red), (0.022f, 0.015f, red), (0.022f, 0.011f, metal), (0.118f, 0.011f, metal),
                    (0.118f, 0.015f, red), (0.14f, 0.015f, red), (0.14f, 0f, red));
                temp.Add(rod);
                Vector3 mid = centre + new Vector3(0f, 0.021f, 0f) + radial * (band + 0.014f);
                gore.Add(Piece(rod, mid - along * 0.07f, Quaternion.FromToRotation(Vector3.up, along)));
            }

            Mesh m = Merge("SoldierStumpMerged", cloth, gore);
            foreach (Mesh t in temp) Free(t);
            return s_stumps[key] = m;
        }

        private static GameObject Renderer(string name, Mesh mesh, Material[] materials)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return go;
        }

        /// <summary>
        /// Mỏm cụt gắn vào bắp tay / đùi: vải rách che chỗ lưới bị bóp vào khuỷu, gối; thịt thò ra dưới mép rách nên nhìn ngang
        /// và từ dưới đều thấy; garô siết phía trên. <paramref name="limb"/> theo WoundMarks.LimbBit. Máu trên vải do shader.
        /// </summary>
        public static GameObject Attach(SoldierWounds w, int limb, Transform cut, bool bloody, bool tourniquet)
        {
            SoldierRig rig = w.Rig;
            Transform parent = rig.GetBone(SoldierWounds.UpperBone(limb));
            Vector3 axis = cut.position - parent.position;
            if (axis.sqrMagnitude < 1e-6f) return null;
            axis.Normalize();
            Material cloth = SoldierWoundMaterials.Find(rig.BodyRenderer, "suit");
            Mesh mesh = StumpMesh(limb, bloody, tourniquet);
            GameObject go = Renderer("Stump_" + limb, mesh, mesh.subMeshCount > 1 ? new[] { cloth, SoldierWoundMaterials.Gore } : new[] { cloth });
            go.layer = w.gameObject.layer;
            // +z của mỏm là phía trước lính (không phải xoắn ngẫu nhiên): que garô luôn quay ra chỗ thấy được.
            Vector3 front = Vector3.ProjectOnPlane(w.transform.forward, axis);
            if (front.sqrMagnitude < 0.04f) front = Vector3.ProjectOnPlane(w.transform.up, axis);
            go.transform.SetPositionAndRotation(cut.position, Quaternion.LookRotation(front, axis));
            go.transform.SetParent(parent, true);
            return go;
        }

        private static Mesh SeveredMesh(bool arm, bool bloody, float len)
        {
            int key = (Mathf.RoundToInt(len * 100f) << 2) | (arm ? 2 : 0) | (bloody ? 1 : 0);
            if (s_severed.TryGetValue(key, out Mesh m) && m != null) return m;
            float r = arm ? 0.046f : 0.064f;
            var temp = new List<Mesh>();
            // Mặt cắt ở gốc (y = 0): ống quay đầu cắt xuống dưới.
            Mesh limb = Tube(r * 0.8f, r, len);
            Quaternion flip = Quaternion.Euler(180f, 0f, 0f);
            var at = new Vector3(0f, len, 0f);
            var cloth = new List<CombineInstance> { Piece(limb, at, flip) };
            var gore = new List<CombineInstance>();
            if (bloody) gore.Add(Piece(Painted(limb, SoldierWoundMaterials.FleshColor, temp), at, flip, 1));
            else cloth.Add(Piece(limb, at, flip, 1));
            Mesh tip = Tube(arm ? 0.04f : 0.065f, arm ? 0.028f : 0.052f, arm ? 0.13f : 0.2f);
            Quaternion bend = arm ? Quaternion.identity : Quaternion.Euler(80f, 0f, 0f); // bàn chân gập khỏi ống chân
            var end = new List<CombineInstance> { Piece(tip, at, bend), Piece(tip, at, bend, 1) };
            m = Merge("SeveredLimbMerged", cloth, end, gore);
            foreach (Mesh t in temp) Free(t);
            return s_severed[key] = m;
        }

        /// <summary>Chi rơi ra: cẳng + bàn tay / bốt, có vật lý.</summary>
        public static GameObject Severed(SoldierWounds w, int limb, bool bloody)
        {
            SoldierRig rig = w.Rig;
            bool arm = limb < 2;
            Transform from = rig.GetBone(WoundMarks.LimbBone[limb]);
            Transform to = rig.GetBone(WoundMarks.LimbBone[limb] + 1);
            Vector3 axis = to.position - from.position;
            float len = Mathf.Clamp(axis.magnitude, 0.2f, 0.45f);
            Material cloth = SoldierWoundMaterials.Find(rig.BodyRenderer, "suit");
            Material end = SoldierWoundMaterials.Find(rig.BodyRenderer, arm ? "glove" : "boot");
            float r = arm ? 0.046f : 0.064f;
            GameObject root = Renderer("SeveredLimb", SeveredMesh(arm, bloody, len),
                bloody ? new[] { cloth, end, SoldierWoundMaterials.Gore } : new[] { cloth, end });
            root.layer = 2; // Ignore Raycast: đạn đi qua
            Vector3 dir = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.down;
            root.transform.SetPositionAndRotation(from.position, Quaternion.FromToRotation(Vector3.up, dir) );
            // Hộp chứ không phải capsule: capsule lăn gần như không ma sát, khúc chi trôi đi nhiều mét khỏi chỗ rơi.
            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(r * 2f, len + 0.12f, r * 2f);
            col.center = new Vector3(0f, col.size.y * 0.5f, 0f);
            col.excludeLayers = ~LayerMask.GetMask("Default", "World");
            var body = root.AddComponent<Rigidbody>();
            body.mass = arm ? 2f : 5f;
            body.angularDamping = 1f;
            Vector3 away = from.position - rig.Torso.position;
            away.y = 0f;
            body.linearVelocity = away.normalized * Random.Range(1f, 2.5f) + Vector3.up * Random.Range(1f, 2.5f);
            body.angularVelocity = Random.insideUnitSphere * 7f;
            return root;
        }
    }
}
