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
        };

        [TestCaseSource(nameof(AllMapIds))]
        public void Load_BuildsTerrainWithinOneCmAndAllBoxes(string mapId)
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles(mapId, out MapMeta meta, out MapPlacements placements, out byte[] r16Bytes, out string err), err);

            using (LoadedMap loaded = MapLoader.Load(mapId))
            {
                Assert.IsNotNull(loaded.Root);
                Assert.IsNotNull(loaded.Terrain);
                Assert.IsNotNull(loaded.TerrainData);
                Assert.IsNotNull(loaded.BoxesRoot);

                int res = meta.unity.heightmapResolution;
                Assert.AreEqual(res, loaded.TerrainData.heightmapResolution);
                Assert.That(Vector3.Distance(loaded.TerrainData.size, meta.unity.terrainSize.ToVector3()), Is.LessThan(1e-3f));
                Assert.That(Vector3.Distance(loaded.Terrain.transform.position, meta.unity.terrainPosition.ToVector3()), Is.LessThan(1e-3f));

                int expectedBoxes = placements.boxes != null ? placements.boxes.Length : 0;
                Assert.AreEqual(expectedBoxes, loaded.BoxCount, $"BoxCount mismatch on '{mapId}'");
                Assert.AreEqual(expectedBoxes, loaded.BoxesRoot.childCount, $"BoxesRoot.childCount mismatch on '{mapId}'");

                if (expectedBoxes > 0)
                {
                    int probeIdx = Mathf.Min(10, expectedBoxes - 1);
                    BoxPlacement expected = placements.boxes[probeIdx];
                    Transform actual = loaded.BoxesRoot.GetChild(probeIdx);

                    Vector3 expectedPos = new Vector3(-expected.x, expected.y, expected.z);
                    Quaternion expectedRot = Quaternion.Euler(expected.pitch * Mathf.Rad2Deg, -expected.rot * Mathf.Rad2Deg, 0f);
                    Vector3 expectedScale = new Vector3(expected.w, expected.h, expected.d);

                    Assert.That(Vector3.Distance(actual.localPosition, expectedPos), Is.LessThan(1e-3f));
                    Assert.That(Quaternion.Angle(actual.localRotation, expectedRot), Is.LessThan(0.05f));
                    Assert.That(Vector3.Distance(actual.localScale, expectedScale), Is.LessThan(1e-3f));

                    BoxCollider col = actual.GetComponent<BoxCollider>();
                    Assert.IsNotNull(col);
                    Assert.AreEqual(expected.solid, col.enabled);
                }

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
        }

        [Test]
        public void Load_NonMatchingSeed_SkipsSeedDependentAndKeepsBoxes()
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles("frontier", out _, out MapPlacements placements, out _, out string err), err);
            using (LoadedMap loaded = MapLoader.Load("frontier", 98765u))
            {
                Assert.IsTrue(loaded.SeedDependentSkipped);
                Assert.AreEqual(0, loaded.TreeCount);
                Assert.AreEqual(placements.boxes.Length, loaded.BoxCount);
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

            Assert.IsFalse(MapCatalog.TryResolveFromState("battle", "solo", "frontier", 99u, out _, out _, out string soloReason));
            StringAssert.Contains("solo", soloReason);

            Assert.IsFalse(MapCatalog.TryResolveFromState("battle", "naval", "frontier", 99u, out _, out _, out string navalReason));
            StringAssert.Contains("naval", navalReason);

            Assert.IsFalse(MapCatalog.TryResolveFromState("story", "solo", "frontier", 99u, out _, out _, out string storyReason));
            StringAssert.Contains("story", storyReason);
        }
    }
}
