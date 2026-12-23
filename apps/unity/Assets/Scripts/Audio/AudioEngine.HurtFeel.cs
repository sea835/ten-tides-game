using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Giật mình khi bị trúng đạn (W23 hitfx): bắn trúng đầu → "ping" kim loại sát tai + ù tai (1–2 s) với thế giới bị bóp rồi hồi dần
    /// (snapshot Stunned, thoát 0,8 s); trúng thân nặng → bóp ngắn 0,5 s. Cường độ theo sát thương, có giới hạn tần suất
    /// (<see cref="HurtShockGate"/>) để không lạm dụng. Hook ở <c>PlayHurt</c> (AudioEngine.cs).
    /// </summary>
    public sealed partial class AudioEngine
    {
        private readonly HurtShockGate _hurtGate = new HurtShockGate();

        private double _nextHeartbeat;
        private bool _hurtBusBound;

        // CameraDirector báo mình bị trúng (có sát thương). Engine đã huỷ thì tự gỡ.
        private void OnHurtBus(float amount, bool armor, bool? head)
        {
            if (!this)
            {
                HurtBus.Hurt -= OnHurtBus;
                return;
            }

            DuckMusic(TenTides.Core.Audio.MusicPlan.HurtDuckSeconds(amount)); // A10: hạ nhạc khi trúng đạn nặng (AudioEngine.Music.cs)
            PlayHurtFeel(amount, armor, head);
        }

        /// <summary>Số nhịp tim đã phát (cho test/chẩn đoán).</summary>
        public int HeartbeatCount { get; private set; }

        /// <summary>
        /// Máu thấp (&lt; <see cref="HurtFeel.LowHp"/>, còn sống): "thịch-thịch" theo <see cref="HurtFeel.HeartbeatPeriod"/>, nhanh dần khi máu càng thấp.
        /// Đọc máu từ <see cref="TenTides.Settings.FeelBus"/> (CameraDirector/HUD ghi). Bus UI nên không bị bóp khi ù tai.
        /// </summary>
        private void HurtFeelTick(double now)
        {
            if (!_hurtBusBound && Application.isPlaying)
            {
                _hurtBusBound = true;
                HurtBus.Hurt += OnHurtBus;
            }

            float hp = TenTides.Settings.FeelBus.Hp;
            if (!Application.isPlaying || muted || !TenTides.Settings.FeelBus.Alive || !TenTides.Settings.FeelBus.PlayerFresh(Time.unscaledTime) || hp <= 0f || hp >= HurtFeel.LowHp)
            {
                _nextHeartbeat = 0.0;
                return;
            }

            if (now < _nextHeartbeat) return;
            _nextHeartbeat = now + HurtFeel.HeartbeatPeriod(hp);
            HeartbeatCount++;
            float low = Mathf.Clamp01((HurtFeel.LowHp - hp) / (HurtFeel.LowHp - 5f));
            HitSoundBank bank = _hitBank ?? (_hitBank = new HitSoundBank());
            PlayClipInternal(bank.Get(HitSoundKind.Heartbeat), null, 0.35f + 0.5f * low, Bus.Ui,
                rate: 1f, priority: VoicePriority.Self, hearing: AudioDefaults.DefaultHearing, delay: 0f,
                useGunshotCurve: false, useDistantCutoff: false, refDistance: 20f);
        }

        /// <summary>Số cú "giật đầu đã phát (cho test/chẩn đoán).</summary>
        public int HurtHeadShockCount { get; private set; }

        /// <summary>Cú giật gần nhất (None nếu bị giới hạn tần suất / không có sát thương).</summary>
        public HurtShockGate.Shock LastHurtShock { get; private set; }

        /// <summary>`amount` &lt; 0: không biết sát thương (người gọi cũ) thì không giật.</summary>
        private void PlayHurtFeel(double amount, bool armor, bool? explicitHead = null)
        {
            LastHurtShock = HurtShockGate.Shock.None;
            if (amount < 0.0) return;
            bool head = HurtFeel.IsHeadHit((float)amount, armor, explicitHead);
            HurtShockGate.Shock shock = _hurtGate.Allow(Clock() * 1000.0, head, out float scale);
            LastHurtShock = shock;
            if (shock == HurtShockGate.Shock.None) return;

            bool headShock = shock == HurtShockGate.Shock.Head;
            float intensity = HurtFeel.Intensity((float)amount, headShock) * scale;
            float stunSec = HurtFeel.TinnitusSeconds(intensity, headShock);
            HitSoundBank bank = _hitBank ?? (_hitBank = new HitSoundBank());

            if (headShock)
            {
                HurtHeadShockCount++;
                PlayClipInternal(bank.Get(HitSoundKind.HurtHead), null, Mathf.Clamp01(0.6f + intensity * 0.4f), Bus.Ui,
                    rate: 1f, priority: VoicePriority.Self, hearing: AudioDefaults.DefaultHearing, delay: 0f,
                    useGunshotCurve: false, useDistantCutoff: false, refDistance: 20f);
            }

            if (stunSec > 0f)
            {
                TriggerStun(stunSec, 0f); // strength 0: chỉ bóp thế giới, tiếng ù do ta phát bên dưới
                if (headShock && MixAllowTinnitus())
                {
                    PlayClipInternal(bank.Get(HitSoundKind.Tinnitus), null, Mathf.Clamp01(0.4f + intensity * 0.6f), Bus.Ui,
                        rate: 1f, priority: VoicePriority.Self, hearing: AudioDefaults.DefaultHearing, delay: 0.05f,
                        useGunshotCurve: false, useDistantCutoff: false, refDistance: 20f);
                }
            }
        }
    }
}
