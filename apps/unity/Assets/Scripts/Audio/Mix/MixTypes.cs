// Kiểu chung của lớp trộn âm (B-AUD-12/13/15): 6 môi trường vang, tên snapshot mở rộng, tuỳ chọn bật/tắt từng phần.
using TenTides.Core.Audio;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    /// <summary>Môi trường vang của người nghe: 5 loại K6 (Core Acoustic) + hầm (dò mái/tường cũ của AudioEngine).</summary>
    public enum MixEnv
    {
        Open = 0,
        Hilltop = 1,
        Forest = 2,
        Urban = 3,
        Indoor = 4,
        Tunnel = 5,
    }

    /// <summary>Tên snapshot trong TenTides.mixer cho từng môi trường (thường và khi ngắm).</summary>
    public static class MixSnapshotNames
    {
        public const int EnvCount = 6;

        /// <summary>Snapshot thường theo thứ tự MixEnv (Open dùng lại "Outdoor" có sẵn).</summary>
        public static readonly string[] Normal = { "Outdoor", "Hilltop", "Forest", "Urban", "Indoor", "Tunnel" };

        /// <summary>Snapshot khi ngắm (ADS: nền môi trường lùi xuống) theo thứ tự MixEnv.</summary>
        public static readonly string[] Ads = { "Outdoor_ADS", "Hilltop_ADS", "Forest_ADS", "Urban_ADS", "Indoor_ADS", "Tunnel_ADS" };

        public const string Stunned = "Stunned";
        public const string Underwater = "Underwater";

        /// <summary>Snapshot mới do AudioMixBuilder thêm; thiếu thì dùng snapshot dự phòng (Outdoor).</summary>
        public static bool IsExtended(MixEnv env) => env == MixEnv.Hilltop || env == MixEnv.Forest || env == MixEnv.Urban;

        /// <summary>Snapshot dự phòng khi mixer chưa dựng lại (thiếu Hilltop/Forest/Urban).</summary>
        public static MixEnv Fallback(MixEnv env) => IsExtended(env) ? MixEnv.Open : env;
    }

    /// <summary>Luật chọn môi trường người nghe từ hai nguồn dò.</summary>
    public static class MixEnvRules
    {
        /// <summary>Đổi loại K6 sang MixEnv.</summary>
        public static MixEnv FromAcoustic(Acoustic a)
        {
            switch (a)
            {
                case Acoustic.Hilltop: return MixEnv.Hilltop;
                case Acoustic.Forest: return MixEnv.Forest;
                case Acoustic.Urban: return MixEnv.Urban;
                case Acoustic.Indoor: return MixEnv.Indoor;
                default: return MixEnv.Open;
            }
        }

        /// <summary>Đổi môi trường 3 loại cũ (Outdoor/Indoor/Tunnel) sang MixEnv.</summary>
        public static MixEnv FromLegacy(AcousticEnvironment e)
        {
            switch (e)
            {
                case AcousticEnvironment.Indoor: return MixEnv.Indoor;
                case AcousticEnvironment.Tunnel: return MixEnv.Tunnel;
                default: return MixEnv.Open;
            }
        }

        /// <summary>
        /// Gộp dò mái/tường tại đúng chỗ đứng (cũ, 0,15 s/lần) với ô K6 6 m (nhớ 15 s). Dò cũ thấy hầm hay trong nhà thì tin
        /// nó (chính xác theo vị trí); ô K6 nói trong nhà mà dò cũ thấy trời trống thì coi là phố (ô đo ở điểm khác trong ô).
        /// Không có ô K6 (ngoài trận, chưa dò) thì dùng dò cũ.
        /// </summary>
        public static MixEnv Resolve(AcousticEnvironment legacy, Acoustic? k6)
        {
            if (legacy == AcousticEnvironment.Tunnel) return MixEnv.Tunnel;
            if (legacy == AcousticEnvironment.Indoor) return MixEnv.Indoor;
            if (!k6.HasValue) return MixEnv.Open;
            MixEnv e = FromAcoustic(k6.Value);
            return e == MixEnv.Indoor ? MixEnv.Urban : e;
        }
    }

    /// <summary>
    /// Bật/tắt từng phần của lớp trộn. Trong trận tất cả bật; AudioEngine.InitializeForTesting tắt hết (test cũ giữ nguyên hành vi),
    /// test mới tự bật phần mình cần.
    /// </summary>
    public sealed class AudioMixOptions
    {
        /// <summary>Trộn nhiều snapshot có trọng số theo môi trường (B-AUD-12).</summary>
        public bool Snapshots = true;
        /// <summary>Dò ô môi trường K6 quanh người nghe / chỗ bắn.</summary>
        public bool EnvironmentProbe = true;
        /// <summary>Tiếng dội vách / "ùng" trong nhà theo môi trường chỗ bắn (guns.ts 6b–6c).</summary>
        public bool Reflections = true;
        /// <summary>Cửa sổ độ to kiểu HDR + nâng ưu tiên tiếng gần (B-AUD-13a).</summary>
        public bool LoudnessWindow = true;
        /// <summary>Chặn đỉnh cuối trên AudioListener (B-AUD-13c).</summary>
        public bool Limiter = true;
        /// <summary>Theo tuỳ chọn người chơi "ù tai" (AudioMixPrefs.Tinnitus). Tắt: luôn cho phát như trước.</summary>
        public bool TinnitusPref = true;

        public static AudioMixOptions Defaults() => new AudioMixOptions();

        public static AudioMixOptions AllOff() => new AudioMixOptions
        {
            Snapshots = false,
            EnvironmentProbe = false,
            Reflections = false,
            LoudnessWindow = false,
            Limiter = false,
            TinnitusPref = false,
        };
    }

    /// <summary>Tuỳ chọn người chơi của lớp trộn (lưu PlayerPrefs; màn Cài đặt gắn sau, chuỗi ở Localization/pending/aud-mix.csv).</summary>
    public static class AudioMixPrefs
    {
        public const string TinnitusKey = "tt_audio_tinnitus";

        private static int _tinnitus = -1;

        /// <summary>Ù tai sau nổ rất gần (mặc định bật). Tắt thì vẫn nghe bí tiếng (snapshot Stunned) nhưng không có tiếng rít.</summary>
        public static bool Tinnitus
        {
            get
            {
                if (_tinnitus < 0) _tinnitus = PlayerPrefs.GetInt(TinnitusKey, 1) != 0 ? 1 : 0;
                return _tinnitus == 1;
            }
            set
            {
                _tinnitus = value ? 1 : 0;
                PlayerPrefs.SetInt(TinnitusKey, _tinnitus);
            }
        }

        /// <summary>Đặt giá trị chỉ trong bộ nhớ (test), không ghi PlayerPrefs. null: đọc lại từ PlayerPrefs.</summary>
        public static void OverrideForTesting(bool? value)
        {
            _tinnitus = value.HasValue ? (value.Value ? 1 : 0) : -1;
        }
    }
}
