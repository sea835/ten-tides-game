using System;
using TenTides.Audio;
using TenTides.Audio.Footsteps;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;
using TenTides.Map;
using TenTides.Settings;
using TenTides.Weapons.Impacts;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Va chạm đạn theo thời gian bay (B-GUN-1) và xuyên / nảy (B-GUN-2) cho súng mình (SpawnShotEffects) và người khác
    /// (HandleRemoteShot): mỗi điểm cuối, lỗ vào / ra, tia lửa nảy xếp vào ImpactQueue với thời điểm tới theo
    /// BulletPhysics (có lực cản), tiếng trễ thêm quãng / 343 m/s; LateUpdate phát khi tới giờ (StepImpacts).
    /// Vách xuyên dò lại bằng chỉ mục khối như server (Boxes.BulletThrough), nên lỗ ra chỉ hiện khi server cho xuyên.
    /// </summary>
    public sealed partial class WeaponController
    {
        /// <summary>Đạn của người khác không rõ súng: sơ tốc mặc định (như HandleRemoteShot).</summary>
        private const double UnknownVelocity = 900;

        private ImpactQueue _impactQueue;
        private ImpactPlayer _impactPlayer;
        private ImpactPlanner _impactPlanner;
        private Func<PenHole, bool> _acceptHole;

        /// <summary>Hàng đợi va chạm (kiểm thử / chẩn đoán).</summary>
        public ImpactQueue Impacts
        {
            get
            {
                EnsureImpacts();
                return _impactQueue;
            }
        }

        public ImpactPlayer ImpactFx
        {
            get
            {
                EnsureImpacts();
                return _impactPlayer;
            }
        }

        /// <summary>Đổi lớp vân địa hình tại điểm đạn trúng sang loại decal tương ứng.</summary>
        public static DecalKind TerrainDecalFor(LoadedMap map, Vector3 hitPoint)
        {
            if (map == null || map.Meta == null) return DecalKind.BulletDirt;
            FootstepSurface s = FootstepSurfaceProbe.Shared.SampleTerrain(map, hitPoint);
            switch (s)
            {
                case FootstepSurface.Sand: return DecalKind.BulletSand;
                case FootstepSurface.Mud: return DecalKind.BulletMud;
                case FootstepSurface.Concrete: return DecalKind.BulletConcrete;
                default: return DecalKind.BulletDirt;
            }
        }

        private WeaponImpactSurface ImpactSurfaceFor(Collider col, DecalKind decalKind)
        {
            LoadedMap map = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            BoxPlacement[] boxes = map?.Placements?.boxes;
            if (boxes != null && map.TryGetBoxIndex(col, out int i) && i >= 0 && i < boxes.Length
                && string.Equals(boxes[i].mat, "sandbag", StringComparison.OrdinalIgnoreCase))
            {
                return WeaponImpactSurface.Dirt;
            }
            return WeaponFxPool.SurfaceForDecal(decalKind);
        }

        private void EnsureImpacts()
        {
            if (_impactQueue != null) return;
            _impactQueue = new ImpactQueue();
            _impactPlayer = new ImpactPlayer(fxPool, PlayImpactSound);
            _impactPlanner = new ImpactPlanner(_impactQueue, _impactPlayer);
            _acceptHole = HoleHasCollider;
        }

        private static void PlayImpactSound(Vector3 p, string group)
        {
            if (Application.isPlaying) AudioEngine.Instance?.PlayImpact(p, group);
        }

        /// <summary>Gọi mỗi khung (LateUpdate): phát mọi va chạm đã tới giờ.</summary>
        private void StepImpacts(double nowSec)
        {
            EnsureImpacts();
            _impactQueue.Drain(nowSec, _impactPlayer);
        }

        private Vector3 ImpactListener() =>
            AudioEngine.Instance != null
                ? AudioEngine.Instance.ListenerPosition
                : (mainCamera != null ? mainCamera.transform.position : Vector3.zero);

        /// <summary>Đường đạn từ gốc tới điểm cuối (toạ độ Unity) dựng lại theo luật server: hướng, quãng, cỡ đạn.</summary>
        private static void ShotGeometry(WeaponDef def, Vector3 originUnity, Vector3 endUnity,
            out V3 o, out V3 d, out double s, out double velocity, out Boost? boost, out double maxRange, out Caliber cal)
        {
            velocity = def != null && def.Velocity > 0 ? def.Velocity : UnknownVelocity;
            boost = def?.Boost;
            maxRange = def != null ? WeaponRules.MaxRangeOf(def) : 600;
            cal = def != null ? Ballistics.CaliberOf(def.Ammo, def.Pellets) : Caliber.Rifle;
            o = ImpactBallistics.ToWeb(originUnity);
            ImpactBallistics.SolveRay(o, ImpactBallistics.ToWeb(endUnity), velocity, boost, out d, out s);
        }

        /// <summary>Lỗ trên khối đã vỡ (không còn collider) thì bỏ: dò ngắn quanh lỗ vào.</summary>
        private bool HoleHasCollider(PenHole h)
        {
            Vector3 p = ImpactBallistics.ToUnity(h.In);
            Vector3 q = ImpactBallistics.ToUnity(h.Out);
            Vector3 dir = q - p;
            if (dir.sqrMagnitude < 1e-8f) return false;
            dir.Normalize();
            return Physics.Raycast(p - dir * 0.3f, dir, 0.6f, _shotWorld.WorldMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Đạn của mình trúng người: lỗ xuyên trên đường (nếu có) rồi máu lúc đạn tới.</summary>
        private void QueueBloodImpact(float nowSec, WeaponDef def, Vector3 originUnity, Vector3 endUnity, Vector3 dir, bool head)
        {
            if (fxPool == null) return;
            EnsureImpacts();
            ShotGeometry(def, originUnity, endUnity, out V3 o, out V3 d, out double s, out double v, out Boost? boost, out double maxRange, out Caliber cal);
            Vector3 listener = ImpactListener();
            float size = def != null && def.Class == "sniper" ? 0.16f : 0.12f;
            _impactPlanner.PlanPenetrations(_shotWorld.Boxes, o, d, v, boost, maxRange, s, cal, nowSec, listener, size, sound: true, _acceptHole);
            GoreDirector.WorldMask = _shotWorld.WorldMask; // W24 gore: vệt máu raycast cùng mặt nạ với đạn
            _impactPlanner.PlanBlood(nowSec, v, boost, s, endUnity, dir, head);
        }

        /// <summary>
        /// Đạn (mình hoặc người khác) dừng ở endUnity không phải người: lỗ xuyên trên đường, rồi nước / bề mặt ở điểm cuối,
        /// nảy nếu sượt kim loại / bê tông (tiếng nảy chỉ cho 2 viên đầu như web).
        /// </summary>
        private void QueueSurfaceImpact(float nowSec, WeaponDef def, int rayIndex, Vector3 originUnity, Vector3 endUnity, float decalSize)
        {
            if (fxPool == null) return;
            EnsureImpacts();
            ShotGeometry(def, originUnity, endUnity, out V3 o, out V3 d, out double s, out double v, out Boost? boost, out double maxRange, out Caliber cal);
            Vector3 listener = ImpactListener();
            BoxIndex index = _shotWorld.Boxes;
            _impactPlanner.PlanPenetrations(index, o, d, v, boost, maxRange, s, cal, nowSec, listener, decalSize, sound: true, _acceptHole);

            Vector3 segDir = (endUnity - originUnity).normalized;
            if (TryGetWaterHit(originUnity, endUnity, out Vector3 waterPoint))
            {
                float full = Vector3.Distance(originUnity, endUnity);
                double sWater = full > 1e-4f ? s * (Vector3.Distance(originUnity, waterPoint) / full) : s;
                _impactPlanner.PlanSurface(nowSec, v, boost, sWater, waterPoint, Vector3.up, segDir, WaterImpact.BulletColumn(def?.Class), DecalKind.BulletDirt,
                    WeaponImpactSurface.Water, listener, sound: true);
                return;
            }

            if (segDir.sqrMagnitude > 1e-6f &&
                Physics.Raycast(endUnity - segDir * 0.25f, segDir, out RaycastHit surfHit, 0.55f, _shotWorld.WorldMask, QueryTriggerInteraction.Ignore))
            {
                DecalKind decalKind = BulletDecalFor(surfHit.collider, surfHit.point);
                WeaponImpactSurface surf = ImpactSurfaceFor(surfHit.collider, decalKind);
                _impactPlanner.PlanSurface(nowSec, v, boost, s, surfHit.point, surfHit.normal, segDir, decalSize, decalKind, surf, listener, sound: true);
                _impactPlanner.PlanRicochet(index, o, d, v, boost, maxRange, s, ImpactBallistics.ToWeb(endUnity), nowSec, listener, sound: rayIndex < 2);
            }
        }
    }
}
