// AUD-P0-FIX (A, B): kênh riêng cho súng của MÌNH (Guns/SelfGunChannel.cs) và cắt sẵn đoạn im đầu mẫu (Guns/GunClipTrim.cs).
// Hook trong AudioEngine.cs: SelfGunBuild (cuối BuildVoicePool), SelfGunTryPlay (PlayClipInternal, ngay trước MixAdmit),
// SelfGunTick (Tick, trước FixTickVoices), SelfGunDestroy (DestroyPooledObjects). Hook khác: OvFadeChain gọi SelfGunFadeChain.
//
// Súng mình (chuỗi ChainLocalBody / Tail / Reflection) KHÔNG đi qua bể 32 voice nữa: không SetActive, không VoiceLimiter, không
// VoiceBudget (OvAdmit), không thu hồi dưới −50 dBFS (OvTickVoices), không giới hạn chuỗi (EnforceChain), không bị cửa sổ độ to
// (LoudnessWindow) bỏ. Cửa sổ độ to vẫn được ghi nhận tiếng súng mình (Register) để tiếng của người khác tiếp tục bị hạ so với nó.
using System;
using TenTides.Audio.Mix;
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        private SelfGunChannel _selfGun;
        private readonly GunLayerSpec _selfPlainSpec = new GunLayerSpec();
        private Action<SelfGunLane> _selfRetire;
        private float _selfSuppressApplied = 1f;
        private long _selfSerial;

        /// <summary>Kênh riêng súng mình (null trước khi khởi tạo).</summary>
        public SelfGunChannel SelfGun => _selfGun;

        /// <summary>Tắt kênh riêng (chỉ cho bàn đo "trước": súng mình quay lại bể chung).</summary>
        public bool SelfGunChannelEnabled { get; set; } = true;

        /// <summary>Tăng mỗi phát súng của mình (PlayLayered, isLocal). Probe dùng để đếm phát.</summary>
        public int LocalShotSerial { get; private set; }

        /// <summary>Nguồn thân súng của phát súng mình gần nhất đi qua kênh riêng (null nếu chưa có).</summary>
        public SelfGunLane LastSelfBodyLane { get; private set; }

        private void SelfGunNoteShot()
        {
            LocalShotSerial++;
        }

        private void SelfGunBuild()
        {
            if (_selfGun != null) return;
            _selfGun = new SelfGunChannel(transform);
            _selfRetire = SelfGunRetire;
            SelfGunPrewarm();
        }

        private void SelfGunDestroy()
        {
            if (_selfGun == null) return;
            _selfGun.Destroy();
            _selfGun = null;
            LastSelfBodyLane = null;
        }

        /// <summary>Dựng sẵn bản cắt đoạn im của mọi mẫu thân / xa / giảm thanh trong bảng (không cấp phát lúc bắn).</summary>
        private void SelfGunPrewarm()
        {
            if (_bank == null) return;
            foreach (GunSampleChoice c in GunSampleTable.All)
            {
                GunClipTrim.Shared.Prewarm(_bank.PickNamed(c.BodyGroup, c.BodyClip));
                GunClipTrim.Shared.Prewarm(_bank.PickNamed(GunSampleTable.FarGroup, c.FarClip));
                GunClipTrim.Shared.Prewarm(_bank.PickNamed(GunSampleTable.SuppressedGroup, c.SuppressedClip));
            }
        }

        private void SelfGunRetire(SelfGunLane lane)
        {
            if (lane.ReflectionSlot >= 0) MixReleaseReflection(lane.ReflectionSlot, lane.ReflectionEnd);
        }

        private void SelfGunFadeChain(int chain)
        {
            if (_selfGun != null) _selfGun.FadeChain(chain, Clock());
        }

        private void SelfGunTick(double now)
        {
            if (_selfGun == null) return;
            bool changed = _suppressGain != _selfSuppressApplied;
            _selfSuppressApplied = _suppressGain;
            _selfGun.Tick(now, _suppressGain, changed, _selfRetire);
        }

        /// <summary>
        /// Hook PlayClipInternal ngay trước MixAdmit: nếu tiếng này thuộc chuỗi súng mình (thân / đuôi / dội) thì phát trên kênh riêng
        /// và trả true (PlayClipInternal kết thúc). Trả false cho mọi tiếng khác.
        /// </summary>
        private bool SelfGunTryPlay(AudioClip clip, float gain, float pan, float cutoff, float pitch, float delay, Bus bus, VoicePriority prio, double now)
        {
            if (_selfGun == null || !SelfGunChannelEnabled) return false;
            SelfLaneKind kind;
            int chain = _fixChainPending;
            if (chain == ChainLocalBody) kind = SelfLaneKind.Body;
            else if (chain == ChainLocalTail) kind = SelfLaneKind.Tail;
            else if (chain == ChainLocalReflection) kind = SelfLaneKind.Reflection;
            else return false;

            // Bản sao dội gần như im (dưới −50 dBFS): không chiếm nguồn. Thân / đuôi luôn phát.
            if (kind == SelfLaneKind.Reflection && gain * ClipEnvelope.Shared.Peak(clip) < VoiceBudget.InaudibleGain)
            {
                _voiceStats.Inaudible++;
                _voiceStatsWindow.Inaudible++;
                _gunSpecPending = false;
                return true;
            }

            GunLayerSpec spec;
            if (_gunSpecPending)
            {
                spec = _gunSpec;
                _gunSpecPending = false;
            }
            else
            {
                spec = _selfPlainSpec;
                spec.Clear();
                if (cutoff < AudioMath.UnfilteredCutoffHz - 1f) spec.PostCut = cutoff;
            }

            // B: đoạn im đầu đã cắt sẵn trong clip PCM, không seek.
            AudioClip play = _fixSkipLeadPending ? GunClipTrim.Shared.Trimmed(clip) : clip;
            _fixSkipLeadPending = false;

            if (MixOptions.LoudnessWindow) _mixLoudness.Register(gain, now + Math.Max(0f, delay), _fixSourcePending);

            float suppress = SuppressionDuck.IsDuckedBus(bus) ? _suppressGain : 1f;
            long serial = ++_fixSerial;
            SelfGunLane lane = _selfGun.Start(kind, play, gain, suppress, pitch, pan, delay, spec, GetMixerGroup(bus), now, serial, chain, _selfRetire);
            if (lane == null)
            {
                FixDiagRejected(prio);
                return true;
            }

            lane.ReflectionSlot = _fixReflectionPending;
            lane.ReflectionEnd = MixReflectionEnd(_fixReflectionPending);
            _fixReflectionPending = -1;
            if (kind == SelfLaneKind.Body) LastSelfBodyLane = lane;
            _fixStarted = true;
            FixDiagStarted(prio, lane.Source);
            return true;
        }

        // ------------------------------------------------------------------ truy vấn (test, AudioLab, probe)

        /// <summary>Mọi AudioSource của kênh riêng súng mình (thân, đuôi, dội).</summary>
        public System.Collections.Generic.IReadOnlyList<AudioSource> GetSelfLaneSources()
        {
            if (_selfGun == null) return Array.Empty<AudioSource>();
            var list = new AudioSource[_selfGun.Count];
            for (int i = 0; i < list.Length; i++) list[i] = _selfGun.Lanes[i].Source;
            return list;
        }

        /// <summary>Bể voice one-shot + kênh riêng súng mình (test: "có tiếng nào đang phát").</summary>
        public System.Collections.Generic.IReadOnlyList<AudioSource> GetAllVoiceSources()
        {
            var list = new System.Collections.Generic.List<AudioSource>(_pool.Count + SelfGunChannel.TotalLanes);
            for (int i = 0; i < _pool.Count; i++) list.Add(_pool[i].Source);
            if (_selfGun != null)
            {
                for (int i = 0; i < _selfGun.Count; i++) list.Add(_selfGun.Lanes[i].Source);
            }
            return list;
        }

        /// <summary>Nguồn `src` có thuộc kênh riêng súng mình không; trả voice đang giữ (Busy) nếu có.</summary>
        public bool TryGetSelfLane(AudioSource src, out SelfGunLane lane)
        {
            lane = null;
            if (_selfGun == null || src == null) return false;
            for (int i = 0; i < _selfGun.Count; i++)
            {
                if (_selfGun.Lanes[i].Source == src)
                {
                    lane = _selfGun.Lanes[i];
                    return true;
                }
            }
            return false;
        }

        private static VoiceCategory SelfCategoryOf(SelfLaneKind kind)
        {
            switch (kind)
            {
                case SelfLaneKind.Body: return VoiceCategory.SelfBody;
                case SelfLaneKind.Tail: return VoiceCategory.SelfTail;
                default: return VoiceCategory.SelfReflection;
            }
        }

        /// <summary>Cộng số voice kênh riêng đang bận vào `into` theo nhóm (CountVoicesByCategory); trả số voice.</summary>
        private int SelfGunCountInto(int[] into)
        {
            if (_selfGun == null) return 0;
            int n = 0;
            for (int i = 0; i < _selfGun.Count; i++)
            {
                SelfGunLane l = _selfGun.Lanes[i];
                if (!l.Busy) continue;
                n++;
                into[(int)SelfCategoryOf(l.Kind)]++;
            }
            return n;
        }

        /// <summary>Số voice đang bận (không tính đang mờ) của nhóm `c` trên kênh riêng.</summary>
        private int SelfGunActiveIn(VoiceCategory c)
        {
            if (_selfGun == null) return 0;
            int n = 0;
            for (int i = 0; i < _selfGun.Count; i++)
            {
                SelfGunLane l = _selfGun.Lanes[i];
                if (l.Busy && !l.Cutting && SelfCategoryOf(l.Kind) == c) n++;
            }
            return n;
        }

        /// <summary>Gain hiệu dụng của voice kênh riêng đang phát `src` (NaN nếu không phải).</summary>
        private float SelfGunEffectiveGain(AudioSource src, double now)
        {
            if (!TryGetSelfLane(src, out SelfGunLane l) || !l.Busy) return float.NaN;
            if (now < l.Start || src.clip == null) return 1f;
            float t = Application.isPlaying && src.isPlaying ? src.time : (float)((now - l.Start) * Mathf.Abs(src.pitch));
            return src.volume * l.HostGain * ClipEnvelope.Shared.At(src.clip, t);
        }
    }
}
