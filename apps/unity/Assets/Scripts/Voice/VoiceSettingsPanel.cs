using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace TenTides.Voice
{
    /// <summary>
    /// Bảng cài đặt giọng nói (phím F8): bật/tắt, mở micro luôn, đổi phím nói và phím bộ đàm, âm lượng giọng nói, chọn micro với
    /// thanh mức, và danh sách người trong phòng để tắt tiếng / chỉnh âm lượng từng người. Cài đặt lưu qua <see cref="VoiceSettingsStore"/>.
    /// Mở bảng thì thả chuột; đóng thì khoá chuột lại nếu trước đó đang khoá.
    /// </summary>
    // TS: apps/client/src/game/voice/VoiceChat.tsx dòng 100–194 (KeyButton, VoiceSettingsSection, MuteList)
    public sealed class VoiceSettingsPanel : MonoBehaviour
    {
        public const string UxmlResource = "Voice/VoiceSettings";
        public const int SortingOrder = 70;

        private enum Capture { None, Ptt, Radio }

        private VoiceController _controller;
        private VoiceSettingsStore _store;
        private UIDocument _doc;
        private PanelSettings _panel;
        private VisualElement _root;
        private Toggle _enabled, _openMic;
        private Button _pttKey, _radioKey, _micPrev, _micNext, _defaults, _close;
        private Slider _volume;
        private Label _volValue, _micName, _error, _peersTitle;
        private VisualElement _body, _levelFill;
        private ScrollView _peers;
        private Capture _capture;
        private bool _open;
        private bool _wasLocked;
        private bool _syncing;
        private string _peerSig = "";
        private double _nextPeers;

        public bool IsOpen => _open;
        public VisualElement Root => _root;

        public void Bind(VoiceController controller)
        {
            _controller = controller;
            Bind(controller.Settings);
        }

        /// <summary>Gắn với kho cài đặt (dùng cho ảnh kiểm / test khi không có VoiceController).</summary>
        public void Bind(VoiceSettingsStore store)
        {
            if (_store != null) _store.Changed -= SyncFromSettings;
            _store = store;
            _store.Changed += SyncFromSettings;
        }

        private void OnDestroy()
        {
            if (_store != null) _store.Changed -= SyncFromSettings;
            if (_open) SetCursor(false);
            VoiceController.KeyCaptureActive = false;
            if (_panel != null) Destroy(_panel);
        }

        // ------------------------------------------------------------------------------------------ mở / đóng

        public void Toggle()
        {
            if (_open) Close();
            else Open();
        }

        public void Open()
        {
            EnsureUi();
            if (_root == null) return;
            _open = true;
            _root.style.display = DisplayStyle.Flex;
            SyncFromSettings();
            RebuildPeers(true);
            _controller?.EnsureMic();
            SetCursor(true);
        }

        public void Close()
        {
            CancelCapture();
            _open = false;
            if (_root != null) _root.style.display = DisplayStyle.None;
            SetCursor(false);
        }

        private void SetCursor(bool open)
        {
            if (open)
            {
                _wasLocked = Cursor.lockState == CursorLockMode.Locked;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (_wasLocked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                _wasLocked = false;
            }
        }

        // ------------------------------------------------------------------------------------------ giao diện

        private void EnsureUi()
        {
            if (_root != null) return;
            VisualTreeAsset tree = Resources.Load<VisualTreeAsset>(UxmlResource);
            if (tree == null)
            {
                Debug.LogWarning("[Voice] Không nạp được Resources/" + UxmlResource + ".uxml; không mở được cài đặt giọng nói.");
                return;
            }
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.name = "VoiceSettingsPanel";
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panel.referenceResolution = new Vector2Int(1920, 1080);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panel.match = 0.5f;
            _panel.sortingOrder = SortingOrder;
            // PanelSettings tạo bằng mã không có theme nên cần gắn theme mặc định (assembly không tham chiếu TenTides.UI.Frame).
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("TenTidesTheme");
            var go = new GameObject("VoiceSettingsUI");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _doc = go.AddComponent<UIDocument>();
            _doc.panelSettings = _panel;
            _doc.visualTreeAsset = tree;
            go.SetActive(true);
            // Gốc UIDocument (sortingOrder 70 > HUD 50) mặc định PickingMode.Position phủ toàn màn hình nên sẽ nuốt hết chuột của HUD (như menu mua) kể cả khi bảng đóng.
            if (_doc.rootVisualElement != null) _doc.rootVisualElement.pickingMode = PickingMode.Ignore;
            BindRoot(_doc.rootVisualElement);
            if (Application.isPlaying) _doc.rootVisualElement.style.unityFontDefinition = new StyleFontDefinition(VoiceIcons.UiFont);
            _root.style.display = DisplayStyle.None;
        }

        /// <summary>Gắn các phần tử của bảng (gọi sau khi UXML đã nạp). Cũng dùng cho ảnh kiểm.</summary>
        public void BindRoot(VisualElement rootElement)
        {
            _root = rootElement.Q<VisualElement>("vs-root") ?? rootElement;
            _enabled = _root.Q<Toggle>("vs-enabled");
            _openMic = _root.Q<Toggle>("vs-openmic");
            _pttKey = _root.Q<Button>("vs-ptt-key");
            _radioKey = _root.Q<Button>("vs-radio-key");
            _volume = _root.Q<Slider>("vs-volume");
            _volValue = _root.Q<Label>("vs-vol-value");
            _micName = _root.Q<Label>("vs-mic-name");
            _micPrev = _root.Q<Button>("vs-mic-prev");
            _micNext = _root.Q<Button>("vs-mic-next");
            _error = _root.Q<Label>("vs-error");
            _peersTitle = _root.Q<Label>("vs-peers-title");
            _peers = _root.Q<ScrollView>("vs-peers");
            _defaults = _root.Q<Button>("vs-defaults");
            _close = _root.Q<Button>("vs-close");
            _body = _root.Q<VisualElement>("vs-body");
            _levelFill = _root.Q<VisualElement>("vs-level-fill");
            VisualElement track = _root.Q<VisualElement>("vs-level");
            if (track != null) track.style.backgroundColor = new Color(0.24f, 0.27f, 0.29f, 1f);

            SetText("vs-title", "voice.settings.title");
            SetText("vs-ptt-label", "voice.settings.pttKey");
            SetText("vs-radio-label", "voice.settings.radioKey");
            SetText("vs-vol-label", "voice.settings.volume");
            SetText("vs-mic-label", "voice.settings.mic");
            SetText("vs-level-label", "voice.settings.micLevel");
            if (_peersTitle != null) _peersTitle.text = VoiceText.Get("voice.settings.peers");
            if (_enabled != null) _enabled.text = VoiceText.Get("voice.settings.enable");
            if (_openMic != null) _openMic.text = VoiceText.Get("voice.settings.openMic");
            if (_defaults != null) _defaults.text = VoiceText.Get("voice.settings.defaults");
            if (_close != null) _close.text = VoiceText.Get("common.action.close");

            _enabled?.RegisterValueChangedCallback(e => { if (!_syncing) _store.Update(s => s.enabled = e.newValue); });
            _openMic?.RegisterValueChangedCallback(e => { if (!_syncing) _store.Update(s => s.openMic = e.newValue); });
            _volume?.RegisterValueChangedCallback(e => { if (!_syncing) _store.Update(s => s.volume = Mathf.Round(e.newValue * 20f) / 20f); });
            if (_pttKey != null) _pttKey.clicked += () => BeginCapture(Capture.Ptt);
            if (_radioKey != null) _radioKey.clicked += () => BeginCapture(Capture.Radio);
            if (_micPrev != null) _micPrev.clicked += () => StepMic(-1);
            if (_micNext != null) _micNext.clicked += () => StepMic(1);
            if (_defaults != null) _defaults.clicked += () => _store.ResetKeysAndVolume();
            if (_close != null) _close.clicked += Close;
            SyncFromSettings();
        }

        private void SetText(string name, string key)
        {
            Label l = _root.Q<Label>(name);
            if (l != null) l.text = VoiceText.Get(key);
        }

        /// <summary>Đưa giá trị cài đặt lên các điều khiển.</summary>
        public void SyncFromSettings()
        {
            if (_root == null || _store == null) return;
            VoiceSettings s = _store.Current;
            _syncing = true;
            try
            {
                _enabled?.SetValueWithoutNotify(s.enabled);
                _openMic?.SetValueWithoutNotify(s.openMic);
                _volume?.SetValueWithoutNotify(s.volume);
                if (_volValue != null) _volValue.text = s.volume <= 0f ? VoiceText.Get("common.label.off") : Mathf.RoundToInt(s.volume * 100f) + "%";
                if (_body != null) _body.style.display = s.enabled ? DisplayStyle.Flex : DisplayStyle.None;
                if (_pttKey != null && _capture != Capture.Ptt) _pttKey.text = VoiceKeys.Label(s.pttKey);
                if (_radioKey != null && _capture != Capture.Radio) _radioKey.text = VoiceKeys.Label(s.radioKey);
                if (_micName != null) _micName.text = string.IsNullOrEmpty(s.micDevice) ? VoiceText.Get("voice.settings.micDefault") : s.micDevice;
            }
            finally
            {
                _syncing = false;
            }
        }

        // ------------------------------------------------------------------------------------------ đổi phím

        private void BeginCapture(Capture which)
        {
            CancelCapture();
            _capture = which;
            VoiceController.KeyCaptureActive = true;
            Button b = which == Capture.Ptt ? _pttKey : _radioKey;
            if (b != null)
            {
                b.text = VoiceText.Get("voice.settings.pressKey");
                b.AddToClassList("vs-key--wait");
            }
        }

        /// <summary>Hiện trạng thái đang chờ phím (ảnh kiểm).</summary>
        public void ShowCaptureState(bool radio) => BeginCapture(radio ? Capture.Radio : Capture.Ptt);

        private void CancelCapture()
        {
            if (_capture == Capture.None) return;
            _capture = Capture.None;
            VoiceController.KeyCaptureActive = false;
            _pttKey?.RemoveFromClassList("vs-key--wait");
            _radioKey?.RemoveFromClassList("vs-key--wait");
            SyncFromSettings();
        }

        /// <summary>Gán phím vừa bấm cho ô đang chờ. Trả true nếu đã dùng phím đó.</summary>
        public bool TryAssignKey(Key key)
        {
            if (_capture == Capture.None) return false;
            if (key == Key.Escape)
            {
                CancelCapture();
                return true;
            }
            string code = VoiceKeys.ToCode(key);
            if (string.IsNullOrEmpty(code)) return false;
            Capture which = _capture;
            CancelCapture();
            _store.Update(s =>
            {
                if (which == Capture.Ptt) s.pttKey = code;
                else s.radioKey = code;
            });
            return true;
        }

        // ------------------------------------------------------------------------------------------ micro

        private void StepMic(int dir)
        {
            string[] devs = UnityMicCapture.Devices();
            // Mục 0 = mặc định hệ thống, các mục sau là thiết bị.
            int count = devs.Length + 1;
            int cur = Array.IndexOf(devs, _store.Current.micDevice) + 1;
            int next = ((cur + dir) % count + count) % count;
            string pick = next == 0 ? "" : devs[next - 1];
            _store.Update(s => s.micDevice = pick);
        }

        // ------------------------------------------------------------------------------------------ danh sách người

        private void RebuildPeers(bool force)
        {
            if (_peers == null || _controller == null || _controller.Port == null) return;
            var players = new List<VoicePlayer>();
            _controller.Port.GetPlayers(players);
            string me = _controller.Port.MyId;
            players.RemoveAll(p => p.Bot || p.Id == me || !p.Connected);
            players.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            VoiceSettings s = _store.Current;
            var sig = new System.Text.StringBuilder();
            foreach (VoicePlayer p in players) sig.Append(p.Id).Append(':').Append(s.IsMuted(p.Id) ? 'm' : 'u').Append(s.PeerVolume(p.Id)).Append(';');
            string signature = sig.ToString();
            if (!force && signature == _peerSig) return;
            _peerSig = signature;
            PopulatePeers(players, s);
        }

        /// <summary>Dựng danh sách người trong phòng (tách riêng cho ảnh kiểm).</summary>
        public void PopulatePeers(IReadOnlyList<VoicePlayer> players, VoiceSettings s)
        {
            if (_peers == null) return;
            _peers.Clear();
            if (players.Count == 0)
            {
                var none = new Label(VoiceText.Get("voice.settings.nobody"));
                none.AddToClassList("vs-none");
                _peers.Add(none);
                return;
            }
            foreach (VoicePlayer p in players)
            {
                string id = p.Id;
                bool muted = s.IsMuted(id);
                var row = new VisualElement();
                row.AddToClassList("vs-peer");
                var dot = new VisualElement { name = "talk-" + id };
                dot.AddToClassList("vs-peer__talk");
                var name = new Label(p.Name);
                name.AddToClassList("vs-peer__name");
                var mute = new Button { text = VoiceText.Get(muted ? "voice.settings.unmute" : "voice.settings.mute") };
                mute.tooltip = mute.text;
                mute.AddToClassList("vs-peer__mute");
                if (muted) mute.AddToClassList("vs-peer__mute--on");
                mute.clicked += () => _store.ToggleMuted(id);
                var vol = new Slider(0f, VoiceConstants.MaxVolume) { value = s.PeerVolume(id) };
                vol.AddToClassList("vs-peer__volume");
                vol.AddToClassList("vs-slider");
                vol.SetEnabled(!muted);
                vol.RegisterValueChangedCallback(e => _store.SetPeerVolume(id, Mathf.Round(e.newValue * 20f) / 20f));
                row.Add(dot);
                row.Add(name);
                row.Add(mute);
                row.Add(vol);
                _peers.Add(row);
            }
        }

        // ------------------------------------------------------------------------------------------ mỗi khung

        private void Update()
        {
            if (!_open || _root == null) return;
            Keyboard kb = Keyboard.current;
            if (_capture != Capture.None && kb != null)
            {
                foreach (var key in kb.allKeys)
                {
                    if (key.wasPressedThisFrame && TryAssignKey(key.keyCode)) break;
                }
            }
            else if (kb != null && kb[Key.Escape].wasPressedThisFrame)
            {
                Close();
                return;
            }

            if (_controller == null) return;
            SetMicLevel(_controller.Mic.LastLevel);
            if (_error != null) _error.text = _controller.MicError;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= _nextPeers)
            {
                _nextPeers = now + 0.5;
                RebuildPeers(false);
            }
            UpdateTalkDots();
        }

        /// <summary>Vẽ thanh mức micro từ RMS (thang căn cho giọng nói thường: RMS 0.1 ≈ đầy).</summary>
        public void SetMicLevel(float rms)
        {
            if (_levelFill == null) return;
            float lvl = Mathf.Clamp01(rms * 10f);
            VisualElement track = _levelFill.parent;
            float full = track != null && track.layout.width > 1f ? track.layout.width : 300f;
            _levelFill.style.width = full * lvl;
            _levelFill.style.height = 8f;
            _levelFill.style.backgroundColor = new Color(0.47f, 0.86f, 0.51f, 1f);
        }

        private void UpdateTalkDots()
        {
            if (_peers == null || _controller.Session == null) return;
            _peers.Query<VisualElement>(className: "vs-peer__talk").ForEach(d =>
            {
                string id = d.name.Length > 5 ? d.name.Substring(5) : "";
                bool on = _controller.Session.IsTalking(id) && !_store.Current.IsMuted(id);
                d.EnableInClassList("vs-peer__talk--on", on);
            });
        }
    }
}
