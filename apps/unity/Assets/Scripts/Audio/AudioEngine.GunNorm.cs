// AUD-FIX: chuẩn độ to các biến thể mẫu của cùng một khẩu. Đo bằng PCM (SampleLoudness): m416 xen kẽ gun_556_427596 (RMS
// 150 ms đầu −6,9 dB) và gun_556_427598 (−14,4 dB) nên hai phát liền nhau lệch 7,7 dB; awm (−4,8 / −6,6 / −13,1), s686 (−9,6 /
// −16,2 / −17,7), ump45 (−6,9…−14,2) cũng vậy. Mỗi mẫu được nhân về mức trung bình (dB) của bộ mẫu khẩu đó (độ to chung giữ
// nguyên), kẹp ±8 dB. Bộ mẫu lấy đúng như PickGunshotClip (AudioEngine.cs).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        /// <summary>Hệ số chuẩn độ to lớn nhất / nhỏ nhất cho một mẫu (±8 dB).</summary>
        public const float GunNormMaxGain = 2.5f;
        public const float GunNormMinGain = 0.4f;

        private readonly Dictionary<(string, int[]), Vector2> _gunNormMean = new Dictionary<(string, int[]), Vector2>();

        /// <summary>Bộ mẫu (nhóm + id) mà PickGunshotClip dùng cho khẩu này.</summary>
        internal static void GunSampleSet(string weaponId, string cls, bool suppressed, bool distant, out string group, out int[] ids)
        {
            bool small = cls == "pistol" || cls == "smg";
            if (suppressed)
            {
                group = "gun_suppressed";
                ids = small ? SmallSuppressedIds : RifleSuppressedIds;
                return;
            }
            if (distant)
            {
                group = "gun_distant";
                ids = small ? SmallDistantIds : (cls == "sniper" || cls == "dmr" ? SniperDistantIds : RifleDistantIds);
                return;
            }
            ids = null;
            switch (weaponId)
            {
                case "p92":
                case "vector": group = "gun_9mm"; return;
                case "deagle": group = "gun_magnum"; return;
                case "ump45": group = "gun_45"; return;
                case "m416": group = "gun_556"; ids = M416Ids; return;
                case "scar": group = "gun_556"; ids = ScarIds; return;
                case "m249":
                case "minigun": group = "gun_556"; return;
                case "akm":
                case "dp28": group = "gun_762"; ids = AkmIds; return;
                case "sks": group = "gun_762"; ids = SksIds; return;
                case "s686":
                case "s1897": group = "gun_12g"; return;
                case "kar98k": group = "gun_bolt"; ids = Kar98Ids; return;
                case "awm": group = "gun_bolt"; ids = AwmIds; return;
            }
            switch (cls)
            {
                case "pistol": group = "gun_9mm"; return;
                case "smg": group = "gun_45"; return;
                case "shotgun": group = "gun_12g"; return;
                case "dmr": group = "gun_762"; return;
                case "sniper": group = "gun_bolt"; return;
                case "launcher": group = "gun_cannon"; return;
                default: group = "gun_556"; return;
            }
        }

        /// <summary>
        /// Hệ số nhân cho mẫu `clip` để độ to phần đầu bằng trung bình (dB) bộ mẫu của khẩu (1 nếu không đo được). Áp bằng
        /// GunLayerSpec.HostGain trong GunLayerFx (không qua AudioSource.volume vốn bị kẹp ở 1, không nhân lớp cơ khí / thump).
        /// </summary>
        public float GunNormGain(AudioClip clip, string weaponId, string cls, bool suppressed, bool distant)
        {
            if (clip == null || _bank == null) return 1f;
            float db = SampleLoudness.Shared.AttackDb(clip);
            if (float.IsNaN(db)) return 1f;
            string c = cls ?? "ar";
            GunSampleSet(weaponId ?? string.Empty, c, suppressed, distant, out string group, out int[] ids);
            if (!_gunNormMean.TryGetValue((group, ids), out Vector2 stat))
            {
                if (!TryMeanAttackDb(group, ids, out float mean, out float minDb)) return 1f;
                stat = new Vector2(mean, minDb);
                _gunNormMean[(group, ids)] = stat;
            }
            return Mathf.Clamp(Mathf.Pow(10f, (stat.x - db) / 20f), GunNormMinGain, GunNormMaxGain);
        }

        private bool TryMeanAttackDb(string group, int[] ids, out float mean, out float minDb)
        {
            mean = 0f;
            minDb = float.PositiveInfinity;
            IReadOnlyList<SampleVariant> entries = _bank.GetGroupEntries(group);
            int n = 0;
            double sum = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                SampleVariant v = entries[i];
                if (v.Clip == null || (ids != null && Array.IndexOf(ids, v.Id) < 0)) continue;
                float db = SampleLoudness.Shared.AttackDb(v.Clip);
                if (float.IsNaN(db)) return false; // chưa nạp đủ: lần sau tính lại
                sum += db;
                if (db < minDb) minDb = db;
                n++;
            }
            if (n == 0) return false;
            mean = (float)(sum / n);
            return true;
        }
    }
}
