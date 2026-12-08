using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class MapLoaderTests
    {
        private static readonly string[] AllMapIds =
        {
            "frontier",
            "dienbien",
            "normandy",
            "verdun",
            "stalingrad",
            "alamein",
            "phadin",
            "island",
            "naval",
        };

        private static readonly Vector3[] UnitCornerSigns =
        {
            new Vector3(-0.5f, -0.5f, -0.5f),
            new Vector3(-0.5f, -0.5f,  0.5f),
            new Vector3(-0.5f,  0.5f, -0.5f),
            new Vector3(-0.5f,  0.5f,  0.5f),
            new Vector3( 0.5f, -0.5f, -0.5f),
            new Vector3( 0.5f, -0.5f,  0.5f),
            new Vector3( 0.5f,  0.5f, -0.5f),
            new Vector3( 0.5f,  0.5f,  0.5f),
        };

        [TestCaseSource(nameof(AllMapIds))]
        public void Load_BuildsTerrainWithinOneCmAndMergedBoxesWithColliders(string mapId)
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles(mapId, out MapMeta meta, out MapPlacements placements, out byte[] r16Bytes, out string err), err);

            using (LoadedMap loaded = MapLoader.Load(mapId))
            {
                Assert.IsNotNull(loaded.Root);
                Assert.IsNotNull(loaded.Terrain);
                Assert.IsNotNull(loaded.TerrainData);
                Assert.IsNotNull(loaded.BoxesRoot);
                Assert.IsNotNull(loaded.CollidersRoot);

                int res = meta.unity.heightmapResolution;
                Assert.AreEqual(res, loaded.TerrainData.heightmapResolution);
                Assert.That(Vector3.Distance(loaded.TerrainData.size, meta.unity.terrainSize.ToVector3()), Is.LessThan(1e-3f));
                Assert.That(Vector3.Distance(loaded.Terrain.transform.position, meta.unity.terrainPosition.ToVector3()), Is.LessThan(1e-3f));

                int expectedBoxes = placements.boxes != null ? placements.boxes.Length : 0;
                Assert.AreEqual(expectedBoxes, loaded.BoxCount, $"BoxCount mismatch on '{mapId}'");
                Assert.AreEqual(expectedBoxes, loaded.BoxColliderCount, $"BoxColliderCount mismatch on '{mapId}'");

                BoxCollider[] colliders = loaded.CollidersRoot.GetComponentsInChildren<BoxCollider>(true);
                Assert.AreEqual(expectedBoxes, colliders.Length, $"BoxCollider count mismatch on '{mapId}'");
                Assert.AreEqual(0, loaded.CollidersRoot.GetComponentsInChildren<MeshRenderer>(true).Length, "Colliders root must not contain MeshRenderers");

                int expectedWorldLayer = LayerMask.NameToLayer("World");
                if (expectedWorldLayer >= 0)
                {
                    Assert.AreEqual(expectedWorldLayer, loaded.CollidersRoot.gameObject.layer);
                }

                MeshRenderer[] boxRenderers = loaded.BoxesRoot.GetComponentsInChildren<MeshRenderer>(true);
                Assert.AreEqual(loaded.BoxRendererCount, boxRenderers.Length);

                if (expectedBoxes == 0)
                {
                    Assert.AreEqual(0, boxRenderers.Length, $"Expected 0 box renderers on '{mapId}'");
                }
                else
                {
                    float half = meta.half > 0f ? meta.half : 240f;
                    var cells = new HashSet<(int cx, int cz)>();
                    var mats = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < expectedBoxes; i++)
                    {
                        BoxPlacement b = placements.boxes[i];
                        int cx = Mathf.FloorToInt((-b.x + half) / MapLoader.ChunkSize);
                        int cz = Mathf.FloorToInt((b.z + half) / MapLoader.ChunkSize);
                        cells.Add((cx, cz));
                        mats.Add(string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat);
                    }

                    int maxRenderers = cells.Count * mats.Count;
                    Assert.That(boxRenderers.Length, Is.GreaterThan(0).And.LessThanOrEqualTo(maxRenderers),
                        $"[{mapId}] renderers={boxRenderers.Length} exceeds cells({cells.Count}) * mats({mats.Count})={maxRenderers}");

                    var sharedMaterials = new HashSet<Material>();
                    foreach (MeshRenderer mr in boxRenderers)
                    {
                        if (mr.sharedMaterial != null)
                        {
                            sharedMaterials.Add(mr.sharedMaterial);
                        }
                    }
                    Assert.That(sharedMaterials.Count, Is.LessThanOrEqualTo(mats.Count),
                        $"[{mapId}] sharedMaterials={sharedMaterials.Count} exceeds unique BoxMat count={mats.Count}");

                    VerifySampleBoxCollidersAndCorners(loaded, meta, placements.boxes, expectedWorldLayer);
                }

                VerifyTerrainHeights(mapId, meta, r16Bytes, loaded);
            }
        }

        private static void VerifySampleBoxCollidersAndCorners(
            LoadedMap loaded,
            MapMeta meta,
            BoxPlacement[] boxes,
            int expectedWorldLayer)
        {
            var probeIndices = new List<int> { 0, Mathf.Min(10, boxes.Length - 1), boxes.Length / 2, boxes.Length - 1 };
            for (int i = 0; i < boxes.Length; i++)
            {
                if (Mathf.Abs(boxes[i].pitch) > 1e-4f || Mathf.Abs(boxes[i].roll) > 1e-4f)
                {
                    probeIndices.Add(i);
                    break;
                }
            }

            float half = meta.half > 0f ? meta.half : 240f;
            var checkedSet = new HashSet<int>();

            foreach (int idx in probeIndices)
            {
                if (!checkedSet.Add(idx))
                {
                    continue;
                }

                BoxPlacement b = boxes[idx];
                BoxCollider col = loaded.GetBoxCollider(idx);
                Assert.IsNotNull(col, $"Missing BoxCollider for index {idx}");
                Assert.AreEqual(b.solid, col.enabled);
                Assert.IsTrue(loaded.TryGetBoxIndex(col, out int mappedIdx));
                Assert.AreEqual(idx, mappedIdx);

                BoxColliderRef colRef = col.GetComponent<BoxColliderRef>();
                Assert.IsNotNull(colRef);
                Assert.AreEqual(idx, colRef.BoxIndex);

                if (expectedWorldLayer >= 0)
                {
                    Assert.AreEqual(expectedWorldLayer, col.gameObject.layer);
                }

                Vector3 expectedPos = new Vector3(-b.x, b.y, b.z);
                Quaternion expectedRot = MapLoader.BoxRotation(b);
                Vector3 expectedSize = new Vector3(b.w, b.h, b.d);

                Assert.That(Vector3.Distance(col.transform.localPosition, expectedPos), Is.LessThan(1e-3f));
                Assert.That(Quaternion.Angle(col.transform.localRotation, expectedRot), Is.LessThan(0.05f));
                Assert.That(Vector3.Distance(col.size, expectedSize), Is.LessThan(1e-3f));

                int cx = Mathf.FloorToInt((-b.x + half) / MapLoader.ChunkSize);
                int cz = Mathf.FloorToInt((b.z + half) / MapLoader.ChunkSize);
                string matKey = string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat;
                Transform cellTransform = loaded.BoxesRoot.Find($"Cell_{cx}_{cz}_{matKey}");
                Assert.IsNotNull(cellTransform, $"Missing chunk GameObject Cell_{cx}_{cz}_{matKey} for box {idx}");

                MeshFilter mf = cellTransform.GetComponent<MeshFilter>();
                Assert.IsNotNull(mf);
                Assert.IsNotNull(mf.sharedMesh);

                Vector3[] localVerts = mf.sharedMesh.vertices;
                var worldVerts = new Vector3[localVerts.Length];
                for (int v = 0; v < localVerts.Length; v++)
                {
                    worldVerts[v] = cellTransform.TransformPoint(localVerts[v]);
                }

                for (int c = 0; c < UnitCornerSigns.Length; c++)
                {
                    Vector3 expectedCorner = expectedPos + expectedRot * Vector3.Scale(UnitCornerSigns[c], expectedSize);
                    float bestDist = float.MaxValue;
                    for (int v = 0; v < worldVerts.Length; v++)
                    {
                        float d = Vector3.Distance(worldVerts[v], expectedCorner);
                        if (d < bestDist)
                        {
                            bestDist = d;
                        }
                    }

                    Assert.LessOrEqual(bestDist, 0.001f,
                        $"Box {idx} corner {c} missed mesh vertex by {bestDist * 1000f:F3} mm (> 1 mm)");
                }
            }
        }

        private static void VerifyTerrainHeights(string mapId, MapMeta meta, byte[] r16Bytes, LoadedMap loaded)
        {
            int res = meta.unity.heightmapResolution;
            float terrainBaseY = loaded.Terrain.transform.position.y;
            double minH = meta.minHeight;
            double rangeH = meta.maxHeight - meta.minHeight;

            // 25 nút lưới chính xác trải khắp bản đồ (bao gồm các mép và vùng trong).
            for (int k = 0; k < 25; k++)
            {
                int i = k == 0 ? 0 : (k == 1 ? res - 1 : (k * 97) % res);
                int j = k == 0 ? 0 : (k == 1 ? res - 1 : (k * 131) % res);

                float wx = meta.origin.x + i * meta.heightmap.spacing;
                float wz = meta.origin.z + j * meta.heightmap.spacing;
                int byteIdx = (j * res + i) * 2;
                ushort raw = (ushort)(r16Bytes[byteIdx] | (r16Bytes[byteIdx + 1] << 8));
                double expectedY = minH + (raw / 65535.0) * rangeH;

                float sampledY = loaded.Terrain.SampleHeight(new Vector3(-wx, 0f, wz)) + terrainBaseY;
                float diff = Mathf.Abs(sampledY - (float)expectedY);
                Assert.LessOrEqual(diff, 0.01f, $"[{mapId}] grid ({i},{j}) diff={diff:F4}m (> 1 cm)");
            }

            // 10 điểm nội suy nằm giữa các nút lưới.
            for (int k = 0; k < 10; k++)
            {
                double fi = ((k * 0.6180339) % 1.0) * (res - 2) + 0.37;
                double fj = ((k * 0.4142135) % 1.0) * (res - 2) + 0.61;
                int i = (int)fi;
                int j = (int)fj;
                double u = fi - i;
                double v = fj - j;

                double DecodeNode(int ni, int nj)
                {
                    int byteIdx = (nj * res + ni) * 2;
                    ushort raw = (ushort)(r16Bytes[byteIdx] | (r16Bytes[byteIdx + 1] << 8));
                    return minH + (raw / 65535.0) * rangeH;
                }

                double expectedY =
                    DecodeNode(i, j) * (1.0 - u) * (1.0 - v) +
                    DecodeNode(i + 1, j) * u * (1.0 - v) +
                    DecodeNode(i, j + 1) * (1.0 - u) * v +
                    DecodeNode(i + 1, j + 1) * u * v;

                float wx = meta.origin.x + (float)(fi * meta.heightmap.spacing);
                float wz = meta.origin.z + (float)(fj * meta.heightmap.spacing);
                float sampledY = loaded.Terrain.SampleHeight(new Vector3(-wx, 0f, wz)) + terrainBaseY;
                float diff = Mathf.Abs(sampledY - (float)expectedY);
                Assert.LessOrEqual(diff, 0.01f, $"[{mapId}] interp ({fi:F2},{fj:F2}) diff={diff:F4}m (> 1 cm)");
            }
        }

        [Test]
        public void BoxRotation_PitchAndRoll_MatchesMirroredYXZ()
        {
            var box = new BoxPlacement
            {
                rot = 0.4f,
                pitch = 0.25f,
                roll = -0.15f,
            };

            Quaternion q = MapLoader.BoxRotation(box);
            // Web YXZ Euler: R_web = Ry(rot) * Rx(pitch) * Rz(roll). Mirror X (Ux = -x): U_vec = M * R_web * w_vec.
            Vector3 webLocal = new Vector3(1.2f, -0.7f, 0.5f);
            Matrix4x4 ry = Matrix4x4.Rotate(Quaternion.AngleAxis(-box.rot * Mathf.Rad2Deg, Vector3.up));
            Matrix4x4 rx = Matrix4x4.Rotate(Quaternion.AngleAxis(box.pitch * Mathf.Rad2Deg, Vector3.right));
            Matrix4x4 rz = Matrix4x4.Rotate(Quaternion.AngleAxis(-box.roll * Mathf.Rad2Deg, Vector3.forward));
            Vector3 expected = (ry * rx * rz).MultiplyVector(new Vector3(-webLocal.x, webLocal.y, webLocal.z));
            Vector3 actual = q * new Vector3(-webLocal.x, webLocal.y, webLocal.z);

            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-4f));
        }

        [Test]
        public void Load_NonMatchingSeed_ScattersVegetationForThatSeedAndKeepsBoxes()
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles("frontier", out _, out MapPlacements placements, out _, out string err), err);
            using (LoadedMap loaded = MapLoader.Load("frontier", 98765u))
            {
                Assert.IsFalse(loaded.SeedDependentSkipped);
                Assert.Greater(loaded.TreeCount, 0, "Core scatter must produce trees for any war-map seed");
                Assert.Greater(loaded.TallGrassCount, 0);
                Assert.AreEqual(loaded.TreeCount, loaded.TreeColliderCount);
                Assert.AreEqual(placements.boxes.Length, loaded.BoxCount);
                Assert.AreEqual(placements.boxes.Length, loaded.BoxColliderCount);
            }
        }

        [Test]
        public void MapCatalog_ResolveFromState_MatchesWebClientRules()
        {
            Assert.IsTrue(MapCatalog.TryResolveFromState("battle", "war", "alamein", 42u, out string mapId, out uint seed, out _));
            Assert.AreEqual("alamein", mapId);
            Assert.AreEqual(42u, seed);

            Assert.IsTrue(MapCatalog.TryResolveFromState("battle", "war", "", 0u, out mapId, out seed, out _));
            Assert.AreEqual("frontier", mapId);
            Assert.AreEqual(1u, seed);

            Assert.IsTrue(MapCatalog.TryResolveFromState("battle", "solo", "frontier", 99u, out mapId, out seed, out _));
            Assert.AreEqual("island", mapId);
            Assert.AreEqual(99u, seed);

            Assert.IsTrue(MapCatalog.TryResolveFromState("battle", "squad", "verdun", 7u, out mapId, out seed, out _));
            Assert.AreEqual("island", mapId);
            Assert.AreEqual(7u, seed);

            Assert.IsTrue(MapCatalog.TryResolveFromState("battle", "", "frontier", 5u, out mapId, out seed, out _));
            Assert.AreEqual("island", mapId);
            Assert.AreEqual(5u, seed);

            Assert.IsTrue(MapCatalog.TryResolveFromState("battle", "naval", "frontier", 99u, out mapId, out seed, out _));
            Assert.AreEqual("naval", mapId);
            Assert.AreEqual(99u, seed);

            Assert.IsFalse(MapCatalog.TryResolveFromState("story", "solo", "frontier", 99u, out _, out _, out string storyReason));
            StringAssert.Contains("story", storyReason);
        }
    }
}
