using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.GrassView;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode.Vegetation
{
    /// <summary>W23 veg: gốc cây (rễ, cành, sỏi, lá mục), mảng trơ đất của cỏ, gió ba tầng và tán tối ở lõi của shader cây.</summary>
    public class VegetationLookTests
    {
        private const string InstancedShader = "Assets/Shaders/Vegetation/TenTidesInstanced.shader";
        private const string GrassShader = "Assets/Shaders/Grass/TenTidesGrass.shader";

        private static float Define(string path, string name)
        {
            Match m = Regex.Match(File.ReadAllText(path), @"#define\s+" + name + @"\s+([-0-9.]+)");
            Assert.IsTrue(m.Success, $"{path} thiếu #define {name}");
            return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        [Test]
        public void TreeFoot_StaysNearTrunk_NoWindWeight_ValidIndices()
        {
            Mesh mesh = TreeFootMeshes.Foot();
            try
            {
                Vector3[] v = mesh.vertices;
                Color32[] col = mesh.colors32;
                int[] tris = mesh.triangles;
                Assert.That(v.Length, Is.GreaterThan(100));
                Assert.That(tris.Length / 3, Is.LessThanOrEqualTo(600), "ngân sách tam giác mỗi gốc cây");
                foreach (int i in tris) Assert.That(i, Is.InRange(0, v.Length - 1));
                for (int i = 0; i < v.Length; i++)
                {
                    Assert.That(new Vector2(v[i].x, v[i].z).magnitude, Is.LessThanOrEqualTo(TreeFootMeshes.MaxReach), $"đỉnh {i} quá xa gốc");
                    Assert.That(v[i].y, Is.InRange(TreeFootMeshes.GroundLevel - 0.15f, TreeFootMeshes.GroundLevel + 0.4f), $"đỉnh {i} lệch mặt đất");
                    Assert.AreEqual(0, col[i].a, "gốc cây không được dính trọng số gió");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void LeafLitter_FlatNearGround_UvInsideAtlas()
        {
            Mesh mesh = TreeFootMeshes.LeafLitter();
            try
            {
                Vector3[] v = mesh.vertices;
                Vector2[] uv = mesh.uv;
                Assert.AreEqual(TreeFootMeshes.LitterCards * 4, v.Length);
                Assert.AreEqual(TreeFootMeshes.LitterCards * 6, mesh.triangles.Length);
                for (int i = 0; i < v.Length; i++)
                {
                    Assert.That(v[i].y, Is.InRange(0f, 0.2f), "lá mục phải sát đất");
                    Assert.That(new Vector2(v[i].x, v[i].z).magnitude, Is.LessThanOrEqualTo(TreeFootMeshes.MaxReach));
                    Assert.That(uv[i].x, Is.InRange(0f, 1f));
                    Assert.That(uv[i].y, Is.InRange(0f, 1f));
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void LitterColour_EveryBiomeIsOpaqueAndNotBlack()
        {
            foreach (string biome in new[] { "temperate", "snow", "desert", "mud", "jungle", null })
            {
                Color c = MapVegetation.LitterColour(biome);
                Assert.That(Mathf.Max(c.r, c.g, c.b), Is.GreaterThan(0.1f), biome);
                Assert.AreEqual(1f, c.a, 1e-4f);
            }
        }

        [Test]
        public void GrassCover_HasBarePatchesAndDenseStands_AndMirrorsShaderDefines()
        {
            Assert.That(Define(GrassShader, "TT_GRASS_BARE_LO"), Is.EqualTo(GrassLook.BareLo));
            Assert.That(Define(GrassShader, "TT_GRASS_BARE_HI"), Is.EqualTo(GrassLook.BareHi));
            Assert.That(Define(GrassShader, "TT_GRASS_DENS_LO"), Is.EqualTo(GrassLook.DensLo));
            Assert.That(Define(GrassShader, "TT_GRASS_DENS_HI"), Is.EqualTo(GrassLook.DensHi));
            StringAssert.Contains("mask.r * TT_GRASS_KEEP_GAIN * cover", File.ReadAllText(GrassShader));

            int bare = 0, dense = 0, total = 0;
            double sum = 0;
            for (float x = 0f; x < 400f; x += 2f)
            {
                for (float z = 0f; z < 400f; z += 2f)
                {
                    float c = GrassLook.Cover(x, z);
                    total++;
                    sum += c;
                    if (c < 0.05f) bare++;
                    if (c > 1f) dense++;
                }
            }
            float bareShare = bare / (float)total;
            float denseShare = dense / (float)total;
            Assert.That(bareShare, Is.InRange(0.02f, 0.25f), $"mảng trơ đất {bareShare:P1}");
            Assert.That(denseShare, Is.InRange(0.10f, 0.65f), $"mảng rậm {denseShare:P1}");
            Assert.That(sum / total, Is.InRange(0.6, 1.1), "phủ trung bình không được trụi hơn thảm cũ quá nhiều");
        }

        [Test]
        public void InstancedShader_AllPassesShareSwayAndNewPropertiesAreInCbuffer()
        {
            string src = File.ReadAllText(InstancedShader);
            // ForwardLit, ShadowCaster và hai pass depth đều đi qua TT_SwayPositionWS: bóng/depth khớp hình vẽ khi cây lắc.
            Assert.That(Regex.Matches(src, @"TT_SwayPositionWS\(IN\.positionOS\.xyz, IN\.color\)").Count, Is.EqualTo(3), "ForwardLit + ShadowCaster + TTDepthVert");
            foreach (string prop in new[] { "_TrunkShare", "_LeafFlutter", "_CrownAO" })
            {
                Assert.That(Regex.Matches(src, Regex.Escape(prop)).Count, Is.GreaterThanOrEqualTo(3), $"{prop}: Properties + CBUFFER + dùng");
            }
            StringAssert.Contains("multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH", src);
        }

        [Test]
        public void TreeSway_BarkAndCanopyShareSpeedAndTrunkAmplitude()
        {
            // Vỏ dời ở ngọn = _WindStrength vỏ; tán dời cả khối = _WindStrength tán × _TrunkShare: hai số phải cùng nguồn để tán không tách khỏi thân.
            string src = File.ReadAllText("Assets/Scripts/Map/MapVegetation.cs");
            StringAssert.Contains("\"VegBroadBark\", Color.white, 0.10f, TreeCrownWind * TreeTrunkShare, TreeCrownSpeed", src);
            StringAssert.Contains("\"VegBroadLeaf\", CanopyColour(c.Biome), 0.22f, TreeCrownWind, TreeCrownSpeed", src);
            StringAssert.Contains("\"VegPalmBark\", Color.white, 0.08f, PalmCrownWind * TreeTrunkShare, PalmCrownSpeed", src);
            Assert.That(MapVegetation.TreeTrunkShare, Is.InRange(0.1f, 0.6f));
            Assert.That(MapVegetation.FootCull, Is.GreaterThan(MapVegetation.LitterCull));
        }

        [Test]
        public void TreeArchetypes_UnitHeight_UvInsideOneAtlasCell_TriangleBudget()
        {
            var shapes = new System.Collections.Generic.HashSet<Vector3>();
            for (int arch = 0; arch < TreeCanopyMeshes.ArchCount; arch++)
            {
                Mesh canopy = TreeCanopyMeshes.Canopy(arch), lod = TreeCanopyMeshes.CanopyLod(arch);
                Mesh bark = TreeCanopyMeshes.Bark(arch), barkLod = TreeCanopyMeshes.BarkLod(arch);
                try
                {
                    Assert.AreEqual(TreeCanopyMeshes.CanopyCardCount * 4, canopy.vertexCount);
                    Assert.AreEqual(TreeCanopyMeshes.LodCardCount * 4, lod.vertexCount);
                    Assert.AreEqual(canopy.vertexCount, canopy.uv2.Length);
                    // Trước W25: gần 956 tam giác/cây, xa 232.
                    Assert.That((canopy.triangles.Length + bark.triangles.Length) / 3, Is.LessThanOrEqualTo(956), "gần, dáng " + arch);
                    Assert.That((lod.triangles.Length + barkLod.triangles.Length) / 3, Is.LessThanOrEqualTo(260), "xa, dáng " + arch);

                    Vector2[] uv = canopy.uv;
                    for (int card = 0; card < canopy.vertexCount / 4; card++)
                        for (int k = 1; k < 4; k++) Assert.AreEqual(Cell(uv[card * 4]), Cell(uv[card * 4 + k]), $"thẻ {card} lệch ô");
                    // Lá bắt đầu từ khoảng 40 % chiều cao, ngọn quanh 1.
                    Assert.That(canopy.bounds.min.y, Is.InRange(0.38f, 0.65f));
                    Assert.That(canopy.bounds.max.y, Is.InRange(0.85f, 1.3f));
                    Assert.That(barkLod.bounds.max.y, Is.EqualTo(bark.bounds.max.y).Within(0.05f), "tầng xa giữ khối");

                    // Dưới 2,5 m thân thẳng đứng quanh trục để khớp collider.
                    foreach (Vector3 v in bark.vertices)
                        if (v.y > 0f && v.y < 0.25f) Assert.That(new Vector2(v.x, v.z).magnitude, Is.LessThan(0.65f));
                    foreach (Color32 c in bark.colors32) Assert.AreEqual(0, c.a);
                    shapes.Add(canopy.bounds.size);
                }
                finally
                {
                    Object.DestroyImmediate(canopy);
                    Object.DestroyImmediate(lod);
                    Object.DestroyImmediate(bark);
                    Object.DestroyImmediate(barkLod);
                }
            }
            Assert.AreEqual(TreeCanopyMeshes.ArchCount, shapes.Count);
        }

        private static Vector2 Cell(Vector2 uv) => new Vector2(Mathf.Floor(uv.x * 4f), Mathf.Floor(uv.y * 3f));

        [Test]
        public void TreeLook_SameEverywhere_VariesBetweenNeighbours()
        {
            Assert.AreEqual(MapVegetation.TreeLook(12.3, -45.6), MapVegetation.TreeLook(12.3, -45.6));
            var archs = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < 40; i++)
            {
                var look = MapVegetation.TreeLook(i * 4.7, i * 3.1);
                archs.Add(look.arch);
                Assert.That(look.height, Is.InRange(0.8f, 1.25f));
                Assert.That(Quaternion.Angle(Quaternion.identity, look.tilt), Is.LessThanOrEqualTo(3.01f));
            }
            Assert.AreEqual(TreeCanopyMeshes.ArchCount, archs.Count);
        }

        [Test]
        public void SelectTrees_EachTreeInExactlyOneTier()
        {
            var all = new[] { Matrix4x4.Translate(new Vector3(0, 0, 10)), Matrix4x4.Translate(new Vector3(0, 0, 200)), Matrix4x4.Translate(new Vector3(0, 0, -100)) };
            var into = new Matrix4x4[3];
            Assert.AreEqual(1, MapVegetation.SelectTrees(all, Vector3.zero, Vector3.forward, 0f, 115f, into));
            Assert.AreEqual(10f, into[0].m23);
            Assert.AreEqual(1, MapVegetation.SelectTrees(all, Vector3.zero, Vector3.forward, 115f, float.MaxValue, into));
            Assert.AreEqual(200f, into[0].m23);

            var go = new GameObject("cam");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.farClipPlane = 1000f;
                var side = new[] { Matrix4x4.Translate(new Vector3(0, 0, 200)), Matrix4x4.Translate(new Vector3(200, 0, 0)) };
                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                Assert.AreEqual(1, MapVegetation.SelectTrees(side, Vector3.zero, Vector3.forward, 115f, float.MaxValue, into, planes), "cây xa ngoài khung bị bỏ");
                Assert.AreEqual(200f, into[0].m23);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PalmMeshes_FrondCountAndLodCheaper_TrunkTopUnchanged()
        {
            Mesh crown = VegetationMeshes.PalmCrown(), crownLod = VegetationMeshes.PalmCrown(far: true);
            Mesh trunk = VegetationMeshes.PalmTrunk();
            try
            {
                Assert.That(VegetationMeshes.PalmFronds, Is.InRange(12, 18));
                Assert.That(crownLod.triangles.Length, Is.LessThan(crown.triangles.Length / 3));
                Assert.That(trunk.bounds.max.y, Is.EqualTo(1f).Within(1e-4f));
                Assert.That(trunk.bounds.min.x, Is.InRange(-0.34f, -0.26f), "gốc giữ bán kính collider 0,3 m");
            }
            finally
            {
                Object.DestroyImmediate(crown);
                Object.DestroyImmediate(crownLod);
                Object.DestroyImmediate(trunk);
            }
        }

        [Test]
        public void LeafSprigAtlas_NoStraightCellEdges_CoverageKeptInMips()
        {
            Texture2D tex = LeafSprigAtlas.Build();
            try
            {
                Color32[] px = tex.GetPixels32(0);
                int size = LeafSprigAtlas.CellSize, w = tex.width;
                for (int i = 0; i < w; i++)
                    for (int edge = 0; edge < tex.height; edge += size)
                        Assert.AreEqual(0, px[edge * w + i].a, "lá chạm mép ngang của ô");
                for (int i = 0; i < tex.height; i++)
                    for (int edge = 0; edge < w; edge += size)
                        Assert.AreEqual(0, px[i * w + edge].a, "lá chạm mép dọc của ô");
                float full = Coverage(px), far = Coverage(tex.GetPixels32(3));
                Assert.That(full, Is.InRange(0.15f, 0.6f));
                Assert.That(far, Is.EqualTo(full).Within(0.08f));
            }
            finally { Object.DestroyImmediate(tex); }
        }

        private static float Coverage(Color32[] px)
        {
            int n = 0;
            foreach (Color32 c in px) if (c.a >= LeafSprigAtlas.Cutoff * 255f) n++;
            return n / (float)px.Length;
        }

        [Test]
        public void CanopyColour_IsMutedOliveNotNeon()
        {
            foreach (string biome in new[] { "temperate", "jungle", "mud", "desert", "snow", null })
            {
                Color c = MapVegetation.CanopyColour(biome);
                float max = Mathf.Max(c.r, c.g, c.b), min = Mathf.Min(c.r, c.g, c.b);
                Assert.That(max, Is.LessThan(0.80f), biome);
                Assert.That(max > 0f ? (max - min) / max : 0f, Is.LessThan(0.55f), $"{biome} quá bão hoà");
            }
            Color t = MapVegetation.CanopyColour("temperate");
            Assert.That(t.g, Is.GreaterThan(t.r), "lá vẫn thiên xanh");
            Assert.That(t.g, Is.GreaterThan(0.45f), "không tối đen (bản vòng 2 chỉ 0,44 làm tán gần đen)");
            Assert.That(t.g, Is.GreaterThan(t.b));
        }

        [Test]
        public void InstancedShader_LeafTilesAndEdgeFadeAndRigidBranches()
        {
            string src = File.ReadAllText(InstancedShader);
            StringAssert.Contains("_LeafTiles", src);
            StringAssert.Contains("TT_LeafWrapUV", src);
            StringAssert.Contains("SAMPLE_TEXTURE2D_GRAD(_MainTex", src);
            StringAssert.Contains("clip(ndv - 0.12)", src);
            StringAssert.Contains("_LeafTiles > 2.5", src);
            StringAssert.Contains("_RigidSway > 0.5 ? 1.0 : trunkW", src);
            Assert.AreEqual(1, Regex.Matches(src, @"posWS\.xz \+= sway \* TT_WindDir\(\);").Count, "công thức lắc chỉ ở hàm dùng chung (SkyTests)");
        }

        [Test]
        public void CanopyUnderside_IsSparse()
        {
            for (int arch = 0; arch < TreeCanopyMeshes.ArchCount; arch++)
            {
                Mesh m = TreeCanopyMeshes.Canopy(arch);
                try
                {
                    int low = 0;
                    Vector2[] shade = m.uv2;
                    foreach (Vector2 s in shade) if (s.y < -0.6f) low++;
                    Assert.That(low / (float)shade.Length, Is.LessThan(0.2f), "đáy cụm lá phải thưa");
                }
                finally { Object.DestroyImmediate(m); }
            }
        }

        [Test]
        public void GrassZone_PushesColour_AndNearCameraIsFilled_MirrorsShader()
        {
            Assert.That(Define(GrassShader, "TT_GRASS_ZONE"), Is.EqualTo(GrassLook.ZoneMeters));
            Assert.That(Define(GrassShader, "TT_GRASS_ZONE_DRY"), Is.EqualTo(GrassLook.ZoneDry));
            Assert.That(Define(GrassShader, "TT_GRASS_NEAR_FILL_LO"), Is.EqualTo(GrassLook.NearFillLo));
            Assert.That(Define(GrassShader, "TT_GRASS_NEAR_FILL_HI"), Is.EqualTo(GrassLook.NearFillHi));
            Assert.That(Define(GrassShader, "TT_GRASS_NEAR_COVER"), Is.EqualTo(GrassLook.NearCoverMin));
            Assert.That(Define(GrassShader, "TT_GRASS_NEAR_THR"), Is.EqualTo(GrassLook.NearThrScale));
            Assert.AreEqual(0.9f, GrassLook.NearCover(0f, 0f), 1e-4f, "sát chân không còn đất trọc");
            Assert.AreEqual(0f, GrassLook.NearCover(0f, 20f), 1e-4f, "xa vẫn loang lổ");
            Assert.AreEqual(1.3f, GrassLook.NearCover(1.3f, 0f), 1e-4f, "mảng rậm không bị hạ");
            float lo = 1f, hi = 0f;
            for (float x = -300f; x < 300f; x += 9f)
                for (float z = -300f; z < 300f; z += 9f)
                {
                    float zn = GrassLook.Zone(x, z);
                    lo = Mathf.Min(lo, zn);
                    hi = Mathf.Max(hi, zn);
                }
            Assert.That(hi - lo, Is.GreaterThan(0.5f), "vùng xanh/khô khác nhau rõ");
        }

        [Test]
        public void InstancedShader_HasClusterHueTranslucencyAndBarkMoss()
        {
            string src = File.ReadAllText(InstancedShader);
            StringAssert.Contains("float cluster : TEXCOORD7", src);
            StringAssert.Contains("IN.cluster", src);
            StringAssert.Contains("normalize(mainLight.direction + n * 0.35)", src);
            StringAssert.Contains("TT_VNoise", src);
            StringAssert.Contains("lerp(0.62, 1.0, belly)", src);
        }
    }
}
