using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class DressInstancingTests
    {
        private readonly List<Object> _toDestroy = new List<Object>();
        private readonly List<LoadedMap> _loadedMaps = new List<LoadedMap>();
        private readonly List<Camera> _disabledSceneCameras = new List<Camera>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _disabledSceneCameras.Count; i++)
            {
                if (_disabledSceneCameras[i] != null)
                {
                    _disabledSceneCameras[i].enabled = true;
                }
            }
            _disabledSceneCameras.Clear();

            for (int i = _toDestroy.Count - 1; i >= 0; i--)
            {
                if (_toDestroy[i] != null)
                {
                    Object.DestroyImmediate(_toDestroy[i]);
                }
            }
            _toDestroy.Clear();

            for (int i = _loadedMaps.Count - 1; i >= 0; i--)
            {
                _loadedMaps[i]?.Dispose();
            }
            _loadedMaps.Clear();
        }

        private GameObject CreateRoot(string name)
        {
            var go = new GameObject(name);
            _toDestroy.Add(go);
            return go;
        }

        private LoadedMap CreateLoaded()
        {
            var loaded = new LoadedMap();
            _loadedMaps.Add(loaded);
            return loaded;
        }

        private Material CreateTestMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Hidden/InternalErrorShader");
            var mat = new Material(shader);
            _toDestroy.Add(mat);
            return mat;
        }

        [Test]
        public void TwoIdenticalBoxesSameChunk_ShareOneBatchAndOneLod0MeshWithoutCombiningLod0()
        {
            GameObject root = CreateRoot("TestInstancingSameChunk");
            LoadedMap loaded = CreateLoaded();
            Material mat = CreateTestMaterial();
            Assert.IsFalse(mat.enableInstancing);

            var boxes = new[]
            {
                new BoxPlacement { x = 2f, y = 0.45f, z = 2f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true },
                new BoxPlacement { mat = "concrete" },
                new BoxPlacement { mat = "concrete" },
                new BoxPlacement { mat = "concrete" },
                new BoxPlacement { x = 6f, y = 0.45f, z = 2f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true },
            };
            var placed = new bool[boxes.Length];

            int dressed = SandbagDress.Place(root.transform, boxes, placed, loaded, mat);
            Assert.AreEqual(2, dressed);

            DressBatch[] batches = root.GetComponentsInChildren<DressBatch>(true);
            Assert.AreEqual(1, batches.Length);

            DressBatch batch = batches[0];
            Assert.AreEqual(1, batch.Lod0MeshCount);
            Assert.AreEqual(2, batch.VisibleInstanceCount);

            // Bảo đảm batch chỉ sở hữu mesh LOD1 (≤ 24 đỉnh/khối), không gộp đỉnh LOD0 theo chunk.
            MeshFilter[] filters = batch.GetComponentsInChildren<MeshFilter>(true);
            Assert.AreEqual(1, filters.Length);
            int totalBatchVerts = 0;
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i].sharedMesh != null) totalBatchVerts += filters[i].sharedMesh.vertexCount;
            }
            Assert.LessOrEqual(totalBatchVerts, 24 * 2);
            Assert.AreEqual(48, totalBatchVerts);

            Assert.IsFalse(mat.enableInstancing, "không sửa trực tiếp material gốc");
            Material batchMat = batch.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            Assert.AreNotSame(mat, batchMat);
            Assert.IsTrue(batchMat.enableInstancing);
        }

        [Test]
        public void DifferentChunkOrDifferentMaterial_CreatesTwoBatches()
        {
            // Khác chunk (x = 0 ở chunk 5, x = 100 ở chunk 2).
            GameObject chunkRoot = CreateRoot("TestInstancingDiffChunk");
            LoadedMap chunkLoaded = CreateLoaded();
            Material matA = CreateTestMaterial();

            var chunkBoxes = new[]
            {
                new BoxPlacement { x = 0f, y = 0.45f, z = 0f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true },
                new BoxPlacement { x = 100f, y = 0.45f, z = 0f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true },
            };
            SandbagDress.Place(chunkRoot.transform, chunkBoxes, new bool[chunkBoxes.Length], chunkLoaded, matA);
            Assert.AreEqual(2, chunkRoot.GetComponentsInChildren<DressBatch>(true).Length);

            // Cùng chunk nhưng khác vật liệu (tint khác nhau trên vách gỗ).
            GameObject matRoot = CreateRoot("TestInstancingDiffMaterial");
            LoadedMap matLoaded = CreateLoaded();
            Material matB = CreateTestMaterial();

            var matBoxes = new[]
            {
                new BoxPlacement { x = 2f, y = 0.5f, z = 2f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", solid = true },
                new BoxPlacement { x = 6f, y = 0.5f, z = 2f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", tint = "#5d4a34", solid = true },
            };
            PlankDress.Place(
                matRoot.transform,
                matBoxes,
                new bool[matBoxes.Length],
                matLoaded,
                matA,
                tint => string.IsNullOrEmpty(tint) ? matA : matB);

            Assert.AreEqual(2, matRoot.GetComponentsInChildren<DressBatch>(true).Length);
        }

        [Test]
        public void HideAndShow_UpdatesVisibleCountAndLod1VertexCount()
        {
            GameObject root = CreateRoot("TestInstancingHideShow");
            LoadedMap loaded = CreateLoaded();
            Material mat = CreateTestMaterial();

            var boxes = new[]
            {
                new BoxPlacement { x = 2f, y = 0.45f, z = 2f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true },
                new BoxPlacement { mat = "concrete" },
                new BoxPlacement { mat = "concrete" },
                new BoxPlacement { mat = "concrete" },
                new BoxPlacement { x = 6f, y = 0.45f, z = 2f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true },
            };
            SandbagDress.Place(root.transform, boxes, new bool[boxes.Length], loaded, mat);

            DressBatch batch = root.GetComponentInChildren<DressBatch>(true);
            Mesh lod1Mesh = batch.transform.Find("LOD1").GetComponent<MeshFilter>().sharedMesh;

            Assert.AreEqual(2, batch.VisibleInstanceCount);
            Assert.AreEqual(48, lod1Mesh.vertexCount);

            loaded.SetPropVisible(0, false);
            Assert.AreEqual(1, batch.VisibleInstanceCount);
            Assert.AreEqual(24, lod1Mesh.vertexCount);

            loaded.SetPropVisible(4, false);
            Assert.AreEqual(0, batch.VisibleInstanceCount);
            Assert.AreEqual(0, lod1Mesh.vertexCount);

            loaded.SetPropVisible(0, true);
            Assert.AreEqual(1, batch.VisibleInstanceCount);
            Assert.AreEqual(24, lod1Mesh.vertexCount);

            loaded.SetPropVisible(4, true);
            Assert.AreEqual(2, batch.VisibleInstanceCount);
            Assert.AreEqual(48, lod1Mesh.vertexCount);
        }

        [Test]
        public void Tick_SwitchesBetweenLod0AndLod1ByMainCameraDistance()
        {
            Camera[] existing = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].enabled && existing[i].CompareTag("MainCamera"))
                {
                    existing[i].enabled = false;
                    _disabledSceneCameras.Add(existing[i]);
                }
            }

            GameObject root = CreateRoot("TestInstancingLod");
            LoadedMap loaded = CreateLoaded();
            Material mat = CreateTestMaterial();

            var boxes = new[]
            {
                new BoxPlacement { x = 0f, y = 0.45f, z = 0f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true },
            };
            SandbagDress.Place(root.transform, boxes, new bool[boxes.Length], loaded, mat);

            DressBatch batch = root.GetComponentInChildren<DressBatch>(true);
            MeshRenderer lod1Renderer = batch.transform.Find("LOD1").GetComponent<MeshRenderer>();

            GameObject camGo = CreateRoot("TestMainCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();

            camGo.transform.position = new Vector3(0f, 0.45f, -10f);
            batch.Tick();
            Assert.IsTrue(batch.LastFrameDrawnLod0);
            Assert.IsFalse(lod1Renderer.enabled);

            camGo.transform.position = new Vector3(0f, 0.45f, -200f);
            batch.Tick();
            Assert.IsFalse(batch.LastFrameDrawnLod0);
            Assert.IsTrue(lod1Renderer.enabled);

            // Khi Camera.main là null phải quay về LOD1.
            cam.enabled = false;
            batch.Tick();
            Assert.IsFalse(batch.LastFrameDrawnLod0);
            Assert.IsTrue(lod1Renderer.enabled);
        }
    }
}
