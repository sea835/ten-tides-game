using NUnit.Framework;
using TenTides.Core.MapGen;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.TerrainView;
using UnityEngine;

namespace TenTides.Tests.EditMode.Grass
{
    public sealed class FarTerrainTests
    {
        [Test]
        public void Ring_MeetsMapEdge_StaysLowNearIt_AndFitsBudget()
        {
            using (LoadedMap map = MapLoader.Load("dienbien"))
            {
                GameObject ring = FarTerrain.Build(map);
                float half = map.TerrainData.size.x * 0.5f, baseY = map.Terrain.transform.position.y;
                ITerrain ground = WarMaps.TerrainOf("dienbien");
                int tris = 0, onEdge = 0, width = FarTerrain.ColumnsPerSide + 1;
                var filters = ring.GetComponentsInChildren<MeshFilter>();
                foreach (MeshFilter f in filters)
                {
                    tris += (int)f.sharedMesh.GetIndexCount(0) / 3;
                    if (!f.name.StartsWith("Ground")) continue;
                    Vector3[] v = f.sharedMesh.vertices;
                    for (int i = width; i < v.Length; i++) // hàng 0 là váy
                    {
                        Vector3 p = v[i];
                        if (new Vector2(p.x, p.z).magnitude < 1000f) Assert.Less(p.y, 220f);
                        if (i < width * 2)
                        {
                            Assert.AreEqual(map.Terrain.SampleHeight(new Vector3(p.x, 0f, p.z)) + baseY, p.y, 0.05f);
                            onEdge++;
                            continue;
                        }
                        float cx = Mathf.Clamp(p.x, -half, half), cz = Mathf.Clamp(p.z, -half, half);
                        if (new Vector2(p.x - cx, p.z - cz).magnitude < FarTerrain.NearBand)
                            Assert.LessOrEqual(p.y, (float)ground.HeightAt(-cx, cz) + FarTerrain.NearRise + 0.01f);
                    }
                }
                Assert.AreEqual(4 * width, onEdge);
                Assert.LessOrEqual(tris, 60000);
                Assert.LessOrEqual(filters.Length, 12);
            }
        }

        [Test]
        public void Ring_NotOnMapsWithSea()
        {
            foreach (string id in new[] { "frontier", "island", "naval", "normandy", "alamein" }) Assert.IsFalse(FarTerrain.Applies(id), id);
        }

        [Test]
        public void Runway_HasNoGrass_AndThinsAtTheEdge()
        {
            using (LoadedMap map = MapLoader.Load("dienbien"))
            {
                var paved = PavedAreas.Of(map.MapId, map.Placements);
                for (float z = -139f; z < 100f; z += 7f)
                {
                    for (float x = 106.5f; x < 134f; x += 4.5f) Assert.AreEqual(0f, PavedAreas.Keep(paved, x, z));
                }
                float mid = PavedAreas.Keep(paved, 136.5f, 60f);
                Assert.Greater(mid, 0f);
                Assert.Less(mid, 1f);
                Assert.AreEqual(1f, PavedAreas.Keep(paved, 141f, 60f));

                GrassMapData bake = GrassBake.Compute(new GrassBakeInput
                {
                    Res = 16, Origin = new Vector2(112f, 0f), Size = new Vector2(16f, 16f),
                    Height = new float[256], SeaLevel = -10f, DefaultDensity = 1f, Paved = paved,
                });
                foreach (Color32 c in bake.Mask) Assert.AreEqual(0, c.r);
            }
        }
    }
}
