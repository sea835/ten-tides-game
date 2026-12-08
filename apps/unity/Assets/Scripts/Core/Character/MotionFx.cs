// Port phần toán của motionFx.ts: dò mặt đất cho chân (groundProbe). Hai phần còn lại (kickDust, scrapeSparks) chỉ đẩy
// hạt vào Effects.tsx và dùng Math.random: không port, nằm ở lớp hiển thị Unity.
// Mapping: world.heightAt → HeightAt, physicsProbe.cast → RayCast (null nếu không có tia), `n` out → out V3.
using System;

namespace TenTides.Core.Character
{
    /// <summary>Độ cao địa hình tại (x, z).</summary>
    public delegate double HeightAt(double x, double z);

    /// <summary>Kết quả tia xuống: quãng đi t (m), pháp tuyến nx, ny, nz.</summary>
    public readonly struct RayHit
    {
        public readonly double T, Nx, Ny, Nz;
        public RayHit(double t, double nx, double ny, double nz) { T = t; Nx = nx; Ny = ny; Nz = nz; }
    }

    /// <summary>Bắn tia (ox, oy, oz) theo (dx, dy, dz) tối đa max m. Null nếu không trúng.</summary>
    public delegate RayHit? RayCast(double ox, double oy, double oz, double dx, double dy, double dz, double max);

    public static class MotionFx
    {
        /// <summary>
        /// Dò mặt đất ở (x, y, z): có tia thì bắn thẳng xuống từ trên đầu gối 0,55 m, không thì lấy độ cao địa hình và
        /// pháp tuyến bằng sai phân. Không thấy đất trong tầm thì NaN. Pháp tuyến ghi vào n.
        /// </summary>
        public static double GroundProbe(RayCast cast, HeightAt heightAt, double x, double y, double z, out V3 n)
        {
            n = new V3(0, 1, 0);
            if (cast != null)
            {
                RayHit? hit = cast(x, y + 0.55, z, 0, -1, 0, 1.15);
                if (!hit.HasValue) return double.NaN;
                n = new V3(hit.Value.Nx, hit.Value.Ny, hit.Value.Nz);
                return y + 0.55 - hit.Value.T;
            }
            double h = heightAt(x, z);
            if (Math.Abs(h - y) > 0.6) return double.NaN;
            const double e = 0.25;
            double gx = heightAt(x + e, z) - heightAt(x - e, z);
            double gz = heightAt(x, z + e) - heightAt(x, z - e);
            double l = JsMath.Hypot(gx, 2 * e, gz);
            n = new V3(-gx / l, (2 * e) / l, -gz / l);
            return h;
        }
    }
}
