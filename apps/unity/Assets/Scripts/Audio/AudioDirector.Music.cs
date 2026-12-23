// A10 / B-AUD-14: cầu nối cảnh → nhạc nền. Mỗi khung đọc pha và zone.shrinking của phòng trận để đặt pha nhạc (AudioEngine.Music.cs);
// khi pha chuyển battle → ended thì phát stinger thắng/thua (mình thắng khi winner là id của mình hoặc phe của mình).
// Hook: LateUpdate → MusicLateUpdate (AudioDirector.cs). TS: Soundscape.tsx dòng 723 (music.step với BattleCue).
using TenTides.Core.Audio;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioDirector
    {
        /// <summary>Chờ tối đa từng ấy giây sau khi hết trận cho `winner` tới (đồng bộ schema) rồi coi như không ai thắng.</summary>
        private const float StingerWinnerWait = 1f;

        private string _musicPrevPhase = "";
        private bool _musicStingerPending;
        private float _musicEndedAt;

        private void MusicLateUpdate()
        {
            IslandState st = netClient != null && netClient.Room != null ? netClient.Room.State : null;
            if (st == null || st.mode != "battle")
            {
                audioEngine.SetMusicPhase(MusicPhase.None);
                _musicPrevPhase = "";
                _musicStingerPending = false;
                return;
            }

            string phase = st.phase ?? "";
            audioEngine.SetMusicPhase(MusicPlan.PhaseOf(phase, st.zone != null && st.zone.shrinking));

            if (phase == "ended" && _musicPrevPhase == "battle")
            {
                _musicStingerPending = true;
                _musicEndedAt = Time.unscaledTime;
            }
            else if (phase != "ended")
            {
                _musicStingerPending = false;
            }

            _musicPrevPhase = phase;
            if (!_musicStingerPending) return;

            bool haveWinner = !string.IsNullOrEmpty(st.winner);
            if (!haveWinner && Time.unscaledTime - _musicEndedAt < StingerWinnerWait) return;

            _musicStingerPending = false;
            string myId = netClient.MyPlayerId;
            string myTeam = netClient.TryGetMyServerPlayer(out PlayerState me) && me != null ? me.team : "";
            audioEngine.PlayMusicStinger(MusicPlan.IsWin(st.winner, myId, myTeam));
        }
    }
}
