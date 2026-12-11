// AUD-FIX: số đo voice cho AudioLab / log / test — đếm theo ưu tiên: đã phát, bị bỏ (limiter / hết pool), bị cửa sổ độ to bỏ,
// bị cướp, mờ dần trong chuỗi; voice thật/ảo của Unity (AudioSource.isVirtual) và số AudioSource đang phát.
// Bật `AudioEngine.LogVoiceStats = true` (hoặc biến môi trường TT_AUDIO_STATS=1) để log mỗi giây một dòng khi đang chơi.
using System;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Bộ đếm voice (cộng dồn kể từ ResetVoiceStats).</summary>
    public sealed class AudioVoiceStats
    {
        public readonly int[] Started = new int[4];
        public readonly int[] Rejected = new int[4];
        /// <summary>Voice bị cướp, theo ưu tiên của NẠN NHÂN.</summary>
        public readonly int[] StolenVictims = new int[4];
        public int Culled;
        /// <summary>Tiếng bị cửa sổ độ to bỏ, theo ưu tiên (Combat phải luôn 0 sau AUD-FIX).</summary>
        public readonly int[] CulledByPrio = new int[4];
        public int ChainFades;
        /// <summary>AUD-OVERHAUL: bỏ lúc nhận vì đỉnh mẫu × gain &lt; −50 dBFS; bỏ / thay do ngân sách nhóm; thu hồi vì đã nhỏ dưới ngưỡng.</summary>
        public int Inaudible, BudgetRejected, BudgetFaded, Reclaimed;
        /// <summary>AUD-OVERHAUL: lần cướp mà nạn nhân còn nghe được (không đang mờ, gain ≥ −50 dBFS) — "cướp tiếng" thật.</summary>
        public int StolenAudible;
        /// <summary>AUD-OVERHAUL: voice của người khác bị cắt đuôi (mờ 150 ms) khi quá tuổi thọ của nhóm.</summary>
        public int Trimmed;

        public void Reset()
        {
            Inaudible = BudgetRejected = BudgetFaded = Reclaimed = StolenAudible = Trimmed = 0;
            Array.Clear(Started, 0, 4);
            Array.Clear(Rejected, 0, 4);
            Array.Clear(StolenVictims, 0, 4);
            Array.Clear(CulledByPrio, 0, 4);
            Culled = 0;
            ChainFades = 0;
        }

        public override string ToString()
        {
            return $"phát S/V/C/D {Started[0]}/{Started[1]}/{Started[2]}/{Started[3]}  bỏ {Rejected[0]}/{Rejected[1]}/{Rejected[2]}/{Rejected[3]}  " +
                   $"bị cướp {StolenVictims[0]}/{StolenVictims[1]}/{StolenVictims[2]}/{StolenVictims[3]}  HDR bỏ {Culled}  mờ chuỗi {ChainFades}  " +
                   $"cướp tiếng nghe được {StolenAudible}  câm bỏ {Inaudible}  ngân sách bỏ {BudgetRejected} thay {BudgetFaded}  thu hồi {Reclaimed}  cắt tuổi {Trimmed}";
        }
    }

    public sealed partial class AudioEngine
    {
        /// <summary>Log một dòng số đo mỗi giây khi đang chơi.</summary>
        public static bool LogVoiceStats = Environment.GetEnvironmentVariable("TT_AUDIO_STATS") == "1";

        private readonly AudioVoiceStats _voiceStats = new AudioVoiceStats();
        private readonly AudioVoiceStats _voiceStatsWindow = new AudioVoiceStats();
        private double _voiceStatsLogAt;

        /// <summary>Bộ đếm cộng dồn.</summary>
        public AudioVoiceStats VoiceStats => _voiceStats;

        public void ResetVoiceStats()
        {
            _voiceStats.Reset();
            _voiceStatsWindow.Reset();
        }

        /// <summary>Số voice one-shot đang hoạt động / đang mờ dần.</summary>
        public int ActiveVoiceCount(out int fading)
        {
            int n = 0;
            fading = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].Active) continue;
                n++;
                if (_pool[i].Fading) fading++;
            }
            return n;
        }

        /// <summary>Đếm AudioSource đang phát của engine (one-shot + loop + UI): thật / ảo (Unity đã tắt vì hết voice thật).</summary>
        public int CountPlayingSources(out int virtualCount)
        {
            int n = 0;
            virtualCount = 0;
            for (int i = 0; i < _pool.Count; i++) Count(_pool[i].Source, ref n, ref virtualCount);
            for (int i = 0; i < _loopPool.Count; i++) Count(_loopPool[i].Source, ref n, ref virtualCount);
            Count(_uiSource, ref n, ref virtualCount);
            if (_selfGun != null)
            {
                for (int i = 0; i < _selfGun.Count; i++) Count(_selfGun.Lanes[i].Source, ref n, ref virtualCount); // AUD-P0-FIX
            }
            return n;
        }

        private static void Count(AudioSource s, ref int n, ref int virt)
        {
            if (s == null || !s.isPlaying) return;
            n++;
            if (s.isVirtual) virt++;
        }

        /// <summary>Thông tin voice đang phát nguồn `src` (test, AudioLab): ưu tiên, đang mờ, khoá chuỗi, che khuất đã làm mượt.</summary>
        public bool TryGetVoiceInfo(AudioSource src, out VoicePriority prio, out bool fading, out int chain, out float occlusionLoss, out float occlusionGain)
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (v.Source != src || !v.Active) continue;
                prio = v.Prio;
                fading = v.Fading;
                chain = v.Chain;
                occlusionLoss = v.OccSmoothed;
                occlusionGain = v.OccGainSmoothed;
                return true;
            }
            if (TryGetSelfLane(src, out SelfGunLane lane) && lane.Busy)
            {
                prio = lane.Kind == SelfLaneKind.Body ? VoicePriority.Self : VoicePriority.Vital;
                fading = lane.Cutting;
                chain = lane.Chain;
                occlusionLoss = 0f;
                occlusionGain = 1f;
                return true;
            }
            prio = VoicePriority.Distant;
            fading = false;
            chain = 0;
            occlusionLoss = 0f;
            occlusionGain = 1f;
            return false;
        }

        /// <summary>Một dòng tóm tắt (AudioLab / log).</summary>
        public string VoiceStatsLine()
        {
            int active = ActiveVoiceCount(out int fading);
            int playing = CountPlayingSources(out int virt);
            return $"voice {active}/{_pool.Count} (mờ {fading})  nguồn đang phát {playing} (ảo {virt})  {_voiceStats}  {SelfGunStatsLine()}";
        }

        /// <summary>AUD-P0-FIX: số liệu kênh riêng súng mình (bật AudioEngine.StatsEnabled để in mỗi giây).</summary>
        public string SelfGunStatsLine() => _selfGun != null ? _selfGun.StatsLine() : "selfGun (chưa dựng)";

        private readonly AudioSource[] _lastStarted = new AudioSource[4];

        /// <summary>AudioSource của voice vừa khởi động gần nhất ở mức ưu tiên `prio` (test, AudioLab).</summary>
        public AudioSource LastStartedSource(VoicePriority prio) => _lastStarted[(int)prio];

        private void FixDiagStarted(VoicePriority p, AudioSource src)
        {
            _lastStarted[(int)p] = src;
            _voiceStats.Started[(int)p]++;
            _voiceStatsWindow.Started[(int)p]++;
        }

        private void FixDiagRejected(VoicePriority p)
        {
            _voiceStats.Rejected[(int)p]++;
            _voiceStatsWindow.Rejected[(int)p]++;
        }

        private void FixDiagAdmitted(VoicePriority p, PooledVoice victim)
        {
            if (victim == null || !victim.Active) return;
            _voiceStats.StolenVictims[(int)victim.Prio]++;
            _voiceStatsWindow.StolenVictims[(int)victim.Prio]++;
        }

        private void FixDiagCulled(VoicePriority p)
        {
            _voiceStats.Culled++;
            _voiceStatsWindow.Culled++;
            _voiceStats.CulledByPrio[(int)p]++;
            _voiceStatsWindow.CulledByPrio[(int)p]++;
        }

        private void FixDiagChainFade()
        {
            _voiceStats.ChainFades++;
            _voiceStatsWindow.ChainFades++;
        }

        private void FixDiagTick(double now)
        {
            if (!LogVoiceStats || !Application.isPlaying || now < _voiceStatsLogAt) return;
            _voiceStatsLogAt = now + 1.0;
            int active = ActiveVoiceCount(out int fading);
            int playing = CountPlayingSources(out int virt);
            Debug.Log($"[AudioStats] voice {active}/{_pool.Count} (mờ {fading}) nguồn {playing} (ảo {virt}) nhóm: {OvStatsCategoryLine()}| 1 s: {_voiceStatsWindow} | {SelfGunStatsLine()}");
            _voiceStatsWindow.Reset();
        }
    }
}
