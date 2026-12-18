using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.Surfaces
{
    /// <summary>UV theo mét, tiếp tuyến, submesh (vân mặt ngửa, tint) của mesh chunk hộp.</summary>
    public class BoxMeshTests
    {
        private static BoxPlacement Box(float x, float y, float z, float w, float h, float d, string mat, string tint = null) =>
            new BoxPlacement { x = x, y = y, z = z, w = w, h = h, d = d, mat = mat, tint = tint, solid = true };

        private static Mesh Build(BoxPlacement[] boxes, List<(string mat, string tint)> subs, bool[] propPlaced = null)
        {
            var indices = new List<int>();
            for (int i = 0; i < boxes.Length; i++) indices.Add(i);
            return MapLoader.BuildBoxChunkMesh("test", Vector3.zero, boxes, indices, propPlaced, subs);
        }

        private static void UvRange(Mesh mesh, int from, int count, out Vector2 min, out Vector2 max)
        {
            Vector2[] uv = mesh.uv;
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            for (int i = from; i < from + count; i++)
            {
                min = Vector2.Min(min, uv[i]);
                max = Vector2.Max(max, uv[i]);
            }
        }

        [Test]
        public void FourByTwoBox_RepeatsTwoTimesAlongLengthAndOnceUp()
        {
            // Mặt +Z (f=2 → đỉnh 8..11): u = X dài 4 m, v = Y cao 2 m. Mặt +X (f=4 → đỉnh 16..19): u = Z sâu 1 m.
            var subs = new List<(string mat, string tint)>();
            Mesh mesh = Build(new[] { Box(0f, 1f, 0f, 4f, 2f, 1f, "wood") }, subs);

            UvRange(mesh, 8, 4, out Vector2 minZ, out Vector2 maxZ);
            Assert.AreEqual(2f, maxZ.x - minZ.x, 1e-3f, "u mặt +Z");
            Assert.AreEqual(1f, maxZ.y - minZ.y, 1e-3f, "v mặt +Z");

            UvRange(mesh, 16, 4, out Vector2 minX, out Vector2 maxX);
            Assert.AreEqual(0.5f, maxX.x - minX.x, 1e-3f, "u mặt +X (sâu 1 m)");
            Assert.AreEqual(1f, maxX.y - minX.y, 1e-3f, "v mặt +X");
        }

        [Test]
        public void SharedEdgeOfNeighbourBoxes_UvIsContinuous()
        {
            // Hai khối cạnh nhau, cùng hướng: mép phải của khối A và mép trái của khối B phải có cùng u (UV theo toạ độ thế giới).
            var subs = new List<(string mat, string tint)>();
            Mesh mesh = Build(new[] { Box(-1f, 1f, 0f, 2f, 2f, 2f, "brick"), Box(-3f, 1f, 0f, 2f, 2f, 2f, "brick") }, subs);

            UvRange(mesh, 8, 4, out Vector2 minA, out Vector2 maxA);
            UvRange(mesh, 24 + 8, 4, out Vector2 minB, out Vector2 maxB);
            Assert.AreEqual(maxA.x, minB.x, 1e-4f, "mép chung: A max u = B min u (cùng phía X=2)");
        }

        [Test]
        public void ConcreteTopFaces_GoToTopSubmesh_OtherFacesStayOnSideMaterial()
        {
            var subs = new List<(string mat, string tint)>();
            Mesh mesh = Build(new[] { Box(0f, 1f, 0f, 2f, 1f, 2f, "concrete") }, subs);

            int top = subs.FindIndex(s => s.mat == "concrete_top");
            int side = subs.FindIndex(s => s.mat == "concrete");
            Assert.That(top, Is.GreaterThanOrEqualTo(0), "có submesh concrete_top");
            Assert.That(side, Is.GreaterThanOrEqualTo(0), "có submesh concrete");
            Assert.AreEqual(subs.Count, mesh.subMeshCount);

            int[] topTris = mesh.GetTriangles(top);
            Assert.AreEqual(6, topTris.Length, "chỉ mặt +Y (2 tam giác)");
            foreach (int v in topTris) Assert.Less(v, 4, "đỉnh mặt +Y là f=0");
        }

        [Test]
        public void Tangents_FollowUvDirectionAndHandedness()
        {
            var subs = new List<(string mat, string tint)>();
            Mesh mesh = Build(new[] { Box(0f, 1f, 0f, 2f, 1f, 1f, "metal") }, subs);
            Vector4[] tan = mesh.tangents;
            Vector3[] n = mesh.normals;
            // Mặt +Z: tiếp tuyến theo +X, bitangent = cross(N, T) * w phải là +Y (hướng tăng v).
            Vector3 T = new Vector3(tan[8].x, tan[8].y, tan[8].z);
            Vector3 B = Vector3.Cross(n[8], T) * tan[8].w;
            Assert.AreEqual(1f, T.x, 1e-4f);
            Assert.AreEqual(1f, B.y, 1e-4f);
        }

        private static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out Color c); return c; }

        [Test]
        public void Tint_IsDeviationFromWebDefault_NotMultipliedOntoTexture()
        {
            // Gỗ Verdun #5d4a34 so với gỗ mặc định web #8a6a44: tối ~30 %, không phải nhân thẳng (≈ 0,36 → albedo gần đen).
            Color wood = MapLoader.TintedBaseColor("wood", Color.white, Hex("#5d4a34"));
            Assert.AreEqual(0x5d / (float)0x8a, wood.r, 0.01f);
            Assert.AreEqual(0x34 / (float)0x44, wood.b, 0.01f);
            Assert.Greater(wood.r, 0.6f);
            // Tint bằng mặc định web → giữ nguyên màu gốc vật liệu (dùng chung vật liệu gốc).
            Color base_ = new Color(0.96f, 0.68f, 0.4f, 1f);
            Assert.AreEqual(base_, MapLoader.TintedBaseColor("sandbag", base_, Hex("#a8966b")));
            // Gạch/container: web để trắng, vân là màu → tint trắng không đổi gì.
            Assert.AreEqual(Color.white, MapLoader.TintedBaseColor("brick", Color.white, Color.white));
            // Mặt ngửa dùng mặc định của chất liệu gốc.
            Assert.AreEqual(MapLoader.TintedBaseColor("concrete", Color.white, Hex("#a8a596")),
                MapLoader.TintedBaseColor("concrete_top", Color.white, Hex("#a8a596")));
            // Tint sáng hơn nhiều bị chặn.
            Assert.LessOrEqual(MapLoader.TintedBaseColor("hull", Color.white, Color.white).g, MapLoader.MaxTintRatio + 1e-4f);
        }

        [Test]
        public void TintedBox_GetsOwnSubmeshWithLowercasedTint()
        {
            var subs = new List<(string mat, string tint)>();
            Build(new[] { Box(0f, 1f, 0f, 2f, 1f, 2f, "plaster", "#FF8800") }, subs);
            Assert.IsTrue(subs.Contains(("plaster", "#ff8800")));
        }

        [Test]
        public void PropPlacedBox_ProducesNoTriangles()
        {
            var subs = new List<(string mat, string tint)>();
            Mesh mesh = Build(new[] { Box(0f, 1f, 0f, 1f, 1f, 1f, "wood", null), Box(3f, 1f, 0f, 1f, 1f, 1f, "wood") },
                subs, new[] { true, false });
            int total = 0;
            for (int s = 0; s < mesh.subMeshCount; s++) total += (int)mesh.GetIndexCount(s);
            Assert.AreEqual(36, total, "chỉ khối không có mô hình còn 12 tam giác");
        }
    }
}
