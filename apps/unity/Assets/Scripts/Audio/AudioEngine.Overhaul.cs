// AUD-OVERHAUL (A, E): chống "cướp tiếng" bằng ngân sách voice theo nhóm (Mix/VoiceBudget.cs), bỏ tiếng không nghe được ngay
// lúc nhận và thu hồi voice đã nhỏ dưới −50 dBFS (Mix/ClipEnvelope.cs), môi trường đuôi vang có trễ (không đổi qua lại / không
// phát hai môi trường cùng lúc), thống kê mỗi giây bật được không cần biến môi trường (StatsEnabled).
// Hook trong AudioEngine.cs: OvAdmit (PlayClipInternal, trước Voices.Admit), OvBeforePlay (ngay sau FixBeforePlay),
// OvTickVoices (Tick, trước FixTickVoices).
using System.Collections.Generic;
using TenTides.Audio.Mix;
using TenTides.Core.Audio;
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        private sealed partial class PooledVoice
        {
            /// <summary>Nhóm ngân sách của voice.</summary>
            public VoiceCategory Category;
            /// <summary>HostGain của GunLayerFx lúc phát (1 nếu không phải tiếng súng).</summary>
            public float OvHostGain = 1f;
            /// <summary>Số giây liên tục dưới ngưỡng nghe.</summary>
            public float OvQuietFor;
            /// <summary>Bus của voice (để quy độ to về dBFS có tính hệ số nền của bus).</summary>
            public Bus OvBus;
            /// <summary>Chỗ bắt đầu đọc trong mẫu (giây; bỏ đoạn im đầu của tiếng súng).</summary>
            public float OvLeadSeconds;
        }

        /// <summary>Bật log thống kê voice mỗi giây (không cần env TT_AUDIO_STATS=1; snippet trong trận đặt được bằng phản chiếu).</summary>
        public static bool StatsEnabled
        {
            get => LogVoiceStats;
            set => LogVoiceStats = value;
        }

        /// <summary>Tắt ngân sách / thu hồi (chỉ cho bàn đo "trước").</summary>
        public bool OverhaulBudgetEnabled { get; set; } = true;

        private bool _ovExplosionPending;
        private bool _ovFootstepPending;
        private bool _ovFlybyPending;
        private bool _ovImpactPending;
        private VoiceCategory _ovCategoryPending;
        private Bus _ovBusPending = Bus.Sfx;
        private readonly int[] _ovCount = new int[VoiceBudget.CategoryCount];
        private readonly TailEnvHysteresis _tailEnv = new TailEnvHysteresis();

        /// <summary>Trễ môi trường đuôi vang (test).</summary>
        public TailEnvHysteresis TailEnvironment => _tailEnv;

        /// <summary>Số voice one-shot đang hoạt động (không tính đang mờ) của nhóm `c`.</summary>
        public int ActiveVoicesIn(VoiceCategory c)
        {
            int n = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (v.Active && !v.Fading && v.Category == c) n++;
            }
            return n + SelfGunActiveIn(c); // AUD-P0-FIX: súng mình ở kênh riêng
        }

        /// <summary>Đếm voice đang hoạt động theo nhóm vào `into` (độ dài ≥ CategoryCount, gồm cả kênh riêng súng mình); trả tổng của BỂ one-shot (kể cả đang mờ, không tính kênh riêng).</summary>
        public int CountVoicesByCategory(int[] into)
        {
            int total = 0;
            for (int i = 0; i < into.Length; i++) into[i] = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active) continue;
                total++;
                into[(int)v.Category]++;
            }
            SelfGunCountInto(into); // AUD-P0-FIX: súng mình ở kênh riêng (14 nguồn thêm, không tính vào tổng của bể 32)
            return total;
        }

        /// <summary>Gain hiệu dụng hiện tại của voice đang phát `src` (âm lượng × HostGain × RMS mẫu tại đầu đọc); NaN nếu không phải voice.</summary>
        public float EffectiveGainOf(AudioSource src)
        {
            double now = Clock();
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (v.Source == src && v.Active) return OvEffectiveGain(v, now);
            }
            return SelfGunEffectiveGain(src, now); // AUD-P0-FIX: NaN nếu không phải voice nào
        }

        /// <summary>Thông tin voice đang hoạt động trên nguồn `src`: số thứ tự khởi động, nhóm ngân sách, đang mờ.</summary>
        public bool TryGetVoiceSerial(AudioSource src, out long serial, out VoiceCategory category, out bool fading)
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (v.Source != src || !v.Active) continue;
                serial = v.Serial;
                category = v.Category;
                fading = v.Fading;
                return true;
            }
            if (TryGetSelfLane(src, out SelfGunLane lane) && lane.Busy)
            {
                serial = lane.Serial;
                category = SelfCategoryOf(lane.Kind);
                fading = lane.Cutting;
                return true;
            }
            serial = 0;
            category = VoiceCategory.Other;
            fading = false;
            return false;
        }

        /// <summary>Số thứ tự voice đã khởi động gần nhất (đo: so voice trước / sau một lần phát).</summary>
        public long VoiceSerial => _fixSerial;

        /// <summary>
        /// Độ to lớn nhất (dB, ≈ dBFS trước mixer chủ) trong các voice khởi động sau `serial`: 20·log10(âm lượng × HostGain × hệ số
        /// nền của bus) + RMS 150 ms đầu của mẫu. NaN nếu không có voice nào. `clip`: tên mẫu của voice to nhất.
        /// </summary>
        public float MaxStartedLevelDb(long serial, out string clip, out int voices)
        {
            float best = float.NaN;
            clip = null;
            voices = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active || v.Serial <= serial || v.Source == null || v.Source.clip == null) continue;
                voices++;
                float rms = SampleLoudness.Shared.AttackDb(v.Source.clip);
                if (float.IsNaN(rms)) continue;
                float lin = v.Source.volume * v.OvHostGain * AudioDefaults.GetBaseMultiplier(v.OvBus);
                float db = 20f * Mathf.Log10(Mathf.Max(1e-7f, lin)) + rms;
                if (float.IsNaN(best) || db > best)
                {
                    best = db;
                    clip = v.Source.clip.name;
                }
            }
            // AUD-P0-FIX: voice của kênh riêng súng mình
            if (_selfGun != null)
            {
                for (int i = 0; i < _selfGun.Count; i++)
                {
                    SelfGunLane l = _selfGun.Lanes[i];
                    if (!l.Busy || l.Serial <= serial || l.Source.clip == null) continue;
                    voices++;
                    float rms = SampleLoudness.Shared.AttackDb(l.Source.clip);
                    if (float.IsNaN(rms)) continue;
                    float lin = l.Source.volume * l.HostGain * AudioDefaults.GetBaseMultiplier(Bus.Weapons);
                    float db = 20f * Mathf.Log10(Mathf.Max(1e-7f, lin)) + rms;
                    if (float.IsNaN(best) || db > best)
                    {
                        best = db;
                        clip = l.Source.clip.name;
                    }
                }
            }
            return best;
        }

        private VoiceCategory OvPendingCategory(Bus bus, AudioClip clip)
        {
            if (_fixChainPending != 0) return VoiceBudget.FromChain(_fixChainPending);
            if (_ovExplosionPending) return VoiceCategory.Explosion;
            if (_ovFootstepPending) return VoiceCategory.Footstep;
            if (_ovFlybyPending) return VoiceCategory.Flyby;
            if (_ovImpactPending) return VoiceCategory.Impact;
            if (bus == Bus.Ambience) return VoiceCategory.Ambient;
            // AUD-P0-FIX: không cờ nào → theo nhóm mẫu của clip (pháo xe, cối, tên lửa, đuôi gun_tail_open_heavy của lớp nổ nặng, thao tác
            // súng...). Trước đây tất cả rơi vào Other (không trần, không tuổi thọ tối đa).
            if (_bank != null) return VoiceBudget.CategoryOfGroup(_bank.GroupOf(clip));
            return VoiceCategory.Other;
        }

        /// <summary>
        /// Hook trong PlayClipInternal trước Voices.Admit: (1) bỏ tiếng mà đỉnh mẫu × gain vẫn dưới −50 dBFS (không bao giờ nghe
        /// được nhưng giữ voice cả mẫu); (2) nhóm đầy thì tiếng mới thay voice yếu nhất cùng nhóm (nhóm của mình: cũ nhất) hoặc
        /// bị bỏ nếu yếu hơn mọi voice trong nhóm. Trả false: không phát (đã đếm vào thống kê).
        /// </summary>
        private bool OvAdmit(AudioClip clip, Bus bus, VoicePriority prio, float gain, double now)
        {
            VoiceCategory cat = OvPendingCategory(bus, clip);
            _ovCategoryPending = cat;
            _ovBusPending = bus;
            if (!OverhaulBudgetEnabled) return true;

            float host = _gunSpecPending ? Mathf.Max(1f, _gunSpec.HostGain) : 1f;
            float newEff = gain * host * ClipEnvelope.Shared.Peak(clip);
            // Chỉ bỏ ngay lúc nhận với tiếng Distant (nền, súng > 150 m, đuôi xa): tiếng Combat / Vital nhỏ (vd súng địch 140 m sau
            // 4 lớp tường) vẫn được phát — nếu thật sự dưới ngưỡng thì OvTickVoices thu hồi sau 0,12 s.
            if (prio == VoicePriority.Distant)
            {
                if (newEff < VoiceBudget.InaudibleGain)
                {
                    _voiceStats.Inaudible++;
                    _voiceStatsWindow.Inaudible++;
                    return false;
                }
            }

            int cap = VoiceBudget.Cap(cat);
            if (cap <= 0) return true;

            int count = 0;
            PooledVoice weakest = null, oldest = null;
            double weakestScore = double.PositiveInfinity;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active || v.Fading || v.Category != cat) continue;
                // Voice cùng chuỗi sẽ bị chuỗi (cap 1) cho mờ ngay khi tiếng mới phát: không tính vào nhóm.
                if (_fixChainPending != 0 && _fixChainCapPending == 1 && v.Chain == _fixChainPending) continue;
                count++;
                // So bằng độ to THẬT lúc này (âm lượng × đường bao mẫu tại đầu đọc), không theo Score tuyến tính: thân súng 2 s
                // sau 0,5 s đã nhỏ hơn 20 dB nhưng Score còn 76 %.
                double sc = now < v.Start
                    ? v.Level * v.OvHostGain * ClipEnvelope.Shared.Peak(v.Source != null ? v.Source.clip : null)
                    : OvEffectiveGain(v, now);
                if (sc < weakestScore)
                {
                    weakestScore = sc;
                    weakest = v;
                }
                if (oldest == null || v.Serial < oldest.Serial) oldest = v;
            }
            if (count < cap) return true;

            if (!VoiceBudget.AdmitWhenFull(cat, newEff, weakestScore))
            {
                _voiceStats.BudgetRejected++;
                _voiceStatsWindow.BudgetRejected++;
                return false;
            }

            PooledVoice victim = VoiceBudget.AlwaysAdmit(cat) ? oldest : weakest;
            if (victim != null)
            {
                StartFade(victim, VoiceFadeSeconds);
                _voiceStats.BudgetFaded++;
                _voiceStatsWindow.BudgetFaded++;
            }
            return true;
        }

        /// <summary>Hook ngay sau FixBeforePlay: gắn nhóm và HostGain cho voice vừa khởi động.</summary>
        private void OvBeforePlay(PooledVoice slot)
        {
            slot.Category = _ovCategoryPending;
            slot.OvBus = _ovBusPending;
            _ovCategoryPending = VoiceCategory.Other;
            slot.OvQuietFor = 0f;
            slot.OvHostGain = 1f;
            AudioSource src = slot.Source;
            slot.OvLeadSeconds = src != null && src.clip != null && src.clip.frequency > 0 ? (float)src.timeSamples / src.clip.frequency : 0f;
            if (src != null && src.TryGetComponent(out GunLayerFx fx) && fx.enabled) slot.OvHostGain = Mathf.Max(0f, fx.Staged.HostGain);
            if (slot.Category == VoiceCategory.Footstep && slot.IsPositional && slot.LowPass != null)
            {
                FootstepShape(slot, slot.OcclusionLoss);
                slot.LowPass.cutoffFrequency = slot.TargetCutoff;
                slot.LowPass.lowpassResonanceQ = slot.TargetResonanceQ;
            }
        }

        private float OvEffectiveGain(PooledVoice v, double now)
        {
            AudioSource src = v.Source;
            if (src == null || src.clip == null) return 0f;
            if (now < v.Start) return 1f; // đang chờ trễ tốc độ âm thanh
            float t = Application.isPlaying && src.isPlaying
                ? src.time
                : v.OvLeadSeconds + (float)((now - v.Start) * Mathf.Abs(src.pitch));
            return src.volume * v.OvHostGain * ClipEnvelope.Shared.At(src.clip, t);
        }

        /// <summary>Hook trong Tick: voice dưới −50 dBFS liên tục quá 0,12 s thì mờ 40 ms rồi trả chỗ (kể cả súng mình sau 0,3 s đầu).</summary>
        private void OvTickVoices(double now, float dt)
        {
            if (!OverhaulBudgetEnabled) return;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active || v.Fading) continue;
                // Súng mình: chỉ xét sau 0,3 s (đầu phát có lớp cơ khí / thump / tiếng dội trộn trong GunLayerFx, ngoài đường bao mẫu).
                if (v.Prio == VoicePriority.Self && now - v.Start < 0.3) continue;
                float life = VoiceBudget.MaxLifeSeconds(v.Category);
                if (life > 0f && now - v.Start > life)
                {
                    StartFade(v, VoiceBudget.TrimFadeSeconds);
                    _voiceStats.Trimmed++;
                    _voiceStatsWindow.Trimmed++;
                    continue;
                }
                float g = OvEffectiveGain(v, now);
                if (g >= VoiceBudget.InaudibleGain)
                {
                    v.OvQuietFor = 0f;
                    continue;
                }
                v.OvQuietFor += Mathf.Max(0f, dt);
                if (v.OvQuietFor < VoiceBudget.InaudibleHoldSeconds) continue;
                StartFade(v, VoiceBudget.ReclaimFadeSeconds);
                _voiceStats.Reclaimed++;
                _voiceStatsWindow.Reclaimed++;
            }
        }

        /// <summary>Đếm lần cướp mà nạn nhân còn nghe được (chưa mờ, gain hiệu dụng ≥ −50 dBFS).</summary>
        private void OvNoteSteal(PooledVoice victim)
        {
            if (victim == null || !victim.Active || victim.Fading) return;
            if (OvEffectiveGain(victim, Clock()) < VoiceBudget.InaudibleGain) return;
            _voiceStats.StolenAudible++;
            _voiceStatsWindow.StolenAudible++;
        }

        /// <summary>Hết nguồn rảnh: lấy nguồn của voice đang mờ gần tắt nhất (dừng nó luôn; nó đã gần như im). Null nếu không có.</summary>
        private PooledVoice OvTakeFadingSlot()
        {
            PooledVoice best = null;
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active || !v.Fading) continue;
                if (best == null || v.FadeMul < best.FadeMul) best = v;
            }
            if (best == null) return null;
            ReleaseVoice(best);
            return best;
        }

        /// <summary>Mờ mọi voice đang hoạt động của chuỗi `chain` (đổi môi trường đuôi vang: đuôi môi trường cũ tắt).</summary>
        private void OvFadeChain(int chain)
        {
            if (chain == 0) return;
            SelfGunFadeChain(chain); // AUD-P0-FIX (AudioEngine.SelfGun.cs): đuôi của kênh riêng súng mình cũng tắt khi đổi môi trường
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (v.Active && !v.Fading && v.Chain == chain) StartFade(v, 0.12f);
            }
        }

        /// <summary>Môi trường ổn định cho nguồn `source`; đổi môi trường thì mờ đuôi cũ của chuỗi `tailChain`.</summary>
        private Acoustic OvStableEnv(int source, Acoustic env, double now, int tailChain)
        {
            Acoustic stable = _tailEnv.Resolve(source, env, now, out bool switched);
            if (switched) OvFadeChain(tailChain);
            return stable;
        }

        private string OvStatsCategoryLine()
        {
            CountVoicesByCategory(_ovCount);
            var sb = new System.Text.StringBuilder(96);
            for (int i = 0; i < _ovCount.Length; i++)
            {
                if (_ovCount[i] == 0) continue;
                sb.Append(VoiceBudget.Short((VoiceCategory)i)).Append('=').Append(_ovCount[i]).Append(' ');
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Trễ đổi môi trường đuôi vang theo nguồn (AUD-OVERHAUL B): môi trường mới chỉ được nhận khi nó được dò thấy liên tục
    /// ≥ HoldSeconds; dò lẫn lộn (đứng sát mép nhà: Phố / Bãi trống xen kẽ) thì giữ môi trường cũ. Trước đây mỗi phát dò lại ô,
    /// nên đuôi vang open và urban phát xen kẽ, chồng lên nhau.
    /// </summary>
    public sealed class TailEnvHysteresis
    {
        public const double HoldSeconds = 0.6;
        private const int MaxSources = 256;

        private struct State
        {
            public Acoustic Current;
            public Acoustic Candidate;
            public double CandidateSince;
            public bool HasCandidate;
        }

        private readonly Dictionary<int, State> _bySource = new Dictionary<int, State>(64);

        public int Count => _bySource.Count;

        public void Clear() => _bySource.Clear();

        /// <summary>Môi trường dùng cho phát này; `switched` true khi vừa đổi sang môi trường mới (không tính lần đầu).</summary>
        public Acoustic Resolve(int source, Acoustic probed, double now, out bool switched)
        {
            switched = false;
            if (!_bySource.TryGetValue(source, out State s))
            {
                if (_bySource.Count >= MaxSources) _bySource.Clear();
                _bySource[source] = new State { Current = probed };
                return probed;
            }
            if (probed == s.Current)
            {
                s.HasCandidate = false;
            }
            else if (!s.HasCandidate || s.Candidate != probed)
            {
                s.HasCandidate = true;
                s.Candidate = probed;
                s.CandidateSince = now;
            }
            else if (now - s.CandidateSince >= HoldSeconds)
            {
                s.Current = probed;
                s.HasCandidate = false;
                switched = true;
            }
            _bySource[source] = s;
            return s.Current;
        }
    }
}
