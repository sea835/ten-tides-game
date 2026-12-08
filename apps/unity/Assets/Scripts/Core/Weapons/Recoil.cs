// Giật súng theo loạt bắn. Port từ apps/client/src/game/battle/Shooter.tsx (recoilFor, weaponSeed, RECOIL_SCALE).
// Hai số ngẫu nhiên của bản TS (Math.random) được truyền vào `rand` theo đúng thứ tự gọi: lần 1 cho giật dọc, lần 2 cho giật ngang.
using System;

namespace TenTides.Core.Weapons
{
    /// <summary>Tư thế lúc bắn (những cờ recoilFor cần).</summary>
    public sealed class RecoilStance
    {
        public bool Aiming;
        public bool Crouching;
        public bool Prone;
        public bool Moving;
        public bool Airborne;
    }

    public sealed class RecoilKick
    {
        /// <summary>Giật dọc (radian, nhấc nòng lên).</summary>
        public double Up;
        /// <summary>Giật ngang (radian, lượn sang bên).</summary>
        public double Side;
    }

    public static class Recoil
    {
        /// <summary>Giật chung nhân thêm (nặng tay hơn số liệu gốc của từng khẩu).</summary>
        public const double RecoilScale = 1.4;

        /// <summary>Số giả ngẫu nhiên cố định theo tên súng (FNV-1a, lấy trong [0, 1)): mỗi khẩu một kiểu lượn ngang riêng.</summary>
        public static double WeaponSeed(string id)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char ch in id) h = (h ^ ch) * 16777619;
                return (double)(h % 1000) / 1000;
            }
        }

        /// <summary>
        /// Giật của một phát trong loạt (radian). Liên thanh: phát đầu nhẹ, nặng dần tới phát thứ tám rồi chững lại; ngang lượn
        /// theo đường cố định của từng khẩu, cộng rung tay ngẫu nhiên. Ngắm, ngồi xổm, nằm sấp thì đỡ giật; chạy, nhảy thì giật mạnh hơn.
        /// `rand` trả về số trong [0, 1) (bản TS gọi Math.random đúng hai lần, giật dọc trước).
        /// </summary>
        public static RecoilKick RecoilFor(WeaponDef def, int shot, RecoilStance st, Func<double> rand)
        {
            // Nằm sấp giảm 65% giật, ngồi xổm giảm 20%, ngắm giảm 22%.
            double tame = (st.Aiming ? 0.78 : 1) * (st.Prone ? 0.35 : st.Crouching ? 0.8 : 1) * (st.Moving ? 1.15 : 1) * (st.Airborne ? 1.6 : 1);
            double seed = WeaponSeed(def.Id) * Math.PI * 2;
            // Liên thanh: phát đầu nhẹ, nặng dần tới phát thứ tám, sau đó chững lại.
            double ramp = def.Auto
                ? (shot == 0 ? 0.7 : shot < 8 ? 0.9 + shot * 0.05 : Math.Max(0.8, 1.25 - (shot - 8) * 0.04))
                : 1;
            double up = def.Recoil * RecoilScale * ramp * tame * (0.9 + rand() * 0.2);
            double grow = def.Auto ? Math.Min(1, shot / 4.0) : 0.4;
            double sway = Math.Sin(shot * 0.42 + seed) * 0.9 + Math.Sin(shot * 1.17 + seed * 1.7) * 0.35 + (seed > Math.PI ? 0.25 : -0.25) * Math.Min(1, shot / 10.0);
            double side = def.RecoilSide * RecoilScale * 1.1 * tame * (sway * grow * 1.6 + (rand() - 0.5) * 0.9);
            return new RecoilKick { Up = up, Side = side };
        }
    }
}
