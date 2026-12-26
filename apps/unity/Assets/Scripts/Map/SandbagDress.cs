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
        /// <summary>Khối nhiều bao hơn ngưỡng này được chia đoạn dọc cạnh dài (≈ 3 m), dùng chung mesh giữa các đoạn.</summary>
        public const int MaxBagsPerSegment = 320;
        public const float SegmentMeters = 3f;
        // Khớp TT_KIND_SANDBAG: uv4 = (loại, hạt giống từng bao) để shader đổi sắc từng bao.
        private const float WeatherKindSandbag = 8f;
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
        private static Mesh _midPillowMesh;
        private static Mesh _farPillowMesh;

        /// <summary>Kiểm tra khối có đủ điều kiện xếp bao cát (cùng chất liệu, không nghiêng, đủ cỡ ≥ 1 bao).</summary>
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
            return bagCount > 0;
        }

        /// <summary>
        /// Sinh danh sách bao cát xếp so le lấp đầy khối w×h×d theo seed xác định; mọi bao đều nằm gọn trong ±4% khung khối.
        /// </summary>
        /// <remarks>joinStart / joinEnd: tường còn chạy tiếp ở đầu đó (đoạn của tường dài), gạch so le nối liền qua mối.</remarks>
        public static List<Bag> Layout(float w, float h, float d, int seed, bool joinStart = false, bool joinEnd = false)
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

                    // Bao vắt qua mối nối do đoạn trước đặt.
                    for (int k = odd && joinStart ? 1 : 0; k < cols; k++)
                    {
                        float uMin, uMax;
                        if (odd)
                        {
                            // Hàng lẻ dịch nửa bao và kẹp hai đầu để đầu tường phẳng, không thò khỏi khối.
                            uMin = Mathf.Max(-halfL, -halfL + (k - 0.5f) * cellL);
                            uMax = -halfL + (k + 0.5f) * cellL;
                            if (!joinEnd) uMax = Mathf.Min(halfL, uMax);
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
                        // Phình hơn ô để các bao đè lên nhau, không hở kẽ như gối xếp rời.
                        float sx = NextRange(rng, 1.01f, 1.11f);
                        float sy = NextRange(rng, 1.08f, 1.22f);
                        float sz = NextRange(rng, 0.96f, 1.08f);

                        float scaleL = (bagLen / BagLength) * sx;
                        float scaleH = (courseH / BagHeight) * sy;
                        float scaleW = (rowW / BagWidth) * sz;

                        ClampBagToBox(
                            ref yawJitter, ref scaleL, ref scaleH, ref scaleW,
                            maxU, maxV, maxY,
                            out float extU, out float extV, out float extY);

                        float u = Mathf.Clamp(uBase + du,
                            joinStart ? float.MinValue : -(maxU - extU),
                            joinEnd ? float.MaxValue : maxU - extU);
                        float v = Mathf.Clamp(vBase + dv, -(maxV - extV), maxV - extV);
                        float y = Mathf.Clamp(yBase, -(maxY - extY), maxY - extY);

                        // Chỉ xếp lớp vỏ: bao lõi (không ở mặt trước/sau, đầu tường hay lớp trên cùng) không bao giờ thấy được.
                        if (r > 0 && r < rows - 1 && (k > 0 || joinStart) && (k < cols - 1 || joinEnd) && c < courses - 1) continue;

                        Vector3 center = alongX ? new Vector3(u, y, v) : new Vector3(v, y, u);
                        float yaw = (alongX ? 0f : 90f) + yawJitter;
                        result.Add(new Bag(center, yaw, new Vector3(scaleL, scaleH, scaleW)));
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Dựng các lô bao cát (LOD0 GPU instancing + LOD1 khối đơn gộp theo chunk) dưới `Sandbags` và đánh dấu `placed[i] = true`
        /// để `CreateMergedBoxes` bỏ tam giác gốc nhưng giữ collider/phá huỷ. Trả về số khối đã thay thế.
        /// </summary>
        public static int Place(Transform mapRoot, BoxPlacement[] boxes, bool[] placed, LoadedMap loaded, Material material)
        {
            if (material == null || mapRoot == null || boxes == null || boxes.Length == 0 || placed == null)
            {
                return 0;
            }

            Transform sandbagsRoot = null;
            DressBatchBuilder builder = null;
            var combinedCache = new Dictionary<(int w, int h, int d, int variant), (Mesh full, Mesh mid, Mesh far)>();
            Mesh pillow = GetPillowMesh();
            Mesh midPillow = GetMidPillowMesh();
            Mesh farPillow = GetFarPillowMesh();

            int count = Mathf.Min(boxes.Length, placed.Length);
            int dressed = 0;

            for (int i = 0; i < count; i++)
            {
                if (placed[i]) continue;
                BoxPlacement b = boxes[i];
                if (!ShouldDress(b, out int bagCount)) continue;

                if (sandbagsRoot == null)
                {
                    // Đặt ngang hàng với Boxes/Props để tách khỏi chunk phá huỷ của CreateMergedBoxes.
                    var rootGo = new GameObject("Sandbags");
                    rootGo.layer = mapRoot.gameObject.layer;
                    sandbagsRoot = rootGo.transform;
                    sandbagsRoot.SetParent(mapRoot, false);
                    builder = new DressBatchBuilder(sandbagsRoot, loaded, "Sandbag");
                }

                bool alongX = b.w >= b.d;
                float longSize = alongX ? b.w : b.d;
                int segments = bagCount > MaxBagsPerSegment ? Mathf.Max(1, Mathf.CeilToInt(longSize / SegmentMeters)) : 1;
                float segLong = longSize / segments;
                float sw = alongX && segments > 1 ? segLong : b.w;
                float sd = !alongX && segments > 1 ? segLong : b.d;

                for (int s = 0; s < segments; s++)
                {
                    bool joinStart = s > 0;
                    bool joinEnd = s < segments - 1;
                    // Khối nguyên: 4 biến thể theo chỉ số; đoạn: đầu / cuối / 2 loại giữa.
                    int variant = segments == 1 ? i % 4 : 4 + (joinStart ? 1 : 0) + (joinEnd ? 2 : 0) + (joinStart && joinEnd ? 2 * (s & 1) : 0);
                    var meshKey = (Mathf.RoundToInt(sw * 10f), Mathf.RoundToInt(b.h * 10f), Mathf.RoundToInt(sd * 10f), variant);

                    if (!combinedCache.TryGetValue(meshKey, out var stack))
                    {
                        List<Bag> bags = Layout(sw, b.h, sd, segments == 1 ? i : variant, joinStart, joinEnd);
                        string name = $"SandbagStack_{meshKey.Item1}_{meshKey.Item2}_{meshKey.Item3}_{variant}";
                        stack = (BuildCombinedMesh(name, pillow, bags), BuildCombinedMesh(name + "_Mid", midPillow, bags), BuildCombinedMesh(name + "_Far", farPillow, bags));
                        loaded?.TrackAsset(stack.full);
                        loaded?.TrackAsset(stack.mid);
                        loaded?.TrackAsset(stack.far);
                        combinedCache[meshKey] = stack;
                    }

                    float offset = segments > 1 ? -longSize * 0.5f + (s + 0.5f) * segLong : 0f;
                    builder.Add(i, b, stack.full, Quaternion.identity, material, stack.mid,
                        alongX ? new Vector3(offset, 0f, 0f) : new Vector3(0f, 0f, offset), new Vector3(sw, b.h, sd), stack.far);
                }

                placed[i] = true;
                dressed++;
            }

            builder?.Build();
            return dressed;
        }

        /// <summary>Mesh một bao cát dạng gối siêu ellipsoid (104 tam giác, UV theo mét; giữ mặt đáy vì nhìn từ dưới lên thấy khe giữa các hàng), dùng chung qua cache tĩnh.</summary>
        public static Mesh GetPillowMesh()
        {
            if (_pillowMesh == null)
            {
                _pillowMesh = BuildPillowMesh();
            }
            return _pillowMesh;
        }

        /// <summary>Bao mức giữa (32 tam giác): cùng mặt siêu ellipsoid, cùng phép chiếu UV với bao gần nên đổi mức không nhảy hình.</summary>
        public static Mesh GetMidPillowMesh()
        {
            if (_midPillowMesh == null)
            {
                _midPillowMesh = BuildMidPillowMesh();
            }
            return _midPillowMesh;
        }

        /// <summary>Bao mức xa (12 tam giác): nội tiếp mặt bao đầy đủ nên dùng làm lưới đổ bóng không gây tự bóng.</summary>
        public static Mesh GetFarPillowMesh()
        {
            if (_farPillowMesh == null)
            {
                Vector3[] top = { new Vector3(0.85f, 1f, 0.85f), new Vector3(-0.85f, 1f, 0.85f), new Vector3(-0.85f, 1f, -0.85f), new Vector3(0.85f, 1f, -0.85f) };
                Vector3[] low = { new Vector3(1f, -0.7f, 1f), new Vector3(-1f, -0.7f, 1f), new Vector3(-1f, -0.7f, -1f), new Vector3(1f, -0.7f, -1f) };
                var cube = new List<Vector3> { top[0], top[1], top[2], top[0], top[2], top[3], low[0], low[1], low[2], low[0], low[2], low[3] };
                for (int q = 0; q < 4; q++)
                {
                    int n = (q + 1) % 4;
                    cube.AddRange(new[] { low[q], low[n], top[n], low[q], top[n], top[q] });
                }
                _farPillowMesh = BuildCoarseMesh("SandbagPillowFar", cube);
            }
            return _farPillowMesh;
        }

        private static Mesh BuildMidPillowMesh()
        {
            var cube = new List<Vector3>();
            // Vòng xích đạo 8 điểm (giữ đúng dài/rộng), vòng trên/dưới 4 điểm + 1 tâm (giữ đúng cao).
            Vector3[] ring =
            {
                new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1), new Vector3(-1, 0, 1),
                new Vector3(-1, 0, 0), new Vector3(-1, 0, -1), new Vector3(0, 0, -1), new Vector3(1, 0, -1),
            };
            foreach (float y in new[] { 1f, -1f })
            {
                const float t = 0.6f;
                Vector3[] cap = { new Vector3(t, y, t), new Vector3(-t, y, t), new Vector3(-t, y, -t), new Vector3(t, y, -t) };
                for (int q = 0; q < 4; q++)
                {
                    Vector3 next = cap[(q + 1) % 4];
                    cube.AddRange(new[] { ring[2 * q], ring[2 * q + 1], cap[q] });
                    cube.AddRange(new[] { ring[2 * q + 1], ring[(2 * q + 2) % 8], cap[q] });
                    cube.AddRange(new[] { ring[(2 * q + 2) % 8], next, cap[q] });
                    cube.AddRange(new[] { new Vector3(0, y, 0), cap[q], next });
                }
            }
            return BuildCoarseMesh("SandbagPillowMid", cube);
        }

        // Tam giác cho theo điểm trên khối lập phương đơn vị, nắn lên mặt bao; UV chiếu theo mét như bao gần.
        private static Mesh BuildCoarseMesh(string name, List<Vector3> cube)
        {
            float hx = BagLength * 0.5f;
            float hy = BagHeight * 0.5f;
            float hz = BagWidth * 0.5f;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var index = new Dictionary<(Vector3 p, int axis), int>();

            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 pa = ShapePillowPoint(a, hx, hy, hz);
                Vector3 pb = ShapePillowPoint(b, hx, hy, hz);
                Vector3 pc = ShapePillowPoint(c, hx, hy, hz);
                Vector3 n = Vector3.Cross(pb - pa, pc - pa);
                if (Vector3.Dot(n, pa + pb + pc) < 0f) (pb, pc) = (pc, pb);
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                int axis = ay >= ax && ay >= az ? 1 : (az >= ax ? 2 : 0);
                foreach (Vector3 p in new[] { pa, pb, pc })
                {
                    if (!index.TryGetValue((p, axis), out int i))
                    {
                        i = index[(p, axis)] = verts.Count;
                        verts.Add(p);
                        uvs.Add(axis == 1 ? new Vector2(p.x + hx, p.z + hz)
                            : axis == 2 ? new Vector2(p.x + hx, p.y + hy)
                            : new Vector2(p.z + hz, p.y + hy));
                    }
                    tris.Add(i);
                }
            }

            for (int i = 0; i < cube.Count; i += 3) Triangle(cube[i], cube[i + 1], cube[i + 2]);

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            SmoothSharedVertexNormals(mesh, verts);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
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
            var kinds = new Vector2[bags.Count * pillow.vertexCount];
            for (int i = 0; i < kinds.Length; i++)
            {
                kinds[i] = new Vector2(WeatherKindSandbag, (i / pillow.vertexCount * 0.618034f) % 1f);
            }
            mesh.SetUVs(4, kinds);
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
            // Bậc cao: mặt trên/dưới bẹt như bao đất bị đè, không phồng như gối.
            const float pXZ = 3.4f;
            const float pY = 4.5f;
            float ax = Mathf.Pow(Mathf.Abs(c.x), pXZ);
            float az = Mathf.Pow(Mathf.Abs(c.z), pXZ);
            float ay = Mathf.Pow(Mathf.Abs(c.y), pY);
            float k = Mathf.Pow(Mathf.Pow(ax + az, pY / pXZ) + ay, -1f / pY);

            float nx = c.x * k;
            float ny = c.y * k;
            float nz = c.z * k;

            // Hai đầu bẹp thành mép may; bốn góc túi chìa ra thành "tai".
            float seamPinch = 1f - 0.45f * Mathf.Pow(Mathf.Abs(nx), 6f);
            if (Mathf.Abs(c.x) > 0.99f && Mathf.Abs(c.z) > 0.99f && Mathf.Abs(c.y) < 0.01f)
            {
                nx *= 1.21f;
                nz *= 1.12f;
            }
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
