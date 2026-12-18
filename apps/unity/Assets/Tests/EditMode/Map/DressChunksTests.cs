using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Tests.EditMode
{
    public sealed class DressChunksTests
    {
        private GameObject _root;
        private LoadedMap _loaded;
        private readonly List<Object> _assets = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("TestDressChunks");
            _loaded = new LoadedMap();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
                _root = null;
            }
            _loaded?.Dispose();
            _loaded = null;

            for (int i = _assets.Count - 1; i >= 0; i--)
            {
                if (_assets[i] != null) Object.DestroyImmediate(_assets[i]);
            }
            _assets.Clear();
        }

        private Material CreateTestMaterial(string name)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Hidden/InternalErrorShader");
            var mat = new Material(shader) { name = name };
            _assets.Add(mat);
            return mat;
        }

        [Test]
        public void SameChunkAndMaterial_BatchesIntoSingleDressChunk()
        {
            Material mat = CreateTestMaterial("SandbagMat");
            var boxes = new[]
            {
                new BoxPlacement { x = -1f, y = 0.45f, z = 1f, w = 2.0f, h = 0.9f, d = 0.6f, mat = "sandbag", solid = true },
                new BoxPlacement { x = -5f, y = 0.45f, z = 5f, w = 2.0f, h = 0.9f, d = 0.6f, mat = "sandbag", solid = true },
            };
            var placed = new bool[boxes.Length];

            int dressed = SandbagDress.Place(_root.transform, boxes, placed, _loaded, mat);
            Assert.AreEqual(2, dressed);

            DressChunk[] chunks = _root.GetComponentsInChildren<DressChunk>(true);
            Assert.AreEqual(1, chunks.Length);

            MeshRenderer[] renderers = _root.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(2, renderers.Length);
            foreach (MeshRenderer mr in renderers)
            {
                Assert.AreEqual(ShadowCastingMode.On, mr.shadowCastingMode);
                Assert.IsTrue(mr.receiveShadows);
            }

            LODGroup lodGroup = chunks[0].GetComponent<LODGroup>();
            Assert.IsNotNull(lodGroup);
            Assert.AreEqual(2, lodGroup.lodCount);
            Assert.AreEqual(MapLoader.ChunkSize, lodGroup.size, 1e-4f);

            LOD[] lods = lodGroup.GetLODs();
            Assert.AreEqual(DressChunk.ChunkLodScreenHeight, lods[0].screenRelativeTransitionHeight, 1e-5f);
            Assert.AreEqual(0f, lods[1].screenRelativeTransitionHeight, 1e-5f);
        }

        [Test]
        public void DifferentChunks_CreateSeparateDressChunks()
        {
            Material mat = CreateTestMaterial("SandbagMat");
            var boxes = new[]
            {
                // ux = 1 -> cx = 5; ux = 60 -> cx = 6 (with default half = 240, ChunkSize = 48).
                new BoxPlacement { x = -1f, y = 0.45f, z = 1f, w = 2.0f, h = 0.9f, d = 0.6f, mat = "sandbag", solid = true },
                new BoxPlacement { x = -60f, y = 0.45f, z = 1f, w = 2.0f, h = 0.9f, d = 0.6f, mat = "sandbag", solid = true },
            };
            var placed = new bool[boxes.Length];

            int dressed = SandbagDress.Place(_root.transform, boxes, placed, _loaded, mat);
            Assert.AreEqual(2, dressed);
            Assert.AreEqual(2, _root.GetComponentsInChildren<DressChunk>(true).Length);
            Assert.AreEqual(4, _root.GetComponentsInChildren<MeshRenderer>(true).Length);
        }

        [Test]
        public void DifferentMaterialsInSameChunk_CreateSeparateDressChunks()
        {
            Material baseMat = CreateTestMaterial("WoodBase");
            Material darkMat = CreateTestMaterial("WoodDark");
            var boxes = new[]
            {
                new BoxPlacement { x = -1f, y = 0.5f, z = 1f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", solid = true },
                new BoxPlacement { x = -4f, y = 0.5f, z = 1f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", tint = "#5d4a34", solid = true },
            };
            var placed = new bool[boxes.Length];

            int dressed = PlankDress.Place(_root.transform, boxes, placed, _loaded, baseMat,
                tint => string.IsNullOrEmpty(tint) ? baseMat : darkMat);
            Assert.AreEqual(2, dressed);
            Assert.AreEqual(2, _root.GetComponentsInChildren<DressChunk>(true).Length);
            Assert.AreEqual(4, _root.GetComponentsInChildren<MeshRenderer>(true).Length);
        }

        [Test]
        public void SetPropVisible_UpdatesCountsAndReusesMeshOnRebuildIfDirty()
        {
            Material mat = CreateTestMaterial("SandbagMat");
            var boxes = new[]
            {
                new BoxPlacement { x = -1f, y = 0.45f, z = 1f, w = 2.0f, h = 0.9f, d = 0.6f, mat = "sandbag", solid = true },
                new BoxPlacement { x = -5f, y = 0.45f, z = 1f, w = 2.4f, h = 0.9f, d = 0.6f, mat = "sandbag", solid = true },
            };
            var placed = new bool[boxes.Length];

            SandbagDress.Place(_root.transform, boxes, placed, _loaded, mat);

            DressChunk chunk = _root.GetComponentInChildren<DressChunk>(true);
            DressProxy proxy0 = _root.transform.Find("Sandbags/Sandbag_0").GetComponent<DressProxy>();
            Mesh lod0Mesh = chunk.transform.Find("LOD0").GetComponent<MeshFilter>().sharedMesh;

            int box0Verts = chunk.GetEntryLod0Mesh(proxy0.Slot).vertexCount;
            int initialVerts = chunk.VertexCountLod0;
            Assert.AreEqual(2, chunk.VisibleCount);
            Assert.Greater(box0Verts, 0);

            _loaded.SetPropVisible(0, false);
            chunk.RebuildIfDirty();
            Assert.AreEqual(1, chunk.VisibleCount);
            Assert.AreEqual(initialVerts - box0Verts, chunk.VertexCountLod0);
            Assert.AreSame(lod0Mesh, chunk.transform.Find("LOD0").GetComponent<MeshFilter>().sharedMesh);

            _loaded.SetPropVisible(0, true);
            chunk.RebuildIfDirty();
            Assert.AreEqual(2, chunk.VisibleCount);
            Assert.AreEqual(initialVerts, chunk.VertexCountLod0);
            Assert.AreSame(lod0Mesh, chunk.transform.Find("LOD0").GetComponent<MeshFilter>().sharedMesh);
        }

        [Test]
        public void CombinedVerticesOver65535_UsesUInt32IndexFormat()
        {
            Material mat = CreateTestMaterial("SandbagMat");
            // Each 2.5 x 1.04 x 0.9 box generates 132 bags * 94 verts = 12,408 verts -> 6 boxes = 74,448 > 65535.
            const int boxCount = 6;
            var boxes = new BoxPlacement[boxCount];
            for (int i = 0; i < boxCount; i++)
            {
                boxes[i] = new BoxPlacement
                {
                    x = -1f - i * 3f,
                    y = 0.52f,
                    z = 1f,
                    w = 2.5f,
                    h = 1.04f,
                    d = 0.9f,
                    mat = "sandbag",
                    solid = true,
                };
            }
            var placed = new bool[boxCount];

            int dressed = SandbagDress.Place(_root.transform, boxes, placed, _loaded, mat);
            Assert.AreEqual(boxCount, dressed);

            DressChunk[] chunks = _root.GetComponentsInChildren<DressChunk>(true);
            Assert.AreEqual(1, chunks.Length);
            Assert.Greater(chunks[0].VertexCountLod0, 65535);

            Mesh lod0Mesh = chunks[0].transform.Find("LOD0").GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(IndexFormat.UInt32, lod0Mesh.indexFormat);
        }
    }
}
