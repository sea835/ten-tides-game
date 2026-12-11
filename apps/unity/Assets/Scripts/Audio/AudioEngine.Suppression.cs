// Giảm âm thế giới một thoáng khi đạn sượt sát tai (B-GUN-7), khớp bản web:
//  - Kích hoạt chỉ khi đạn ở vùng sượt (FlybyZone.Snap, cách đầu dưới < 1 m, Acoustics.SnapRange) và người chơi còn sống.
//    Hook: WeaponController.Audio.cs (TryPlayRemoteFlyby). TS: apps/client/src/game/battle/Effects.tsx dòng 929–937.
//  - Mỗi lần sượt là một lần duck: độ sâu 0,45 · 0,8 = 0,36, dài 0,7 s, trễ 0,04 s, attack 0,03 s, bắt đầu sau tiếng nứt
//    (nếu crackDelay > 0,03 s, không thì ngay). TS: apps/client/src/game/sound/guns.ts dòng 1727–1729.
//  - Nhiều duck cùng lúc lấy MAX độ sâu, không cộng (Acoustics.DuckAt, TS: acoustics.ts dòng 208–215).
//    Gain đích = 1 − depth·0,985, làm mượt một cực với hằng thời gian 0,03 s khi còn duck, 0,2 s khi hết.
//    TS: apps/client/src/game/sound/engine.ts dòng 198–230.
//  - Bus chịu giảm: Sfx, Weapons, Ambience (kể cả tiếng của chính người chơi, như web). Không giảm UI, Music, Voice (bộ đàm).
//    TS: engine.ts dòng 99–110.
//  - Áp lên tiếng đang phát, không chỉ tiếng mới:
//      · voice định vị: SuppressionFactor nhân vào TargetGain (UpdateVoiceSpatial), rồi lerp như cũ;
//      · voice không định vị: SuppressionTick đặt src.volume = TargetGain · gain mỗi khi gain đổi.
//      · loop (SampleLoop): âm lượng thực = gain hiện tại · SuppressionGain nếu bus chịu giảm (SampleLoop.SuppressionFactorFor);
//        fade-out khi Stop và điều kiện dừng sớm vẫn tính trên gain chưa nhân duck.
// Hook trong AudioEngine.cs: SuppressionTick(now, dt) trong Tick; SuppressionMark(slot, bus) sau gán mixer group trong
// PlayClipInternal; SuppressionFactor(v) trong UpdateVoiceSpatial.
using System;
using System.Collections.Generic;
using TenTides.Core.Audio;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Bộ duck cho giảm âm thế giới (B-GUN-7). Thuần C#, không cấp phát khi chạy: 8 khe <see cref="Duck"/> tạo sẵn,
    /// khi đầy thì thay khe có Start cũ nhất.
    /// </summary>
    public sealed class SuppressionDuck
    {
        /// <summary>Số khe duck tối đa.</summary>
        public const int Slots = 8;
        /// <summary>Độ sâu một lần sượt: 0,45 · 0,8 = 0,36. TS: guns.ts dòng 1727; s = 0,8 từ Effects.tsx dòng 935.</summary>
        public const double SnapDepth = 0.36;
        /// <summary>Thời lượng một lần duck (giây). TS: guns.ts dòng 1727.</summary>
        public const double SnapSeconds = 0.7;
        /// <summary>Trễ từ lúc tiếng nứt tới khi duck bắt đầu (giây). TS: guns.ts dòng 1728.</summary>
        public const double SnapDelay = 0.04;
        /// <summary>Thời gian giảm xuống (giây). TS: guns.ts dòng 1729.</summary>
        public const double SnapAttack = 0.03;
        /// <summary>Tiếng nứt có trễ không quá mức này thì coi như ngay. TS: Effects.tsx dòng 929–937.</summary>
        public const double ImmediateCrack = 0.03;
        /// <summary>Hệ số trong gain đích 1 − depth·0,985. TS: engine.ts dòng 198–230.</summary>
        public const double DepthScale = 0.985;
        /// <summary>Hằng thời gian làm mượt khi còn duck (giây). TS: engine.ts dòng 198–230.</summary>
        public const double TauActive = 0.03;
        /// <summary>Hằng thời gian làm mượt khi hết duck (giây). TS: engine.ts dòng 198–230.</summary>
        public const double TauRelease = 0.2;

        private readonly Duck[] _ducks = new Duck[Slots];
        private int _used;

        /// <summary>Hệ số âm lượng thế giới 0–1 (1 khi không giảm).</summary>
        public float Gain { get; private set; } = 1f;

        /// <summary>Độ giảm lớn nhất hiện tại (0–1) do <see cref="Acoustics.DuckAt"/>, lấy MAX giữa các duck.</summary>
        public double Depth { get; private set; }

        /// <summary>Số khe đã dùng (tối đa <see cref="Slots"/>).</summary>
        public int UsedSlots => _used;

        /// <summary>Tạo bộ duck với các khe rỗng.</summary>
        public SuppressionDuck()
        {
            for (int i = 0; i < Slots; i++)
            {
                _ducks[i] = new Duck();
            }
        }

        /// <summary>
        /// Ghi nhận một đạn sượt tại thời điểm <paramref name="now"/> (giây). Không làm gì nếu đạn cách 1 m trở lên.
        /// <paramref name="crackDelaySec"/> là độ trễ tiếng nứt; duck bắt đầu sau trễ đó (nếu trên 0,03 s) rồi thêm 0,04 s.
        /// </summary>
        /// <returns>True nếu đã đăng ký một duck.</returns>
        public bool Push(double now, float missMeters, double crackDelaySec)
        {
            if (!(missMeters >= 0f && missMeters < Acoustics.SnapRange))
            {
                return false;
            }

            double crack = crackDelaySec > ImmediateCrack ? crackDelaySec : 0.0;
            Duck d = NextSlot();
            d.Start = now + crack + SnapDelay;
            d.Seconds = SnapSeconds;
            d.Depth = SnapDepth;
            d.Attack = SnapAttack;
            return true;
        }

        /// <summary>
        /// Tính độ sâu tại <paramref name="now"/> (MAX của các duck) rồi làm mượt gain về 1 − depth·0,985.
        /// Trả về gain mới. Khi <paramref name="dt"/> ≤ 0 gain giữ nguyên.
        /// </summary>
        public float Step(double now, double dt)
        {
            double depth = 0.0;
            bool live = false;
            for (int i = 0; i < _used; i++)
            {
                Duck d = _ducks[i];
                double x = Acoustics.DuckAt(d, now);
                if (x > depth)
                {
                    depth = x;
                }

                if (now < d.Start + d.Seconds)
                {
                    live = true;
                }
            }

            Depth = depth;
            double target = 1.0 - depth * DepthScale;
            if (dt > 0.0)
            {
                double tau = live ? TauActive : TauRelease;
                double k = 1.0 - Math.Exp(-dt / tau);
                double next = Gain + (target - Gain) * k;
                // Sát đích thì đặt đúng đích để "không duck" cho ra đúng 1.
                Gain = Math.Abs(target - next) < 1e-6 ? (float)target : (float)next;
            }

            return Gain;
        }

        /// <summary>Voice nào chịu giảm theo bus: Sfx, Weapons, Ambience. UI, Music, Voice (bộ đàm) thì không.</summary>
        public static bool IsDuckedBus(Bus bus)
        {
            return bus == Bus.Sfx || bus == Bus.Weapons || bus == Bus.Ambience;
        }

        private Duck NextSlot()
        {
            if (_used < Slots)
            {
                return _ducks[_used++];
            }

            int oldest = 0;
            for (int i = 1; i < Slots; i++)
            {
                if (_ducks[i].Start < _ducks[oldest].Start)
                {
                    oldest = i;
                }
            }

            return _ducks[oldest];
        }
    }

    public sealed partial class AudioEngine
    {
        private readonly SuppressionDuck _suppression = new SuppressionDuck();
        private readonly HashSet<PooledVoice> _duckedVoices = new HashSet<PooledVoice>();
        private float _suppressGain = 1f;
        private float _suppressApplied = 1f;

        /// <summary>Hệ số âm lượng thế giới hiện tại do áp chế (1 khi không giảm).</summary>
        public float SuppressionGain => _suppressGain;

        /// <summary>
        /// Đạn vừa sượt gần người chơi (chỉ gọi khi đạn ở vùng sượt và người chơi còn sống). Gọi ngay sau PlayBulletFlyby
        /// (WeaponController.Audio.cs). Tiếng thế giới giảm tối đa 0,36 (−3 dB) rồi hồi trong khoảng 0,7 s.
        /// </summary>
        public void NotifySuppressed(float missMeters, float crackDelaySec)
        {
            _suppression.Push(Clock(), missMeters, crackDelaySec);
        }

        /// <summary>
        /// Bước áp chế mỗi khung (gọi từ Tick): cập nhật hệ số, rồi đặt lại âm lượng các voice không định vị
        /// đang chịu giảm khi hệ số đổi.
        /// </summary>
        private void SuppressionTick(double now, float dt)
        {
            _suppressGain = _suppression.Step(now, dt);
            if (_suppressGain == _suppressApplied)
            {
                return;
            }

            _suppressApplied = _suppressGain;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (v.Active && !v.IsPositional && v.Source != null && _duckedVoices.Contains(v))
                {
                    v.Source.volume = v.TargetGain * _suppressGain;
                }
            }
        }

        /// <summary>
        /// Hook trong PlayClipInternal, sau khi gán mixer group: ghi nhớ voice có chịu giảm theo bus (ghi đè lần admit trước
        /// của cùng khe), và đặt âm lượng ban đầu cho voice không định vị.
        /// </summary>
        private void SuppressionMark(PooledVoice v, Bus bus)
        {
            if (!SuppressionDuck.IsDuckedBus(bus))
            {
                _duckedVoices.Remove(v);
                return;
            }

            _duckedVoices.Add(v);
            if (!v.IsPositional && v.Source != null)
            {
                v.Source.volume = v.TargetGain * _suppressGain;
            }
        }

        /// <summary>Hệ số giảm cho voice định vị (1 nếu voice không chịu giảm); hook trong UpdateVoiceSpatial.</summary>
        private float SuppressionFactor(PooledVoice v)
        {
            return _suppressGain < 1f && _duckedVoices.Contains(v) ? _suppressGain : 1f;
        }
    }
}
