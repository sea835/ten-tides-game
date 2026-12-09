using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>Âm lượng riêng của một người (ngoài tắt tiếng). Chỉ có ở bản Unity; bản web chỉ có tắt tiếng.</summary>
    [Serializable]
    public sealed class VoicePeerVolume
    {
        public string id = "";
        public float volume = 1f;
    }

    /// <summary>
    /// Cài đặt giọng nói của người chơi, lưu PlayerPrefs dạng JSON. Khớp voiceSettings.ts: bật/tắt, mở micro luôn, phím nói
    /// (mã KeyboardEvent.code như bản web), phím bộ đàm, âm lượng 0–1.5, danh sách tắt tiếng; thêm chọn micro và âm lượng từng người.
    /// </summary>
    // TS: apps/client/src/game/voice/voiceSettings.ts dòng 5–23
    [Serializable]
    public sealed class VoiceSettings
    {
        /// <summary>Tắt hẳn: không nối với ai, không nghe ai.</summary>
        public bool enabled = true;
        /// <summary>Mở micro luôn (tự phát khi có tiếng nói); tắt thì phải giữ phím để nói.</summary>
        public bool openMic;
        /// <summary>Mã phím (KeyboardEvent.code) giữ để nói với người xung quanh.</summary>
        public string pttKey = VoiceConstants.DefaultPttKey;
        /// <summary>Mã phím giữ để nói qua bộ đàm với đồng đội.</summary>
        public string radioKey = VoiceConstants.DefaultRadioKey;
        /// <summary>Âm lượng giọng người khác (0–1.5).</summary>
        public float volume = 1f;
        /// <summary>Tên thiết bị micro; rỗng = mặc định của hệ điều hành.</summary>
        public string micDevice = "";
        /// <summary>Id những người đã tắt tiếng.</summary>
        public List<string> muted = new List<string>();
        /// <summary>Âm lượng riêng từng người (mặc định 1 nếu không có).</summary>
        public List<VoicePeerVolume> peerVolumes = new List<VoicePeerVolume>();

        public static VoiceSettings CreateDefault() => new VoiceSettings();

        public bool IsMuted(string id) => id != null && muted.Contains(id);

        /// <summary>Âm lượng riêng của người này (1 nếu chưa đặt).</summary>
        public float PeerVolume(string id)
        {
            for (int i = 0; i < peerVolumes.Count; i++)
            {
                if (peerVolumes[i].id == id) return peerVolumes[i].volume;
            }
            return 1f;
        }

        /// <summary>Đặt lại giá trị về khoảng hợp lệ và bỏ phần tử rác (đọc từ PlayerPrefs có thể hỏng).</summary>
        public void Clamp()
        {
            if (string.IsNullOrEmpty(pttKey)) pttKey = VoiceConstants.DefaultPttKey;
            if (string.IsNullOrEmpty(radioKey)) radioKey = VoiceConstants.DefaultRadioKey;
            volume = ClampFinite(volume, 0f, VoiceConstants.MaxVolume, 1f);
            micDevice = micDevice ?? "";
            if (muted == null) muted = new List<string>();
            muted.RemoveAll(m => string.IsNullOrEmpty(m));
            if (muted.Count > VoiceConstants.MaxMuted) muted.RemoveRange(VoiceConstants.MaxMuted, muted.Count - VoiceConstants.MaxMuted);
            if (peerVolumes == null) peerVolumes = new List<VoicePeerVolume>();
            peerVolumes.RemoveAll(p => p == null || string.IsNullOrEmpty(p.id));
            if (peerVolumes.Count > VoiceConstants.MaxMuted) peerVolumes.RemoveRange(VoiceConstants.MaxMuted, peerVolumes.Count - VoiceConstants.MaxMuted);
            for (int i = 0; i < peerVolumes.Count; i++)
            {
                peerVolumes[i].volume = ClampFinite(peerVolumes[i].volume, 0f, VoiceConstants.MaxVolume, 1f);
            }
        }

        public VoiceSettings Clone() => JsonUtility.FromJson<VoiceSettings>(JsonUtility.ToJson(this));

        private static float ClampFinite(float v, float lo, float hi, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return Mathf.Clamp(v, lo, hi);
        }
    }

    /// <summary>Nơi lưu chuỗi JSON cài đặt (PlayerPrefs ở bản thật, bộ nhớ trong test).</summary>
    public interface IVoiceSettingsStorage
    {
        string Load();
        void Save(string json);
    }

    public sealed class PlayerPrefsVoiceStorage : IVoiceSettingsStorage
    {
        public const string Key = "tentides.voice";
        public string Load() => PlayerPrefs.GetString(Key, "");
        public void Save(string json)
        {
            PlayerPrefs.SetString(Key, json);
            PlayerPrefs.Save();
        }
    }

    public sealed class MemoryVoiceStorage : IVoiceSettingsStorage
    {
        public string Json = "";
        public int Saves;
        public string Load() => Json;
        public void Save(string json)
        {
            Json = json;
            Saves++;
        }
    }

    /// <summary>
    /// Giữ cài đặt hiện hành, báo khi đổi và ghi xuống bộ nhớ. Dùng <see cref="Shared"/> trong game; test tạo riêng với bộ nhớ giả.
    /// </summary>
    public sealed class VoiceSettingsStore
    {
        private static VoiceSettingsStore s_shared;
        private readonly IVoiceSettingsStorage _storage;
        private VoiceSettings _current;

        public static VoiceSettingsStore Shared => s_shared ?? (s_shared = new VoiceSettingsStore(new PlayerPrefsVoiceStorage()));

        public event Action Changed;

        public VoiceSettings Current => _current;

        public VoiceSettingsStore(IVoiceSettingsStorage storage)
        {
            _storage = storage;
            _current = Parse(storage?.Load());
        }

        /// <summary>Đọc JSON; hỏng hoặc rỗng thì dùng mặc định.</summary>
        public static VoiceSettings Parse(string json)
        {
            VoiceSettings s = null;
            if (!string.IsNullOrEmpty(json))
            {
                try { s = JsonUtility.FromJson<VoiceSettings>(json); }
                catch (Exception) { s = null; }
            }
            s = s ?? VoiceSettings.CreateDefault();
            s.Clamp();
            return s;
        }

        /// <summary>Sửa cài đặt trong <paramref name="edit"/>, kẹp lại, lưu, báo thay đổi.</summary>
        public void Update(Action<VoiceSettings> edit)
        {
            VoiceSettings next = _current.Clone();
            edit(next);
            next.Clamp();
            _current = next;
            _storage?.Save(JsonUtility.ToJson(next));
            Changed?.Invoke();
        }

        // TS: apps/client/src/game/voice/voiceSettings.ts dòng 59–62
        public void ToggleMuted(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            Update(s =>
            {
                if (!s.muted.Remove(id)) s.muted.Add(id);
            });
        }

        public void SetPeerVolume(string id, float volume)
        {
            if (string.IsNullOrEmpty(id)) return;
            Update(s =>
            {
                for (int i = 0; i < s.peerVolumes.Count; i++)
                {
                    if (s.peerVolumes[i].id != id) continue;
                    if (Mathf.Abs(volume - 1f) < 0.001f) s.peerVolumes.RemoveAt(i);
                    else s.peerVolumes[i].volume = volume;
                    return;
                }
                if (Mathf.Abs(volume - 1f) >= 0.001f) s.peerVolumes.Add(new VoicePeerVolume { id = id, volume = volume });
            });
        }

        /// <summary>Phím + âm lượng + mở micro luôn về mặc định (nút "mặc định" của bản web); giữ danh sách tắt tiếng.</summary>
        public void ResetKeysAndVolume()
        {
            Update(s =>
            {
                VoiceSettings d = VoiceSettings.CreateDefault();
                s.openMic = d.openMic;
                s.pttKey = d.pttKey;
                s.radioKey = d.radioKey;
                s.volume = d.volume;
            });
        }
    }
}
