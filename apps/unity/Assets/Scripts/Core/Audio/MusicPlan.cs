// Nhạc nền trận Battleground (parity A10 / B-AUD-14), phần thuần: chọn lớp theo pha, mức, crossfade, hạ nhạc (duck), lịch tiếng dâng,
// thắng/thua. TS: apps/client/src/game/sound/Soundscape.tsx lớp Music.war() dòng 244–298 (mức theo pha: ended 0,45, shrink 0,72,
// fight 0,5, lobby 0,95; swell mỗi 22–40 s ở giữa trận, 14–26 s ở sảnh, ×0,7 khi vùng co). Mẫu nhạc do scripts/audio/recipes.music.mjs sinh.
// Không phụ thuộc UnityEngine; biên dịch netstandard2.1. Tick không cấp phát.
using System;

namespace TenTides.Core.Audio
{
    /// <summary>Pha nhạc: suy ra từ state.phase của phòng và zone.shrinking.</summary>
    public enum MusicPhase
    {
        /// <summary>Chưa vào phòng trận (menu, mất kết nối): im.</summary>
        None = 0,
        /// <summary>Sảnh chờ, chuẩn bị.</summary>
        Lobby = 1,
        /// <summary>Đang đánh, vùng chưa thu hẹp.</summary>
        Fight = 2,
        /// <summary>Đang đánh, vùng đang thu hẹp.</summary>
        Shrink = 3,
        /// <summary>Hết trận.</summary>
        Ended = 4,
    }

    /// <summary>Bảy vòng nhạc (nhóm trong sample_index.json); chỉ số dùng làm khe trong <see cref="MusicMixer"/>.</summary>
    public static class MusicTracks
    {
        public const int DroneLobby = 0;
        public const int DroneFight = 1;
        public const int DroneShrink = 2;
        public const int DrumsLobby = 3;
        public const int DrumsFight = 4;
        public const int DrumsShrink = 5;
        public const int OstShrink = 6;
        public const int Count = 7;

        /// <summary>Nhóm mẫu theo khe.</summary>
        public static readonly string[] Groups =
        {
            "music_drone_lobby", "music_drone_fight", "music_drone_shrink",
            "music_drums_lobby", "music_drums_fight", "music_drums_shrink",
            "music_ost_shrink",
        };

        public const string Swell = "music_swell";
        public const string StingerWin = "music_stinger_win";
        public const string StingerLose = "music_stinger_lose";
    }

    public static class MusicPlan
    {
        /// <summary>Độ dài crossfade giữa hai pha (giây): 2–3 s theo spec.</summary>
        public const float FadeSeconds = 2.5f;
        /// <summary>Hạ nhạc khi nổ lớn / trúng đạn nặng: −6 dB ≈ 0,5.</summary>
        public const float DuckGain = 0.5f;
        /// <summary>Độ to tương đối của một tiếng dâng (nhân mức pha) và của stinger.</summary>
        public const float SwellGain = 0.5f;
        public const float StingerGain = 0.9f;

        /// <summary>Tên pha của server → pha nhạc. Rỗng/null: chưa có trận (im); lobby, prep và pha lạ coi là sảnh.</summary>
        public static MusicPhase PhaseOf(string phase, bool shrinking)
        {
            if (string.IsNullOrEmpty(phase)) return MusicPhase.None;
            if (phase == "battle") return shrinking ? MusicPhase.Shrink : MusicPhase.Fight;
            if (phase == "ended") return MusicPhase.Ended;
            return MusicPhase.Lobby;
        }

        /// <summary>Mức tổng của nhạc theo pha (Soundscape.tsx dòng 253): sảnh rõ, giữa trận khẽ dưới tiếng súng, vùng co đậm lên.</summary>
        public static float Level(MusicPhase p)
        {
            switch (p)
            {
                case MusicPhase.Lobby: return 0.95f;
                case MusicPhase.Fight: return 0.5f;
                case MusicPhase.Shrink: return 0.72f;
                case MusicPhase.Ended: return 0.45f;
                default: return 0f;
            }
        }

        /// <summary>
        /// Độ to của một vòng trong pha (0 là vòng không dùng ở pha đó), chưa nhân <see cref="Level"/>. Mỗi tệp đã chuẩn hoá −1 dBFS nên
        /// đây là tỉ lệ giữa các lớp: trống giữa trận ×0,75 như web; hết trận chỉ còn trầm ngân (web: 0,06/0,14).
        /// </summary>
        public static float TrackGain(MusicPhase p, int track)
        {
            switch (p)
            {
                case MusicPhase.Lobby:
                    return track == MusicTracks.DroneLobby ? 0.6f : track == MusicTracks.DrumsLobby ? 0.85f : 0f;
                case MusicPhase.Fight:
                    return track == MusicTracks.DroneFight ? 0.6f : track == MusicTracks.DrumsFight ? 0.64f : 0f;
                case MusicPhase.Shrink:
                    return track == MusicTracks.DroneShrink ? 0.6f : track == MusicTracks.DrumsShrink ? 0.85f : track == MusicTracks.OstShrink ? 0.45f : 0f;
                case MusicPhase.Ended:
                    return track == MusicTracks.DroneFight ? 0.26f : 0f;
                default:
                    return 0f;
            }
        }

        /// <summary>Độ trễ tới tiếng dâng kế (giây) theo pha, <paramref name="u01"/> ∈ [0,1): giữa trận 22–40, sảnh 14–26, vùng co ×0,7.</summary>
        public static double SwellDelay(MusicPhase p, double u01)
        {
            if (u01 < 0) u01 = 0;
            if (u01 > 1) u01 = 1;
            if (p == MusicPhase.Lobby) return 14 + 12 * u01;
            return (22 + 18 * u01) * (p == MusicPhase.Shrink ? 0.7 : 1.0);
        }

        /// <summary>Mình thắng khi người thắng là id của mình hoặc phe của mình; rỗng (không ai sống sót) là thua.</summary>
        public static bool IsWin(string winner, string myId, string myTeam)
        {
            if (string.IsNullOrEmpty(winner)) return false;
            return winner == myId || (!string.IsNullOrEmpty(myTeam) && winner == myTeam);
        }

        /// <summary>Nổ đủ gần và đủ to thì hạ nhạc: khói không; &lt; 25 m hạ 1,8 s; &lt; 60 m hạ 1,2 s; xa hơn thì thôi.</summary>
        public static float BlastDuckSeconds(float distance, string kind)
        {
            if (kind == "smoke" || distance >= 60f) return 0f;
            return distance < 25f ? 1.8f : 1.2f;
        }

        /// <summary>Trúng đạn nặng (sát thương từ 30) hạ nhạc 0,9 s.</summary>
        public static float HurtDuckSeconds(float amount) => amount >= 30f ? 0.9f : 0f;

        public static string StingerGroup(bool win) => win ? MusicTracks.StingerWin : MusicTracks.StingerLose;
    }

    /// <summary>
    /// Trộn các vòng nhạc: mỗi khe có gain hiện tại tiến tuyến tính tới gain đích (crossfade <see cref="MusicPlan.FadeSeconds"/>),
    /// nhân hệ số duck. Tắt nhạc thì mọi đích về 0. Không cấp phát.
    /// </summary>
    public sealed class MusicMixer
    {
        /// <summary>Độ dốc gain/giây: vòng to nhất (~0,6) đầy/tắt trong ~FadeSeconds.</summary>
        private const float Slope = 0.6f / MusicPlan.FadeSeconds;
        private const float DuckAttackTau = 0.05f;
        private const float DuckReleaseTau = 0.6f;
        private const float Silent = 0.0005f;

        private readonly float[] _gain = new float[MusicTracks.Count];
        private readonly float[] _target = new float[MusicTracks.Count];
        private bool _enabled = true;
        private float _duck = 1f;
        private float _duckHold;
        private double _nextSwell = -1;

        public MusicPhase Phase { get; private set; } = MusicPhase.None;
        public bool Enabled => _enabled;
        /// <summary>Hệ số duck hiện tại (1 là không hạ, <see cref="MusicPlan.DuckGain"/> là hạ hết cỡ).</summary>
        public float DuckFactor => _duck;

        /// <summary>Đổi pha: đặt lại đích các khe và lịch tiếng dâng. Cùng pha thì không làm gì.</summary>
        public void SetPhase(MusicPhase p)
        {
            if (p == Phase) return;
            Phase = p;
            _nextSwell = -1;
            Retarget();
        }

        public void SetEnabled(bool on)
        {
            if (on == _enabled) return;
            _enabled = on;
            _nextSwell = -1;
            Retarget();
        }

        /// <summary>Hạ nhạc −6 dB trong <paramref name="seconds"/> giây (nhiều lần thì lấy dài nhất, không cộng dồn).</summary>
        public void Duck(float seconds)
        {
            if (seconds > _duckHold) _duckHold = seconds;
        }

        private void Retarget()
        {
            float level = _enabled ? MusicPlan.Level(Phase) : 0f;
            for (int i = 0; i < _target.Length; i++) _target[i] = level * MusicPlan.TrackGain(Phase, i);
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            float step = Slope * dt;
            for (int i = 0; i < _gain.Length; i++)
            {
                float d = _target[i] - _gain[i];
                _gain[i] = d > step ? _gain[i] + step : d < -step ? _gain[i] - step : _target[i];
            }

            float want = _duckHold > 0f ? MusicPlan.DuckGain : 1f;
            _duckHold = _duckHold > dt ? _duckHold - dt : 0f;
            float tau = want < _duck ? DuckAttackTau : DuckReleaseTau;
            _duck += (want - _duck) * (1f - (float)Math.Exp(-dt / tau));
        }

        /// <summary>Gain thực của khe sau duck (đưa thẳng vào SampleLoop.Set).</summary>
        public float Gain(int track) => _gain[track] * _duck;

        /// <summary>Gain đích của khe (0 là khe không dùng ở pha này).</summary>
        public float Target(int track) => _target[track];

        /// <summary>Khe cần có vòng phát (đang hoặc sắp nghe thấy); false và gần 0 thì thả vòng về kho.</summary>
        public bool Wanted(int track) => _target[track] > 0f || _gain[track] > Silent;

        /// <summary>
        /// Gọi mỗi khung: true đúng một lần khi tới lịch tiếng dâng (rồi tự hẹn lần sau). Chỉ hẹn khi đang đánh/sảnh và nhạc bật;
        /// <paramref name="rnd01"/> là số ngẫu nhiên [0,1) của người gọi (Core không giữ PRNG).
        /// </summary>
        public bool SwellDue(double now, double rnd01)
        {
            if (!_enabled || Phase == MusicPhase.None || Phase == MusicPhase.Ended)
            {
                _nextSwell = -1;
                return false;
            }

            if (_nextSwell < 0)
            {
                _nextSwell = now + MusicPlan.SwellDelay(Phase, rnd01);
                return false;
            }

            if (now < _nextSwell) return false;
            _nextSwell = -1;
            return true;
        }
    }
}
