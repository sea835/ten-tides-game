using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.GrassView;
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
    }
}
