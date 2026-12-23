// Lịch tiếng thao tác súng: các pha thay đạn (tháo băng, lắp băng, kéo khoá...), kéo khoá nòng / bơm sau phát bắn.
// Cấu trúc theo playReload / playBolt / playPump của web (client/src/game/sound/guns.ts dòng 1018–1096, 1098–1108, 1130–1140;
// battle/Shooter.tsx dòng 1040–1042: bolt sau 0,45 s, bơm sau 0,22 s). Mốc thời gian băng đạn rời theo hoạt ảnh Unity
// (Weapons/WeaponViewModel.cs: băng ra 0,12–0,30, băng vào 0,62–0,76, tay về 0,76–0,90) thay cho mốc web (0,08 / 0,55 / 0,82)
// để tiếng khớp hình; các nhánh còn lại giữ mốc web. Thuần C#, không cấp phát (ghi vào mảng có sẵn).
using System;

namespace TenTides.Core.Audio
{
    /// <summary>Loại tiếng thao tác (bên Unity chọn mẫu theo loại).</summary>
    public enum GunFoleyKind
    {
        /// <summary>Nhả băng, rút băng ra.</summary>
        MagOut,
        /// <summary>Đẩy băng vào, khớp lẫy.</summary>
        MagIn,
        /// <summary>Kéo khoá nòng lên đạn (súng trường, tiểu liên, trung liên).</summary>
        Charge,
        /// <summary>Nhả khoá trượt súng lục.</summary>
        SlideRelease,
        /// <summary>Mở / đóng khoá nòng súng bắn tỉa (một nửa chu trình).</summary>
        BoltOpen,
        BoltClose,
        /// <summary>Cả chu trình khoá nòng sau phát bắn tỉa.</summary>
        BoltCycle,
        /// <summary>Kéo bơm sau phát bắn shotgun bơm.</summary>
        Pump,
        /// <summary>Nhét một viên đạn (ống tiếp đạn, nòng bẻ, hộp đạn súng tỉa).</summary>
        ShellInsert,
        /// <summary>Lẫy kim loại ngắn (lật súng, bẻ nòng, đóng nòng).</summary>
        Clack,
        /// <summary>Nắp hộp tiếp đạn trung liên mở / đóng.</summary>
        CoverOpen,
        CoverClose,
    }

    public struct GunFoleyEvent
    {
        /// <summary>Thời điểm (giây kể từ lúc bắt đầu).</summary>
        public double T;
        public GunFoleyKind Kind;
        /// <summary>Mức tương đối 0–1.</summary>
        public double Gain;
    }

    public static class GunSoundFoley
    {
        /// <summary>Kéo khoá nòng sau phát bắn tỉa (giây). TS: Shooter.tsx dòng 1040.</summary>
        public const double BoltAfterShot = 0.45;
        /// <summary>Kéo bơm sau phát shotgun bơm (giây). TS: Shooter.tsx dòng 1042.</summary>
        public const double PumpAfterShot = 0.22;
        /// <summary>Đủ chỗ cho lần nạp dài nhất (8 viên shotgun + mở đầu).</summary>
        public const int MaxEvents = 16;

        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        private static void Put(GunFoleyEvent[] buf, ref int n, double t, GunFoleyKind k, double gain)
        {
            if (n >= buf.Length) return;
            buf[n].T = t;
            buf[n].Kind = k;
            buf[n].Gain = gain;
            n++;
        }

        /// <summary>
        /// Lịch tiếng một lần thay đạn dài `seconds` giây (TS: playReload). `shells` &gt; 0 với súng nạp từng viên (S1897: `reloadBase`
        /// là thời gian mở đầu, `shellTime` mỗi viên); `flip`: hộp đạn kép chỉ lật băng. Trả số sự kiện, theo thứ tự thời gian.
        /// </summary>
        public static int Reload(string cls, double seconds, int shells, bool flip, double reloadBase, double shellTime, GunFoleyEvent[] buf)
        {
            double s = Clamp(double.IsNaN(seconds) || double.IsInfinity(seconds) ? 2 : seconds, 0.5, 8);
            int n = 0;
            if (shells > 0 && shellTime > 0)
            {
                // TS dòng 1033–1043: lật súng, nhét từng viên mỗi nhịp.
                Put(buf, ref n, 0.05, GunFoleyKind.Clack, 0.4);
                for (int i = 0; i < shells; i++) Put(buf, ref n, reloadBase + i * shellTime + shellTime * 0.45, GunFoleyKind.ShellInsert, 0.5);
            }
            else if (flip)
            {
                // TS dòng 1044–1048.
                Put(buf, ref n, s * 0.1, GunFoleyKind.MagOut, 0.8);
                Put(buf, ref n, s * 0.45, GunFoleyKind.MagIn, 0.8);
                Put(buf, ref n, s * 0.78, GunFoleyKind.Charge, 0.8);
            }
            else if (cls == "shotgun")
            {
                // TS dòng 1049–1063: bẻ nòng, nạp hai viên, đóng nòng.
                Put(buf, ref n, 0.05, GunFoleyKind.Clack, 0.8);
                for (int i = 0; i < 2; i++) Put(buf, ref n, s * (0.35 + i * 0.22), GunFoleyKind.ShellInsert, 0.5);
                Put(buf, ref n, s * 0.88, GunFoleyKind.Clack, 1);
            }
            else if (cls == "sniper")
            {
                // TS dòng 1064–1076: mở khoá, ấn 4 viên, đóng khoá.
                Put(buf, ref n, 0.05, GunFoleyKind.BoltOpen, 0.8);
                for (int i = 0; i < 4; i++) Put(buf, ref n, s * (0.3 + i * 0.4 / 4), GunFoleyKind.ShellInsert, 0.4);
                Put(buf, ref n, s * 0.82, GunFoleyKind.BoltClose, 0.8);
            }
            else if (cls == "launcher")
            {
                // Không có trong web: tháo nắp ống, nhét quả đạn, khoá.
                Put(buf, ref n, s * 0.15, GunFoleyKind.Clack, 0.6);
                Put(buf, ref n, s * 0.66, GunFoleyKind.MagIn, 0.9);
                Put(buf, ref n, s * 0.86, GunFoleyKind.Clack, 0.8);
            }
            else
            {
                // TS dòng 1077–1091, mốc theo hoạt ảnh băng đạn của WeaponViewModel.
                if (cls == "lmg") Put(buf, ref n, s * 0.06, GunFoleyKind.CoverOpen, 0.6);
                Put(buf, ref n, s * 0.12, GunFoleyKind.MagOut, 0.8);
                Put(buf, ref n, s * 0.70, GunFoleyKind.MagIn, 0.8);
                if (cls == "lmg") Put(buf, ref n, s * 0.80, GunFoleyKind.CoverClose, 1);
                else if (cls == "pistol") Put(buf, ref n, s * 0.86, GunFoleyKind.SlideRelease, 0.9);
                else Put(buf, ref n, s * 0.84, GunFoleyKind.Charge, 0.8);
            }
            return n;
        }

        /// <summary>
        /// Thao tác sau mỗi phát bắn: bolt (súng bắn tỉa) hoặc bơm (shotgun bơm). Trả false nếu khẩu không cần.
        /// Từ 2026-12-23 người chơi (và người khác) dùng 4 nhịp <see cref="TenTides.Core.Fire.BoltCycle.Beats"/> thay cho một tiếng bolt ở đây
        /// cho súng bắn tỉa lên đạn tay; hàm này còn cho bơm shotgun và đường cũ.
        /// TS: Shooter.tsx dòng 1040–1042 (người khác bắn tỉa: Effects.tsx dòng 881).
        /// </summary>
        public static bool AfterShot(string cls, bool pump, out GunFoleyEvent ev)
        {
            ev = default;
            if (pump)
            {
                ev.T = PumpAfterShot;
                ev.Kind = GunFoleyKind.Pump;
                ev.Gain = 0.8;
                return true;
            }
            if (cls == "sniper")
            {
                ev.T = BoltAfterShot;
                ev.Kind = GunFoleyKind.BoltCycle;
                ev.Gain = 0.8;
                return true;
            }
            return false;
        }
    }
}
