using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>
    /// Vẽ các khối vách hào bằng gỗ ("wood") thành ván ngang xếp chồng và cọc đứng phía mặt hào (chỉ phần hình ảnh;
    /// va chạm và phá huỷ vẫn giữ nguyên trên BoxCollider và hệ thống hộp của MapLoader).
    /// </summary>
    public static class PlankDress
    {
        public const float LodScreenHeight = 0.035f;

        private const float TiltEpsilon = 1e-3f;
        private const float MinPlankHeight = 0.16f;
        private const float MaxPlankHeight = 0.24f;
        private const float MinGap = 0.008f;
        private const float MaxGap = 0.020f;
        private const float PostInset = 0.12f;
        private const float MinPostRadius = 0.06f;
        private const float MaxPostRadius = 0.075f;
        private const float MinPostExtraHeight = 0.12f;
        private const float MaxPostExtraHeight = 0.25f;
        private const int PostSides = 8;

        /// <summary>Một thanh ván ngang trong hệ toạ độ cục bộ của vách (Y từ đáy = 0 lên tới h).</summary>
        public readonly struct Plank
        {
            public readonly float Bottom, Height, CenterX, Length, Thick, OffsetZ, RollDeg;
            public float Top => Bottom + Height;
            public float CenterY => Bottom + Height * 0.5f;

            public Plank(float bottom, float height, float centerX, float length, float thick, float offsetZ, float rollDeg)
            {
                Bottom = bottom; Height = height; CenterX = centerX; Length = length;
                Thick = thick; OffsetZ = offsetZ; RollDeg = rollDeg;
            }
        }

        /// <summary>Cọc gỗ tròn 8 cạnh đứng trên mặt hào (-Z cục bộ của mesh vách, ứng với trục -thin của khối).</summary>
        public readonly struct Post
        {
            public readonly float X, Z, Radius, Height;

            public Post(float x, float z, float radius, float height)
            {
                X = x; Z = z; Radius = radius; Height = height;
            }
        }

        /// <summary>Kiểm tra khối gỗ phẳng (vách hào) đủ điều kiện thay bằng ván gỗ và cọc.</summary>
        public static bool ShouldDress(BoxPlacement b)
        {
            if (b == null) return false;
            if (!string.Equals(b.mat, "wood", StringComparison.Ordinal)) return false;
            if (!string.IsNullOrEmpty(b.prop)) return false;
            if (Mathf.Abs(b.pitch) > TiltEpsilon) return false;

            float thin = Mathf.Min(b.w, b.d);
            float longSide = Mathf.Max(b.w, b.d);
            return thin > 0f && thin <= 0.3f && longSide >= 1.2f && longSide <= 3.2f && b.h >= 0.6f && b.h <= 1.8f;
        }

        /// <summary>Sinh danh sách ván ngang xếp từ đáy (0) lên đỉnh (h) theo seed xác định.</summary>
        public static List<Plank> Layout(float len, float h, float thick, int seed)
        {
            var planks = new List<Plank>();
            if (!(len > 0f && h > 0f && thick > 0f)) return planks;

            var rng = new System.Random(seed & 0x7FFFFFFF);
            float plankThick = ComputePlankThick(thick);
            float minLen = Mathf.Min(len, 0.1f);
            float maxLen = len + 0.04f;
            float y = 0f;

            while (y < h - 1e-4f)
            {
                float plankH = NextRange(rng, MinPlankHeight, MaxPlankHeight);
                float gap = NextRange(rng, MinGap, MaxGap);
                float remaining = h - y;

                // Kẹp thanh cuối chạm đúng đỉnh h và tránh để lại mẩu ván quá mỏng phía trên.
                if (plankH >= remaining || remaining - plankH <= gap + 0.02f) plankH = remaining;

                float plankLen = Mathf.Clamp(len + NextRange(rng, -0.03f, 0.03f), minLen, maxLen);
                float centerX = NextRange(rng, -0.01f, 0.01f);
                float offsetZ = NextRange(rng, -0.012f, 0.012f);
                float rollDeg = NextRange(rng, -1.5f, 1.5f);

                planks.Add(new Plank(y, plankH, centerX, plankLen, plankThick, offsetZ, rollDeg));
                y += plankH + gap;
            }
            return planks;
        }

        /// <summary>Sinh 2 cọc đứng cách hai đầu 0,12 m trên mặt hào (-thin của khối), cao hơn vách 0,12–0,25 m.</summary>
        public static List<Post> LayoutPosts(float len, float h, float thick, int seed)
        {
            var posts = new List<Post>(2);
            if (!(len > 0f && h > 0f && thick > 0f)) return posts;

            var rng = new System.Random((seed ^ 0x51A7F3) & 0x7FFFFFFF);
            float inset = Mathf.Min(PostInset, len * 0.25f);
            float frontOfPlanks = ComputeBasePlankZ(thick) - ComputePlankThick(thick) * 0.5f;

            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -len * 0.5f + inset : len * 0.5f - inset;
                float radius = NextRange(rng, MinPostRadius, MaxPostRadius);
                float height = h + NextRange(rng, MinPostExtraHeight, MaxPostExtraHeight);
                // Đặt tâm cọc lệch ra phía -Z (mặt hào) để áp sát mặt trước của hàng ván.
                posts.Add(new Post(x, frontOfPlanks - radius * 0.45f, radius, height));
            }
            return posts;
        }

        /// <summary>
        /// Dựng các nhóm vách ván gỗ (LOD0 ván + cọc, LOD1 hộp đơn 12 tam giác) dưới `Planks` và đánh dấu `placed[i] = true`
        /// để `CreateMergedBoxes` bỏ qua tam giác gốc nhưng giữ nguyên collider/phá huỷ.
        /// </summary>
        public static int Place(Transform mapRoot, BoxPlacement[] boxes, bool[] placed, LoadedMap loaded, Material material,
            System.Func<string, Material> materialForTint = null)
        {
            if (material == null || mapRoot == null || boxes == null || boxes.Length == 0 || placed == null) return 0;

            Transform planksRoot = null;
            var combinedCache = new Dictionary<(int len, int h, int thick, int variant), Mesh>();
            var lodBoxCache = new Dictionary<(int w, int h, int d), Mesh>();
            int count = Mathf.Min(boxes.Length, placed.Length);
            int dressed = 0;

            for (int i = 0; i < count; i++)
            {
                if (placed[i]) continue;
                BoxPlacement b = boxes[i];
                if (!ShouldDress(b)) continue;

                if (planksRoot == null)
                {
                    planksRoot = new GameObject("Planks").transform;
                    planksRoot.SetParent(mapRoot, false);
                }

                bool rotatedZ = b.d > b.w;
                float len = rotatedZ ? b.d : b.w;
                float thick = rotatedZ ? b.w : b.d;
                int kLen = Mathf.RoundToInt(len * 10f);
                int kh = Mathf.RoundToInt(b.h * 10f);
                int kThick = Mathf.RoundToInt(thick * 10f);
                int variant = i & 7;
                var meshKey = (kLen, kh, kThick, variant);

                if (!combinedCache.TryGetValue(meshKey, out Mesh wallMesh))
                {
                    wallMesh = BuildCombinedMesh($"PlankWall_{kLen}_{kh}_{kThick}_{variant}", b.h, thick,
                        Layout(len, b.h, thick, variant), LayoutPosts(len, b.h, thick, variant));
                    loaded?.TrackAsset(wallMesh);
                    combinedCache[meshKey] = wallMesh;
                }

                int kw = Mathf.RoundToInt(b.w * 10f);
                int kd = Mathf.RoundToInt(b.d * 10f);
                var boxKey = (kw, kh, kd);
                if (!lodBoxCache.TryGetValue(boxKey, out Mesh lodBoxMesh))
                {
                    lodBoxMesh = BuildPlainBoxMesh($"PlankLodBox_{kw}_{kh}_{kd}", b.w, b.h, b.d);
                    loaded?.TrackAsset(lodBoxMesh);
                    lodBoxCache[boxKey] = lodBoxMesh;
                }

                // Giữ màu tint riêng của từng khối (vd gỗ tối Verdun #5d4a34) như khối gộp.
                Material boxMat = materialForTint?.Invoke(b.tint) ?? material;
                var group = new GameObject($"Plank_{i}");
                group.transform.SetParent(planksRoot, false);
                group.transform.localPosition = new Vector3(-b.x, b.y, b.z);
                group.transform.localRotation = MapLoader.BoxRotation(b);

                MeshRenderer r0 = CreatePart(group.transform, "LOD0", wallMesh, boxMat);
                // Xoay +90° quanh Y đưa trục dài X sang Z và giữ mặt hào -Z thành -X (-thin).
                if (rotatedZ) r0.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                MeshRenderer r1 = CreatePart(group.transform, "LOD1", lodBoxMesh, boxMat);

                LODGroup lodGroup = group.AddComponent<LODGroup>();
                lodGroup.SetLODs(new[]
                {
                    new LOD(LodScreenHeight, new Renderer[] { r0 }),
                    new LOD(0f, new Renderer[] { r1 }),
                });
                lodGroup.RecalculateBounds();

                loaded?.SetPropGroup(i, group);
                placed[i] = true;
                dressed++;
            }

            return dressed;
        }

        private static float ComputePlankThick(float thick) => Mathf.Clamp(thick * 0.50f, 0.035f, 0.12f);
        private static float ComputeBasePlankZ(float thick) => thick * 0.10f;

        private static Mesh BuildCombinedMesh(string name, float wallH, float wallThick, List<Plank> planks, List<Post> posts)
        {
            int vertCap = planks.Count * 24 + posts.Count * ((PostSides + 1) * 4);
            var verts = new List<Vector3>(vertCap);
            var norms = new List<Vector3>(vertCap);
            var uvs = new List<Vector2>(vertCap);
            var tris = new List<int>(planks.Count * 36 + posts.Count * PostSides * 12);

            float halfWallH = wallH * 0.5f;
            float baseZ = ComputeBasePlankZ(wallThick);
            for (int i = 0; i < planks.Count; i++) AppendPlank(verts, norms, uvs, tris, planks[i], halfWallH, baseZ);
            for (int i = 0; i < posts.Count; i++) AppendPost(verts, norms, uvs, tris, posts[i], halfWallH);

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AppendPlank(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris, Plank plank, float halfWallH, float baseZ)
        {
            var center = new Vector3(plank.CenterX, plank.CenterY - halfWallH, baseZ + plank.OffsetZ);
            var size = new Vector3(plank.Length, plank.Height, plank.Thick);
            Quaternion rollRot = Quaternion.Euler(plank.RollDeg, 0f, 0f);

            for (int f = 0; f < 6; f++)
            {
                int q = verts.Count;
                Vector3 n = rollRot * MapLoader.CubeFaceNormals[f];
                Vector3 uDir = MapLoader.FaceAxisU[f];
                Vector3 vDir = MapLoader.FaceAxisV[f];

                for (int c = 0; c < 4; c++)
                {
                    Vector3 p = center + rollRot * Vector3.Scale(MapLoader.CubeFaceCorners[f, c], size);
                    verts.Add(p);
                    norms.Add(n);
                    // UV theo mét (thớ gỗ chạy ngang theo X trên mặt trước/sau/trên/dưới).
                    uvs.Add(new Vector2(Vector3.Dot(p, uDir), Vector3.Dot(p, vDir)));
                }

                tris.Add(q); tris.Add(q + 1); tris.Add(q + 2);
                tris.Add(q); tris.Add(q + 2); tris.Add(q + 3);
            }
        }

        private static void AppendPost(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris, Post post, float halfWallH)
        {
            float y0 = -halfWallH;
            float y1 = -halfWallH + post.Height;
            int sideBase = verts.Count;

            for (int s = 0; s <= PostSides; s++)
            {
                float u = (float)s / PostSides;
                float angle = u * (2f * Mathf.PI);
                float cx = Mathf.Cos(angle), sz = Mathf.Sin(angle);
                var n = new Vector3(cx, 0f, sz);

                verts.Add(new Vector3(post.X + cx * post.Radius, y0, post.Z + sz * post.Radius));
                norms.Add(n);
                uvs.Add(new Vector2(u, 0f));

                verts.Add(new Vector3(post.X + cx * post.Radius, y1, post.Z + sz * post.Radius));
                norms.Add(n);
                uvs.Add(new Vector2(u, post.Height));
            }

            for (int s = 0; s < PostSides; s++)
            {
                int b0 = sideBase + s * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                tris.Add(b0); tris.Add(t0); tris.Add(t1);
                tris.Add(b0); tris.Add(t1); tris.Add(b1);
            }

            AppendPostCap(verts, norms, uvs, tris, post, y1, Vector3.up, true);
            AppendPostCap(verts, norms, uvs, tris, post, y0, Vector3.down, false);
        }

        private static void AppendPostCap(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris, Post post, float y, Vector3 normal, bool flipWinding)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(post.X, y, post.Z));
            norms.Add(normal);
            uvs.Add(new Vector2(0.5f, 0.5f));

            for (int s = 0; s < PostSides; s++)
            {
                float angle = s * (2f * Mathf.PI / PostSides);
                float cx = Mathf.Cos(angle), sz = Mathf.Sin(angle);
                verts.Add(new Vector3(post.X + cx * post.Radius, y, post.Z + sz * post.Radius));
                norms.Add(normal);
                uvs.Add(new Vector2(0.5f + cx * 0.5f, 0.5f + sz * 0.5f));
            }

            for (int s = 0; s < PostSides; s++)
            {
                int i0 = centerIdx + 1 + s;
                int i1 = centerIdx + 1 + ((s + 1) % PostSides);
                tris.Add(centerIdx);
                tris.Add(flipWinding ? i1 : i0);
                tris.Add(flipWinding ? i0 : i1);
            }
        }

        private static MeshRenderer CreatePart(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return mr;
        }

        private static Mesh BuildPlainBoxMesh(string name, float w, float h, float d)
        {
            var verts = new Vector3[24];
            var norms = new Vector3[24];
            var tans = new Vector4[24];
            var uvs = new Vector2[24];
            var tris = new int[36];
            var size = new Vector3(w, h, d);

            for (int f = 0; f < 6; f++)
            {
                Vector3 n = MapLoader.CubeFaceNormals[f], uDir = MapLoader.FaceAxisU[f], vDir = MapLoader.FaceAxisV[f];
                var tan = new Vector4(uDir.x, uDir.y, uDir.z, Vector3.Dot(Vector3.Cross(n, uDir), vDir) < 0f ? -1f : 1f);
                int q = f * 4, t = f * 6;

                for (int c = 0; c < 4; c++)
                {
                    Vector3 p = Vector3.Scale(MapLoader.CubeFaceCorners[f, c], size);
                    verts[q + c] = p;
                    norms[q + c] = n;
                    tans[q + c] = tan;
                    uvs[q + c] = new Vector2(Vector3.Dot(p, uDir), Vector3.Dot(p, vDir)) / MapLoader.SurfaceTileMeters;
                }
                tris[t] = q; tris[t + 1] = q + 1; tris[t + 2] = q + 2;
                tris[t + 3] = q; tris[t + 4] = q + 2; tris[t + 5] = q + 3;
            }

            var mesh = new Mesh { name = name, vertices = verts, normals = norms, tangents = tans, uv = uvs, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float NextRange(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);
    }
}
