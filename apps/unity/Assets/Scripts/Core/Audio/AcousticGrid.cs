// Lưới ô môi trường âm thanh (client/src/game/sound/environment.ts): ước lượng môi trường quanh một điểm bằng vài tia dò khối
// nhà, đếm cây và so độ cao địa hình; kết quả nhớ theo ô 6 m (tầng 4 m), làm mới sau 15 s vì tường có thể bị phá.
//
// Phần TS phụ thuộc BattleMap / three.js được tách thành đầu vào thuần:
//  - AcousticMap: độ cao địa hình (HeightAt), tia dò khối (Raycast, đúng chữ ký Boxes.RaycastBoxes: gốc, hướng đơn vị, tầm
//    tối đa → khoảng cách hoặc Infinity; có sẵn AcousticMap.FromBoxes cho BoxIndex của Core), vị trí cây và cây đã đổ.
//  - Đồng hồ: performance.now() / 1000 của TS thành tham số `now` (giây) của At, bên gọi tự cấp (vd. Time.realtimeSinceStartup).
//  - Bản đồ hiện tại: SetMap nhận hàm lấy bản đồ như setAcousticMap; đổi sang bản đồ khác (so tham chiếu) thì xoá bộ nhớ.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;

namespace TenTides.Core.Audio
{
    /// <summary>Kết quả dò một ô: loại môi trường và khoảng cách vách theo từng hướng (TS: AcousticCell, environment.ts dòng 8–12).</summary>
    public sealed class AcousticCell
    {
        public Acoustic Kind;
        /// <summary>
        /// Khoảng cách tới vách theo từng hướng (xem Acoustics.ProbeDirs), Infinity nếu không có. TS lưu Float32Array nên mỗi giá
        /// trị đã làm tròn về float32 (rồi giữ ở double).
        /// </summary>
        public double[] Walls;
    }

    /// <summary>Phần bản đồ mà môi trường âm thanh cần (TS đọc từ BattleMap: world.heightAt, world.trees, treeDead, index).</summary>
    public sealed class AcousticMap
    {
        /// <summary>Độ cao mặt đất tại (x, z) (TS: world.heightAt).</summary>
        public Func<double, double, double> HeightAt;
        /// <summary>Tia (gốc, hướng đơn vị, tầm tối đa) → khoảng cách tới khối đặc đầu tiên, Infinity nếu không chạm (TS: raycastBoxes).</summary>
        public Func<V3, V3, double, double> Raycast;
        /// <summary>Vị trí cây theo thứ tự world.trees (TreeX[i], TreeZ[i]).</summary>
        public double[] TreeX = new double[0];
        public double[] TreeZ = new double[0];
        /// <summary>Cây đã đổ (true) theo cùng thứ tự; null nếu chưa có cây nào đổ (TS: treeDead).</summary>
        public bool[] TreeDead;

        /// <summary>Bản đồ dò tia bằng chỉ mục khối của Core (Boxes.RaycastBoxes, đạn = false như TS).</summary>
        public static AcousticMap FromBoxes(BoxIndex index, Func<double, double, double> heightAt, double[] treeX, double[] treeZ, bool[] treeDead = null) =>
            new AcousticMap
            {
                HeightAt = heightAt,
                Raycast = (o, d, max) => Boxes.RaycastBoxes(index, o, d, max),
                TreeX = treeX,
                TreeZ = treeZ,
                TreeDead = treeDead,
            };
    }

    /// <summary>
    /// Bộ nhớ ô môi trường (TS: module environment.ts, ở đây là đối tượng để giữ nhiều bản và test). Không an toàn đa luồng.
    /// </summary>
    public sealed class AcousticGrid
    {
        // TS: environment.ts dòng 14–18.
        public const double Cell = 6;
        public const double Floor = 4;
        /// <summary>Ô cũ hơn chừng này giây thì dò lại (tường, nhà có thể đã sập).</summary>
        public const double Ttl = 15;
        public const int MaxCells = 2048;

        private sealed class Entry
        {
            public AcousticCell Cell;
            public double At;
        }

        private Func<AcousticMap> _getMap;
        private AcousticMap _cacheMap;
        private readonly Dictionary<long, Entry> _cache = new Dictionary<long, Entry>();

        /// <summary>Gắn bản đồ hiện tại (gọi khi vào trận; null khi rời). TS: setAcousticMap, dòng 25.</summary>
        public void SetMap(Func<AcousticMap> get)
        {
            _getMap = get;
        }

        /// <summary>Số ô đang nhớ (để test).</summary>
        public int CachedCount => _cache.Count;

        /// <summary>Dò môi trường tại (x, y, z) (TS: probe, dòng 33–66). Dò ở tầm tai: tối thiểu 1,4 m trên mặt đất.</summary>
        public static AcousticCell Probe(AcousticMap map, double x, double y, double z)
        {
            double ground = map.HeightAt(x, z);
            var origin = new V3(x, Math.Max(y, ground + 1.4), z);
            var walls = new double[Acoustics.ProbeDirs];
            for (int k = 0; k < Acoustics.ProbeDirs; k++)
            {
                double a = ((double)k / Acoustics.ProbeDirs) * Math.PI * 2;
                var dir = new V3(Math.Cos(a), 0, Math.Sin(a));
                // TS ghi vào Float32Array.
                walls[k] = (double)(float)map.Raycast(origin, dir, Acoustics.ProbeReach);
            }
            double roof = map.Raycast(origin, new V3(0, 1, 0), 12);
            int trees = 0;
            for (int i = 0; i < map.TreeX.Length; i++)
            {
                if (map.TreeDead != null && map.TreeDead[i]) continue;
                double dx = map.TreeX[i] - x;
                double dz = map.TreeZ[i] - z;
                if (dx * dx + dz * dz < 225) trees++;
            }
            double around = 0;
            for (int k = 0; k < 8; k++)
            {
                double a = ((double)k / 8) * Math.PI * 2;
                around += map.HeightAt(x + Math.Cos(a) * 35, z + Math.Sin(a) * 35);
            }
            double rise = ground - around / 8;
            return new AcousticCell { Kind = Acoustics.ClassifyEnvironment(new EnvProbe { Walls = walls, Roof = roof, Trees = trees, Rise = rise }), Walls = walls };
        }

        /// <summary>
        /// Môi trường quanh điểm (x, y, z) lúc `now` (giây), hoặc null khi chưa có bản đồ (ngoài trận). TS: acousticAt, dòng 68–89.
        /// Như TS, lỗi gì bên trong (vd. hàm bản đồ ném ngoại lệ) cũng trả null.
        /// </summary>
        public AcousticCell At(double x, double y, double z, double now)
        {
            try
            {
                AcousticMap map = _getMap?.Invoke();
                if (map == null) return null;
                if (!ReferenceEquals(map, _cacheMap))
                {
                    _cache.Clear();
                    _cacheMap = map;
                }
                long gx = (long)Math.Floor(x / Cell);
                long gz = (long)Math.Floor(z / Cell);
                long gy = (long)Math.Floor(y / Floor);
                long key = ((gx + 512) * 1024 + (gz + 512)) * 256 + ((gy + 64) & 255);
                if (_cache.TryGetValue(key, out Entry hit) && now - hit.At < Ttl) return hit.Cell;
                if (_cache.Count >= MaxCells) _cache.Clear();
                // Dò ở chính điểm đầu tiên hỏi tới ô (tâm ô có thể nằm trong tường); các điểm khác trong ô dùng chung kết quả.
                AcousticCell cell = Probe(map, x, y, z);
                _cache[key] = new Entry { Cell = cell, At = now };
                return cell;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
