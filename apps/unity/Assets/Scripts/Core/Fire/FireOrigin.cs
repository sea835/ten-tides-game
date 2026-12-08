// Gốc phát bắn của máy mình (Shooter.tsx fire(), dòng 843–862): đầu nòng ở góc nhất hay góc ba, và việc kéo đầu nòng về
// trước vật cản đứng sát tường. Vật lý (tia chắn) để bên gọi cung cấp qua `cast`.
using System;
using TenTides.Core;

namespace TenTides.Core.Fire
{
    public static class FireOrigin
    {
        /// <summary>Đầu nòng góc nhất: trước mặt camera một đoạn, lệch phải, hơi thấp (dòng 844).</summary>
        public static V3 FirstPersonMuzzle(V3 cam, V3 fwd, V3 right)
        {
            double x = cam.X + fwd.X * 0.4 + right.X * 0.08;
            double y = cam.Y + fwd.Y * 0.4 + right.Y * 0.08 - 0.07;
            double z = cam.Z + fwd.Z * 0.4 + right.Z * 0.08;
            return new V3(x, y, z);
        }

        /// <summary>
        /// Đầu nòng góc ba (dòng 845): từ chân nhân vật, lên tới tay, lệch phải theo tư thế và nghiêng người (LEAN.side × 0,7).
        /// `lean` từ −1 tới 1.
        /// </summary>
        public static V3 ThirdPersonMuzzle(V3 pos, V3 fwd, V3 right, bool prone, bool crouching, double lean)
        {
            double h = prone ? 0.36 : crouching ? 1.05 : 1.42;
            double leanChest = lean * HitBody.LeanSide * 0.7;
            double rs = (prone ? 0.12 : 0.28) + leanChest;
            double fs = prone ? 1.35 : 0.75;
            double x = pos.X + right.X * rs + fwd.X * fs;
            double y = pos.Y + h + right.Y * rs + fwd.Y * fs;
            double z = pos.Z + right.Z * rs + fwd.Z * fs;
            return new V3(x, y, z);
        }

        /// <summary>Vector phải của hướng nhìn: (−fwd.z, 0, fwd.x) chuẩn hoá (Shooter.tsx dòng 638).</summary>
        public static V3 RightOf(V3 fwd) => FireRules.Norm(new V3(-fwd.Z, 0, fwd.X));

        /// <summary>Gốc tia kiểu góc ba trước khi nâng tay: chân nhân vật + hướng nhìn × 0,6 khi nằm sấp, cộng lệch phải (dòng 854).</summary>
        public static V3 ThirdPersonFrom(V3 pos, V3 fwd, V3 right, bool prone, bool crouching, double lean)
        {
            double h = prone ? 0.36 : crouching ? 1.05 : 1.42;
            double leanChest = lean * HitBody.LeanSide * 0.7;
            double fs = prone ? 0.6 : 0;
            return new V3(pos.X + fwd.X * fs + right.X * leanChest, pos.Y + h + fwd.Y * fs + right.Y * leanChest, pos.Z + fwd.Z * fs + right.Z * leanChest);
        }

        /// <summary>
        /// Điểm muốn bắn (dòng 825–839): tia từ camera qua tâm ngắm, bỏ qua đoạn trước mặt nhân vật (góc ba) hoặc 0,3 m
        /// (góc nhất); dừng ở vật cản đầu tiên hoặc người địch gần nhất. Trả về điểm và gốc đoạn dò (o).
        /// </summary>
        public static V3 AimPoint(V3 camPos, V3 fwd, V3 localPos, bool firstPerson, double maxRange, IShotWorld world, System.Collections.Generic.IReadOnlyList<ShotTarget> enemies)
        {
            double skip = firstPerson
                ? 0.3
                : Math.Max(0, (localPos.X - camPos.X) * fwd.X + (localPos.Y + 1.5 - camPos.Y) * fwd.Y + (localPos.Z - camPos.Z) * fwd.Z) + 0.6;
            V3 o = new V3(camPos.X + fwd.X * skip, camPos.Y + fwd.Y * skip, camPos.Z + fwd.Z * skip);
            double aimT = maxRange;
            ShotCast? hitCam = world.Cast(o, fwd, maxRange);
            if (hitCam.HasValue) aimT = hitCam.Value.T;
            foreach (ShotTarget e in enemies)
            {
                PersonRayHit? h = HitBody.RayBody(o, fwd, e.Pose);
                if (h.HasValue && h.Value.T < aimT) aimT = h.Value.T;
            }
            return new V3(o.X + fwd.X * aimT, o.Y + fwd.Y * aimT, o.Z + fwd.Z * aimT);
        }

        /// <summary>
        /// Đầu nòng khẩu trên tay nhân vật (dòng 847–851): chỉ dùng khi nó cách nhân vật dưới 3 m. `held` null nếu không có.
        /// </summary>
        public static V3 HeldMuzzleOrFallback(V3 fallback, V3? held, V3 pos)
        {
            if (!held.HasValue) return fallback;
            V3 h = held.Value;
            double dx = h.X - pos.X, dy = h.Y - pos.Y, dz = h.Z - pos.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz) < 3 ? h : fallback;
        }

        /// <summary>
        /// Đầu nòng thò qua tường (dòng 853–862): tia từ gốc tới đầu nòng, nếu có vật chắn thì đặt đầu nòng ngay mặt tường
        /// phía mình (trừ 6 cm). `cast(from, dir, len)` trả quãng tới vật chắn đầu tiên hoặc null.
        /// </summary>
        public static V3 ClipToWall(V3 muzzle, V3 from, Func<V3, V3, double, double?> cast)
        {
            V3 to = muzzle - from;
            double len = Math.Sqrt(to.X * to.X + to.Y * to.Y + to.Z * to.Z);
            if (!(len > 1e-3)) return muzzle;
            double inv = 1 / len;
            to = new V3(to.X * inv, to.Y * inv, to.Z * inv);
            double? block = cast(from, to, len);
            if (!block.HasValue) return muzzle;
            double k = Math.Max(0, block.Value - 0.06);
            return new V3(from.X + to.X * k, from.Y + to.Y * k, from.Z + to.Z * k);
        }
    }
}
