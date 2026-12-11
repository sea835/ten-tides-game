// AUD-FIX → AUD-OVERHAUL: chuẩn độ to mẫu súng. Wave K chuẩn mỗi mẫu về trung bình bộ mẫu của khẩu (vì khẩu xoay vòng 2–4 mẫu
// lệch nhau tới 7,7 dB). Nay mỗi khẩu chỉ còn MỘT mẫu (Guns/GunSampleTable.cs) nên chuẩn về một mốc chung theo lớp
// (thân −10 dB, xa −15 dB, giảm thanh −12 dB, RMS 150 ms đầu): mẫu ghi to / nhỏ không còn quyết khẩu nào to hơn, GunSound.Mix
// (độ to theo nhóm súng, port guns.ts) quyết. Kẹp ±8 dB như cũ. m416: 427596 (−6,5 dB) → ×0,67; trước đây trung bình bộ
// mẫu m416 là −10,7 dB nên mức nghe của m416 gần như giữ nguyên.
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        /// <summary>Hệ số chuẩn độ to lớn nhất / nhỏ nhất cho một mẫu (±8 dB).</summary>
        public const float GunNormMaxGain = 2.5f;
        public const float GunNormMinGain = 0.4f;

        /// <summary>Mốc độ to (dB, RMS 150 ms đầu) cho lớp thân / xa / giảm thanh.</summary>
        public static float GunNormTargetDb(bool suppressed, bool distant)
        {
            if (suppressed) return GunSampleTable.SuppressedTargetDb;
            return distant ? GunSampleTable.FarTargetDb : GunSampleTable.BodyTargetDb;
        }

        /// <summary>
        /// Hệ số nhân cho mẫu `clip` để độ to phần đầu bằng mốc của lớp (1 nếu không đo được). Áp bằng GunLayerSpec.HostGain
        /// trong GunLayerFx (không qua AudioSource.volume vốn bị kẹp ở 1, không nhân lớp cơ khí / thump).
        /// `weaponId`, `cls` giữ cho tương thích (mốc không còn phụ thuộc khẩu).
        /// </summary>
        public float GunNormGain(AudioClip clip, string weaponId, string cls, bool suppressed, bool distant)
        {
            if (clip == null || _bank == null) return 1f;
            float db = SampleLoudness.Shared.AttackDb(clip);
            if (float.IsNaN(db)) return 1f;
            return Mathf.Clamp(Mathf.Pow(10f, (GunNormTargetDb(suppressed, distant) - db) / 20f), GunNormMinGain, GunNormMaxGain);
        }
    }
}
