using System;
using System.Collections;
using System.Collections.Generic;
using TenTides.Audio;
using Unity.WebRTC;
using UnityEngine;

namespace TenTides.Voice.WebRtc
{
    /// <summary>
    /// Một kết nối giọng nói tới một người: RTCPeerConnection một transceiver âm thanh hai chiều (sendrecv) dùng chung track gửi
    /// của <see cref="WebRtcVoiceTransport"/>, và một AudioSource 3D phát tiếng người kia tại chỗ họ đứng
    /// (tuyến tính: rõ trong 2 m, im hẳn ở <see cref="VoiceConstants.Range"/> mét; bộ đàm thì 2D qua bộ lọc bộ đàm).
    /// </summary>
    // TS: apps/client/src/game/voice/voiceChat.ts dòng 318–362 (newPeer, call) và 500–530 (wirePeer)
    internal sealed class WebRtcVoiceLink : IVoiceLink
    {
        private readonly string _peerId;
        private readonly bool _initiator;
        private readonly AudioStreamTrack _sendTrack;
        private readonly RTCPeerConnection _pc;
        private readonly List<VoiceIceCandidate> _localQueue = new List<VoiceIceCandidate>();
        private readonly List<Coroutine> _routines = new List<Coroutine>();
        private Action<VoiceIceCandidate> _onIce;
        private Action _onFailed;
        private bool _sdpSent;
        private bool _disposed;
        private GameObject _speakerGo;
        private AudioSource _source;
        private VoiceSpeakerFilter _filter;
        private VoiceMix _lastMix;
        private bool _hasMix;

        public WebRtcVoiceLink(string peerId, bool initiator, AudioStreamTrack sendTrack, List<VoiceIceServer> servers)
        {
            _peerId = peerId;
            _initiator = initiator;
            _sendTrack = sendTrack;

            var cfg = new RTCConfiguration { iceServers = ToRtc(servers) };
            _pc = new RTCPeerConnection(ref cfg);
            _pc.OnIceCandidate = OnLocalCandidate;
            _pc.OnConnectionStateChange = OnState;
            _pc.OnTrack = OnTrack;

            // Bên gọi mở sẵn một kênh tiếng hai chiều gắn track gửi (đang tắt cho tới khi bấm nói).
            if (initiator)
            {
                _pc.AddTransceiver(sendTrack, new RTCRtpTransceiverInit { direction = RTCRtpTransceiverDirection.SendRecv });
            }
        }

        private static RTCIceServer[] ToRtc(List<VoiceIceServer> servers)
        {
            var list = new List<RTCIceServer>();
            foreach (VoiceIceServer s in servers)
            {
                var r = new RTCIceServer { urls = s.Urls };
                if (!string.IsNullOrEmpty(s.Username)) r.username = s.Username;
                if (!string.IsNullOrEmpty(s.Credential))
                {
                    r.credential = s.Credential;
                    r.credentialType = RTCIceCredentialType.Password;
                }
                list.Add(r);
            }
            return list.ToArray();
        }

        public void SetHandlers(Action<VoiceIceCandidate> onLocalIce, Action onFailed)
        {
            _onIce = onLocalIce;
            _onFailed = onFailed;
        }

        // ------------------------------------------------------------------------------------------ sự kiện

        private void OnLocalCandidate(RTCIceCandidate c)
        {
            if (_disposed || c == null || string.IsNullOrEmpty(c.Candidate)) return;
            var cand = new VoiceIceCandidate(c.Candidate, c.SdpMid, c.SdpMLineIndex);
            // Server chuyển gói theo thứ tự: ICE phải đến sau offer/answer, nếu không bên kia bỏ rơi (chưa có kết nối).
            if (!_sdpSent) _localQueue.Add(cand);
            else _onIce?.Invoke(cand);
        }

        private void FlushLocalCandidates()
        {
            _sdpSent = true;
            for (int i = 0; i < _localQueue.Count; i++) _onIce?.Invoke(_localQueue[i]);
            _localQueue.Clear();
        }

        private void OnState(RTCPeerConnectionState state)
        {
            if (_disposed) return;
            if (state == RTCPeerConnectionState.Failed || state == RTCPeerConnectionState.Closed) _onFailed?.Invoke();
        }

        private void OnTrack(RTCTrackEvent e)
        {
            if (_disposed) return;
            if (e.Track is AudioStreamTrack track) AttachSpeaker(track);
        }

        // ------------------------------------------------------------------------------------------ bắt tay

        public void CreateOffer(Action<string> onOffer, Action onError)
        {
            Run(OfferRoutine(onOffer, onError));
        }

        private IEnumerator OfferRoutine(Action<string> onOffer, Action onError)
        {
            RTCSessionDescriptionAsyncOperation create;
            try { create = _pc.CreateOffer(); }
            catch (Exception e) { Fail(e, onError); yield break; }
            yield return create;
            if (_disposed) yield break;
            if (create.IsError) { Fail(create.Error.message, onError); yield break; }
            RTCSessionDescription desc = create.Desc;
            RTCSetSessionDescriptionAsyncOperation set;
            try { set = _pc.SetLocalDescription(ref desc); }
            catch (Exception e) { Fail(e, onError); yield break; }
            yield return set;
            if (_disposed) yield break;
            if (set.IsError) { Fail(set.Error.message, onError); yield break; }
            onOffer(desc.sdp);
            FlushLocalCandidates();
        }

        public void AcceptOffer(string sdp, Action onRemoteSet, Action<string> onAnswer, Action onError)
        {
            Run(AnswerRoutine(sdp, onRemoteSet, onAnswer, onError));
        }

        private IEnumerator AnswerRoutine(string sdp, Action onRemoteSet, Action<string> onAnswer, Action onError)
        {
            var offer = new RTCSessionDescription { type = RTCSdpType.Offer, sdp = sdp };
            RTCSetSessionDescriptionAsyncOperation setRemote;
            try { setRemote = _pc.SetRemoteDescription(ref offer); }
            catch (Exception e) { Fail(e, onError); yield break; }
            yield return setRemote;
            if (_disposed) yield break;
            if (setRemote.IsError) { Fail(setRemote.Error.message, onError); yield break; }
            onRemoteSet();

            // Transceiver tạo từ offer mặc định chỉ nhận: bật hai chiều và gắn track gửi (replaceTrack như bản web).
            try
            {
                foreach (RTCRtpTransceiver t in _pc.GetTransceivers())
                {
                    t.Direction = RTCRtpTransceiverDirection.SendRecv;
                    t.Sender.ReplaceTrack(_sendTrack);
                    break;
                }
            }
            catch (Exception e) { Fail(e, onError); yield break; }

            RTCSessionDescriptionAsyncOperation create;
            try { create = _pc.CreateAnswer(); }
            catch (Exception e) { Fail(e, onError); yield break; }
            yield return create;
            if (_disposed) yield break;
            if (create.IsError) { Fail(create.Error.message, onError); yield break; }
            RTCSessionDescription answer = create.Desc;
            RTCSetSessionDescriptionAsyncOperation setLocal;
            try { setLocal = _pc.SetLocalDescription(ref answer); }
            catch (Exception e) { Fail(e, onError); yield break; }
            yield return setLocal;
            if (_disposed) yield break;
            if (setLocal.IsError) { Fail(setLocal.Error.message, onError); yield break; }
            onAnswer(answer.sdp);
            FlushLocalCandidates();
        }

        public void AcceptAnswer(string sdp, Action onDone, Action onError)
        {
            Run(AcceptAnswerRoutine(sdp, onDone, onError));
        }

        private IEnumerator AcceptAnswerRoutine(string sdp, Action onDone, Action onError)
        {
            var answer = new RTCSessionDescription { type = RTCSdpType.Answer, sdp = sdp };
            RTCSetSessionDescriptionAsyncOperation op;
            try { op = _pc.SetRemoteDescription(ref answer); }
            catch (Exception e) { Fail(e, onError); yield break; }
            yield return op;
            if (_disposed) yield break;
            if (op.IsError) { Fail(op.Error.message, onError); yield break; }
            onDone();
        }

        public void AddRemoteCandidate(VoiceIceCandidate candidate)
        {
            if (_disposed) return;
            try
            {
                var init = new RTCIceCandidateInit
                {
                    candidate = candidate.Candidate,
                    sdpMid = candidate.SdpMid,
                    sdpMLineIndex = candidate.SdpMLineIndex,
                };
                using (var c = new RTCIceCandidate(init))
                {
                    _pc.AddIceCandidate(c);
                }
            }
            catch (Exception e)
            {
                // Web: .catch(() => {}): ứng viên hỏng không làm sập kết nối.
                Debug.Log("[Voice] Bỏ ứng viên ICE của " + _peerId + ": " + e.Message);
            }
        }

        private void Fail(Exception e, Action onError) => Fail(e.Message, onError);

        private void Fail(string message, Action onError)
        {
            Debug.Log("[Voice] Bắt tay với " + _peerId + " lỗi: " + message);
            if (!_disposed) onError?.Invoke();
        }

        private void Run(IEnumerator routine)
        {
            _routines.Add(WebRtcRunner.Instance.StartCoroutine(routine));
        }

        // ------------------------------------------------------------------------------------------ phát tiếng

        private void AttachSpeaker(AudioStreamTrack track)
        {
            if (_speakerGo != null) return;
            _speakerGo = new GameObject("VoiceSpeaker_" + _peerId);
            _speakerGo.transform.SetParent(WebRtcRunner.Instance.transform, false);
            _source = _speakerGo.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 1f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 2f;
            _source.maxDistance = VoiceConstants.Range;
            _source.dopplerLevel = 0f;
            _source.spread = 0f;
            _source.bypassReverbZones = true;
            // Giọng nói không bị nước làm ù như tiếng súng: đi qua bus UI (vẫn theo âm lượng tổng).
            AudioEngine engine = AudioEngine.Instance;
            if (engine != null) _source.outputAudioMixerGroup = engine.GetMixerGroup(Bus.Ui);
            // Thứ tự: bộ nhận WebRTC (do SetTrack gắn) trước, bộ lọc bộ đàm / âm lượng của mình sau.
            _source.SetTrack(track);
            _source.loop = true;
            _source.Play();
            _filter = _speakerGo.AddComponent<VoiceSpeakerFilter>();
            if (_hasMix) ApplyMix(in _lastMix);
        }

        public void ApplyMix(in VoiceMix mix)
        {
            _lastMix = mix;
            _hasMix = true;
            if (_speakerGo == null || _disposed) return;
            _speakerGo.transform.position = mix.Position;
            float blend = mix.Radio ? 0f : 1f;
            if (!Mathf.Approximately(_source.spatialBlend, blend)) _source.spatialBlend = blend;
            _filter.Radio = mix.Radio;
            _filter.Volume = mix.Volume;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (WebRtcRunner.HasInstance)
            {
                foreach (Coroutine c in _routines)
                {
                    if (c != null) WebRtcRunner.Instance.StopCoroutine(c);
                }
            }
            _routines.Clear();
            _pc.OnIceCandidate = null;
            _pc.OnConnectionStateChange = null;
            _pc.OnTrack = null;
            try { _pc.Close(); }
            catch (Exception) { /* đã đóng */ }
            _pc.Dispose();
            if (_speakerGo != null) UnityEngine.Object.Destroy(_speakerGo);
            _speakerGo = null;
        }
    }
}
