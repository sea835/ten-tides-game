using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.TerrainView;
using UnityEngine;

namespace TenTides.Tests.EditMode.Grass
{
    public sealed class GrassFieldTests
    {
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _made)
            {
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
            }
            _made.Clear();
        }

        private GrassField CreateField()
        {
            // Tạo khi đối tượng còn tắt để OnEnable chưa chạy trước khi gán vật liệu (không có vật liệu thì nó báo lỗi).
            var go = new GameObject("GrassTest");
            go.SetActive(false);
            _made.Add(go);
            GrassField field = go.AddComponent<GrassField>();
            Material mat = new Material(Shader.Find("TenTides/Grass/Blades"));
            _made.Add(mat);
            typeof(GrassField).GetField("grassMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(field, mat);
            go.SetActive(true);
            return field;
        }

        [Test]
        public void Blades_HaveTwoColumnsFourRowsAndSixTriangles()
        {
            Mesh m = GrassField.CreateBladeMesh();
            _made.Add(m);
            Assert.AreEqual(8, m.vertexCount);
            Assert.AreEqual(18, m.GetIndexCount(0));
        }

        [Test]
        public void Buffers_AreReusedAndInstanceCountIsFixed_WhenCameraMoves()
        {
            GrassField field = CreateField();
            Assert.IsNotNull(field.NearArgs);
            Assert.IsNotNull(field.FarArgs);
            GraphicsBuffer near = field.NearArgs;
            GraphicsBuffer far = field.FarArgs;

            field.Draw(Vector3.zero);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                field.Draw(new Vector3(i * 0.37f, 0f, -i * 0.21f));
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreSame(near, field.NearArgs, "không tạo lại bộ đệm khi camera đi trong ô");
            Assert.AreSame(far, field.FarArgs);
            Assert.Less(allocated, 16 * 1024, $"không cấp phát mỗi khung (đã cấp {allocated} byte)");

            var args = new GraphicsBuffer.IndirectDrawIndexedArgs[1];
            near.GetData(args);
            // Wave L: số instance theo mức chất lượng (GrassLayout.For); Thấp = Near/Far cũ.
            Assert.AreEqual((uint)field.Layout.Near.Count, args[0].instanceCount);
            far.GetData(args);
            Assert.AreEqual((uint)field.Layout.Far.Count, args[0].instanceCount);
        }

        [Test]
        public void Trample_PacksAtMost64ActiveSourcesOnly()
        {
            var sources = new List<GrassTrampler>();
            for (int i = 0; i < 70; i++)
            {
                var go = new GameObject($"Soldier{i}");
                _made.Add(go);
                go.transform.position = new Vector3(i, 0f, 0f);
                sources.Add(go.AddComponent<GrassTrampler>());
            }
            var dst = new Vector4[GrassTrampler.MaxPoints];
            Assert.AreEqual(64, GrassTrampler.Pack(sources, dst), "tối đa 64 điểm");
            Assert.AreEqual(3f, dst[3].x, 1e-6f);

            var few = sources.GetRange(0, 5);
            Assert.AreEqual(5, GrassTrampler.Pack(few, dst));
            few[3].gameObject.SetActive(false);
            Assert.AreEqual(4, GrassTrampler.Pack(few, dst), "đối tượng tắt không rạp cỏ");
            Assert.AreEqual(1, GrassTrampler.Pack(sources.GetRange(0, 2), new Vector4[1]), "dst ngắn thì cắt");

            // Quá 64 nguồn: giữ các điểm gần camera nhất (camera ở x = 69 → bỏ x = 0..5, giữ 69).
            Assert.AreEqual(64, GrassTrampler.Pack(sources, dst, new Vector3(69f, 0f, 0f)));
            var xs = new HashSet<float>();
            for (int k = 0; k < 64; k++) xs.Add(dst[k].x);
            Assert.IsTrue(xs.Contains(69f), "lính sát camera phải rạp cỏ");
            Assert.IsFalse(xs.Contains(0f), "lính xa nhất bị bỏ");
        }

        [Test]
        public void GrassField_SubscribesToTerrainTexturerApplied_NotMapLoaded()
        {
            string grassSrc = File.ReadAllText("Assets/Scripts/Grass/GrassField.cs");
            string terrainSrc = File.ReadAllText("Assets/Scripts/Terrain/TerrainTexturer.cs");

            StringAssert.DoesNotContain("MapLoaded +=", grassSrc, "GrassField không nướng trực tiếp trên MapLoaded");
            StringAssert.DoesNotContain("MapLoaded -=", grassSrc);
            StringAssert.Contains("TerrainTexturer.Applied +=", grassSrc);
            StringAssert.Contains("TerrainTexturer.Applied -=", grassSrc);
            StringAssert.Contains("Applied?.Invoke(", terrainSrc);

            int splatIdx = terrainSrc.IndexOf("td.SetAlphamaps(", StringComparison.Ordinal);
            int notifyIdx = terrainSrc.IndexOf("NotifyApplied(", splatIdx, StringComparison.Ordinal);
            Assert.Greater(splatIdx, 0);
            Assert.Greater(notifyIdx, splatIdx, "Applied phải bắn sau khi ghi splatmap lên TerrainData");
        }

        [Test]
        public void TerrainTexturer_Applied_TriggersGrassBake_ReadingGrassAndPathSplats()
        {
            var texturerGo = new GameObject("TerrainTexturerTest");
            texturerGo.SetActive(false);
            _made.Add(texturerGo);
            TerrainTexturer texturer = texturerGo.AddComponent<TerrainTexturer>();

            string[] slots = TerrainBiomeSets.For("temperate");
            var lib = new List<TerrainLayer>();
            foreach (string id in slots)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var layer = new TerrainLayer { name = id };
                _made.Add(layer);
                lib.Add(layer);
            }
            typeof(TerrainTexturer).GetField("layerLibrary", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(texturer, lib.ToArray());
            texturerGo.SetActive(true);

            GrassField field = CreateField();
            Assert.IsFalse(field.Ready);

            using (LoadedMap map = MapLoader.Load("frontier", 1u))
            {
                texturer.Apply(map);
                Assert.IsTrue(field.Ready, "GrassField phải tự nướng sau khi TerrainTexturer.Applied phát");

                var mask = typeof(GrassField).GetField("_maskTex", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.GetValue(field) as Texture2D;
                Assert.IsNotNull(mask);

                Color32[] px = mask.GetPixels32();
                int res = mask.width;
                int grassIx = -1, grassIz = -1;
                int grassIx2 = -1, grassIz2 = -1;
                int zeroCount = 0;
                int highCount = 0;
                for (int iz = 0; iz < res; iz++)
                {
                    for (int ix = 0; ix < res; ix++)
                    {
                        byte r = px[iz * res + ix].r;
                        if (r == 0) zeroCount++;
                        if (r >= 220)
                        {
                            highCount++;
                            if (grassIx < 0)
                            {
                                grassIx = ix;
                                grassIz = iz;
                            }
                            else if (grassIx2 < 0 && Mathf.Abs(ix - grassIx) + Mathf.Abs(iz - grassIz) > 20)
                            {
                                grassIx2 = ix;
                                grassIz2 = iz;
                            }
                        }
                    }
                }
                Assert.Greater(highCount, 0, "kênh cỏ trên splat phải cho mật độ cao hơn DefaultDensity (0,6 ≈ 153)");
                Assert.Greater(zeroCount, 0, "vùng cát/nước/dốc/khối phải có mask 0");
                Assert.GreaterOrEqual(grassIx2, 0, "cần đủ ô cỏ phẳng để kiểm đối chứng đường đi");

                // Kiểm kênh đường đi (terrain_path): sơn một ô đang nhiều cỏ thành đường đi → mask về 0, ô cỏ xa vẫn đầy.
                TerrainData td = map.TerrainData;
                int aw = td.alphamapWidth;
                int ah = td.alphamapHeight;
                var grassLayer = new TerrainLayer { name = "terrain_grass" };
                var pathLayer = new TerrainLayer { name = "terrain_path" };
                _made.Add(grassLayer);
                _made.Add(pathLayer);
                map.Meta.biome = "default";
                td.terrainLayers = new[] { grassLayer, pathLayer };
                var alpha = new float[ah, aw, 2];
                for (int y = 0; y < ah; y++)
                {
                    for (int x = 0; x < aw; x++)
                    {
                        alpha[y, x, 0] = 1f;
                        alpha[y, x, 1] = 0f;
                    }
                }
                int ray = Mathf.Min(ah - 1, (int)((grassIz + 0.5f) / res * ah));
                int rax = Mathf.Min(aw - 1, (int)((grassIx + 0.5f) / res * aw));
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int y = Mathf.Clamp(ray + dy, 0, ah - 1);
                        int x = Mathf.Clamp(rax + dx, 0, aw - 1);
                        alpha[y, x, 0] = 0f;
                        alpha[y, x, 1] = 1f;
                    }
                }
                td.SetAlphamaps(0, 0, alpha);
                field.BuildNow(map);

                var roadMask = typeof(GrassField).GetField("_maskTex", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.GetValue(field) as Texture2D;
                Assert.IsNotNull(roadMask);
                Color32[] roadPx = roadMask.GetPixels32();
                Assert.AreEqual(0, roadPx[grassIz * res + grassIx].r, "ô đường đi (terrain_path) phải có mask 0");
                Assert.GreaterOrEqual(roadPx[grassIz2 * res + grassIx2].r, 220, "ô cỏ ngoài đường đọc từ splat chứ không rơi về DefaultDensity");
            }
        }

        [Test]
        public void JunglePalette_LushIsLighterThanBefore()
        {
            Assert.IsTrue(ColorUtility.TryParseHtmlString("#3a6e28", out Color oldLush));
            GrassLayout.PaletteFor("jungle", out Color newLush, out _);
            float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            Assert.Greater(Lum(newLush), Lum(oldLush), "màu xanh rừng mới phải sáng hơn #3a6e28");
        }
    }
}
