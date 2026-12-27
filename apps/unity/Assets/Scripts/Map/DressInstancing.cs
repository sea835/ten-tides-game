using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[assembly: InternalsVisibleTo("TenTides.Tests.EditMode")]

namespace TenTides.Map
{
    /// <summary>
    /// Gom các khối sandbag/plank cùng (chunk 48 m, vật liệu): vẽ LOD0 bằng GPU instancing từ mesh dùng chung
    /// và gộp LOD1 khối đơn 24 đỉnh theo chunk để giảm draw call mà không nhân bản đỉnh LOD0.
    /// </summary>
    // Chạy sau CameraDirector/script camera để chọn LOD theo vị trí camera của chính khung này.
    [DefaultExecutionOrder(10000)]
    public sealed class DressBatch : MonoBehaviour
    {
        public const float Lod0Distance = 70f;
        /// <summary>Trong tầm này (ở FOV 60°) khối vẽ lưới đầy đủ; xa hơn dùng lưới giữa nếu có.</summary>
        public const float NearDistance = 22f;
        /// <summary>Ngoài tầm này (ở FOV 60°) dùng lưới xa (bao 12 tam giác).</summary>
        public const float FarDistance = 42f;
        private const int MaxInstancesPerCall = 1023;

        private sealed class Lod0Group
        {
            public Mesh Mesh;
            public Mesh MidMesh;
            public Mesh FarMesh;
            public readonly List<Matrix4x4> FarMatrices = new List<Matrix4x4>();
            public readonly List<Matrix4x4> ShadowMatrices = new List<Matrix4x4>();
            public readonly List<Matrix4x4> NearMatrices = new List<Matrix4x4>();
            public readonly List<Matrix4x4> MidMatrices = new List<Matrix4x4>();
            public readonly List<int> VisibleSlots = new List<int>();
            public readonly List<Matrix4x4> AllMatrices = new List<Matrix4x4>();
            public readonly List<int> OwnerSlots = new List<int>();
            public readonly List<Matrix4x4> VisibleMatrices = new List<Matrix4x4>();
        }

        internal struct SlotEntry
        {
            public Mesh Lod0Mesh;
            public Mesh MidMesh;
            public Mesh FarMesh;
            public Matrix4x4 Lod0WorldMatrix;
            public Matrix4x4 BoxWorldMatrix;
            public Vector3 ChunkLocalPos;
            public Quaternion LocalRot;
            public Vector3 BoxSize;
        }

        private readonly List<Lod0Group> _lod0Groups = new List<Lod0Group>();
        private readonly List<SlotEntry> _slots = new List<SlotEntry>();
        private readonly List<bool> _hidden = new List<bool>();
        private readonly List<Bounds> _slotBounds = new List<Bounds>();

        private readonly List<Vector3> _lod1Verts = new List<Vector3>();
        private readonly List<Vector3> _lod1Norms = new List<Vector3>();
        private readonly List<Vector4> _lod1Tans = new List<Vector4>();
        private readonly List<Vector2> _lod1Uvs = new List<Vector2>();
        private readonly List<int> _lod1Tris = new List<int>();

        private Mesh _lod1Mesh;
        private MeshRenderer _lod1Renderer;
        private Bounds _chunkBounds;
        private RenderParams _renderParams;
        private RenderParams _noShadowParams;
        private RenderParams _shadowOnlyParams;
        internal DressSink Sink;
        private int _visibleInstanceCount;
        private bool _dirty;

        public int VisibleInstanceCount => _visibleInstanceCount;
        public int Lod0MeshCount => _lod0Groups.Count;
        public bool LastFrameDrawnLod0 { get; private set; }

        public Mesh GetLod0Mesh(int groupIndex) => _lod0Groups[groupIndex].Mesh;
        public Mesh GetSlotLod0Mesh(int slot) => _slots[slot].Lod0Mesh;
        public Mesh GetMidMesh(int groupIndex) => _lod0Groups[groupIndex].MidMesh;
        /// <summary>Số khối vẽ lưới đầy đủ / lưới giữa ở lần Tick gần nhất.</summary>
        public int LastNearCount { get; private set; }
        public int LastMidCount { get; private set; }
        public int LastFarCount { get; private set; }
        public int LastShadowCount { get; private set; }
        public Mesh GetFarMesh(int groupIndex) => _lod0Groups[groupIndex].FarMesh;

        private static readonly Plane[] Frustum = new Plane[6];

        /// <summary>Tầng của một khối theo bình phương khoảng cách: 0 gần, 1 giữa, 2 xa.</summary>
        public static int TierOf(float sqrDistance, float near, float far) => sqrDistance < near * near ? 0 : sqrDistance < far * far ? 1 : 2;

        internal void Initialize(
            string batchName,
            List<SlotEntry> entries,
            Material instancedMaterial,
            int rootLayer,
            LoadedMap loaded)
        {
            _lod0Groups.Clear();
            _slots.Clear();
            _hidden.Clear();
            _slotBounds.Clear();

            var groupByMesh = new Dictionary<Mesh, Lod0Group>();
            var bounds = default(Bounds);
            bool hasBounds = false;

            for (int i = 0; i < entries.Count; i++)
            {
                SlotEntry entry = entries[i];
                _slots.Add(entry);
                _hidden.Add(false);

                if (!groupByMesh.TryGetValue(entry.Lod0Mesh, out Lod0Group group))
                {
                    group = new Lod0Group { Mesh = entry.Lod0Mesh, MidMesh = entry.MidMesh, FarMesh = entry.FarMesh };
                    groupByMesh[entry.Lod0Mesh] = group;
                    _lod0Groups.Add(group);
                }
                group.AllMatrices.Add(entry.Lod0WorldMatrix);
                group.OwnerSlots.Add(i);

                if (entry.Lod0Mesh != null)
                {
                    EncapsulateTransformedBounds(ref bounds, ref hasBounds, entry.Lod0Mesh.bounds, entry.Lod0WorldMatrix);
                }
                EncapsulateTransformedBounds(ref bounds, ref hasBounds, new Bounds(Vector3.zero, entry.BoxSize), entry.BoxWorldMatrix);

                Bounds slotBounds = default;
                bool hasSlot = false;
                EncapsulateTransformedBounds(ref slotBounds, ref hasSlot, new Bounds(Vector3.zero, entry.BoxSize), entry.BoxWorldMatrix);
                _slotBounds.Add(slotBounds);
            }

            _chunkBounds = hasBounds ? bounds : new Bounds(transform.position, Vector3.zero);
            Bounds worldBounds = _chunkBounds;
            worldBounds.Expand(2f);

            _renderParams = new RenderParams(instancedMaterial)
            {
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
                layer = rootLayer,
                worldBounds = worldBounds,
                lightProbeUsage = LightProbeUsage.Off,
            };
            _noShadowParams = _renderParams;
            _noShadowParams.shadowCastingMode = ShadowCastingMode.Off;
            _shadowOnlyParams = _renderParams;
            _shadowOnlyParams.shadowCastingMode = ShadowCastingMode.ShadowsOnly;

            _lod1Mesh = new Mesh { name = batchName + "_LOD1" };
            loaded?.TrackAsset(_lod1Mesh);

            var lod1Go = new GameObject("LOD1");
            lod1Go.layer = rootLayer;
            lod1Go.transform.SetParent(transform, false);
            lod1Go.AddComponent<MeshFilter>().sharedMesh = _lod1Mesh;
            _lod1Renderer = lod1Go.AddComponent<MeshRenderer>();
            _lod1Renderer.sharedMaterial = instancedMaterial;
            _lod1Renderer.shadowCastingMode = ShadowCastingMode.On;
            _lod1Renderer.receiveShadows = true;

            LastFrameDrawnLod0 = false;
            RebuildVisible();
        }

        public void SetHidden(int slot, bool hidden)
        {
            if (slot < 0 || slot >= _hidden.Count || _hidden[slot] == hidden) return;
            _hidden[slot] = hidden;
            _dirty = true;
            // Cập nhật ngay trong EditMode (LateUpdate không chạy ngoài PlayMode).
            RebuildVisible();
        }

        private void LateUpdate()
        {
            Tick();
        }

        internal void Tick()
        {
            if (_dirty)
            {
                RebuildVisible();
            }

            LastNearCount = 0;
            LastMidCount = 0;
            LastFarCount = 0;
            LastShadowCount = 0;
            if (_visibleInstanceCount == 0)
            {
                if (_lod1Renderer != null) _lod1Renderer.enabled = false;
                LastFrameDrawnLod0 = false;
                return;
            }

            Camera cam = Camera.main;
            bool drawLod0 = cam != null && _chunkBounds.SqrDistance(cam.transform.position) < Lod0Distance * Lod0Distance;

            if (drawLod0)
            {
                if (_lod1Renderer != null) _lod1Renderer.enabled = false;
                Vector3 eye = cam.transform.position;
                // Ống ngắm thu hẹp FOV thì vật to ra trên màn hình: nới tầm lưới đầy đủ tương ứng.
                float zoom = Mathf.Tan(30f * Mathf.Deg2Rad) / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float near = NearDistance * zoom;
                float far = FarDistance * zoom;
                GeometryUtility.CalculateFrustumPlanes(cam, Frustum);
                UniversalRenderPipelineAsset urp = UniversalRenderPipeline.asset;
                float shadow = urp != null ? urp.shadowDistance : float.MaxValue;
                for (int g = 0; g < _lod0Groups.Count; g++)
                {
                    Lod0Group group = _lod0Groups[g];
                    if (group.Mesh == null || group.VisibleMatrices.Count == 0) continue;

                    if (group.MidMesh == null)
                    {
                        Draw(_renderParams, group.Mesh, group.VisibleMatrices);
                        LastNearCount += group.VisibleMatrices.Count;
                        continue;
                    }

                    group.NearMatrices.Clear();
                    group.MidMatrices.Clear();
                    group.FarMatrices.Clear();
                    group.ShadowMatrices.Clear();
                    Mesh farMesh = group.FarMesh != null ? group.FarMesh : group.MidMesh;
                    for (int i = 0; i < group.VisibleMatrices.Count; i++)
                    {
                        Bounds slot = _slotBounds[group.VisibleSlots[i]];
                        float d2 = slot.SqrDistance(eye);
                        // Bóng: mọi khối trong tầm bóng, kể cả ngoài khung hình; hình: chỉ khối camera thấy.
                        if (d2 < shadow * shadow) group.ShadowMatrices.Add(group.VisibleMatrices[i]);
                        if (!GeometryUtility.TestPlanesAABB(Frustum, slot)) continue;
                        int tier = TierOf(d2, near, far);
                        (tier == 0 ? group.NearMatrices : tier == 1 ? group.MidMatrices : group.FarMatrices).Add(group.VisibleMatrices[i]);
                    }
                    Draw(_noShadowParams, group.Mesh, group.NearMatrices);
                    Draw(_noShadowParams, group.MidMesh, group.MidMatrices);
                    Draw(_noShadowParams, farMesh, group.FarMatrices);
                    Draw(_shadowOnlyParams, farMesh, group.ShadowMatrices);
                    LastNearCount += group.NearMatrices.Count;
                    LastMidCount += group.MidMatrices.Count;
                    LastFarCount += group.FarMatrices.Count;
                    LastShadowCount += group.ShadowMatrices.Count;
                }
                LastFrameDrawnLod0 = true;
            }
            else
            {
                if (_lod1Renderer != null) _lod1Renderer.enabled = true;
                LastFrameDrawnLod0 = false;
            }
        }

        private void Draw(in RenderParams rp, Mesh mesh, List<Matrix4x4> matrices)
        {
            // Ngoài Play không có LateUpdate để xả: vẽ ngay (ảnh chụp trong Editor).
            if (Sink != null && Application.isPlaying) Sink.Add(rp, mesh, matrices);
            else Submit(rp, mesh, matrices);
        }

        internal static void Submit(in RenderParams rp, Mesh mesh, List<Matrix4x4> matrices)
        {
            for (int start = 0; start < matrices.Count; start += MaxInstancesPerCall)
            {
                int count = Mathf.Min(MaxInstancesPerCall, matrices.Count - start);
                Graphics.RenderMeshInstanced(rp, mesh, 0, matrices, count, start);
            }
        }

        private void RebuildVisible()
        {
            _dirty = false;
            int visibleCount = 0;

            for (int g = 0; g < _lod0Groups.Count; g++)
            {
                Lod0Group group = _lod0Groups[g];
                group.VisibleMatrices.Clear();
                group.VisibleSlots.Clear();
                for (int i = 0; i < group.AllMatrices.Count; i++)
                {
                    if (!_hidden[group.OwnerSlots[i]])
                    {
                        group.VisibleMatrices.Add(group.AllMatrices[i]);
                        group.VisibleSlots.Add(group.OwnerSlots[i]);
                    }
                }
                visibleCount += group.VisibleMatrices.Count;
            }

            _visibleInstanceCount = visibleCount;
            RebuildLod1Mesh();

            if (_lod1Renderer != null)
            {
                _lod1Renderer.enabled = !LastFrameDrawnLod0 && _visibleInstanceCount > 0;
            }
        }

        private void RebuildLod1Mesh()
        {
            if (_lod1Mesh == null) return;

            _lod1Verts.Clear();
            _lod1Norms.Clear();
            _lod1Tans.Clear();
            _lod1Uvs.Clear();
            _lod1Tris.Clear();

            for (int s = 0; s < _slots.Count; s++)
            {
                if (_hidden[s]) continue;
                SlotEntry entry = _slots[s];
                AppendBoxGeometry(entry.ChunkLocalPos, entry.LocalRot, entry.BoxSize);
            }

            _lod1Mesh.Clear();
            if (_lod1Verts.Count == 0) return;

            _lod1Mesh.indexFormat = _lod1Verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _lod1Mesh.SetVertices(_lod1Verts);
            _lod1Mesh.SetNormals(_lod1Norms);
            _lod1Mesh.SetTangents(_lod1Tans);
            _lod1Mesh.SetUVs(0, _lod1Uvs);
            _lod1Mesh.SetTriangles(_lod1Tris, 0, true);
        }

        private void AppendBoxGeometry(Vector3 center, Quaternion rot, Vector3 size)
        {
            int boxBase = _lod1Verts.Count;
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = rot * MapLoader.CubeFaceNormals[f];
                Vector3 uDir = rot * MapLoader.FaceAxisU[f];
                Vector3 vDir = rot * MapLoader.FaceAxisV[f];
                float handed = Vector3.Dot(Vector3.Cross(n, uDir), vDir) < 0f ? -1f : 1f;
                var tan = new Vector4(uDir.x, uDir.y, uDir.z, handed);

                Vector3 localU = MapLoader.FaceAxisU[f];
                Vector3 localV = MapLoader.FaceAxisV[f];
                int q = boxBase + f * 4;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 pLocal = Vector3.Scale(MapLoader.CubeFaceCorners[f, c], size);
                    _lod1Verts.Add(center + rot * pLocal);
                    _lod1Norms.Add(n);
                    _lod1Tans.Add(tan);
                    _lod1Uvs.Add(new Vector2(Vector3.Dot(pLocal, localU), Vector3.Dot(pLocal, localV)) / MapLoader.SurfaceTileMeters);
                }

                _lod1Tris.Add(q);
                _lod1Tris.Add(q + 1);
                _lod1Tris.Add(q + 2);
                _lod1Tris.Add(q);
                _lod1Tris.Add(q + 2);
                _lod1Tris.Add(q + 3);
            }
        }

        private static void EncapsulateTransformedBounds(ref Bounds bounds, ref bool hasBounds, Bounds localBounds, Matrix4x4 matrix)
        {
            Vector3 min = localBounds.min;
            Vector3 max = localBounds.max;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y,
                    (i & 4) == 0 ? min.z : max.z);
                Vector3 worldPt = matrix.MultiplyPoint3x4(corner);
                if (!hasBounds)
                {
                    bounds = new Bounds(worldPt, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(worldPt);
                }
            }
        }
    }

    /// <summary>
    /// Gom instance của mọi khối 48 m theo (vật liệu, lưới, kiểu bóng) rồi mới gọi vẽ: mỗi lệnh instance đi ngoài SRP Batcher
    /// và lặp lại ở từng lượt (depth, forward, 4 tầng bóng), nên vài chục khối × 4 tầng lưới tốn luồng chính.
    /// </summary>
    // Sau mọi DressBatch (10000).
    [DefaultExecutionOrder(10001)]
    public sealed class DressSink : MonoBehaviour
    {
        private sealed class Bucket
        {
            public RenderParams Params;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
        }

        private readonly Dictionary<(Material, Mesh, ShadowCastingMode), Bucket> _buckets =
            new Dictionary<(Material, Mesh, ShadowCastingMode), Bucket>();

        /// <summary>Số lệnh vẽ (trước khi cắt 1023) và số instance ở lần xả gần nhất.</summary>
        public int LastCalls { get; private set; }
        public int LastInstances { get; private set; }

        public void Add(in RenderParams rp, Mesh mesh, List<Matrix4x4> matrices)
        {
            if (matrices.Count == 0) return;
            var key = (rp.material, mesh, rp.shadowCastingMode);
            if (!_buckets.TryGetValue(key, out Bucket b)) _buckets[key] = b = new Bucket();
            if (b.Matrices.Count == 0)
            {
                b.Params = rp;
            }
            else
            {
                Bounds bounds = b.Params.worldBounds;
                bounds.Encapsulate(rp.worldBounds);
                b.Params.worldBounds = bounds;
            }
            b.Matrices.AddRange(matrices);
        }

        private void LateUpdate() => Flush();

        public void Flush()
        {
            LastCalls = 0;
            LastInstances = 0;
            foreach (KeyValuePair<(Material, Mesh, ShadowCastingMode), Bucket> kv in _buckets)
            {
                Bucket b = kv.Value;
                if (b.Matrices.Count == 0) continue;
                DressBatch.Submit(b.Params, kv.Key.Item2, b.Matrices);
                LastCalls++;
                LastInstances += b.Matrices.Count;
                b.Matrices.Clear();
            }
        }
    }

    /// <summary>
    /// GameObject rỗng đại diện từng khối để DestructionWorld gọi LoadedMap.SetPropVisible trực tiếp.
    /// </summary>
    public sealed class DressProxy : MonoBehaviour
    {
        [SerializeField] private DressBatch batch;
        [SerializeField] private int slot;

        public DressBatch Batch => batch;
        public int Slot => slot;
        // Tường dài chia đoạn: một khối giữ nhiều slot liên tiếp.
        [SerializeField] private int count = 1;

        internal void Initialize(DressBatch ownerBatch, int ownerSlot)
        {
            batch = ownerBatch;
            slot = ownerSlot;
        }

        internal void AddSlot() => count++;

        // Gọi trực tiếp từ LoadedMap.SetPropVisible vì OnDisable không chạy trong EditMode.
        internal void SetVisible(bool v)
        {
            if (batch == null) return;
            for (int i = 0; i < count; i++) batch.SetHidden(slot + i, !v);
        }
    }

    internal sealed class DressBatchBuilder
    {
        private struct PendingEntry
        {
            public int BoxIndex;
            public Mesh Lod0Mesh;
            public Mesh MidMesh;
            public Mesh FarMesh;
            public Vector3 BoxLocalPos;
            public Quaternion BoxLocalRot;
            public Quaternion Lod0ExtraRot;
            public Vector3 BoxSize;
            public Vector3 SlotPos;
        }

        private readonly Transform _root;
        private readonly LoadedMap _loaded;
        private readonly float _half;
        private readonly string _proxyPrefix;
        private readonly Dictionary<Material, Material> _instancedMaterials = new Dictionary<Material, Material>();
        private readonly Dictionary<(int cx, int cz, Material mat), List<PendingEntry>> _groups =
            new Dictionary<(int cx, int cz, Material mat), List<PendingEntry>>();
        private readonly List<(int cx, int cz, Material mat)> _groupOrder =
            new List<(int cx, int cz, Material mat)>();

        public DressBatchBuilder(Transform root, LoadedMap loaded, string proxyPrefix)
        {
            _root = root;
            _loaded = loaded;
            _half = MapLoader.MapHalf(loaded?.Meta);
            _proxyPrefix = proxyPrefix;
        }

        public void Add(int boxIndex, BoxPlacement b, Mesh lod0Mesh, Quaternion lod0ExtraRot, Material sourceMaterial, Mesh midMesh = null,
            Vector3 segmentOffset = default, Vector3? segmentSize = null, Mesh farMesh = null)
        {
            (int cx, int cz) = MapLoader.ChunkCoords(-b.x, b.z, _half);
            Material instancedMat = GetInstancedMaterial(sourceMaterial);
            var key = (cx, cz, instancedMat);

            if (!_groups.TryGetValue(key, out List<PendingEntry> list))
            {
                list = new List<PendingEntry>();
                _groups[key] = list;
                _groupOrder.Add(key);
            }

            list.Add(new PendingEntry
            {
                BoxIndex = boxIndex,
                Lod0Mesh = lod0Mesh,
                MidMesh = midMesh,
                FarMesh = farMesh,
                BoxLocalPos = new Vector3(-b.x, b.y, b.z),
                BoxLocalRot = MapLoader.BoxRotation(b),
                Lod0ExtraRot = lod0ExtraRot,
                BoxSize = segmentSize ?? new Vector3(b.w, b.h, b.d),
                SlotPos = new Vector3(-b.x, b.y, b.z) + MapLoader.BoxRotation(b) * segmentOffset,
            });
        }

        public void Build()
        {
            int rootLayer = _root.gameObject.layer;
            Matrix4x4 rootWorld = _root.localToWorldMatrix;

            for (int g = 0; g < _groupOrder.Count; g++)
            {
                (int cx, int cz, Material mat) = _groupOrder[g];
                List<PendingEntry> pending = _groups[(cx, cz, mat)];
                Vector3 chunkOrigin = MapLoader.ChunkOrigin(cx, cz, _half);

                string batchName = $"Batch_{cx}_{cz}_{g}";
                var batchGo = new GameObject(batchName);
                batchGo.layer = rootLayer;
                batchGo.transform.SetParent(_root, false);
                batchGo.transform.localPosition = chunkOrigin;

                var slotEntries = new List<DressBatch.SlotEntry>(pending.Count);
                DressBatch batch = batchGo.AddComponent<DressBatch>();
                DressProxy proxy = null;

                for (int s = 0; s < pending.Count; s++)
                {
                    PendingEntry p = pending[s];
                    Matrix4x4 boxWorld = rootWorld * Matrix4x4.TRS(p.SlotPos, p.BoxLocalRot, Vector3.one);
                    Matrix4x4 lod0World = rootWorld * Matrix4x4.TRS(p.SlotPos, p.BoxLocalRot * p.Lod0ExtraRot, Vector3.one);

                    slotEntries.Add(new DressBatch.SlotEntry
                    {
                        Lod0Mesh = p.Lod0Mesh,
                        MidMesh = p.MidMesh,
                        FarMesh = p.FarMesh,
                        Lod0WorldMatrix = lod0World,
                        BoxWorldMatrix = boxWorld,
                        ChunkLocalPos = p.SlotPos - chunkOrigin,
                        LocalRot = p.BoxLocalRot,
                        BoxSize = p.BoxSize,
                    });

                    if (s > 0 && pending[s - 1].BoxIndex == p.BoxIndex)
                    {
                        proxy.AddSlot();
                        continue;
                    }

                    var proxyGo = new GameObject($"{_proxyPrefix}_{p.BoxIndex}");
                    proxyGo.layer = rootLayer;
                    proxyGo.transform.SetParent(_root, false);
                    proxyGo.transform.localPosition = p.BoxLocalPos;
                    proxyGo.transform.localRotation = p.BoxLocalRot;

                    proxy = proxyGo.AddComponent<DressProxy>();
                    proxy.Initialize(batch, s);
                    _loaded?.SetPropGroup(p.BoxIndex, proxyGo);
                }

                batch.Initialize(batchName, slotEntries, mat, rootLayer, _loaded);
                if (!_root.TryGetComponent(out DressSink sink)) sink = _root.gameObject.AddComponent<DressSink>();
                batch.Sink = sink;
            }
        }

        private Material GetInstancedMaterial(Material src)
        {
            if (src == null) return null;
            if (_instancedMaterials.TryGetValue(src, out Material cached)) return cached;

            // Tạo bản sao riêng mỗi lần nạp để không sửa thuộc tính enableInstancing trên asset gốc.
            var copy = new Material(src)
            {
                name = src.name + "_Instanced",
                enableInstancing = true,
            };
            _loaded?.TrackAsset(copy);
            _instancedMaterials[src] = copy;
            return copy;
        }
    }
}
