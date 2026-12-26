using System;
using UnityEngine;

namespace TenTides.Weapons.Impacts
{
    /// <summary>
    /// Phát sự kiện va chạm đã tới giờ ra WeaponFxPool (decal, hạt, tia phụ) và tiếng (qua delegate, mặc định
    /// AudioEngine.PlayImpact do WeaponController gắn). Đếm từng loại để kiểm thử.
    /// </summary>
    public sealed class ImpactPlayer : IImpactSink
    {
        public const int BloodEstimateBody = 30;
        public const int BloodEstimateHead = 90;

        private readonly WeaponFxPool _fx;
        private readonly Action<Vector3, string> _sound;
        private readonly int[] _counts = new int[Enum.GetValues(typeof(ImpactKind)).Length];

        public ImpactPlayer(WeaponFxPool fx, Action<Vector3, string> sound)
        {
            _fx = fx;
            _sound = sound;
        }

        /// <summary>Số sự kiện loại k đã phát.</summary>
        public int CountOf(ImpactKind k) => _counts[(int)k];

        /// <summary>Lúc phát sự kiện gần nhất (giây) theo At (chẩn đoán).</summary>
        public double LastAt { get; private set; } = double.NaN;

        public void Play(in ImpactEvent e)
        {
            _counts[(int)e.Kind]++;
            LastAt = e.At;
            if (e.Kind == ImpactKind.Sound)
            {
                _sound?.Invoke(e.Point, e.SoundGroup);
                return;
            }
            if (_fx == null) return;
            switch (e.Kind)
            {
                case ImpactKind.Surface:
                    _fx.SpawnBulletDecal(e.Point, e.Normal, e.Size, e.Decal);
                    _fx.SpawnSurfaceImpact(e.Point, e.Normal, e.Surface);
                    break;
                case ImpactKind.Entry:
                    _fx.SpawnBulletDecal(e.Point, e.Normal, e.Size, e.Decal);
                    _fx.SpawnSurfaceImpact(e.Point, e.Normal, e.Surface);
                    break;
                case ImpactKind.Exit:
                    _fx.SpawnBulletDecal(e.Point, e.Normal, e.Size, e.Decal);
                    _fx.SpawnExitBurst(e.Point, e.Normal, e.Dir, e.Surface);
                    break;
                case ImpactKind.Blood:
                    _fx.SpawnBlood(e.Point, e.Dir, e.Head);
                    // Máu vẽ lúc đạn tới, trước tin hit của server: chưa biết sát thương/đồng đội nên lấy mức điển hình (BloodEstimate).
                    _fx.SpawnBloodFeel(e.Point, e.Dir, e.Head, e.Head ? BloodEstimateHead : BloodEstimateBody, friendly: false);
                    _fx.SpawnBloodGore(e.Point, e.Dir, e.Head, e.Head ? BloodEstimateHead : BloodEstimateBody); // W24 gore
                    break;
                case ImpactKind.Water:
                    _fx.SpawnSurfaceImpact(e.Point, Vector3.up, WeaponImpactSurface.Water);
                    break;
                case ImpactKind.Ricochet:
                    _fx.SpawnRicochetFx(e.Point, e.Normal, e.Length, e.Speed, (float)e.At);
                    break;
            }
        }
    }
}
