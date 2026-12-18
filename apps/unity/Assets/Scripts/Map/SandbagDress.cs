using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>
    /// Vẽ các khối vật liệu "sandbag" thành từng hàng bao cát xếp so le (chỉ phần hình ảnh; va chạm, chặn đạn và phá huỷ
    /// vẫn giữ nguyên trên BoxCollider và hệ thống hộp của MapLoader/DestructionWorld).
    /// </summary>
    public static class SandbagDress
    {
        public const float BagLength = 0.50f;
        public const float BagWidth = 0.30f;
        public const float BagHeight = 0.13f;
        public const int MaxBagsPerBox = 320;
        public const float LodScreenHeight = 0.035f;

        private const float TiltEpsilon = 1e-3f;
        // Chừa biên 3,8% thay vì 4% để sai số dấu phẩy động không vượt ngưỡng ±4%.
        private const float BoundMarginRatio = 0.038f;
        private const int SegX = 4;
        private const int SegY = 2;
        private const int SegZ = 3;

        /// <summary>Một bao cát trong hệ toạ độ cục bộ của khối (gốc ở tâm khối).</summary>
        public readonly struct Bag
        {
            public readonly Vector3 Center;
            public readonly float Yaw;
            public readonly Vector3 Scale;

            public Bag(Vector3 center, float yaw, Vector3 scale)
            {
                Center = center;
                Yaw = yaw;
                Scale = scale;
            }
        }

        private static Mesh _pillowMesh;

        /// <summary>Kiểm tra khối có đủ điều kiện xếp bao cát (cùng chất liệu, không nghiêng, đủ cỡ ≥ 1 bao, không quá giới hạn).</summary>
        public static bool ShouldDress(BoxPlacement b, out int bagCount)
        {
            bagCount = 0;
            if (b == null) return false;
            if (!string.Equals(b.mat, "sandbag", StringComparison.Ordinal)) return false;
            if (!string.IsNullOrEmpty(b.prop)) return false;
            if (Mathf.Abs(b.pitch) > TiltEpsilon || Mathf.Abs(b.roll) > TiltEpsilon) return false;

            float longSize = Mathf.Max(b.w, b.d);
            float shortSize = Mathf.Min(b.w, b.d);
            if (b.h < BagHeight || longSize < BagLength || shortSize < BagWidth) return false;

            ComputeGrid(b.w, b.h, b.d, out _, out int courses, out int rows, out int bagsPerRow);
            long total = 0;
            for (int c = 0; c < courses && total <= int.MaxValue; c++)
            {
                int cols = (c & 1) == 1 ? bagsPerRow + 1 : bagsPerRow;
                total += (long)rows * cols;
                if (c < courses - 1 && rows > 2 && cols > 2) total -= (long)(rows - 2) * (cols - 2);
            }
            bagCount = total > int.MaxValue ? int.MaxValue : (int)total;
            return bagCount > 0 && bagCount <= MaxBagsPerBox;
        }

        /// <summary>
        /// Sinh danh sách bao cát xếp so le lấp đầy khối w×h×d theo seed xác định; mọi bao đều nằm gọn trong ±4% khung khối.
        /// </summary>
        public static List<Bag> Layout(float w, float h, float d, int seed)
        {
            if (!(w > 0f && h > 0f && d > 0f)) return new List<Bag>();

            ComputeGrid(w, h, d, out bool alongX, out int courses, out int rows, out int bagsPerRow);
            float longSize = alongX ? w : d;
            float shortSize = alongX ? d : w;
            float courseH = h / courses;
            float rowW = shortSize / rows;
            float cellL = longSize / bagsPerRow;

            float halfL = longSize * 0.5f;
            float halfS = shortSize * 0.5f;
            float halfH = h * 0.5f;
            float maxU = halfL + BoundMarginRatio * longSize;
            float maxV = halfS + BoundMarginRatio * shortSize;
            float maxY = halfH + BoundMarginRatio * h;

            var result = new List<Bag>();
            var rng = new System.Random(seed);

            for (int c = 0; c < courses; c++)
            {
                float yBase = -halfH + (c + 0.5f) * courseH;
                bool odd = (c & 1) == 1;
                int cols = odd ? bagsPerRow + 1 : bagsPerRow;

                for (int r = 0; r < rows; r++)
                {
                    float vBase = -halfS + (r + 0.5f) * rowW;

                    for (int k = 0; k < cols; k++)
                    {
                        float uMin, uMax;
                        if (odd)
                        {
                            // Hàng lẻ dịch nửa bao và kẹp hai đầu để đầu tường phẳng, không thò khỏi khối.
                            uMin = Mathf.Max(-halfL, -halfL + (k - 0.5f) * cellL);
                            uMax = Mathf.Min(halfL, -halfL + (k + 0.5f) * cellL);
                        }
                        else
                        {
                            uMin = -halfL + k * cellL;
                            uMax = uMin + cellL;
                        }

                        float uBase = 0.5f * (uMin + uMax);
                        float bagLen = uMax - uMin;

                        float yawJitter = NextRange(rng, -5f, 5f);
                        float du = NextRange(rng, -0.02f, 0.02f);
                        float dv = NextRange(rng, -0.02f, 0.02f);
                        float sx = NextRange(rng, 0.92f, 1.06f);
                        float sy = NextRange(rng, 0.92f, 1.06f);
                        float sz = NextRange(rng, 0.92f, 1.06f);

                        float scaleL = (bagLen / BagLength) * sx;
                        float scaleH = (courseH / BagHeight) * sy;
                        float scaleW = (rowW / BagWidth) * sz;

                        ClampBagToBox(
                            ref yawJitter, ref scaleL, ref scaleH, ref scaleW,
                            maxU, maxV, maxY,
                            out float extU, out float extV, out float extY);

                        float u = Mathf.Clamp(uBase + du, -(maxU - extU), maxU - extU);
                        float v = Mathf.Clamp(vBase + dv, -(maxV - extV), maxV - extV);
                        float y = Mathf.Clamp(yBase, -(maxY - extY), maxY - extY);

                        // Chỉ xếp lớp vỏ: bao lõi (không ở mặt trước/sau, đầu tường hay lớp trên cùng) không bao giờ thấy được.
                        if (r > 0 && r < rows - 1 && k > 0 && k < cols - 1 && c < courses - 1) continue;

                        Vector3 center = alongX ? new Vector3(u, y, v) : new Vector3(v, y, u);
                        float yaw = (alongX ? 0f : 90f) + yawJitter;
                        result.Add(new Bag(center, yaw, new Vector3(scaleL, scaleH, scaleW)));
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Dựng các nhóm bao cát (LOD0 chi tiết + LOD1 khối đơn 12 tam giác) dưới `Sandbags` và đánh dấu `placed[i] = true`
        /// để `CreateMergedBoxes` bỏ tam giác gốc nhưng giữ collider/phá huỷ. Trả về số khối đã thay thế.
        /// </summary>
        public static int Place(Transform mapRoot, BoxPlacement[] boxes, bool[] placed, LoadedMap loaded, Material material)
        {
            if (material == null || mapRoot == null || boxes == null || boxes.Length == 0 || placed == null)
            {
                return 0;
            }

            Transform sandbagsRoot = null;
            var combinedCache = new Dictionary<(int w, int h, int d, int variant), Mesh>();
            var lodBoxCache = new Dictionary<(int w, int h, int d), Mesh>();
            Mesh pillow = GetPillowMesh();

            int count = Mathf.Min(boxes.Length, placed.Length);
            int dressed = 0;

            for (int i = 0; i < count; i++)
            {
                if (placed[i]) continue;
                BoxPlacement b = boxes[i];
                if (!ShouldDress(b, out _)) continue;

                if (sandbagsRoot == null)
                {
                    // Đặt ngang hàng với Boxes/Props để tách khỏi chunk phá huỷ của CreateMergedBoxes.
                    sandbagsRoot = new GameObject("Sandbags").transform;
                    sandbagsRoot.SetParent(mapRoot, false);
                }

                int kw = Mathf.RoundToInt(b.w * 10f);
                int kh = Mathf.RoundToInt(b.h * 10f);
                int kd = Mathf.RoundToInt(b.d * 10f);
                var meshKey = (kw, kh, kd, i % 4);

                if (!combinedCache.TryGetValue(meshKey, out Mesh stackMesh))
                {
                    List<Bag> bags = Layout(b.w, b.h, b.d, i);
                    stackMesh = BuildCombinedMesh($"SandbagStack_{kw}_{kh}_{kd}_{i % 4}", pillow, bags);
                    loaded?.TrackAsset(stackMesh);
                    combinedCache[meshKey] = stackMesh;
                }

                var boxKey = (kw, kh, kd);
                if (!lodBoxCache.TryGetValue(boxKey, out Mesh lodBoxMesh))
                {
                    lodBoxMesh = BuildPlainBoxMesh($"SandbagLodBox_{kw}_{kh}_{kd}", b.w, b.h, b.d);
                    loaded?.TrackAsset(lodBoxMesh);
                    lodBoxCache[boxKey] = lodBoxMesh;
                }

                var group = new GameObject($"Sandbag_{i}");
                group.transform.SetParent(sandbagsRoot, false);
                group.transform.localPosition = new Vector3(-b.x, b.y, b.z);
                group.transform.localRotation = MapLoader.BoxRotation(b);

                MeshRenderer r0 = CreatePart(group.transform, "LOD0", stackMesh, material);
                MeshRenderer r1 = CreatePart(group.transform, "LOD1", lodBoxMesh, material);

                LODGroup lodGroup = group.AddComponent<LODGroup>();
                lodGroup.SetLODs(new[]
                {
                    new LOD(LodScreenHeight, new Renderer[] { r0 }),
                    // Giữ LOD1 luôn hiện ở mọi khoảng cách xa (0f) giống hộp gốc, chỉ tốn 12 tam giác.
                    new LOD(0f, new Renderer[] { r1 }),
                });
                lodGroup.RecalculateBounds();

                loaded?.SetPropGroup(i, group);
                placed[i] = true;
                dressed++;
            }

            return dressed;
        }

        /// <summary>Mesh một bao cát dạng gối siêu ellipsoid (~104 tam giác, UV theo mét), dùng chung qua cache tĩnh.</summary>
        public static Mesh GetPillowMesh()
        {
            if (_pillowMesh == null)
            {
                _pillowMesh = BuildPillowMesh();
            }
            return _pillowMesh;
        }

        private static void ComputeGrid(float w, float h, float d, out bool alongX, out int courses, out int rows, out int bagsPerRow)
        {
            alongX = w >= d;
            float longSize = alongX ? w : d;
            float shortSize = alongX ? d : w;
            courses = Mathf.Max(1, Mathf.RoundToInt(h / BagHeight));
            rows = Mathf.Max(1, Mathf.RoundToInt(shortSize / BagWidth));
            bagsPerRow = Mathf.Max(1, Mathf.RoundToInt(longSize / BagLength));
        }

        private static void ClampBagToBox(
            ref float yawJitter,
            ref float scaleL,
            ref float scaleH,
            ref float scaleW,
            float maxU,
            float maxV,
            float maxY,
            out float extU,
            out float extV,
            out float extY)
        {
            float actualL = BagLength * scaleL;
            float actualH = BagHeight * scaleH;
            float actualW = BagWidth * scaleW;

            float rad = yawJitter * Mathf.Deg2Rad;
            float cYaw = Mathf.Abs(Mathf.Cos(rad));
            float sYaw = Mathf.Abs(Mathf.Sin(rad));
            extU = 0.5f * (actualL * cYaw + actualW * sYaw);
            extV = 0.5f * (actualW * cYaw + actualL * sYaw);
            extY = 0.5f * actualH;

            if (extU > maxU || extV > maxV)
            {
                // Ở tường hẹp một hàng, xoay ±5° dễ làm cạnh dài lấn ngang > 4%; hạ nhẹ góc xoay trước khi co cỡ.
                float ratio = 1f;
                if (extU > maxU && actualW * sYaw > 1e-5f)
                {
                    ratio = Mathf.Min(ratio, Mathf.Max(0f, (maxU - 0.5f * actualL * cYaw) / (0.5f * actualW * sYaw)));
                }
                if (extV > maxV && actualL * sYaw > 1e-5f)
                {
                    ratio = Mathf.Min(ratio, Mathf.Max(0f, (maxV - 0.5f * actualW * cYaw) / (0.5f * actualL * sYaw)));
                }
                yawJitter *= Mathf.Clamp01(ratio);
                rad = yawJitter * Mathf.Deg2Rad;
                cYaw = Mathf.Abs(Mathf.Cos(rad));
                sYaw = Mathf.Abs(Mathf.Sin(rad));
                extU = 0.5f * (actualL * cYaw + actualW * sYaw);
                extV = 0.5f * (actualW * cYaw + actualL * sYaw);

                if (extU > maxU)
                {
                    float shrink = maxU / extU;
                    scaleL *= shrink;
                    actualL *= shrink;
                    extU = 0.5f * (actualL * cYaw + actualW * sYaw);
                    extV = 0.5f * (actualW * cYaw + actualL * sYaw);
                }
                if (extV > maxV)
                {
                    float shrink = maxV / extV;
                    scaleW *= shrink;
                    actualW *= shrink;
                    extV = 0.5f * (actualW * cYaw + actualL * sYaw);
                }
            }

            if (extY > maxY)
            {
                scaleH *= maxY / extY;
                extY = maxY;
            }
        }

        private static MeshRenderer CreatePart(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return mr;
        }

        private static Mesh BuildCombinedMesh(string name, Mesh pillow, List<Bag> bags)
        {
            var instances = new CombineInstance[bags.Count];
            for (int i = 0; i < bags.Count; i++)
            {
                Bag bag = bags[i];
                instances[i] = new CombineInstance
                {
                    mesh = pillow,
                    transform = Matrix4x4.TRS(bag.Center, Quaternion.Euler(0f, bag.Yaw, 0f), bag.Scale),
                };
            }

            var mesh = new Mesh { name = name };
            if (bags.Count * pillow.vertexCount > 65535)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.CombineMeshes(instances, true, true);
            mesh.RecalculateBounds();
            return mesh;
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
                Vector3 n = MapLoader.CubeFaceNormals[f];
                Vector3 uDir = MapLoader.FaceAxisU[f];
                Vector3 vDir = MapLoader.FaceAxisV[f];
                float handed = Vector3.Dot(Vector3.Cross(n, uDir), vDir) < 0f ? -1f : 1f;
                var tan = new Vector4(uDir.x, uDir.y, uDir.z, handed);

                int q = f * 4;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 p = Vector3.Scale(MapLoader.CubeFaceCorners[f, c], size);
                    verts[q + c] = p;
                    norms[q + c] = n;
                    tans[q + c] = tan;
                    uvs[q + c] = new Vector2(Vector3.Dot(p, uDir), Vector3.Dot(p, vDir)) / MapLoader.SurfaceTileMeters;
                }

                int t = f * 6;
                tris[t + 0] = q + 0;
                tris[t + 1] = q + 1;
                tris[t + 2] = q + 2;
                tris[t + 3] = q + 0;
                tris[t + 4] = q + 2;
                tris[t + 5] = q + 3;
            }

            var mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.tangents = tans;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildPillowMesh()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            float hx = BagLength * 0.5f;
            float hy = BagHeight * 0.5f;
            float hz = BagWidth * 0.5f;

            // 6 mặt hộp chia lưới 4×2×3 (104 tam giác) rồi nắn thành siêu ellipsoid phình hông, dẹt đỉnh/đáy.
            AddPillowFace(verts, uvs, tris, SegX, SegZ, (u, v) => new Vector3(u, 1f, v), (p) => new Vector2(p.x + hx, p.z + hz), hx, hy, hz);
            AddPillowFace(verts, uvs, tris, SegX, SegZ, (u, v) => new Vector3(u, -1f, -v), (p) => new Vector2(p.x + hx, p.z + hz), hx, hy, hz);
            AddPillowFace(verts, uvs, tris, SegX, SegY, (u, v) => new Vector3(-u, v, 1f), (p) => new Vector2(p.x + hx, p.y + hy), hx, hy, hz);
            AddPillowFace(verts, uvs, tris, SegX, SegY, (u, v) => new Vector3(u, v, -1f), (p) => new Vector2(p.x + hx, p.y + hy), hx, hy, hz);
            AddPillowFace(verts, uvs, tris, SegZ, SegY, (u, v) => new Vector3(1f, v, u), (p) => new Vector2(p.z + hz, p.y + hy), hx, hy, hz);
            AddPillowFace(verts, uvs, tris, SegZ, SegY, (u, v) => new Vector3(-1f, v, -u), (p) => new Vector2(p.z + hz, p.y + hy), hx, hy, hz);

            var mesh = new Mesh { name = "SandbagPillow" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();

            // Hàn pháp tuyến ở các đỉnh trùng vị trí giữa các mặt để bao gối tròn mượt, không lộ gờ cạnh hộp.
            SmoothSharedVertexNormals(mesh, verts);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddPillowFace(
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            int segU,
            int segV,
            Func<float, float, Vector3> cubePoint,
            Func<Vector3, Vector2> uvMap,
            float hx,
            float hy,
            float hz)
        {
            int start = verts.Count;
            for (int iv = 0; iv <= segV; iv++)
            {
                float v = -1f + 2f * iv / segV;
                for (int iu = 0; iu <= segU; iu++)
                {
                    float u = -1f + 2f * iu / segU;
                    Vector3 pos = ShapePillowPoint(cubePoint(u, v), hx, hy, hz);
                    verts.Add(pos);
                    uvs.Add(uvMap(pos));
                }
            }

            int stride = segU + 1;
            for (int iv = 0; iv < segV; iv++)
            {
                for (int iu = 0; iu < segU; iu++)
                {
                    int i00 = start + iv * stride + iu;
                    int i10 = i00 + 1;
                    int i01 = i00 + stride;
                    int i11 = i01 + 1;
                    tris.Add(i00);
                    tris.Add(i01);
                    tris.Add(i11);
                    tris.Add(i00);
                    tris.Add(i11);
                    tris.Add(i10);
                }
            }
        }

        private static Vector3 ShapePillowPoint(Vector3 c, float hx, float hy, float hz)
        {
            // Bậc pXZ=2.6, pY=3.2 làm bo góc mềm nhưng vẫn dẹt mặt trên/dưới và phình hông như bao cát thật.
            const float pXZ = 2.6f;
            const float pY = 3.2f;
            float ax = Mathf.Pow(Mathf.Abs(c.x), pXZ);
            float az = Mathf.Pow(Mathf.Abs(c.z), pXZ);
            float ay = Mathf.Pow(Mathf.Abs(c.y), pY);
            float k = Mathf.Pow(Mathf.Pow(ax + az, pY / pXZ) + ay, -1f / pY);

            float nx = c.x * k;
            float ny = c.y * k;
            float nz = c.z * k;

            // Thắt nhẹ hai đầu mép may để nhìn giống bao buộc miệng.
            float seamPinch = 1f - 0.08f * nx * nx;
            return new Vector3(nx * hx, ny * hy * seamPinch, nz * hz);
        }

        private static void SmoothSharedVertexNormals(Mesh mesh, List<Vector3> verts)
        {
            Vector3[] normals = mesh.normals;
            var accum = new Dictionary<(int, int, int), Vector3>(verts.Count);
            var keys = new (int, int, int)[verts.Count];

            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 p = verts[i];
                var key = (
                    Mathf.RoundToInt(p.x * 10000f),
                    Mathf.RoundToInt(p.y * 10000f),
                    Mathf.RoundToInt(p.z * 10000f));
                keys[i] = key;
                accum.TryGetValue(key, out Vector3 sum);
                accum[key] = sum + normals[i];
            }

            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 n = accum[keys[i]];
                normals[i] = n.sqrMagnitude > 1e-8f ? n.normalized : normals[i];
            }
            mesh.normals = normals;
        }

        private static float NextRange(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }
    }
}
