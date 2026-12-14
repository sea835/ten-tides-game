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

        // Sàn độ phủ của bản gốc (fx_smoke_billow.png trước round 8), theo thứ tự khung f: cột f%4, hàng Grid-1-f/4.
        // Đo bằng chính công thức dưới đây (trung bình alpha và diện tích alpha > 0,08 của ô, làm tròn xuống 4 số).
        // Lý do không so từng texel: khói mới là ảnh thật nên không thể ≥ bản đĩa ở mọi điểm; cái cần giữ là độ phủ.
        private static readonly float[] BaseMeanFloor =
        {
            0.1822f, 0.1534f, 0.1626f, 0.1545f, 0.1349f, 0.1542f, 0.1483f, 0.1523f,
            0.1561f, 0.1802f, 0.1392f, 0.1748f, 0.1505f, 0.1691f, 0.1526f, 0.1615f,
        };
        private static readonly float[] BaseAreaFloor =
        {
            0.2739f, 0.2662f, 0.2610f, 0.2652f, 0.2645f, 0.2623f, 0.2591f, 0.2719f,
            0.2689f, 0.2749f, 0.2613f, 0.2706f, 0.2615f, 0.2819f, 0.2684f, 0.2631f,
        };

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
        public void Atlas_CoverageNotBelowOriginal_PerCell()
        {
            // Mỗi ô: trung bình alpha và diện tích alpha > 0,08 không thấp hơn bản gốc (sàn ở trên).
            Color32[] px = Generated();
            for (int f = 0; f < Grid * Grid; f++)
            {
                int cx = f % Grid, cy = Grid - 1 - f / Grid;
                float sum = 0f, area = 0f;
                for (int y = 0; y < Cell; y++)
                    for (int x = 0; x < Cell; x++)
                    {
                        float a = A(px, cx, cy, x, y);
                        sum += a;
                        if (a > 0.08f) area += 1f;
                    }
                float mean = sum / (Cell * Cell), cover = area / (Cell * Cell);
                Assert.GreaterOrEqual(mean, BaseMeanFloor[f], $"khung {f}: trung bình alpha {mean:F4} < bản gốc {BaseMeanFloor[f]:F4}");
                Assert.GreaterOrEqual(cover, BaseAreaFloor[f], $"khung {f}: diện tích alpha>0,08 {cover:F4} < bản gốc {BaseAreaFloor[f]:F4}");
            }
        }

        [Test]
        public void Atlas_AlphaAboveThreshold_IsOneConnectedBlob_PerCell()
        {
            // Mọi texel alpha > 0,08 trong ô phải liền một khối; chỉ cho phép vài đốm nhỏ (< 0,2% ô).
            const float threshold = 0.08f;
            int maxSpeck = Mathf.RoundToInt(Cell * Cell * 0.002f);
            Color32[] px = Generated();
            for (int cy = 0; cy < Grid; cy++)
            {
                for (int cx = 0; cx < Grid; cx++)
                {
                    var seen = new bool[Cell * Cell];
                    var sizes = new System.Collections.Generic.List<int>();
                    var queue = new System.Collections.Generic.Queue<int>();
                    for (int start = 0; start < Cell * Cell; start++)
                    {
                        if (seen[start] || A(px, cx, cy, start % Cell, start / Cell) <= threshold) continue;
                        int n = 0;
                        seen[start] = true; queue.Enqueue(start);
                        while (queue.Count > 0)
                        {
                            int i = queue.Dequeue(); n++;
                            int x = i % Cell, y = i / Cell;
                            if (x > 0) TryVisit(i - 1);
                            if (x < Cell - 1) TryVisit(i + 1);
                            if (y > 0) TryVisit(i - Cell);
                            if (y < Cell - 1) TryVisit(i + Cell);
                            void TryVisit(int j)
                            {
                                if (!seen[j] && A(px, cx, cy, j % Cell, j / Cell) > threshold) { seen[j] = true; queue.Enqueue(j); }
                            }
                        }
                        sizes.Add(n);
                    }
                    sizes.Sort();
                    for (int k = 0; k < sizes.Count - 1; k++)
                        Assert.LessOrEqual(sizes[k], maxSpeck, $"ô ({cx},{cy}) có đảo rời {sizes[k]} texel");
                }
            }
        }

        [Test]
        public void Atlas_FlipbookGridIsAtMost4x4()
        {
            Assert.LessOrEqual(Grid, 4);
        }
    }
}
