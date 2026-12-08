// Băng đạn, đạn dự trữ, thời gian thay đạn. Port quy tắc thuần từ apps/server/src/battle/kit.ts (reloadTime, reloadStep,
// magSize, addAmmo). Trạng thái hộp đạn kép (lật băng) là một cờ truyền vào / trả về, thay cho WeakMap của bản TS.
namespace TenTides.Core.Weapons
{
    public sealed class ReloadStepResult
    {
        /// <summary>Số đạn trong băng sau chặng.</summary>
        public int Mag;
        /// <summary>Đạn dự trữ còn lại (cùng loại đạn của súng).</summary>
        public int Reserve;
        /// <summary>Giây cho chặng kế tiếp (súng nạp từng viên còn thiếu); 0 là đã thay xong.</summary>
        public double Delay;
        /// <summary>Trạng thái lật băng sau chặng (đổi khi thay xong với hộp đạn kép).</summary>
        public bool DualFlipped;
    }

    public static class Reload
    {
        /// <summary>Sức chứa băng thật của khẩu đã lắp phụ kiện (kit.magSize).</summary>
        public static int MagSize(WeaponDef def, string atts, WeaponCatalog c) => Fitting.WithAttachments(def, atts, c).Mag;

        /// <summary>
        /// Thời gian thay đạn thật (kit.reloadTime). Súng nạp từng viên: đưa súng lên + một viên. Hộp đạn kép đã lật băng
        /// (`dualFlipped`) thì nhanh gấp đôi.
        /// </summary>
        public static double ReloadTime(WeaponDef def, string atts, WeaponCatalog c, bool dualFlipped)
        {
            if (def.Shell > 0) return def.Reload + def.Shell;
            var eff = Fitting.WithAttachments(def, atts, c);
            return eff.DualMag && dualFlipped ? eff.Reload * WeaponRules.DualMagReload : eff.Reload;
        }

        /// <summary>
        /// Một chặng thay đạn (kit.reloadStep): nhét đạn dự trữ vào băng (súng nạp từng viên thì một viên). Nếu còn thiếu đạn
        /// và còn đạn dự trữ thì trả về thời gian chặng kế; không thì thay xong và đổi trạng thái lật băng.
        /// </summary>
        public static ReloadStepResult ReloadStep(WeaponDef def, string atts, WeaponCatalog c, int mag, int reserve, bool dualFlipped)
        {
            var eff = Fitting.WithAttachments(def, atts, c);
            int cap = eff.Mag;
            int need = cap - mag;
            int take = System.Math.Max(0, System.Math.Min(System.Math.Min(def.Shell > 0 ? 1 : need, need), reserve));
            reserve -= take;
            mag += take;
            if (def.Shell > 0 && take > 0 && mag < cap && reserve > 0)
                return new ReloadStepResult { Mag = mag, Reserve = reserve, Delay = def.Shell, DualFlipped = dualFlipped };
            // Thay xong: hộp đạn kép đổi lượt (lần sau lật băng nhanh, lần sau nữa thay thường).
            bool flipped = eff.DualMag ? !dualFlipped : dualFlipped;
            return new ReloadStepResult { Mag = mag, Reserve = reserve, Delay = 0, DualFlipped = flipped };
        }

        /// <summary>Cộng đạn dự trữ, tối đa 999 viên mỗi loại (kit.addAmmo).</summary>
        public static int AddAmmo(int current, int n) => System.Math.Min(999, current + n);
    }
}
