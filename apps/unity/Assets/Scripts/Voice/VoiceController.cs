using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Audio;
using TenTides.Core.Protocol;
using TenTides.CommsView;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Voice
{
    /// <summary>
    /// Giọng nói trong trận, tương thích bản web (cùng phòng nói chuyện được): nối phòng Colyseus, giữ phím để nói / bộ đàm,
    /// thu micro, chạy <see cref="VoiceSession"/> (bắt tay WebRTC nối lưới) và báo ai đang nói cho HUD, biểu tượng trên đầu.
    /// Chỉ gửi tiếng khi đang giữ phím nói (hoặc mở micro luôn mà có tiếng nói): ngoài ra track gửi tắt và không đẩy mẫu nào.
    /// Tạo tự động khi vào cảnh có NetClient (xem <c>VoiceBootstrap</c> trong TenTides.Voice.WebRtc), không cần sửa cảnh.
    /// </summary>
    // TS: apps/client/src/game/voice/VoiceChat.tsx dòng 20–58 + voiceChat.ts (VoiceChat class)
    [DefaultExecutionOrder(50)]
    public sealed class VoiceController : MonoBehaviour
    {
        public const string RootName = "VoiceChat";
        public const Key SettingsKey = Key.F8;
        private const double SelectIntervalMs = 1000;
        private const double MixIntervalMs = 50;
        private const double ToastMs = 2500;

        public static VoiceController Instance { get; private set; }

        /// <summary>Đang đợi người chơi nhấn phím mới (bảng cài đặt): đừng coi là bấm nói.</summary>
        public static bool KeyCaptureActive;

        /// <summary>Hàm tạo lớp truyền tải (WebRTC). Null = giọng nói không khả dụng (HUD báo lỗi).</summary>
        public Func<IVoiceTransport> TransportFactory;

        private NetClient _net;
        private NetVoiceRoomPort _port;
        private VoiceSettingsStore _settings;
        private VoiceSession _session;
        private readonly VoiceTalkGate _gate = new VoiceTalkGate();
        private readonly UnityMicCapture _mic = new UnityMicCapture();
        private IVoiceTransport _transport;
        private bool _transportFailed;
        private Room<IslandState> _boundRoom;
        private Action _offSignal;
        private Action _offTalk;
        private CommsController _comms;
        private double _nextSelect;
        private double _nextMix;
        private double _nextCommsLookup;
        private double _toastUntil;
        private bool _pttPrev;
        private bool _radioPrev;
        private Key _pttKey, _radioKey;
        private string _pttCode, _radioCode;
        private string _micError = "";
        private bool _hadRoom;
        private readonly Action<float[], int, int, float> _onChunk;

        private AudioSource _squelchSource;
        private readonly AudioClip[] _squelchClips = new AudioClip[2];

        private VoiceHeadsView _heads;
        private VoiceHudView _hud;
        private VoiceSettingsPanel _panel;

        public VoiceController()
        {
            _onChunk = OnMicChunk;
        }

        public VoiceSettingsStore Settings => _settings;
        public VoiceSession Session => _session;
        public IVoiceRoomPort Port => _port;
        public UnityMicCapture Mic => _mic;
        public VoiceTalkGate Gate => _gate;
        public bool Transmitting => _gate.SentOn;
        public bool TransmittingRadio => _gate.SentRadio;

        /// <summary>Tăng mỗi khi trạng thái giọng nói đổi (giao diện vẽ lại khi số này đổi).</summary>
        public int Version { get; private set; }

        /// <summary>Lý do không dùng được micro / giọng nói, hoặc thông báo ngắn (rỗng nếu không có).</summary>
        public string MicError => !string.IsNullOrEmpty(_micError) ? _micError
            : (_transportFailed ? VoiceText.Get("voice.err.noTransport")
            : (Time.realtimeSinceStartupAsDouble * 1000 < _toastUntil ? VoiceText.Get("voice.hud.noMates") : ""));

        /// <summary>Tạo (một lần) đối tượng giọng nói trong cảnh hiện tại.</summary>
        public static VoiceController Ensure(Func<IVoiceTransport> factory)
        {
            if (Instance != null) return Instance;
            var go = new GameObject(RootName);
            VoiceController c = go.AddComponent<VoiceController>();
            c.TransportFactory = factory;
            return c;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _settings = VoiceSettingsStore.Shared;
            _settings.Changed += OnSettingsChanged;
            CacheKeys();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            if (_settings != null) _settings.Changed -= OnSettingsChanged;
            Unbind();
            _session?.Dispose();
            _mic.Stop();
            DisposeTransport();
            Instance = null;
        }

        private void OnApplicationFocus(bool focus)
        {
            // Mất tiêu điểm: thả mọi phím nói (như sự kiện blur của bản web).
            if (!focus) _gate.ReleaseAll();
        }

        private void EnsureParts()
        {
            if (_net == null) _net = FindFirstObjectByType<NetClient>();
            if (_net == null) return;
            if (_port == null)
            {
                _port = new NetVoiceRoomPort(_net);
                _session = new VoiceSession(_port, GetTransport, _settings, () => Time.realtimeSinceStartupAsDouble * 1000.0);
                _session.Changed += Bump;
                _session.RadioSquelch += PlaySquelch;
                _heads = gameObject.AddComponent<VoiceHeadsView>();
                _heads.Bind(this);
                _hud = gameObject.AddComponent<VoiceHudView>();
                _hud.Bind(this);
                _panel = gameObject.AddComponent<VoiceSettingsPanel>();
                _panel.Bind(this);
            }
        }

        private IVoiceTransport GetTransport()
        {
            if (_transport != null) return _transport;
            if (TransportFactory == null) throw new InvalidOperationException("Không có lớp truyền tải giọng nói.");
            try
            {
                _transport = TransportFactory();
            }
            catch (Exception e)
            {
                if (!_transportFailed)
                {
                    _transportFailed = true;
                    Bump();
                }
                Debug.LogWarning("[Voice] Không khởi tạo được WebRTC: " + e.Message);
                throw;
            }
            _transport.SetSending(_gate.SentOn);
            return _transport;
        }

        private void DisposeTransport()
        {
            try { _transport?.Dispose(); }
            catch (Exception e) { Debug.LogWarning("[Voice] Lỗi khi đóng WebRTC: " + e.Message); }
            _transport = null;
        }

        private void Bump() => Version++;

        // ------------------------------------------------------------------------------------------ phòng

        private void EnsureBound()
        {
            Room<IslandState> room = _net != null ? _net.Room : null;
            if (room == _boundRoom) return;
            Unbind();
            if (room == null)
            {
                // Rời phòng: thả phím, đóng micro (như detach của bản web).
                _session.Detach();
                _gate.ReleaseAll();
                RefreshGate(Time.realtimeSinceStartupAsDouble * 1000.0);
                _mic.Stop();
                Bump();
                return;
            }
            _boundRoom = room;
            _offSignal = room.OnMessage<VoiceSignalRelay>(VoiceMessageNames.Signal, m => _session.OnSignal(m));
            _offTalk = room.OnMessage<VoiceTalkBroadcast>(VoiceMessageNames.Talk, m => _session.OnTalk(m));
            // Vào phòng mới sau khi phòng cũ rớt (nối lại): chào lại mọi người để họ bỏ kết nối cũ.
            if (_hadRoom) _session.Detach();
            _hadRoom = true;
            Bump();
        }

        private void Unbind()
        {
            _offSignal?.Invoke();
            _offSignal = null;
            _offTalk?.Invoke();
            _offTalk = null;
            _boundRoom = null;
        }

        // ------------------------------------------------------------------------------------------ vòng lặp

        private void Update()
        {
            EnsureParts();
            if (_session == null) return;
            EnsureBound();
            if (_boundRoom == null) return;

            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            VoiceSettings set = _settings.Current;

            HandleInput(set, nowMs);

            if (nowMs >= _nextSelect)
            {
                _nextSelect = nowMs + SelectIntervalMs;
                _session.Select();
                // Mở micro luôn mà chưa có micro (vừa bật trong cài đặt): xin quyền.
                if (set.enabled && set.openMic && !_mic.Started && !_mic.Failed) StartMic(set);
            }

            // Tính trạng thái phát TRƯỚC khi đọc micro để khối mẫu đầu tiên sau khi bấm phím đi được ngay.
            RefreshGate(nowMs);
            PollMic(nowMs);

            if (nowMs >= _nextMix)
            {
                _nextMix = nowMs + MixIntervalMs;
                _session.UpdateMixes();
            }
        }

        private void HandleInput(VoiceSettings set, double nowMs)
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (!IsTyping() && !KeyCaptureActive && kb[SettingsKey].wasPressedThisFrame) _panel.Toggle();

            bool blocked = !set.enabled || IsTyping() || KeyCaptureActive || _panel.IsOpen;
            bool ptt = !blocked && _pttKey != Key.None && kb[_pttKey].isPressed;
            bool radio = !blocked && _radioKey != Key.None && kb[_radioKey].isPressed;

            if (ptt && !_pttPrev) StartMicIfNeeded(set);
            if (radio && !_radioPrev)
            {
                StartMicIfNeeded(set);
                if (!_session.HasRadioMates()) _toastUntil = nowMs + ToastMs;
                Bump();
            }
            _pttPrev = ptt;
            _radioPrev = radio;
            _gate.SetPtt(ptt, false);
            _gate.SetPtt(radio, true);
        }

        /// <summary>Đang gõ chat (không coi phím nói là bấm nói).</summary>
        private bool IsTyping()
        {
            if (_comms == null && Time.realtimeSinceStartupAsDouble >= _nextCommsLookup)
            {
                _comms = FindFirstObjectByType<CommsController>();
                _nextCommsLookup = Time.realtimeSinceStartupAsDouble + 1.0;
            }
            return _comms != null && _comms.IsChatOpen;
        }

        private void RefreshGate(double nowMs)
        {
            VoiceSettings set = _settings.Current;
            bool radioHeld = _gate.RadioHeld;
            bool mates = radioHeld && _session.HasRadioMates();
            if (!_gate.Refresh(set.enabled, set.openMic, _mic.Running, mates, nowMs, out bool radioChanged)) return;
            _transport?.SetSending(_gate.SentOn);
            _port.SendTalk(VoiceSignals.Talk(_gate.SentOn, _gate.SentRadio));
            if (radioChanged) PlaySquelch(_gate.SentRadio);
            Bump();
        }

        // ------------------------------------------------------------------------------------------ micro

        private void StartMicIfNeeded(VoiceSettings set)
        {
            // Bấm nói mà chưa có micro (hoặc lần trước hỏng): thử mở lại như ensureMic của bản web.
            if (!_mic.Running && (!_mic.Started || _mic.Failed)) StartMic(set);
        }

        /// <summary>Mở micro nếu chưa mở (bảng cài đặt gọi để hiện thanh mức).</summary>
        public void EnsureMic()
        {
            if (!_mic.Started && !_mic.Failed) StartMic(_settings.Current);
        }

        private void StartMic(VoiceSettings set)
        {
            if (!set.enabled) return;
            _micError = "";
            if (!_mic.Start(set.micDevice, Time.realtimeSinceStartupAsDouble))
            {
                _micError = VoiceText.Get("voice.err.noMic");
            }
            Bump();
        }

        private void PollMic(double nowMs)
        {
            if (!_mic.Started) return;
            _mic.Poll(Time.realtimeSinceStartupAsDouble, _onChunk);
            if (_mic.Failed && string.IsNullOrEmpty(_micError))
            {
                _micError = VoiceText.Get("voice.err.noMic");
                Bump();
            }
            else if (_mic.Running && !string.IsNullOrEmpty(_micError) && !_mic.Failed)
            {
                _micError = "";
                Bump();
            }
        }

        private void OnMicChunk(float[] samples, int count, int rate, float rms)
        {
            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            if (_settings.Current.openMic) _gate.ObserveLevel(rms, nowMs);
            // Không bấm nói thì tuyệt đối không đẩy mẫu nào lên mạng.
            if (_gate.SentOn && _transport != null) _transport.PushMic(samples, count, rate);
        }

        // ------------------------------------------------------------------------------------------ cài đặt

        private void CacheKeys()
        {
            VoiceSettings set = _settings.Current;
            if (_pttCode != set.pttKey)
            {
                _pttCode = set.pttKey;
                if (!VoiceKeys.TryParse(_pttCode, out _pttKey)) _pttKey = Key.None;
            }
            if (_radioCode != set.radioKey)
            {
                _radioCode = set.radioKey;
                if (!VoiceKeys.TryParse(_radioCode, out _radioKey)) _radioKey = Key.None;
            }
        }

        private string _lastMicDevice;

        private void OnSettingsChanged()
        {
            VoiceSettings set = _settings.Current;
            CacheKeys();
            if (!set.enabled)
            {
                _gate.ReleaseAll();
                _pttPrev = _radioPrev = false;
            }
            if (_lastMicDevice != null && _lastMicDevice != set.micDevice && _mic.Started) StartMic(set);
            _lastMicDevice = set.micDevice;
            _session?.OnSettingsChanged();
            if (_boundRoom != null && _port != null) RefreshGate(Time.realtimeSinceStartupAsDouble * 1000.0);
            Bump();
        }

        // ------------------------------------------------------------------------------------------ cho giao diện

        /// <summary>Tên hiển thị của người thật trong phòng (null nếu không phải người thật hoặc không có mặt).</summary>
        public string NameOf(string id)
        {
            if (_port != null && _port.TryGetPlayer(id, out VoicePlayer p) && !p.Bot) return p.Name;
            return null;
        }

        public bool IsMe(string id) => _port != null && id == _port.MyId;

        /// <summary>Dấu đang nói / tắt tiếng cạnh tên (bảng điểm).</summary>
        public VoiceMark MarkFor(string id)
        {
            if (_session == null) return VoiceMark.None;
            return VoiceHudModel.MarkFor(id, _settings.Current, _session.Talking, IsMe(id), _gate.SentOn, _gate.SentRadio);
        }

        public void OpenSettings() => _panel?.Open();

        // ------------------------------------------------------------------------------------------ tiếng "tách"

        /// <summary>Tiếng "tách" của bộ đàm khi bắt đầu / thôi nói (cả của mình và của đồng đội).</summary>
        public void PlaySquelch(bool open)
        {
            if (!_settings.Current.enabled) return;
            if (_squelchSource == null)
            {
                _squelchSource = gameObject.AddComponent<AudioSource>();
                _squelchSource.playOnAwake = false;
                _squelchSource.spatialBlend = 0f;
                AudioEngine engine = AudioEngine.Instance;
                if (engine != null) _squelchSource.outputAudioMixerGroup = engine.GetMixerGroup(Bus.Ui);
            }
            int i = open ? 1 : 0;
            if (_squelchClips[i] == null)
            {
                int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
                float[] data = VoiceSquelch.Render(open, rate);
                AudioClip clip = AudioClip.Create(open ? "voice_squelch_open" : "voice_squelch_close", data.Length, 1, rate, false);
                clip.SetData(data, 0);
                _squelchClips[i] = clip;
            }
            _squelchSource.PlayOneShot(_squelchClips[i], Mathf.Clamp01(_settings.Current.volume));
        }
    }
}
