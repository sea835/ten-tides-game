using System.IO;
using NUnit.Framework;
using TenTides.FxEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Fx
{
    /// <summary>
    /// B-VIS-10: texture khói flipbook 4×4 phải mềm: alpha về 0 ở mép mỗi ô (không còn đĩa mép cứng), tâm đặc, tắt dần,
    /// các ô khác nhau (nhiễu nhiều tầng) và asset PNG trong Assets khớp bộ sinh.
    /// </summary>
    public class SmokeSoftTextureTests
    {
        private const int Size = SmokeLitGenerator.AtlasSize;
        private const int Grid = SmokeLitGenerator.GridCells;
        private const int Cell = Size / Grid;

        private static Color32[] _generated;

        private static Color32[] Generated()
        {
            if (_generated == null)
            {
                SmokeLitGenerator.PaintAtlas(out _generated, out _);
            }
            return _generated;
        }

        private static Color32[] Asset()
        {
            string full = Path.GetFullPath(SmokeLitGenerator.TexPath);
            Assert.IsTrue(File.Exists(full), full);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            Assert.IsTrue(ImageConversion.LoadImage(tex, File.ReadAllBytes(full), false));
            Assert.AreEqual(Size, tex.width);
            Assert.AreEqual(Size, tex.height);
            Color32[] px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            return px;
        }

        private static float A(Color32[] px, int cx, int cy, int x, int y) => px[(cy * Cell + y) * Size + cx * Cell + x].a / 255f;

        private static void CheckSoftCells(Color32[] px, string what)
        {
            for (int cy = 0; cy < Grid; cy++)
            {
                for (int cx = 0; cx < Grid; cx++)
                {
                    string at = $"{what} ô ({cx},{cy})";
                    // Viền ngoài cùng và 4 px trong cùng: alpha = 0.
                    for (int i = 0; i < Cell; i++)
                    {
                        for (int d = 0; d < 4; d++)
                        {
                            Assert.AreEqual(0f, A(px, cx, cy, i, d), at + " viền dưới");
                            Assert.AreEqual(0f, A(px, cx, cy, i, Cell - 1 - d), at + " viền trên");
                            Assert.AreEqual(0f, A(px, cx, cy, d, i), at + " viền trái");
                            Assert.AreEqual(0f, A(px, cx, cy, Cell - 1 - d, i), at + " viền phải");
                        }
                    }
                    // Tâm (cửa sổ 8×8) đặc hơn 0,5.
                    float centre = 0f;
                    for (int y = Cell / 2 - 4; y < Cell / 2 + 4; y++)
                        for (int x = Cell / 2 - 4; x < Cell / 2 + 4; x++) centre += A(px, cx, cy, x, y);
                    centre /= 64f;
                    Assert.Greater(centre, 0.5f, at + " tâm");

                    // Tắt dần: alpha trung bình quanh bán kính 0,3 > 0,75 > 0,88 của ô (không có bậc cứng).
                    float r30 = RingMean(px, cx, cy, 0.3f), r75 = RingMean(px, cx, cy, 0.75f), r88 = RingMean(px, cx, cy, 0.88f);
                    Assert.Greater(r30, r75, at + " r0.3 > r0.75");
                    Assert.Greater(r75, r88, at + " r0.75 > r0.88");
                    Assert.Less(r88, 0.35f, at + " rìa phải mờ");
                }
            }
        }

        private static float RingMean(Color32[] px, int cx, int cy, float radius01)
        {
            float sum = 0f;
            int n = 0;
            float half = Cell * 0.5f;
            for (int k = 0; k < 360; k += 3)
            {
                float a = k * Mathf.Deg2Rad;
                int x = Mathf.Clamp(Mathf.RoundToInt(half + Mathf.Cos(a) * radius01 * half), 0, Cell - 1);
                int y = Mathf.Clamp(Mathf.RoundToInt(half + Mathf.Sin(a) * radius01 * half), 0, Cell - 1);
                sum += A(px, cx, cy, x, y);
                n++;
            }
            return sum / n;
        }

        [Test]
        public void GeneratedAtlas_HasSoftTransparentEdges_AndSolidCentre()
        {
            CheckSoftCells(Generated(), "bộ sinh");
        }

        [Test]
        public void AssetAtlas_HasSoftTransparentEdges_AndSolidCentre()
        {
            CheckSoftCells(Asset(), "asset PNG");
        }

        [Test]
        public void Atlas_HasSixteenDistinctVariants_NotRadiallySymmetric()
        {
            Color32[] px = Generated();
            var hashes = new System.Collections.Generic.HashSet<int>();
            for (int cy = 0; cy < Grid; cy++)
            {
                for (int cx = 0; cx < Grid; cx++)
                {
                    int h = 17;
                    for (int y = 0; y < Cell; y += 4)
                        for (int x = 0; x < Cell; x += 4) h = h * 31 + px[(cy * Cell + y) * Size + cx * Cell + x].a / 8;
                    hashes.Add(h);

                    // Hình cụm không đều: alpha trung bình ở bán kính 0,55 lệch giữa các hướng.
                    float min = 1f, max = 0f;
                    for (int q = 0; q < 8; q++)
                    {
                        float a = q * Mathf.PI / 4f, half = Cell * 0.5f;
                        float sum = 0f;
                        for (int d = -6; d <= 6; d++)
                        {
                            int x = Mathf.Clamp(Mathf.RoundToInt(half + Mathf.Cos(a + d * 0.02f) * 0.55f * half), 0, Cell - 1);
                            int y = Mathf.Clamp(Mathf.RoundToInt(half + Mathf.Sin(a + d * 0.02f) * 0.55f * half), 0, Cell - 1);
                            sum += A(px, cx, cy, x, y);
                        }
                        sum /= 13f;
                        min = Mathf.Min(min, sum);
                        max = Mathf.Max(max, sum);
                    }
                    Assert.Greater(max - min, 0.012f, $"ô ({cx},{cy}) quá đối xứng tròn");
                }
            }
            Assert.AreEqual(Grid * Grid, hashes.Count, "16 ô phải khác nhau");
        }

        [Test]
        public void Atlas_FlipbookGridIsAtMost4x4()
        {
            Assert.LessOrEqual(Grid, 4);
        }
    }
}
