using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TenTides.Core.Lighting
{
    /// <summary>Hộp va chạm có hướng: tâm, ba trục đơn vị và nửa cạnh (toạ độ Unity).</summary>
    public struct SkyBox
    {
        public float Cx, Cy, Cz;
        public float Xx, Xy, Xz, Yx, Yy, Yz, Zx, Zy, Zz;
        public float Hx, Hy, Hz;

        public static SkyBox Axis(float cx, float cy, float cz, float w, float h, float d) => new SkyBox
        {
            Cx = cx, Cy = cy, Cz = cz, Xx = 1f, Yy = 1f, Zz = 1f, Hx = w * 0.5f, Hy = h * 0.5f, Hz = d * 0.5f,
        };
    }

    /// <summary>
    /// Lưới "độ hở trời" bám theo địa hình: mỗi ô dò tia lên bán cầu qua lưới chiếm chỗ của các hộp và qua địa hình,
    /// rồi cho ánh sáng hắt lan vài ô từ chỗ sáng vào chỗ tối (không xuyên tường). Byte 255 = trời trống, Floor = kín,
    /// 0 = ô nằm trong hộp (không được nội suy).
    /// Phá hộp: <see cref="SetBox"/> rồi <see cref="UpdateDirty"/> tính lại vùng quanh nó (bằng đúng tính lại toàn bộ).
    /// </summary>
    public sealed class SkyVisibility
    {
        public const float CellXZ = 1f;
        public const float CellY = 1.5f;
        public const int Layers = 8;
        public const float Floor = 0.42f;
        // Điểm lấy mẫu lệch khỏi bề mặt theo normal (phải khớp TenTidesSkyVis.shader).
        public const float OffsetXZ = 0.7f;
        public const float OffsetY = 0.8f;

        private const float Voxel = 0.5f;
        private const int PerCell = 2;            // CellXZ / Voxel
        private const int Tile = 32;              // voxel cấp phát theo mảnh 16 × 16 m, chỉ nơi có hộp
        private const float Below = 4f;           // một ulong = 64 voxel: từ đáy cột − 4 m đến + 28 m
        private const float RayLength = 12f;
        private const float FullSky = 0.55f;      // hở ≥ 55% bán cầu coi như ngoài trời (chân tường không bị tối)
        private const float BounceKeep = 0.7f;
        private const float BounceFromBelow = 0.85f; // sàn sáng hắt lên trần
        private const int BounceSteps = 4;
        private const float MinHalf = 0.36f;      // ≈ nửa đường chéo voxel: tường mỏng không bị thủng
        private const int Reach = 13;             // ô: ≥ RayLength / CellXZ + 1
        private const byte Solid = 255;           // trong _raw; 0..254 = độ hở 0..1

        private static readonly float[] Dirs = BuildDirs(24);

        public readonly int Nx, Nz;
        /// <summary>Kết quả, chỉ số x + Nx * (lớp + Layers * z) (đúng thứ tự Texture3D Nx × Layers × Nz).</summary>
        public readonly byte[] Values;
        /// <summary>Độ cao đáy lưới của từng cột (địa hình ở tâm cột), chỉ số x + Nx * z.</summary>
        public readonly float[] Base;

        private readonly float[] _heights;
        private readonly int _res;
        private readonly float _originX, _originZ, _spacing;
        private readonly SkyBox[] _boxes;
        private readonly bool[] _alive;
        private readonly byte[] _raw;
        private readonly float[] _boxTop, _groundTop;

        private readonly ulong[][] _tiles;
        private readonly int _vx, _tx;

        private int _minX = int.MaxValue, _minZ = int.MaxValue, _maxX = -1, _maxZ = -1;

        /// <param name="heights">Độ cao thế giới, hàng z trước: heights[x + res * z], cách nhau <paramref name="spacing"/> m.</param>
        public SkyVisibility(float[] heights, int res, float originX, float originZ, float spacing, SkyBox[] boxes, bool[] alive)
        {
            _heights = heights;
            _res = res;
            _originX = originX;
            _originZ = originZ;
            _spacing = spacing;
            _boxes = boxes;
            _alive = (bool[])alive.Clone();

            float size = (res - 1) * spacing;
            Nx = Nz = Math.Max(1, (int)MathF.Ceiling(size / CellXZ));
            Values = new byte[Nx * Layers * Nz];
            _raw = new byte[Values.Length];
            Base = new float[Nx * Nz];
            _boxTop = new float[Nx * Nz];
            _groundTop = new float[Nx * Nz];

            _vx = Nx * PerCell + 1; // tâm voxel ix ở originX + ix * Voxel, nên tâm ô rơi đúng giữa một voxel
            _tx = (_vx + Tile - 1) / Tile;
            _tiles = new ulong[_tx * _tx][];
        }

        public void Bake()
        {
            for (int z = 0; z < Nz; z++)
            {
                for (int x = 0; x < Nx; x++)
                {
                    int c = x + Nx * z;
                    Base[c] = Ground(_originX + (x + 0.5f) * CellXZ, _originZ + (z + 0.5f) * CellXZ);
                    float top = Base[c];
                    for (float dz = 0f; dz <= CellXZ; dz += 0.5f)
                        for (float dx = 0f; dx <= CellXZ; dx += 0.5f)
                            top = Math.Max(top, Ground(_originX + x * CellXZ + dx, _originZ + z * CellXZ + dz));
                    _groundTop[c] = top;
                }
            }
            Array.Clear(_tiles, 0, _tiles.Length);
            for (int i = 0; i < _boxes.Length; i++)
            {
                if (_alive[i]) Stamp(_boxes[i], 0, 0, _vx - 1, _vx - 1);
            }
            BoxTops(0, 0, Nx - 1, Nz - 1);
            Trace(0, 0, Nx - 1, Nz - 1);
            Bounce(0, 0, Nx - 1, Nz - 1);
        }

        /// <summary>Hộp vỡ / được dựng lại. Chỉ cập nhật lưới chiếm chỗ; gọi <see cref="UpdateDirty"/> để tính lại.</summary>
        public void SetBox(int index, bool alive)
        {
            if (index < 0 || index >= _boxes.Length || _alive[index] == alive) return;
            _alive[index] = alive;
            SkyBox b = _boxes[index];
            Extent(b, out float ex, out _, out float ez);
            int x0 = Column(b.Cx - ex - _originX), x1 = Column(b.Cx + ex - _originX);
            int z0 = Column(b.Cz - ez - _originZ), z1 = Column(b.Cz + ez - _originZ);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    ulong[] tile = _tiles[x / Tile + _tx * (z / Tile)];
                    if (tile != null) tile[x % Tile + Tile * (z % Tile)] = 0UL;
                }
            }
            for (int i = 0; i < _boxes.Length; i++)
            {
                if (!_alive[i]) continue;
                SkyBox o = _boxes[i];
                Extent(o, out float ox, out _, out float oz);
                if (Math.Abs(o.Cx - b.Cx) > ox + ex + Voxel * 2f || Math.Abs(o.Cz - b.Cz) > oz + ez + Voxel * 2f) continue;
                Stamp(o, x0, z0, x1, z1);
            }
            // ±1 ô: BoxTops còn tính thêm một voxel lề quanh hộp.
            _minX = Math.Min(_minX, x0 / PerCell - 1);
            _minZ = Math.Min(_minZ, z0 / PerCell - 1);
            _maxX = Math.Max(_maxX, x1 / PerCell + 1);
            _maxZ = Math.Max(_maxZ, z1 / PerCell + 1);
        }

        /// <returns>True nếu <see cref="Values"/> có thể đã đổi.</returns>
        public bool UpdateDirty()
        {
            if (_maxX < 0) return false;
            int x0 = Math.Max(0, _minX), z0 = Math.Max(0, _minZ);
            int x1 = Math.Min(Nx - 1, _maxX), z1 = Math.Min(Nz - 1, _maxZ);
            BoxTops(x0, z0, x1, z1);
            x0 = Math.Max(0, x0 - Reach); z0 = Math.Max(0, z0 - Reach);
            x1 = Math.Min(Nx - 1, x1 + Reach); z1 = Math.Min(Nz - 1, z1 + Reach);
            Trace(x0, z0, x1, z1);
            // Raw đổi trong vùng thì kết quả đổi rộng thêm BounceSteps, mà muốn đúng cần đọc rộng thêm BounceSteps nữa.
            Bounce(x0 - BounceSteps * 2, z0 - BounceSteps * 2, x1 + BounceSteps * 2, z1 + BounceSteps * 2);
            _minX = _minZ = int.MaxValue;
            _maxX = _maxZ = -1;
            return true;
        }

        /// <summary>Giá trị 0..1 của ô chứa điểm (ô trong hộp = 0), ngoài lưới = 1.</summary>
        public float Sample(float x, float y, float z)
        {
            int cx = (int)MathF.Floor((x - _originX) / CellXZ), cz = (int)MathF.Floor((z - _originZ) / CellXZ);
            if (cx < 0 || cz < 0 || cx >= Nx || cz >= Nz) return 1f;
            int k = Math.Max(0, (int)MathF.Floor((y - Base[cx + Nx * cz]) / CellY));
            return k >= Layers ? 1f : Values[cx + Nx * (k + Layers * cz)] / 255f;
        }

        /// <summary>
        /// Giá trị mà một điểm trên bề mặt nhận được, giống hệt shader (trừ đoạn mờ dần trên đỉnh lưới): lệch theo
        /// normal rồi trộn 8 ô quanh đó, bỏ ô trong hộp. Trộn theo 1/v² để ô tối thắng: góc phòng không bị ô ngoài
        /// tường kéo sáng lên.
        /// </summary>
        public float Shade(float x, float y, float z, float normalX, float normalY, float normalZ)
        {
            float gx = (x + normalX * OffsetXZ - _originX) / CellXZ - 0.5f;
            float gz = (z + normalZ * OffsetXZ - _originZ) / CellXZ - 0.5f;
            if (gx < -0.5f || gz < -0.5f || gx > Nx - 0.5f || gz > Nz - 0.5f) return 1f;
            int ix = (int)MathF.Floor(gx), iz = (int)MathF.Floor(gz);
            float fx = gx - ix, fz = gz - iz;
            float ground = 0f;
            for (int c = 0; c < 4; c++)
            {
                int bx = Math.Min(Math.Max(ix + (c & 1), 0), Nx - 1), bz = Math.Min(Math.Max(iz + (c >> 1), 0), Nz - 1);
                ground += Base[bx + Nx * bz] * ((c & 1) != 0 ? fx : 1f - fx) * ((c >> 1) != 0 ? fz : 1f - fz);
            }
            float gy = (y + normalY * OffsetY - ground) / CellY - 0.5f;
            int iy = (int)MathF.Floor(gy);
            float fy = gy - iy, sum = 0f, weights = 0f;
            for (int c = 0; c < 8; c++)
            {
                int ox = c & 1, oy = (c >> 1) & 1, oz = c >> 2;
                int px = Math.Min(Math.Max(ix + ox, 0), Nx - 1), pz = Math.Min(Math.Max(iz + oz, 0), Nz - 1);
                int py = Math.Min(Math.Max(iy + oy, 0), Layers - 1);
                float v = Values[px + Nx * (py + Layers * pz)] / 255f;
                if (v <= 0f) continue;
                float w = Math.Max((ox != 0 ? fx : 1f - fx) * (oy != 0 ? fy : 1f - fy) * (oz != 0 ? fz : 1f - fz), 1e-4f);
                sum += w / (v * v);
                weights += w;
            }
            return weights > 0f ? MathF.Sqrt(weights / sum) : Floor;
        }

        private void BoxTops(int x0, int z0, int x1, int z1)
        {
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++) _boxTop[x + Nx * z] = float.MinValue;
            for (int i = 0; i < _boxes.Length; i++)
            {
                if (!_alive[i]) continue;
                SkyBox b = _boxes[i];
                Extent(b, out float ex, out float ey, out float ez);
                int bx0 = Math.Max(x0, (int)MathF.Floor((b.Cx - ex - Voxel - _originX) / CellXZ));
                int bx1 = Math.Min(x1, (int)MathF.Floor((b.Cx + ex + Voxel - _originX) / CellXZ));
                int bz0 = Math.Max(z0, (int)MathF.Floor((b.Cz - ez - Voxel - _originZ) / CellXZ));
                int bz1 = Math.Min(z1, (int)MathF.Floor((b.Cz + ez + Voxel - _originZ) / CellXZ));
                for (int z = bz0; z <= bz1; z++)
                    for (int x = bx0; x <= bx1; x++)
                        _boxTop[x + Nx * z] = Math.Max(_boxTop[x + Nx * z], b.Cy + ey + Voxel);
            }
        }

        private void Trace(int x0, int z0, int x1, int z1)
        {
            float[] boxTops = Dilate(_boxTop, x0, z0, x1, z1);
            float[] groundTops = Dilate(_groundTop, x0, z0, x1, z1);
            int width = x1 - x0 + 1, count = Dirs.Length / 3;
            int enough = (int)MathF.Ceiling(count * FullSky);
            Parallel.For(z0, z1 + 1, z =>
            {
                for (int x = x0; x <= x1; x++)
                {
                    float boxTop = boxTops[x - x0 + width * (z - z0)], groundTop = groundTops[x - x0 + width * (z - z0)];
                    float px = _originX + (x + 0.5f) * CellXZ, pz = _originZ + (z + 0.5f) * CellXZ;
                    for (int k = 0; k < Layers; k++)
                    {
                        float py = Base[x + Nx * z] + (k + 0.5f) * CellY;
                        int n = x + Nx * (k + Layers * z);
                        bool nearBox = py < boxTop;
                        // Địa hình chỉ che đáng kể khi cao hơn điểm lấy mẫu rõ rệt (hào, vách); đồng trống bỏ qua.
                        if (!nearBox && py + 0.75f >= groundTop) { _raw[n] = 254; continue; }
                        float step = nearBox ? 0.4f : 1f;
                        int open = 0;
                        // Tia cao trước: ngoài trời đủ sáng là dừng sớm.
                        for (int d = count - 1; d >= 0 && open < enough; d--)
                        {
                            if (Clear(px, py, pz, Dirs[d * 3], Dirs[d * 3 + 1], Dirs[d * 3 + 2], RayLength, step, groundTop, boxTop)) open++;
                        }
                        _raw[n] = (byte)(Math.Min(1f, open / (float)count / FullSky) * 254f + 0.5f);
                    }
                }
            });
            MarkSolid(x0, z0, x1, z1);
        }

        // Cực đại trong cửa sổ ±Reach ô, tách hai chiều.
        private float[] Dilate(float[] source, int x0, int z0, int x1, int z1)
        {
            int width = x1 - x0 + 1, from = Math.Max(0, z0 - Reach), to = Math.Min(Nz - 1, z1 + Reach);
            var rows = new float[width * (to - from + 1)];
            for (int z = from; z <= to; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float m = float.MinValue;
                    for (int i = Math.Max(0, x - Reach); i <= Math.Min(Nx - 1, x + Reach); i++) m = Math.Max(m, source[i + Nx * z]);
                    rows[x - x0 + width * (z - from)] = m;
                }
            }
            var result = new float[width * (z1 - z0 + 1)];
            for (int z = z0; z <= z1; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    float m = float.MinValue;
                    for (int j = Math.Max(from, z - Reach); j <= Math.Min(to, z + Reach); j++) m = Math.Max(m, rows[x + width * (j - from)]);
                    result[x + width * (z - z0)] = m;
                }
            }
            return result;
        }

        // Ô có tâm nằm trong hộp thật (không nới như voxel): ô sát mặt ngoài tường vẫn là ô trời.
        private void MarkSolid(int x0, int z0, int x1, int z1)
        {
            for (int i = 0; i < _boxes.Length; i++)
            {
                if (!_alive[i]) continue;
                SkyBox b = _boxes[i];
                Extent(b, out float ex, out _, out float ez);
                int bx0 = Math.Max(x0, (int)MathF.Floor((b.Cx - ex - _originX) / CellXZ));
                int bx1 = Math.Min(x1, (int)MathF.Floor((b.Cx + ex - _originX) / CellXZ));
                int bz0 = Math.Max(z0, (int)MathF.Floor((b.Cz - ez - _originZ) / CellXZ));
                int bz1 = Math.Min(z1, (int)MathF.Floor((b.Cz + ez - _originZ) / CellXZ));
                for (int z = bz0; z <= bz1; z++)
                {
                    for (int x = bx0; x <= bx1; x++)
                    {
                        float dx = _originX + (x + 0.5f) * CellXZ - b.Cx, dz = _originZ + (z + 0.5f) * CellXZ - b.Cz;
                        for (int k = 0; k < Layers; k++)
                        {
                            float dy = Base[x + Nx * z] + (k + 0.5f) * CellY - b.Cy;
                            if (Math.Abs(dx * b.Xx + dy * b.Xy + dz * b.Xz) > b.Hx) continue;
                            if (Math.Abs(dx * b.Yx + dy * b.Yy + dz * b.Yz) > b.Hy) continue;
                            if (Math.Abs(dx * b.Zx + dy * b.Zy + dz * b.Zz) > b.Hz) continue;
                            _raw[x + Nx * (k + Layers * z)] = Solid;
                        }
                    }
                }
            }
        }

        // Ánh sáng hắt: ô tối nhận một phần độ sáng của ô kề nhìn thấy nó; chuyển từ cửa vào trong nhà nhờ vậy mà mượt.
        private void Bounce(int x0, int z0, int x1, int z1)
        {
            x0 = Math.Max(0, x0); z0 = Math.Max(0, z0);
            x1 = Math.Min(Nx - 1, x1); z1 = Math.Min(Nz - 1, z1);
            int w = x1 - x0 + 1, d = z1 - z0 + 1;
            var cur = new byte[w * Layers * d];
            var next = new byte[cur.Length];
            for (int z = 0; z < d; z++)
                for (int k = 0; k < Layers; k++)
                    Array.Copy(_raw, x0 + Nx * (k + Layers * (z + z0)), cur, w * (k + Layers * z), w);

            for (int it = 0; it < BounceSteps; it++)
            {
                Parallel.For(0, d, z =>
                {
                    for (int k = 0; k < Layers; k++)
                    {
                        for (int x = 0; x < w; x++)
                        {
                            int n = x + w * (k + Layers * z);
                            byte v = cur[n];
                            if (v != Solid && v < (byte)(254 * BounceFromBelow))
                            {
                                if (x > 0) v = Gather(v, cur[n - 1], x + x0, k, z + z0, -1, 0, 0);
                                if (x < w - 1) v = Gather(v, cur[n + 1], x + x0, k, z + z0, 1, 0, 0);
                                if (k > 0) v = Gather(v, cur[n - w], x + x0, k, z + z0, 0, -1, 0);
                                if (k < Layers - 1) v = Gather(v, cur[n + w], x + x0, k, z + z0, 0, 1, 0);
                                if (z > 0) v = Gather(v, cur[n - w * Layers], x + x0, k, z + z0, 0, 0, -1);
                                if (z < d - 1) v = Gather(v, cur[n + w * Layers], x + x0, k, z + z0, 0, 0, 1);
                            }
                            next[n] = v;
                        }
                    }
                });
                byte[] t = cur; cur = next; next = t;
            }

            // Vùng ngoài rìa đọc thiếu hàng xóm: chỉ ghi phần lùi vào trong (trừ mép bản đồ).
            int pad = BounceSteps;
            int wx0 = x0 == 0 ? 0 : pad, wx1 = x1 == Nx - 1 ? w - 1 : w - 1 - pad;
            int wz0 = z0 == 0 ? 0 : pad, wz1 = z1 == Nz - 1 ? d - 1 : d - 1 - pad;
            for (int z = wz0; z <= wz1; z++)
            {
                for (int k = 0; k < Layers; k++)
                {
                    for (int x = wx0; x <= wx1; x++)
                    {
                        byte v = cur[x + w * (k + Layers * z)];
                        Values[x + x0 + Nx * (k + Layers * (z + z0))] =
                            v == Solid ? (byte)0 : (byte)((Floor + (1f - Floor) * (v / 254f)) * 255f + 0.5f);
                    }
                }
            }
        }

        private byte Gather(byte v, byte neighbour, int x, int k, int z, int dx, int dk, int dz)
        {
            if (neighbour == Solid) return v;
            byte give = (byte)(neighbour * (dk < 0 ? BounceFromBelow : BounceKeep));
            if (give <= v) return v;
            float px = _originX + (x + 0.5f) * CellXZ, pz = _originZ + (z + 0.5f) * CellXZ;
            float py = Base[x + Nx * z] + (k + 0.5f) * CellY;
            float tx = dx * CellXZ, tz = dz * CellXZ;
            float ty = Base[x + dx + Nx * (z + dz)] + (k + dk + 0.5f) * CellY - py;
            float len = MathF.Sqrt(tx * tx + ty * ty + tz * tz);
            return Clear(px, py, pz, tx / len, ty / len, tz / len, len, 0.4f, float.MaxValue, float.MaxValue) ? give : v;
        }

        private bool Clear(float x, float y, float z, float dx, float dy, float dz, float length, float step, float groundTop, float boxTop)
        {
            for (float t = 0.3f; t < length; t += step)
            {
                float px = x + dx * t, py = y + dy * t, pz = z + dz * t;
                if (dy > 0f && py > groundTop && py > boxTop) return true;
                if (py < Ground(px, pz)) return false;
                if (py < boxTop && Occupied(px, py, pz)) return false;
            }
            return true;
        }

        private float Ground(float x, float z)
        {
            float fx = Math.Min(Math.Max((x - _originX) / _spacing, 0f), _res - 1.001f);
            float fz = Math.Min(Math.Max((z - _originZ) / _spacing, 0f), _res - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int i = ix + _res * iz;
            float a = _heights[i] + (_heights[i + 1] - _heights[i]) * tx;
            float b = _heights[i + _res] + (_heights[i + _res + 1] - _heights[i + _res]) * tx;
            return a + (b - a) * tz;
        }

        // Tâm voxel (ix, iz) nằm ở originX + ix * Voxel.
        private float VoxelBottom(int ix, int iz) =>
            Base[Math.Min(ix / PerCell, Nx - 1) + Nx * Math.Min(iz / PerCell, Nz - 1)] - Below;

        private bool Occupied(float x, float y, float z)
        {
            int ix = (int)MathF.Floor((x - _originX) / Voxel + 0.5f), iz = (int)MathF.Floor((z - _originZ) / Voxel + 0.5f);
            if (ix < 0 || iz < 0 || ix >= _vx || iz >= _vx) return false;
            ulong[] tile = _tiles[ix / Tile + _tx * (iz / Tile)];
            if (tile == null) return false;
            int iy = (int)MathF.Floor((y - VoxelBottom(ix, iz)) / Voxel);
            return iy >= 0 && iy < 64 && (tile[ix % Tile + Tile * (iz % Tile)] & (1UL << iy)) != 0;
        }

        private int Column(float offset) => Math.Min(Math.Max((int)MathF.Floor(offset / Voxel + 0.5f), 0), _vx - 1);

        private static int VoxelIndex(float offset, int count) => Math.Min(Math.Max((int)MathF.Floor(offset / Voxel), 0), count - 1);

        private void Stamp(in SkyBox b, int minX, int minZ, int maxX, int maxZ)
        {
            float hx = Math.Max(b.Hx, MinHalf), hy = Math.Max(b.Hy, MinHalf), hz = Math.Max(b.Hz, MinHalf);
            Extent(b, out float ex, out float ey, out float ez);
            int x0 = Math.Max(minX, Column(b.Cx - ex - _originX)), x1 = Math.Min(maxX, Column(b.Cx + ex - _originX));
            int z0 = Math.Max(minZ, Column(b.Cz - ez - _originZ)), z1 = Math.Min(maxZ, Column(b.Cz + ez - _originZ));
            for (int z = z0; z <= z1; z++)
            {
                float dz = _originZ + z * Voxel - b.Cz;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = _originX + x * Voxel - b.Cx;
                    float bottom = VoxelBottom(x, z);
                    int y0 = VoxelIndex(b.Cy - ey - bottom, 64), y1 = VoxelIndex(b.Cy + ey - bottom, 64);
                    for (int y = y0; y <= y1; y++)
                    {
                        float dy = bottom + (y + 0.5f) * Voxel - b.Cy;
                        if (Math.Abs(dx * b.Xx + dy * b.Xy + dz * b.Xz) > hx) continue;
                        if (Math.Abs(dx * b.Yx + dy * b.Yy + dz * b.Yz) > hy) continue;
                        if (Math.Abs(dx * b.Zx + dy * b.Zy + dz * b.Zz) > hz) continue;
                        int t = x / Tile + _tx * (z / Tile);
                        ulong[] tile = _tiles[t] ?? (_tiles[t] = new ulong[Tile * Tile]);
                        tile[x % Tile + Tile * (z % Tile)] |= 1UL << y;
                    }
                }
            }
        }

        private static void Extent(in SkyBox b, out float ex, out float ey, out float ez)
        {
            float hx = Math.Max(b.Hx, MinHalf), hy = Math.Max(b.Hy, MinHalf), hz = Math.Max(b.Hz, MinHalf);
            ex = Math.Abs(b.Xx) * hx + Math.Abs(b.Yx) * hy + Math.Abs(b.Zx) * hz;
            ey = Math.Abs(b.Xy) * hx + Math.Abs(b.Yy) * hy + Math.Abs(b.Zy) * hz;
            ez = Math.Abs(b.Xz) * hx + Math.Abs(b.Yz) * hy + Math.Abs(b.Zz) * hz;
        }

        // Bán cầu trên phủ đều theo góc khối (xoắn góc vàng); thấp nhất ~5° để mặt đất phẳng không tự che.
        private static float[] BuildDirs(int count)
        {
            var d = new float[count * 3];
            for (int i = 0; i < count; i++)
            {
                float y = 0.08f + 0.92f * (i + 0.5f) / count;
                float r = MathF.Sqrt(1f - y * y);
                float a = i * 2.399963f;
                d[i * 3] = MathF.Cos(a) * r;
                d[i * 3 + 1] = y;
                d[i * 3 + 2] = MathF.Sin(a) * r;
            }
            return d;
        }
    }
}
