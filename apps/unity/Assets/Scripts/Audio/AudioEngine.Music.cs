// A10 / B-AUD-14: nhạc nền trận Battleground. Bảy vòng (music_drone_*, music_drums_*, music_ost_shrink) phát trên Bus.Music, không 3D,
// không che khuất; vòng nào cần ở pha hiện tại thì crossfade 2,5 s vào, vòng hết dùng thì mờ ra rồi trả về kho. Tiếng dâng ngẫu nhiên,
// stinger thắng/thua, hạ nhạc −6 dB khi nổ gần hoặc trúng đạn nặng. Logic chọn lớp/mức/lịch nằm ở Core/Audio/MusicPlan.cs (đã có test).
// Hook: Tick → MusicTick (AudioEngine.cs); PlayExplosion và OnHurtBus → DuckMusic; AudioDirector.Music.cs cấp pha và stinger.
// Phím N bật/tắt nhạc: MatchFlow (ghi GameSettings.musicEnabled → SyncFromGameSettings → bus nhạc; MusicMixer tự thả các vòng khi tắt).
using TenTides.Core.Audio;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        private readonly MusicMixer _music = new MusicMixer();
        private readonly SampleLoop[] _musicLoops = new SampleLoop[MusicTracks.Count];
        // Không tìm lại mẫu mỗi khung khi thư viện chưa có nhóm nhạc (chưa chạy AudioLibrarySync).
        private readonly bool[] _musicMissing = new bool[MusicTracks.Count];
        // PRNG riêng: dùng chung `_rng` của engine thì mỗi Tick lấy một số làm lệch chuỗi chọn biến thể mẫu của mọi âm khác (test đo mix đỏ 0,11 dB).
        private readonly System.Random _musicRng = new System.Random(0x4d55);

        /// <summary>Bộ trộn nhạc (đọc cho test và chẩn đoán).</summary>
        public MusicMixer Music => _music;

        /// <summary>Nhóm stinger gần nhất được yêu cầu (rỗng nếu chưa có).</summary>
        public string LastStingerGroup { get; private set; } = "";

        /// <summary>Số tiếng dâng đã phát.</summary>
        public int MusicSwellCount { get; private set; }

        /// <summary>Vòng đang phát của khe nhạc (null nếu chưa/không phát).</summary>
        public SampleLoop MusicLoop(int track) => _musicLoops[track];

        /// <summary>Đặt pha nhạc (AudioDirector gọi mỗi khung, rẻ khi không đổi).</summary>
        public void SetMusicPhase(MusicPhase phase) => _music.SetPhase(phase);

        /// <summary>Hạ nhạc −6 dB trong `seconds` giây; ≤ 0 thì bỏ qua.</summary>
        public void DuckMusic(float seconds)
        {
            if (seconds > 0f) _music.Duck(seconds);
        }

        /// <summary>Stinger hết trận. Nhạc tắt thì chỉ ghi nhận (LastStingerGroup), không phát.</summary>
        public bool PlayMusicStinger(bool win)
        {
            string group = MusicPlan.StingerGroup(win);
            LastStingerGroup = group;
            if (!_music.Enabled) return false;
            return PlaySample(group, null, MusicPlan.StingerGain, Bus.Music, null, null, VoicePriority.Self);
        }

        private void MusicTick(double now, float dt)
        {
            _music.SetEnabled(musicEnabled && !muted);
            _music.Tick(dt);
            if (_bank == null) return;

            for (int t = 0; t < MusicTracks.Count; t++)
            {
                SampleLoop loop = _musicLoops[t];
                if (loop != null && loop.IsDisposed) loop = _musicLoops[t] = null;

                if (!_music.Wanted(t))
                {
                    if (loop != null)
                    {
                        loop.Stop();
                        _musicLoops[t] = null;
                    }

                    continue;
                }

                if (loop == null && !_musicMissing[t] && _music.Target(t) > 0f)
                {
                    UnityEngine.AudioClip clip = _bank.Pick(MusicTracks.Groups[t]);
                    if (clip == null)
                    {
                        _musicMissing[t] = true;
                        continue;
                    }

                    loop = _musicLoops[t] = CreateProceduralLoop(clip, Bus.Music); // bắt đầu từ mẫu 0: trống và dây trầm cùng pha
                    if (loop == null) continue;
                }

                loop?.Set(_music.Gain(t)); // không vị trí → spatialBlend 0, không che khuất
            }

            if (_music.SwellDue(now, _musicRng.NextDouble()))
            {
                MusicSwellCount++;
                PlaySample(MusicTracks.Swell, null, MusicPlan.SwellGain * MusicPlan.Level(_music.Phase), Bus.Music, null, null, VoicePriority.Combat);
            }
        }
    }
}
