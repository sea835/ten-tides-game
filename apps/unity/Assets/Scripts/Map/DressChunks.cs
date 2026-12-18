using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>Batches dressed box meshes by (48 m chunk, material) into combined LOD0/LOD1 DressChunk renderers.</summary>
    internal sealed class DressChunkBuilder
    {
        private readonly struct PendingEntry
        {
            public readonly int BoxIndex;
            public readonly Vector3 WorldPos;
            public readonly Quaternion BoxRot;
            public readonly Quaternion Lod0LocalRot;
            public readonly Mesh Lod0;
            public readonly Mesh Lod1;

            public PendingEntry(int boxIndex, Vector3 worldPos, Quaternion boxRot, Quaternion lod0LocalRot, Mesh lod0, Mesh lod1)
            {
                BoxIndex = boxIndex;
                WorldPos = worldPos;
                BoxRot = boxRot;
                Lod0LocalRot = lod0LocalRot;
                Lod0 = lod0;
                Lod1 = lod1;
            }
        }

        private readonly float _half;
        private readonly string _proxyPrefix;
        private readonly Dictionary<(int cx, int cz, Material mat), List<PendingEntry>> _chunks =
            new Dictionary<(int cx, int cz, Material mat), List<PendingEntry>>();
        private readonly List<(int cx, int cz, Material mat)> _order = new List<(int cx, int cz, Material mat)>();

        public DressChunkBuilder(float half, string proxyPrefix)
        {
            _half = half;
            _proxyPrefix = string.IsNullOrEmpty(proxyPrefix) ? "Dress" : proxyPrefix;
        }

        public void Add(int boxIndex, BoxPlacement b, Mesh lod0, Quaternion lod0LocalRotation, Mesh lod1, Material mat)
        {
            if (b == null || lod0 == null || lod1 == null || mat == null) return;

            (int cx, int cz) = MapLoader.ChunkCoords(b, _half);
            var key = (cx, cz, mat);
            if (!_chunks.TryGetValue(key, out List<PendingEntry> list))
            {
                list = new List<PendingEntry>();
                _chunks[key] = list;
                _order.Add(key);
            }

            list.Add(new PendingEntry(
                boxIndex,
                new Vector3(-b.x, b.y, b.z),
                MapLoader.BoxRotation(b),
                lod0LocalRotation,
                lod0,
                lod1));
        }

        public int Build(Transform parent, string rootName, LoadedMap loaded)
        {
            if (parent == null || _order.Count == 0) return 0;

            Transform root = new GameObject(rootName).transform;
            root.SetParent(parent, false);

            int rendererCount = 0;
            for (int k = 0; k < _order.Count; k++)
            {
                (int cx, int cz, Material mat) key = _order[k];
                List<PendingEntry> pending = _chunks[key];
                Vector3 chunkOrigin = MapLoader.ChunkOrigin(key.cx, key.cz, _half);
                string matName = string.IsNullOrEmpty(key.mat.name) ? "Material" : key.mat.name;

                var chunkGo = new GameObject($"Chunk_{key.cx}_{key.cz}_{matName}");
                chunkGo.transform.SetParent(root, false);
                chunkGo.transform.localPosition = chunkOrigin;

                var entries = new DressChunk.Entry[pending.Count];
                for (int s = 0; s < pending.Count; s++)
                {
                    PendingEntry p = pending[s];
                    Vector3 localPos = p.WorldPos - chunkOrigin;
                    entries[s] = new DressChunk.Entry(
                        p.Lod0,
                        p.Lod1,
                        Matrix4x4.TRS(localPos, p.BoxRot * p.Lod0LocalRot, Vector3.one),
                        Matrix4x4.TRS(localPos, p.BoxRot, Vector3.one));
                }

                DressChunk chunk = chunkGo.AddComponent<DressChunk>();
                chunk.Initialize(entries, key.mat, loaded);
                rendererCount += 2;

                for (int s = 0; s < pending.Count; s++)
                {
                    int boxIndex = pending[s].BoxIndex;
                    var proxyGo = new GameObject($"{_proxyPrefix}_{boxIndex}");
                    proxyGo.transform.SetParent(root, false);
                    DressProxy proxy = proxyGo.AddComponent<DressProxy>();
                    proxy.Initialize(chunk, s);
                    loaded?.SetPropGroup(boxIndex, proxyGo);
                }
            }

            return rendererCount;
        }
    }

    /// <summary>Combined LOD0/LOD1 renderer pair for all dressed boxes sharing one (48 m chunk, material).</summary>
    public sealed class DressChunk : MonoBehaviour
    {
        // 48 / (2 * 70 * tan(30°)) ≈ 0.594 -> switches LOD0->LOD1 at ~70 m for 60° vertical FOV.
        public const float ChunkLodScreenHeight = 0.594f;

        internal readonly struct Entry
        {
            public readonly Mesh Lod0;
            public readonly Mesh Lod1;
            public readonly Matrix4x4 MatrixLod0;
            public readonly Matrix4x4 MatrixLod1;

            public Entry(Mesh lod0, Mesh lod1, Matrix4x4 matrixLod0, Matrix4x4 matrixLod1)
            {
                Lod0 = lod0;
                Lod1 = lod1;
                MatrixLod0 = matrixLod0;
                MatrixLod1 = matrixLod1;
            }
        }

        private Entry[] _entries;
        private bool[] _hidden;
        private MeshRenderer _mr0;
        private MeshRenderer _mr1;
        private Mesh _mesh0;
        private Mesh _mesh1;
        private bool _trackedByLoaded;
        private bool _dirty;
        private bool _destroyed;
        private int _visibleCount;
        private int _vertexCountLod0;

        public int VisibleCount => _visibleCount;
        public int VertexCountLod0 => _vertexCountLod0;
        internal bool IsDestroyed => _destroyed;

        public Mesh GetEntryLod0Mesh(int slot) => _entries != null && slot >= 0 && slot < _entries.Length ? _entries[slot].Lod0 : null;
        public Mesh GetEntryLod1Mesh(int slot) => _entries != null && slot >= 0 && slot < _entries.Length ? _entries[slot].Lod1 : null;

        internal void Initialize(Entry[] entries, Material material, LoadedMap loaded)
        {
            _entries = entries;
            _hidden = new bool[entries.Length];

            _mesh0 = new Mesh { name = $"{gameObject.name}_LOD0" };
            _mesh1 = new Mesh { name = $"{gameObject.name}_LOD1" };
            if (loaded != null)
            {
                loaded.TrackAsset(_mesh0);
                loaded.TrackAsset(_mesh1);
                _trackedByLoaded = true;
            }

            _mr0 = CreatePart(transform, "LOD0", _mesh0, material);
            _mr1 = CreatePart(transform, "LOD1", _mesh1, material);

            Rebuild();

            LODGroup lodGroup = gameObject.AddComponent<LODGroup>();
            lodGroup.SetLODs(new[]
            {
                new LOD(ChunkLodScreenHeight, new Renderer[] { _mr0 }),
                new LOD(0f, new Renderer[] { _mr1 }),
            });
            // Center localReferencePoint on actual geometry height, then lock size to ChunkSize for consistent distance switching.
            lodGroup.RecalculateBounds();
            lodGroup.size = MapLoader.ChunkSize;
        }

        internal void SetHidden(int slot, bool hidden)
        {
            if (_destroyed || _hidden == null || slot < 0 || slot >= _hidden.Length) return;
            if (_hidden[slot] == hidden) return;
            _hidden[slot] = hidden;
            _dirty = true;
        }

        private void LateUpdate()
        {
            RebuildIfDirty();
        }

        public void RebuildIfDirty()
        {
            if (_dirty && !_destroyed)
            {
                Rebuild();
            }
        }

        public void Rebuild()
        {
            if (_destroyed || _entries == null || _mesh0 == null || _mesh1 == null) return;
            _dirty = false;

            int visible = 0;
            int verts0 = 0;
            int verts1 = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_hidden[i] || _entries[i].Lod0 == null || _entries[i].Lod1 == null) continue;
                visible++;
                verts0 += _entries[i].Lod0.vertexCount;
                verts1 += _entries[i].Lod1.vertexCount;
            }

            _visibleCount = visible;
            if (visible == 0)
            {
                _mesh0.Clear();
                _mesh1.Clear();
                _vertexCountLod0 = 0;
                if (_mr0 != null) _mr0.enabled = false;
                if (_mr1 != null) _mr1.enabled = false;
                return;
            }

            var inst0 = new CombineInstance[visible];
            var inst1 = new CombineInstance[visible];
            int idx = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_hidden[i] || _entries[i].Lod0 == null || _entries[i].Lod1 == null) continue;
                Entry e = _entries[i];
                inst0[idx] = new CombineInstance { mesh = e.Lod0, transform = e.MatrixLod0 };
                inst1[idx] = new CombineInstance { mesh = e.Lod1, transform = e.MatrixLod1 };
                idx++;
            }

            CombineInto(_mesh0, inst0, verts0);
            CombineInto(_mesh1, inst1, verts1);
            _vertexCountLod0 = _mesh0.vertexCount;
            if (_mr0 != null) _mr0.enabled = true;
            if (_mr1 != null) _mr1.enabled = true;
        }

        private void OnDestroy()
        {
            _destroyed = true;
            _dirty = false;
            if (!_trackedByLoaded)
            {
                DestroyMesh(_mesh0);
                DestroyMesh(_mesh1);
            }
            _mesh0 = null;
            _mesh1 = null;
        }

        private static MeshRenderer CreatePart(Transform parent, string partName, Mesh mesh, Material material)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return mr;
        }

        private static void CombineInto(Mesh target, CombineInstance[] instances, int expectedVerts)
        {
            target.Clear();
            target.indexFormat = expectedVerts > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            target.CombineMeshes(instances, true, true);
            target.RecalculateBounds();
        }

        private static void DestroyMesh(Mesh mesh)
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }

    /// <summary>Empty per-box proxy registered in LoadedMap so SetPropVisible toggles the box slot inside its DressChunk.</summary>
    public sealed class DressProxy : MonoBehaviour
    {
        [SerializeField] private DressChunk chunk;
        [SerializeField] private int slot;

        public DressChunk Chunk => chunk;
        public int Slot => slot;

        internal void Initialize(DressChunk targetChunk, int entrySlot)
        {
            chunk = targetChunk;
            slot = entrySlot;
        }

        /// <summary>Gọi từ LoadedMap.SetPropVisible (không dựa vào OnDisable: EditMode không gọi nó, và tắt cả bản đồ không phải khối vỡ).</summary>
        internal void SetVisible(bool visible)
        {
            if (chunk != null && !chunk.IsDestroyed) chunk.SetHidden(slot, !visible);
        }
    }
}
