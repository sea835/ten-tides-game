using System;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Weapons.Impacts
{
    /// <summary>
    /// Xếp hiệu ứng va chạm của một viên đạn vào ImpactQueue theo thời gian bay (B-GUN-1) và vẽ lỗ vào / lỗ ra khi đạn xuyên
    /// vách, tia lửa + tiếng khi nảy (B-GUN-2; TS: battle/Shooter.tsx dòng 915–921, 951–985). Hiệu ứng hình phát lúc đạn tới,
    /// tiếng trễ thêm quãng tới người nghe / 343 m/s. Không cấp phát mỗi phát (bộ đệm lỗ cố định).
    /// </summary>
    public sealed class ImpactPlanner
    {
        /// <summary>Lỗ ra to hơn lỗ vào (đạn lật, xé mặt sau vách).</summary>
        public const float ExitHoleScale = 1.25f;
        /// <summary>Lỗ vào khi xuyên nhỏ hơn găm thường (web: size 0.8).</summary>
        public const float EntryHoleScale = 0.85f;
        /// <summary>Viên nảy bay chậm lại còn chừng này phần sơ tốc (web: velocity × 0.4).</summary>
        public const float RicochetSpeedFactor = 0.4f;
        /// <summary>Tia phụ khi nảy dài tối đa (m).</summary>
        public const float RicochetTracerMax = 25f;

        private static readonly string[] MatNames = BuildMatNames();

        private readonly PenHole[] _holes = new PenHole[ImpactBallistics.MaxPens];

        public ImpactQueue Queue { get; }
        public IImpactSink Sink { get; set; }

        public ImpactPlanner(ImpactQueue queue, IImpactSink sink)
        {
            Queue = queue ?? new ImpactQueue();
            Sink = sink;
        }

        private static string[] BuildMatNames()
        {
            Array values = Enum.GetValues(typeof(BoxMat));
            var names = new string[values.Length];
            foreach (BoxMat m in values) names[(int)m] = m.ToString().ToLowerInvariant();
            return names;
        }

        /// <summary>Vết đạn theo vật liệu khối (cùng bảng DecalVariants.BulletKindForMat như vết găm thường).</summary>
        public static DecalKind DecalForMat(BoxMat mat) => DecalVariants.BulletKindForMat(MatNames[(int)mat]);

        public static WeaponImpactSurface SurfaceForMat(BoxMat mat) => WeaponFxPool.SurfaceForDecal(DecalForMat(mat));

        /// <summary>Xếp một sự kiện hình và (nếu có nhóm âm) tiếng của nó trễ thêm theo người nghe.</summary>
        public void Schedule(in ImpactEvent e, Vector3 listener, string soundGroup)
        {
            Queue.Enqueue(in e, Sink);
            if (string.IsNullOrEmpty(soundGroup)) return;
            var snd = new ImpactEvent
            {
                At = e.At + ImpactBallistics.SoundDelaySec(e.Point, listener),
                Kind = ImpactKind.Sound,
                Point = e.Point,
                SoundGroup = soundGroup,
            };
            Queue.Enqueue(in snd, Sink);
        }

        /// <summary>
        /// Lỗ vào + lỗ ra cho mọi vách đạn xuyên trước quãng sEnd (toạ độ web o, d như server). `shotSec` là lúc bắn.
        /// Trả số vách. `accept(hole)` (có thể null) để bên gọi loại lỗ trên khối đã vỡ (không còn collider).
        /// </summary>
        public int PlanPenetrations(
            BoxIndex index, V3 o, V3 d, double velocity, Boost? boost, double maxRange, double sEnd, Caliber cal,
            double shotSec, Vector3 listener, float decalSize, bool sound, Func<PenHole, bool> accept = null)
        {
            int n = ImpactBallistics.ScanPenetrations(index, o, d, velocity, maxRange, sEnd, cal, _holes);
            int planned = 0;
            for (int i = 0; i < n; i++)
            {
                PenHole h = _holes[i];
                if (accept != null && !accept(h)) continue;
                Vector3 pin = ImpactBallistics.ToUnity(h.In);
                Vector3 pout = ImpactBallistics.ToUnity(h.Out);
                Vector3 dir = (pout - pin).sqrMagnitude > 1e-8f ? (pout - pin).normalized : ImpactBallistics.ToUnity(d);
                DecalKind decal = DecalForMat(h.Mat);
                WeaponImpactSurface surf = WeaponFxPool.SurfaceForDecal(decal);
                var entry = new ImpactEvent
                {
                    At = shotSec + ImpactBallistics.ArrivalSec(velocity, h.SIn, boost),
                    Kind = ImpactKind.Entry,
                    Point = pin,
                    Normal = ImpactBallistics.ToUnity(h.NormalIn),
                    Dir = dir,
                    Size = decalSize * EntryHoleScale,
                    Decal = decal,
                    Surface = surf,
                };
                Schedule(in entry, listener, sound ? WeaponFxPool.AudioGroupForSurface(surf) : null);
                var exit = new ImpactEvent
                {
                    At = shotSec + ImpactBallistics.ArrivalSec(velocity, h.SOut, boost),
                    Kind = ImpactKind.Exit,
                    Point = pout,
                    Normal = ImpactBallistics.ToUnity(h.NormalOut),
                    Dir = dir,
                    Size = decalSize * ExitHoleScale,
                    Decal = decal,
                    Surface = surf,
                };
                Schedule(in exit, listener, null);
                planned++;
            }
            return planned;
        }

        /// <summary>Đạn găm bề mặt ở điểm cuối (quãng sEnd): lỗ + bụi lúc tới, tiếng trễ thêm.</summary>
        public void PlanSurface(double shotSec, double velocity, Boost? boost, double sEnd, Vector3 point, Vector3 normal, Vector3 dir,
            float decalSize, DecalKind decal, WeaponImpactSurface surface, Vector3 listener, bool sound)
        {
            var e = new ImpactEvent
            {
                At = shotSec + ImpactBallistics.ArrivalSec(velocity, sEnd, boost),
                Kind = surface == WeaponImpactSurface.Water ? ImpactKind.Water : ImpactKind.Surface,
                Point = point,
                Normal = normal,
                Dir = dir,
                Size = decalSize,
                Decal = decal,
                Surface = surface,
            };
            Schedule(in e, listener, sound ? WeaponFxPool.AudioGroupForSurface(surface) : null);
        }

        /// <summary>Trúng người ở điểm cuối: máu lúc đạn tới.</summary>
        public void PlanBlood(double shotSec, double velocity, Boost? boost, double sEnd, Vector3 point, Vector3 dir, bool head)
        {
            var e = new ImpactEvent
            {
                At = shotSec + ImpactBallistics.ArrivalSec(velocity, sEnd, boost),
                Kind = ImpactKind.Blood,
                Point = point,
                Dir = dir,
                Head = head,
            };
            Queue.Enqueue(in e, Sink);
        }

        /// <summary>
        /// Đạn dừng trên khối kim loại / bê tông và sượt đủ để nảy: tia lửa + tia phụ theo hướng nảy lúc tới, tiếng
        /// `ricochet` trễ thêm. Trả true nếu nảy.
        /// </summary>
        public bool PlanRicochet(BoxIndex index, V3 o, V3 d, double velocity, Boost? boost, double maxRange, double sEnd, V3 end,
            double shotSec, Vector3 listener, bool sound)
        {
            if (!ImpactBallistics.TryRicochet(index, o, d, velocity, maxRange, sEnd, end, out V3 rd, out double len)) return false;
            var e = new ImpactEvent
            {
                At = shotSec + ImpactBallistics.ArrivalSec(velocity, sEnd, boost),
                Kind = ImpactKind.Ricochet,
                Point = ImpactBallistics.ToUnity(end),
                Normal = ImpactBallistics.ToUnity(rd),
                Length = Mathf.Min(RicochetTracerMax, (float)len),
                Speed = (float)velocity * RicochetSpeedFactor,
            };
            Schedule(in e, listener, sound ? "ricochet" : null);
            return true;
        }
    }
}
