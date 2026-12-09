using System;

namespace TenTides.Audio.Ambience
{
    /// <summary>
    /// Lưới khoảng cách tới mép nước, dựng một lần khi nạp bản đồ từ độ cao địa hình (thay cho world.surface().inland của
    /// bản web: Soundscape.tsx dòng 528–536 dùng inland để trộn sóng biển và sóng vỗ bờ).
    /// Ô CellSize mét; nước = mặt đất thấp hơn mực nước. Hai lượt BFS 8 hướng (chamfer 1 / √2): khoảng cách vào đất liền
    /// cho ô đất, khoảng cách ra tới bờ cho ô nước. Thuần số, test EditMode được.
    /// </summary>
    public sealed class ShoreField
    {
        public const float DefaultCellSize = 8f;
        /// <summary>Khoảng cách trả về khi không có nước (hoặc không có đất) trên cả bản đồ.</summary>
        public const float Far = 10000f;

        private readonly float[] _inland;
        private readonly float[] _offshore;

        public int Width { get; }
        public int Depth { get; }
        public float CellSize { get; }
        public float MinX { get; }
        public float MinZ { get; }
        /// <summary>Tỉ lệ ô là nước (0–1).</summary>
        public float WaterFraction { get; }

        private ShoreField(int w, int d, float cell, float minX, float minZ, float[] inland, float[] offshore, float waterFraction)
        {
            Width = w;
            Depth = d;
            CellSize = cell;
            MinX = minX;
            MinZ = minZ;
            _inland = inland;
            _offshore = offshore;
            WaterFraction = waterFraction;
        }

        /// <summary>Dựng lưới phủ [minX, minX + sizeX] × [minZ, minZ + sizeZ] (toạ độ Unity) từ hàm độ cao.</summary>
        public static ShoreField Build(Func<float, float, float> heightAt, float seaLevel, float minX, float minZ, float sizeX, float sizeZ, float cellSize = DefaultCellSize)
        {
            if (heightAt == null) throw new ArgumentNullException(nameof(heightAt));
            float cell = Math.Max(1f, cellSize);
            int w = Math.Max(1, (int)Math.Ceiling(sizeX / cell));
            int d = Math.Max(1, (int)Math.Ceiling(sizeZ / cell));
            var water = new bool[w * d];
            int wet = 0;
            for (int j = 0; j < d; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    float x = minX + (i + 0.5f) * cell;
                    float z = minZ + (j + 0.5f) * cell;
                    bool isWater = heightAt(x, z) < seaLevel;
                    water[j * w + i] = isWater;
                    if (isWater) wet++;
                }
            }

            float[] inland = Distance(water, w, d, cell, seedsAreWater: true);
            float[] offshore = Distance(water, w, d, cell, seedsAreWater: false);
            return new ShoreField(w, d, cell, minX, minZ, inland, offshore, (float)wet / (w * d));
        }

        /// <summary>
        /// Khoảng cách có dấu tới mép nước (m): dương trên đất (bao xa vào đất liền), âm dưới nước (bao xa ra khơi), như
        /// `inland` của web. Ngoài lưới thì kẹp vào ô gần nhất.
        /// </summary>
        public float Inland(float x, float z)
        {
            int idx = IndexOf(x, z);
            float land = _inland[idx];
            if (land > 0f)
            {
                return land;
            }

            return -_offshore[idx];
        }

        private int IndexOf(float x, float z)
        {
            int i = (int)Math.Floor((x - MinX) / CellSize);
            int j = (int)Math.Floor((z - MinZ) / CellSize);
            i = i < 0 ? 0 : (i >= Width ? Width - 1 : i);
            j = j < 0 ? 0 : (j >= Depth ? Depth - 1 : j);
            return j * Width + i;
        }

        /// <summary>
        /// Khoảng cách chamfer tới ô nguồn gần nhất. seedsAreWater: nguồn là nước, đo cho ô đất (ô nước = 0); ngược lại nguồn
        /// là đất, đo cho ô nước. Khoảng cách đo từ mép (nửa ô) chứ không từ tâm ô nguồn.
        /// </summary>
        private static float[] Distance(bool[] water, int w, int d, float cell, bool seedsAreWater)
        {
            int n = w * d;
            var dist = new float[n];
            bool any = false;
            for (int k = 0; k < n; k++)
            {
                bool seed = water[k] == seedsAreWater;
                dist[k] = seed ? 0f : float.MaxValue;
                any |= seed;
            }

            if (!any)
            {
                for (int k = 0; k < n; k++) dist[k] = Far;
                return dist;
            }

            const float Diag = 1.41421356f;
            // Hai lượt quét chamfer (trên → dưới, dưới → trên) cho khoảng cách 8 hướng.
            for (int j = 0; j < d; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    int k = j * w + i;
                    float v = dist[k];
                    if (i > 0) v = Math.Min(v, dist[k - 1] + 1f);
                    if (j > 0)
                    {
                        v = Math.Min(v, dist[k - w] + 1f);
                        if (i > 0) v = Math.Min(v, dist[k - w - 1] + Diag);
                        if (i < w - 1) v = Math.Min(v, dist[k - w + 1] + Diag);
                    }

                    dist[k] = v;
                }
            }

            for (int j = d - 1; j >= 0; j--)
            {
                for (int i = w - 1; i >= 0; i--)
                {
                    int k = j * w + i;
                    float v = dist[k];
                    if (i < w - 1) v = Math.Min(v, dist[k + 1] + 1f);
                    if (j < d - 1)
                    {
                        v = Math.Min(v, dist[k + w] + 1f);
                        if (i < w - 1) v = Math.Min(v, dist[k + w + 1] + Diag);
                        if (i > 0) v = Math.Min(v, dist[k + w - 1] + Diag);
                    }

                    dist[k] = v;
                }
            }

            for (int k = 0; k < n; k++)
            {
                // Ô cạnh nguồn cách mép nửa ô.
                dist[k] = dist[k] <= 0f ? 0f : (dist[k] - 0.5f) * cell;
            }

            return dist;
        }
    }
}
