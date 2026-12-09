using System;
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>
    /// Một thanh chi tiết kiến trúc (khung cửa sổ, gờ mái, viền chân tường, bậc cửa) sinh theo kích thước khối nhà.
    /// </summary>
    public readonly struct DetailBox
    {
        public readonly Vector3 Center;
        public readonly Vector3 Size;
        public readonly Quaternion Rotation;
        public readonly string MaterialKey;
        public readonly string Tint;
        /// <summary>Chỉ số (trong mảng boxes của bản đồ) của khối sở hữu chi tiết; khối đó vỡ thì chi tiết biến mất. -1 = không gắn.</summary>
        public readonly int Owner;
        /// <summary>Khối thứ hai cùng sở hữu (khung cửa sổ nằm giữa bệ và thanh trên: vỡ một trong hai là mất khung). -1 = không có.</summary>
        public readonly int Owner2;

        public DetailBox(Vector3 center, Vector3 size, Quaternion rotation, string materialKey, string tint, int owner = -1, int owner2 = -1)
        {
            Center = center;
            Size = size;
            Rotation = rotation;
            MaterialKey = materialKey;
            Tint = tint;
            Owner = owner;
            Owner2 = owner2;
        }
    }

    /// <summary>
    /// Sinh chi tiết kiến trúc rẻ mà đẹp cho nhà (building &gt; 0): khung cửa sổ (bệ đá, khung gỗ, đố giữa), khung cửa ra vào
    /// kèm bậc thềm ngoài, viền chân móng và gờ mái/nóc mái. Gộp theo ô 96 m (một mesh nhiều submesh) dùng lại vật liệu PBR
    /// sẵn có, tách riêng khỏi BoxesRoot để không ảnh hưởng cơ chế phá huỷ theo 24 đỉnh/khối của DestructionWorld.
    /// </summary>
    public static class BuildingDetails
    {
        public const float ChunkSize = 96f;

        private const string FrameWoodMat = "wood";
        private const string FrameWoodTint = "#5c432c";
        private const string TrimStoneMat = "stone";
        private const string TrimStoneTint = "#8c867a";
        private const string RidgeRoofMat = "roof";
        private const string RidgeRoofTint = "#6b382c";

        private sealed class BuildingGroup
        {
            public BoxPlacement BaseBox;
            public int BaseIdx = -1;
            public readonly List<BoxPlacement> Walls = new List<BoxPlacement>();
            public readonly List<int> WallIdx = new List<int>();
            public readonly List<BoxPlacement> Roofs = new List<BoxPlacement>();
            public readonly List<int> RoofIdx = new List<int>();
        }

        /// <summary>
        /// Sinh các thanh chi tiết kiến trúc (pure data, toạ độ Unity) từ danh sách khối của bản đồ.
        /// Tách riêng khỏi bước gộp mesh để test EditMode kiểm được kích thước và số lượng chi tiết.
        /// </summary>
        public static List<DetailBox> Generate(BoxPlacement[] boxes)
        {
            var result = new List<DetailBox>(256);
            if (boxes == null || boxes.Length == 0) return result;

            var buildings = new Dictionary<int, BuildingGroup>();
            for (int i = 0; i < boxes.Length; i++)
            {
                BoxPlacement b = boxes[i];
                if (b == null || b.building <= 0) continue;
                if (!buildings.TryGetValue(b.building, out BuildingGroup g))
                {
                    g = new BuildingGroup();
                    buildings[b.building] = g;
                }
                if (b.part == "base") { g.BaseBox = b; g.BaseIdx = i; }
                else if (b.part == "wall") { g.Walls.Add(b); g.WallIdx.Add(i); }
                else if (b.part == "roof") { g.Roofs.Add(b); g.RoofIdx.Add(i); }
            }

            foreach (BuildingGroup g in buildings.Values)
            {
                AppendBasePlinth(g.BaseBox, g.BaseIdx, result);
                AppendWalls(g, result);
                AppendRoofs(g.Roofs, g.RoofIdx, result);
            }

            return result;
        }

        /// <summary>Dựng các mesh gộp dưới `BuildingDetails` (con của mapRoot), trả về số MeshRenderer đã tạo.</summary>
        public static int Build(
            Transform mapRoot,
            MapMeta meta,
            BoxPlacement[] boxes,
            MapVisualOptions options,
            LoadedMap loaded)
        {
            List<DetailBox> details = Generate(boxes);
            if (details.Count == 0) return 0;

            float half = meta != null && meta.half > 0f ? meta.half : 240f;
            var chunks = new Dictionary<(int cx, int cz), List<DetailBox>>();
            for (int i = 0; i < details.Count; i++)
            {
                DetailBox d = details[i];
                int cx = Mathf.FloorToInt((d.Center.x + half) / ChunkSize);
                int cz = Mathf.FloorToInt((d.Center.z + half) / ChunkSize);
                var key = (cx, cz);
                if (!chunks.TryGetValue(key, out List<DetailBox> list))
                {
                    list = new List<DetailBox>(32);
                    chunks[key] = list;
                }
                list.Add(d);
            }

            Transform detailsRoot = new GameObject("BuildingDetails").transform;
            detailsRoot.SetParent(mapRoot, false);
            // Theo dõi khối vỡ: chi tiết thuộc khối đã vỡ bị bỏ khỏi mesh (xem BuildingDetailsRuntime).
            BuildingDetailsRuntime runtime = detailsRoot.gameObject.AddComponent<BuildingDetailsRuntime>();
            runtime.Init(boxes != null ? boxes.Length : 0);

            Shader boxShader = options?.BoxShader ?? ShaderLibrary.ResolveLit();
            var materials = new MapLoader.BoxMaterialCache(boxShader, options, loaded);
            int rendererCount = 0;

            foreach (var kvp in chunks)
            {
                (int cx, int cz) = kvp.Key;
                Vector3 origin = new Vector3(-half + (cx + 0.5f) * ChunkSize, 0f, -half + (cz + 0.5f) * ChunkSize);
                var subs = new List<(string mat, string tint)>();
                Mesh mesh = BuildChunkMesh($"Details_{cx}_{cz}", origin, kvp.Value, subs, out List<List<int>> subTris, out List<List<int>> subDetail);
                loaded.TrackAsset(mesh);

                var go = new GameObject($"DetailCell_{cx}_{cz}");
                go.transform.SetParent(detailsRoot, false);
                go.transform.localPosition = origin;

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;

                var mats = new Material[subs.Count];
                for (int s = 0; s < subs.Count; s++)
                {
                    mats[s] = materials.Get(subs[s].mat, subs[s].tint);
                }
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                runtime.AddCell(mr, mesh, kvp.Value, subTris, subDetail);
                rendererCount++;
            }

            return rendererCount;
        }

        private static void AppendBasePlinth(BoxPlacement baseBox, int baseIdx, List<DetailBox> dst)
        {
            if (baseBox == null || baseBox.w < 3f || baseBox.d < 3f || baseBox.h < 0.5f) return;

            Vector3 c = UnityCenter(baseBox);
            Quaternion q = MapLoader.BoxRotation(baseBox);
            float y = baseBox.h * 0.5f - 0.08f;
            float trimH = 0.16f;
            float trimD = 0.09f;
            float outOff = 0.025f;

            // Bốn thanh viền mép trên phần móng (nổi nhẹ ra ngoài 0,07 m, không trùng mặt nên không bị z-fighting).
            dst.Add(new DetailBox(c + q * new Vector3(0f, y, -baseBox.d * 0.5f - outOff), new Vector3(baseBox.w + 0.14f, trimH, trimD), q, TrimStoneMat, TrimStoneTint, baseIdx));
            dst.Add(new DetailBox(c + q * new Vector3(0f, y, baseBox.d * 0.5f + outOff), new Vector3(baseBox.w + 0.14f, trimH, trimD), q, TrimStoneMat, TrimStoneTint, baseIdx));
            dst.Add(new DetailBox(c + q * new Vector3(-baseBox.w * 0.5f - outOff, y, 0f), new Vector3(trimD, trimH, baseBox.d + 0.02f), q, TrimStoneMat, TrimStoneTint, baseIdx));
            dst.Add(new DetailBox(c + q * new Vector3(baseBox.w * 0.5f + outOff, y, 0f), new Vector3(trimD, trimH, baseBox.d + 0.02f), q, TrimStoneMat, TrimStoneTint, baseIdx));
        }

        private static void AppendWalls(BuildingGroup g, List<DetailBox> dst)
        {
            Vector3 baseCenter = g.BaseBox != null ? UnityCenter(g.BaseBox) : Vector3.zero;
            float baseTopY = g.BaseBox != null ? g.BaseBox.y + g.BaseBox.h * 0.5f : float.NaN;

            for (int i = 0; i < g.Walls.Count; i++)
            {
                BoxPlacement w = g.Walls[i];
                int wIdx = g.WallIdx[i];
                bool alongX = w.w >= w.d;
                float span = alongX ? w.w : w.d;
                float thick = alongX ? w.d : w.w;
                if (span < 1.0f || thick > 0.6f) continue;

                Quaternion q = MapLoader.BoxRotation(w) * (alongX ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f));

                // 1) Bệ tường dưới cửa sổ (h ≈ 1,0 m) ghép với thanh tường trên (khoảng hở ~1,15 m).
                if (Mathf.Abs(w.h - 1.0f) < 0.06f)
                {
                    float sillTop = w.y + w.h * 0.5f;
                    if (TryFindWindowLintel(g.Walls, w, sillTop, out float lintelBot, out int lintelListIdx))
                    {
                        int lintelIdx = g.WallIdx[lintelListIdx];
                        float winH = lintelBot - sillTop;
                        Vector3 mid = new Vector3(-w.x, (sillTop + lintelBot) * 0.5f, w.z);
                        // Bệ đá dưới cửa sổ.
                        dst.Add(new DetailBox(mid + q * new Vector3(0f, -winH * 0.5f + 0.025f, 0f), new Vector3(span + 0.08f, 0.07f, thick + 0.12f), q, TrimStoneMat, TrimStoneTint, wIdx, lintelIdx));
                        // Thanh gỗ trên.
                        dst.Add(new DetailBox(mid + q * new Vector3(0f, winH * 0.5f - 0.025f, 0f), new Vector3(span + 0.06f, 0.07f, thick + 0.09f), q, FrameWoodMat, FrameWoodTint, wIdx, lintelIdx));
                        // Hai thanh dọc khung bên.
                        float jambX = span * 0.5f - 0.035f;
                        dst.Add(new DetailBox(mid + q * new Vector3(-jambX, 0f, 0f), new Vector3(0.07f, winH - 0.05f, thick + 0.06f), q, FrameWoodMat, FrameWoodTint, wIdx, lintelIdx));
                        dst.Add(new DetailBox(mid + q * new Vector3(jambX, 0f, 0f), new Vector3(0.07f, winH - 0.05f, thick + 0.06f), q, FrameWoodMat, FrameWoodTint, wIdx, lintelIdx));
                        // Đố chữ thập chia ô cửa.
                        dst.Add(new DetailBox(mid, new Vector3(0.05f, winH - 0.06f, 0.07f), q, FrameWoodMat, FrameWoodTint, wIdx, lintelIdx));
                        dst.Add(new DetailBox(mid + q * new Vector3(0f, winH * 0.14f, 0f), new Vector3(span - 0.10f, 0.045f, 0.07f), q, FrameWoodMat, FrameWoodTint, wIdx, lintelIdx));
                    }
                    continue;
                }

                // 2) Thanh tường trên cửa ra vào tầng trệt (h ≈ 0,55 m, đáy cách sàn ~2,45 m).
                if (Mathf.Abs(w.h - 0.55f) < 0.06f)
                {
                    float lintelBot = w.y - w.h * 0.5f;
                    float floorY = !float.IsNaN(baseTopY) ? baseTopY : lintelBot - 2.45f;
                    float doorH = lintelBot - floorY;
                    if (doorH < 2.0f || doorH > 2.9f) continue;

                    Vector3 mid = new Vector3(-w.x, (floorY + lintelBot) * 0.5f, w.z);
                    // Khung cửa gỗ.
                    dst.Add(new DetailBox(mid + q * new Vector3(0f, doorH * 0.5f - 0.03f, 0f), new Vector3(span + 0.06f, 0.08f, thick + 0.09f), q, FrameWoodMat, FrameWoodTint, wIdx));
                    float jambX = span * 0.5f - 0.04f;
                    dst.Add(new DetailBox(mid + q * new Vector3(-jambX, 0f, 0f), new Vector3(0.08f, doorH - 0.06f, thick + 0.07f), q, FrameWoodMat, FrameWoodTint, wIdx));
                    dst.Add(new DetailBox(mid + q * new Vector3(jambX, 0f, 0f), new Vector3(0.08f, doorH - 0.06f, thick + 0.07f), q, FrameWoodMat, FrameWoodTint, wIdx));

                    // Bậc thềm đá phía ngoài cửa (chỉ đặt khi có móng xác định được mặt ngoài).
                    if (g.BaseBox != null)
                    {
                        Vector3 doorPos = new Vector3(-w.x, floorY, w.z);
                        Vector3 wallFwd = q * Vector3.forward;
                        float outSign = Vector3.Dot(doorPos - baseCenter, wallFwd) >= 0f ? 1f : -1f;
                        dst.Add(new DetailBox(
                            doorPos + wallFwd * (outSign * (thick * 0.5f + 0.24f)) + new Vector3(0f, 0.02f, 0f),
                            new Vector3(span + 0.16f, 0.12f, 0.52f),
                            q,
                            TrimStoneMat,
                            TrimStoneTint,
                            g.BaseIdx));
                        dst.Add(new DetailBox(
                            doorPos + wallFwd * (outSign * (thick * 0.5f + 0.58f)) + new Vector3(0f, -0.07f, 0f),
                            new Vector3(span + 0.26f, 0.12f, 0.42f),
                            q,
                            TrimStoneMat,
                            TrimStoneTint,
                            g.BaseIdx));
                    }
                }
            }
        }

        private static bool TryFindWindowLintel(List<BoxPlacement> walls, BoxPlacement sill, float sillTop, out float lintelBot, out int lintelListIdx)
        {
            for (int i = 0; i < walls.Count; i++)
            {
                BoxPlacement cand = walls[i];
                if (ReferenceEquals(cand, sill)) continue;
                if (Mathf.Abs(cand.x - sill.x) > 0.15f || Mathf.Abs(cand.z - sill.z) > 0.15f) continue;
                float bot = cand.y - cand.h * 0.5f;
                float gap = bot - sillTop;
                if (gap >= 0.85f && gap <= 1.45f)
                {
                    lintelBot = bot;
                    lintelListIdx = i;
                    return true;
                }
            }
            lintelBot = 0f;
            lintelListIdx = -1;
            return false;
        }

        private static void AppendRoofs(List<BoxPlacement> roofs, List<int> roofIdx, List<DetailBox> dst)
        {
            for (int i = 0; i < roofs.Count; i++)
            {
                BoxPlacement r = roofs[i];
                int rIdx = roofIdx[i];
                if (r.w < 1.5f || r.d < 1.5f) continue;

                Vector3 c = UnityCenter(r);
                Quaternion q = MapLoader.BoxRotation(r);
                float endX = r.w * 0.5f + 0.01f;
                float fasciaH = Mathf.Max(0.22f, r.h + 0.06f);

                // Hai thanh gờ đầu hồi.
                dst.Add(new DetailBox(c + q * new Vector3(-endX, -0.02f, 0f), new Vector3(0.07f, fasciaH, r.d + 0.04f), q, FrameWoodMat, FrameWoodTint, rIdx));
                dst.Add(new DetailBox(c + q * new Vector3(endX, -0.02f, 0f), new Vector3(0.07f, fasciaH, r.d + 0.04f), q, FrameWoodMat, FrameWoodTint, rIdx));

                // Mái dốc: thanh diềm ở mép thấp, nóc mái ở mép cao.
                float yNeg = (q * new Vector3(0f, 0f, -r.d * 0.5f)).y;
                float yPos = (q * new Vector3(0f, 0f, r.d * 0.5f)).y;
                float eaveSign = yNeg <= yPos ? -1f : 1f;
                dst.Add(new DetailBox(c + q * new Vector3(0f, -0.02f, eaveSign * (r.d * 0.5f + 0.01f)), new Vector3(r.w + 0.08f, fasciaH, 0.07f), q, FrameWoodMat, FrameWoodTint, rIdx));

                if (Mathf.Abs(r.pitch) > 0.04f && eaveSign < 0f)
                {
                    Quaternion yawOnly = Quaternion.Euler(0f, -r.rot * Mathf.Rad2Deg, 0f);
                    Vector3 peak = c + q * new Vector3(0f, r.h * 0.5f + 0.02f, -eaveSign * (r.d * 0.5f));
                    dst.Add(new DetailBox(peak, new Vector3(r.w + 0.08f, 0.12f, 0.24f), yawOnly, RidgeRoofMat, RidgeRoofTint, rIdx));
                }
            }
        }

        private static Vector3 UnityCenter(BoxPlacement b) => new Vector3(-b.x, b.y, b.z);

        private static Mesh BuildChunkMesh(
            string meshName,
            Vector3 chunkOrigin,
            List<DetailBox> items,
            List<(string mat, string tint)> subs,
            out List<List<int>> subTrisOut,
            out List<List<int>> subDetailOut)
        {
            int count = items.Count;
            int vertCount = count * 24;
            var verts = new Vector3[vertCount];
            var norms = new Vector3[vertCount];
            var tans = new Vector4[vertCount];
            var uvs = new Vector2[vertCount];
            var subTris = new List<List<int>>();
            var subDetail = new List<List<int>>();
            var subIndex = new Dictionary<(string, string), int>();

            for (int i = 0; i < count; i++)
            {
                DetailBox d = items[i];
                var subKey = (d.MaterialKey, d.Tint ?? string.Empty);
                if (!subIndex.TryGetValue(subKey, out int sub))
                {
                    sub = subs.Count;
                    subIndex[subKey] = sub;
                    subs.Add(subKey);
                    subTris.Add(new List<int>());
                    subDetail.Add(new List<int>());
                }
                List<int> tris = subTris[sub];
                subDetail[sub].Add(i);
                int vBase = i * 24;

                for (int f = 0; f < 6; f++)
                {
                    Vector3 worldNorm = d.Rotation * MapLoader.CubeFaceNormals[f];
                    Vector3 uDir = d.Rotation * MapLoader.FaceAxisU[f];
                    Vector3 vDir = d.Rotation * MapLoader.FaceAxisV[f];
                    float handed = Vector3.Dot(Vector3.Cross(worldNorm, uDir), vDir) < 0f ? -1f : 1f;
                    var tangent = new Vector4(uDir.x, uDir.y, uDir.z, handed);

                    int q = vBase + f * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 p = d.Center + d.Rotation * Vector3.Scale(MapLoader.CubeFaceCorners[f, c], d.Size);
                        verts[q + c] = p - chunkOrigin;
                        norms[q + c] = worldNorm;
                        tans[q + c] = tangent;
                        uvs[q + c] = new Vector2(Vector3.Dot(p, uDir), Vector3.Dot(p, vDir)) / MapLoader.SurfaceTileMeters;
                    }

                    tris.Add(q + 0);
                    tris.Add(q + 1);
                    tris.Add(q + 2);
                    tris.Add(q + 0);
                    tris.Add(q + 2);
                    tris.Add(q + 3);
                }
            }

            var mesh = new Mesh { name = meshName };
            if (vertCount > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.tangents = tans;
            mesh.uv = uvs;
            mesh.subMeshCount = subTris.Count;
            for (int s = 0; s < subTris.Count; s++) mesh.SetTriangles(subTris[s], s, false);
            mesh.RecalculateBounds();
            subTrisOut = subTris;
            subDetailOut = subDetail;
            return mesh;
        }
    }
}
