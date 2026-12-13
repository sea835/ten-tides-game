// AUD-FIX: quản lý voice one-shot cho trận đông (40 bot + súng mình liên thanh).
//  - Chuỗi cùng nguồn: mỗi lớp tiếng súng (thân / bản xa / đuôi / phản xạ) của một nguồn (súng mình, hoặc ô 2 m của người bắn)
//    chỉ giữ vài voice mới nhất; voice cũ hơn mờ dần 60 ms rồi trả chỗ (đã bị phát mới che). Trước đây mỗi phát m416 chiếm
//    thân 2,1 s + đuôi 2 s + 1–3 phản xạ, 10 phát/s là đầy 32 voice chỉ bằng súng mình → mọi tiếng sau phải cướp.
//  - AudioSource.priority theo ưu tiên voice (Self 8, Vital 32, Combat 96, Distant 176; loop/nền giữ 128–220) để nếu Unity hết
//    voice thật thì nó tắt tiếng nền xa trước, không tắt súng mình.
//  - dopplerLevel = 0 mọi one-shot (đã đặt lúc dựng pool; đặt lại cho chắc), bỏ đoạn im đầu mẫu súng như trimSilence của web.
// Hook trong AudioEngine.cs: FixBeforePlay (PlayClipInternal, trước Play), FixTickVoices (cuối Tick), FixOnRelease (ReleaseVoice).
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        /// <summary>
        /// Số voice one-shot (pool AudioSource và trần VoiceLimiter của engine). Web dùng 32 (voices.ts) nhưng một "voice" web gộp
        /// mọi lớp của một phát trong một đồ thị; Unity tách thân / bản xa / đuôi / phản xạ ra 2–4 AudioSource nên 32 chỉ đủ
        /// ~10 phát. AUD-OVERHAUL: 32 (+ ngân sách theo nhóm Mix/VoiceBudget.cs) + 32 loop + 9 nền + 6 tiếng nền lẻ + bộ đàm + UI ≈ 110 &lt; 128 voice thật (ProjectSettings/AudioManager).
        /// </summary>
        public const int OneShotVoices = TenTides.Audio.Mix.VoiceBudget.Pool; // AUD-OVERHAUL: 48 → 32

        /// <summary>
        /// Trần VoiceLimiter của engine: 8 nguồn còn lại để voice bị cướp mờ dần (StealFadeSeconds) thay vì bị cắt ngang.
        /// </summary>
        public const int VoiceCap = TenTides.Audio.Mix.VoiceBudget.LimiterCap; // AUD-OVERHAUL: 40 → 28

        /// <summary>Thời gian mờ dần voice bị cướp (giây).</summary>
        public const float StealFadeSeconds = 0.03f;

        /// <summary>Thời gian mờ dần voice bị thay trong chuỗi (giây).</summary>
        public const float VoiceFadeSeconds = 0.06f;

        /// <summary>Khoá chuỗi của súng mình (khoá người khác: FixRemoteChain, luôn ≥ 16).</summary>
        public const int ChainLocalBody = 1;
        public const int ChainLocalTail = 2;
        public const int ChainLocalReflection = 4;

        /// <summary>Số voice giữ lại trong mỗi chuỗi (phát mới nhất + vài phát trước còn vang).</summary>
        public const int ChainCapLocalBody = 4;
        // AUD-OVERHAUL: người khác chỉ giữ phát mới nhất mỗi lớp (phát trước mờ 60 ms, bị phát mới che): 40 bot × 2 voice / lớp
        // không vừa ngân sách nhóm (Mix/VoiceBudget.cs) nên thân súng địch gần bị bỏ.
        public const int ChainCapRemoteBody = 1;
        public const int ChainCapFar = 1;
        public const int ChainCapTail = 2;
        public const int ChainCapRemoteTail = 1;
        public const int ChainCapReflection = 3;

        private sealed partial class PooledVoice
        {
            /// <summary>Khoá chuỗi cùng nguồn (0: không thuộc chuỗi).</summary>
            public int Chain;
            /// <summary>Thứ tự khởi động (để tìm voice cũ nhất trong chuỗi).</summary>
            public long Serial;
            public bool Fading;
            public float FadeMul = 1f;
            public float FadeFrom;
            public float FadeSeconds = VoiceFadeSeconds;
            public double FadeLevel;
            /// <summary>Chỗ giữ phản xạ (AudioEngine.Mix.cs) cần trả khi voice dừng; −1: không có.</summary>
            public int ReflectionSlot = -1;
            public double ReflectionEnd;
            /// <summary>Che khuất: giá trị giữ (sau trễ ngưỡng), độ mất và hệ số gain đã làm mượt (AudioEngine.Occlusion.cs).</summary>
            public float OccHeld;
            public float OccSmoothed;
            public float OccGainSmoothed = 1f;

            /// <summary>Mức cho điểm cướp (Score) theo độ mờ: voice sắp tắt hẳn là nạn nhân rẻ nhất, nhưng giữ ưu tiên gốc.</summary>
            public void SetFadeLevel(double level)
            {
                Level = level;
            }
        }

        private int _fixChainPending;
        private int _fixChainCapPending;
        private int _fixSourcePending;
        private int _fixReflectionPending = -1;
        private bool _fixSkipLeadPending;
        private bool _fixStarted;
        private long _fixSerial;

        /// <summary>Ưu tiên AudioSource của Unity (0 cao nhất, 256 thấp nhất) cho một mức ưu tiên voice.</summary>
        public static int UnityPriorityOf(VoicePriority prio)
        {
            switch (prio)
            {
                case VoicePriority.Self: return 8;
                case VoicePriority.Vital: return 32;
                case VoicePriority.Combat: return 96;
                default: return 176;
            }
        }

        /// <summary>Khoá nguồn của người bắn ở `pos` (ô 2 m; ≠ 0, ≠ 1 là súng mình).</summary>
        internal static int FixRemoteSource(Vector3 pos)
        {
            int x = Mathf.FloorToInt(pos.x * 0.5f);
            int y = Mathf.FloorToInt(pos.y * 0.25f);
            int z = Mathf.FloorToInt(pos.z * 0.5f);
            int h = unchecked((x * 73856093) ^ (y * 19349663) ^ (z * 83492791));
            return (h & 0x0FFFFFFF) | 0x10000000;
        }

        /// <summary>Khoá chuỗi cho lớp `layer` (1 thân, 2 xa, 3 đuôi, 4 phản xạ) của người bắn ở `pos`.</summary>
        internal static int FixRemoteChain(Vector3 pos, int layer)
        {
            return unchecked(FixRemoteSource(pos) * 8 + layer) | 16;
        }

        /// <summary>Đặt thông số cho lần PlayClipInternal kế tiếp (chuỗi, khoá nguồn cho cửa sổ độ to, chỗ giữ phản xạ).</summary>
        private void FixPrepareLayer(int chain, int cap, int source, int reflectionSlot, bool skipLead = false)
        {
            _fixChainPending = chain;
            _fixChainCapPending = cap;
            _fixSourcePending = source;
            _fixReflectionPending = reflectionSlot;
            _fixSkipLeadPending = skipLead;
            _fixStarted = false;
        }

        /// <summary>Xoá thông số đang chờ; trả true nếu lần PlayClipInternal vừa rồi đã khởi động một voice.</summary>
        private bool FixFinishLayer()
        {
            bool started = _fixStarted;
            _fixChainPending = 0;
            _fixChainCapPending = 0;
            _fixSourcePending = 0;
            _fixReflectionPending = -1;
            _fixSkipLeadPending = false;
            _fixStarted = false;
            return started;
        }

        /// <summary>Hook trước Play trong PlayClipInternal.</summary>
        private void FixBeforePlay(PooledVoice slot, VoicePriority prio, double now)
        {
            AudioSource src = slot.Source;
            slot.Fading = false;
            slot.FadeMul = 1f;
            slot.Serial = ++_fixSerial;
            slot.ReflectionSlot = _fixReflectionPending;
            slot.ReflectionEnd = MixReflectionEnd(_fixReflectionPending);
            slot.OccHeld = slot.OcclusionLoss;
            slot.OccSmoothed = slot.OcclusionLoss;
            slot.OccGainSmoothed = AudioMath.OcclusionGain(slot.OcclusionLoss);
            _fixReflectionPending = -1;

            if (src != null)
            {
                src.priority = UnityPriorityOf(prio);
                if (src.dopplerLevel != 0f) src.dopplerLevel = 0f;
                // AUD-P0-FIX (B): không còn `src.timeSamples = lead` trước Play(). Đoạn im đầu mẫu được cắt sẵn thành clip PCM (GunClipTrim,
                // dựng lúc khởi tạo), mẫu đầu tiên của clip phát ra đã là tiếng nổ.
                if (_fixSkipLeadPending && src.clip != null) src.clip = GunClipTrim.Shared.Trimmed(src.clip);
            }
            _fixSkipLeadPending = false;

            slot.Chain = _fixChainPending;
            int cap = _fixChainCapPending;
            _fixChainPending = 0;
            _fixChainCapPending = 0;
            if (slot.Chain != 0 && cap > 0) EnforceChain(slot, cap);

            _fixStarted = true;
            FixDiagStarted(prio, src);
        }

        /// <summary>Giữ tối đa `cap` voice (kể cả voice mới) trong chuỗi; voice cũ nhất mờ dần.</summary>
        private void EnforceChain(PooledVoice fresh, int cap)
        {
            while (true)
            {
                int count = 1;
                PooledVoice oldest = null;
                for (int i = 0; i < _pool.Count; i++)
                {
                    PooledVoice v = _pool[i];
                    if (v == fresh || !v.Active || v.Fading || v.Chain != fresh.Chain) continue;
                    count++;
                    if (oldest == null || v.Serial < oldest.Serial) oldest = v;
                }
                if (count <= cap || oldest == null) return;
                StartFade(oldest);
            }
        }

        private void StartFade(PooledVoice v, float seconds = VoiceFadeSeconds)
        {
            // AUD-OVERHAUL: voice đang mờ rời VoiceLimiter ngay (sắp tắt, không còn là "tiếng" để giữ chỗ); nó chỉ còn giữ nguồn
            // vài chục ms. Trước đây nó vẫn tính vào trần 40 nên cứ mỗi loạt bắn, chuỗi mờ dần làm limiter đầy → cướp tiếng thật.
            Voices.Remove(v);
            v.Fading = true;
            v.FadeMul = 1f;
            v.FadeSeconds = Mathf.Max(0.005f, seconds);
            v.FadeFrom = v.Source != null ? v.Source.volume : 0f;
            v.FadeLevel = v.Level;
            FixDiagChainFade();
        }

        /// <summary>
        /// Chọn AudioSource cho tiếng mới. Có nạn nhân: nếu còn nguồn rảnh thì nạn nhân rời VoiceLimiter và mờ dần 30 ms, tiếng mới
        /// dùng nguồn rảnh; hết nguồn rảnh thì dùng lại nguồn của nạn nhân (dừng ngay như cũ).
        /// </summary>
        private PooledVoice FixAcquireSlot(PooledVoice victim)
        {
            if (victim == null) return AcquireSlot(null) ?? OvTakeFadingSlot();
            OvNoteSteal(victim); // AUD-OVERHAUL: đếm cướp tiếng còn nghe được
            if (!victim.Fading)
            {
                for (int i = 0; i < _pool.Count; i++)
                {
                    if (_pool[i].Active) continue;
                    if (Voices.MarkStolen(victim))
                    {
                        StartFade(victim, StealFadeSeconds);
                        return _pool[i];
                    }
                    break;
                }
            }
            return victim;
        }

        /// <summary>Hook cuối Tick (sau cập nhật không gian và áp chế): hạ âm lượng voice đang mờ, hết thì trả chỗ.</summary>
        private void FixTickVoices(double now, float dt)
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active || !v.Fading) continue;
                v.FadeMul -= dt > 0f ? dt / v.FadeSeconds : 1f;
                v.SetFadeLevel(v.FadeLevel * Mathf.Max(0f, v.FadeMul));
                if (v.FadeMul <= 0f)
                {
                    ReleaseVoice(v);
                    continue;
                }
                if (v.Source != null) v.Source.volume = v.FadeFrom * v.FadeMul;
            }
            FixDiagTick(now);
        }

        /// <summary>Hook trong ReleaseVoice: trả chỗ giữ phản xạ, xoá trạng thái chuỗi.</summary>
        private void FixOnRelease(PooledVoice v)
        {
            if (v.ReflectionSlot >= 0) MixReleaseReflection(v.ReflectionSlot, v.ReflectionEnd);
            v.ReflectionSlot = -1;
            v.Chain = 0;
            v.Fading = false;
            v.FadeMul = 1f;
        }
    }
}
