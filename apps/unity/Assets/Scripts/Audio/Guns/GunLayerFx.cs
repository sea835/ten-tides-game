using System;
using System.Threading;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Thông số lớp phụ cho một voice tiếng súng (bên engine điền rồi giao cho <see cref="GunLayerFx.Configure"/>; dùng lại, không
    /// cấp phát). Mức là tương đối so với chính voice: voice đã nhân độ to, khoảng cách và hướng sau bộ lọc này nên các lớp phụ
    /// theo cùng vị trí và cùng độ to với voice.
    /// </summary>
    public sealed class GunLayerSpec
    {
        public const int MaxTaps = 6;
        public const int MaxOverlays = 2;

        /// <summary>Tiếng dội của chính voice (phản xạ sớm, dội vách, dội đồi): trễ (s), mức, lệch trái phải −1…1, lọc thấp (Hz).</summary>
        public int TapCount;
        public readonly float[] TapDelay = new float[MaxTaps];
        public readonly float[] TapGain = new float[MaxTaps];
        public readonly float[] TapPan = new float[MaxTaps];
        public readonly float[] TapCut = new float[MaxTaps];

        /// <summary>Lớp trộn thêm (cơ khí, thump, tiếng rít...): mẫu đã giải mã mono, tần số mẫu, cao độ, mức, lúc bắt đầu (s).</summary>
        public int OverlayCount;
        public readonly float[][] OverlayPcm = new float[MaxOverlays][];
        public readonly int[] OverlayFreq = new int[MaxOverlays];
        public readonly float[] OverlayRate = new float[MaxOverlays];
        public readonly float[] OverlayGain = new float[MaxOverlays];
        public readonly float[] OverlayStart = new float[MaxOverlays];

        /// <summary>Lọc thấp cả voice (Hz), ≤ 0 thì tắt. Dùng cho đuôi vang theo môi trường (rừng nuốt cao tần...).</summary>
        public float PostCut;

        /// <summary>Độ rộng nguồn 3D (AudioSource.spread, độ): đuôi vang tới từ nhiều phía.</summary>
        public float Spread;

        /// <summary>
        /// AUD-FIX: nhân riêng tiếng của mẫu chủ (và tiếng dội của nó), không nhân lớp trộn thêm: chuẩn độ to biến thể mẫu
        /// (AudioEngine.GunNormGain) mà không đụng mức cơ khí / thump, và không bị AudioSource.volume kẹp ở 1.
        /// </summary>
        public float HostGain = 1f;

        public void Clear()
        {
            HostGain = 1f;
            TapCount = 0;
            OverlayCount = 0;
            PostCut = 0f;
            Spread = 0f;
            for (int i = 0; i < MaxOverlays; i++) OverlayPcm[i] = null;
        }

        public bool AddTap(float delay, float gain, float pan, float cut)
        {
            if (TapCount >= MaxTaps || gain <= 1e-4f || delay <= 0f) return false;
            TapDelay[TapCount] = delay;
            TapGain[TapCount] = gain;
            TapPan[TapCount] = Mathf.Clamp(pan, -1f, 1f);
            TapCut[TapCount] = cut;
            TapCount++;
            return true;
        }

        public bool AddOverlay(GunPcm pcm, float rate, float gain, float start)
        {
            if (pcm == null || pcm.Data == null || pcm.Data.Length < 2 || OverlayCount >= MaxOverlays || gain <= 1e-4f) return false;
            OverlayPcm[OverlayCount] = pcm.Data;
            OverlayFreq[OverlayCount] = pcm.Frequency;
            OverlayRate[OverlayCount] = Mathf.Max(0.25f, rate);
            OverlayGain[OverlayCount] = gain;
            OverlayStart[OverlayCount] = Mathf.Max(0f, start);
            OverlayCount++;
            return true;
        }

        public void CopyFrom(GunLayerSpec o)
        {
            TapCount = o.TapCount;
            for (int i = 0; i < MaxTaps; i++)
            {
                TapDelay[i] = o.TapDelay[i];
                TapGain[i] = o.TapGain[i];
                TapPan[i] = o.TapPan[i];
                TapCut[i] = o.TapCut[i];
            }
            OverlayCount = o.OverlayCount;
            for (int i = 0; i < MaxOverlays; i++)
            {
                OverlayPcm[i] = o.OverlayPcm[i];
                OverlayFreq[i] = o.OverlayFreq[i];
                OverlayRate[i] = o.OverlayRate[i];
                OverlayGain[i] = o.OverlayGain[i];
                OverlayStart[i] = o.OverlayStart[i];
            }
            PostCut = o.PostCut;
            Spread = o.Spread;
            HostGain = o.HostGain;
        }
    }

    /// <summary>
    /// Bộ lọc DSP gắn trên voice của AudioEngine cho tiếng súng nhiều lớp mà vẫn chỉ tốn một voice: cộng tiếng dội trễ của
    /// chính voice (phản xạ sớm trong nhà, dội vách theo echoTaps, dội đồi) qua lọc thấp và lệch trái phải riêng, trộn thêm
    /// tối đa 2 mẫu ngắn (cơ khí, thump, tiếng rít) và lọc thấp cả voice. Không cấp phát trên luồng âm thanh; vòng đệm chỉ cấp
    /// một lần khi voice lần đầu cần tiếng dội. Tắt (enabled = false) thì Unity bỏ qua hẳn OnAudioFilterRead.
    /// Các lớp trộn thêm bắt đầu đếm giờ từ mẫu có tiếng đầu tiên của voice (PlayDelayed vẫn khớp), nên thump / cơ khí luôn đi
    /// CÙNG voice và CÙNG thời điểm với thân súng, không bao giờ phát một mình.
    /// AUD-P0-FIX (C): chuyển cấu hình sang luồng âm thanh bằng bộ đệm ba tầng không khoá (luồng chính ghi vào bộ ghi, hoán
    /// đổi với hộp thư bằng Interlocked.Exchange; luồng âm thanh hoán đổi hộp thư lấy bản mới nhất). Trước đây Apply dùng
    /// khoá (TryEnter): tranh khoá thì khối đệm đó chạy với cấu hình CŨ (HostGain / thump / dội của phát trước) rồi khối sau
    /// Apply lại và đặt lại giờ của lớp trộn giữa chừng. Giờ không còn khoá nào trong OnAudioFilterRead và mỗi khối đệm đều
    /// được xử lý đầy đủ. Kèm mờ dần ≤ 5 ms ngay trên luồng âm thanh (BeginFadeOut) để kênh riêng súng mình cắt voice cũ không
    /// gây tiếng "tách".
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class GunLayerFx : MonoBehaviour
    {
        /// <summary>Vòng đệm mono 2^15 mẫu (0,68 s ở 48 kHz): đủ cho dội đồi tới 0,65 s.</summary>
        public const int RingSize = 1 << 15;
        private const int RingMask = RingSize - 1;
        public const float MaxTapDelaySeconds = 0.65f;

        private const int NewFlag = 4;
        private const int IndexMask = 3;

        // Bộ đệm ba tầng: _bufs[_writer] (luồng chính), _bufs[_reader] (luồng âm thanh), hộp thư _mail (chỉ số + cờ NewFlag).
        private readonly GunLayerSpec[] _bufs = { new GunLayerSpec(), new GunLayerSpec(), new GunLayerSpec() };
        private int _writer;
        private int _reader = 2;
        private int _mail = 1;
        private readonly GunLayerSpec _staged = new GunLayerSpec(); // bản của luồng chính để đọc lại (Staged)
        private readonly GunLayerSpec _active = new GunLayerSpec();  // bản riêng của luồng âm thanh

        private int _fadeRequest;   // số mẫu mờ dần luồng chính yêu cầu (0: không)
        private bool _fading;       // chỉ luồng âm thanh
        private int _fadeTotal, _fadeLeft;

        private float[] _ring;
        private int _write;
        private int _sampleRate = 48000;
        private bool _armed;
        private long _since;
        private int _configCount;
        private int _appliedCount;
        private int _blocksProcessed;
        private int _onsetCount;

        private readonly int[] _tapSamples = new int[GunLayerSpec.MaxTaps];
        private readonly float[] _tapA = new float[GunLayerSpec.MaxTaps];
        private readonly float[] _tapState = new float[GunLayerSpec.MaxTaps];
        private readonly float[] _tapGl = new float[GunLayerSpec.MaxTaps];
        private readonly float[] _tapGr = new float[GunLayerSpec.MaxTaps];
        private readonly double[] _ovStep = new double[GunLayerSpec.MaxOverlays];
        private readonly long[] _ovStart = new long[GunLayerSpec.MaxOverlays];
        private float _postA = 1f;
        private float _postL, _postR;

        /// <summary>Thông số mới nhất luồng chính đã giao (để test đọc lại).</summary>
        public GunLayerSpec Staged => _staged;
        public int SampleRate => _sampleRate;

        /// <summary>Số lần Configure (luồng chính).</summary>
        public int ConfigCount => Volatile.Read(ref _configCount);

        /// <summary>Số lần luồng âm thanh đã nhận cấu hình mới (Apply). Có thể nhỏ hơn ConfigCount nếu hai phát tới trong cùng một khối.</summary>
        public int AppliedCount => Volatile.Read(ref _appliedCount);

        /// <summary>Số khối đệm đã xử lý (chẩn đoán: voice súng mình phải có khối chạy qua bộ lọc ngay sau Play).</summary>
        public int BlocksProcessed => Volatile.Read(ref _blocksProcessed);

        /// <summary>
        /// Số lần tiếng của voice (mẫu có tiếng đầu tiên) thực sự chảy vào bộ lọc kể từ mỗi lần nhận cấu hình mới. Probe dùng để biết
        /// một phát súng đã tới tầng DSP hay chưa (khác BlocksProcessed: Unity có thể gọi bộ lọc cả khi nguồn đang im).
        /// </summary>
        public int OnsetCount => Volatile.Read(ref _onsetCount);

        private void Awake()
        {
            _sampleRate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        }

        /// <summary>Chỉ dùng trong test: đặt tần số mẫu đầu ra.</summary>
        public void SetSampleRateForTesting(int rate)
        {
            _sampleRate = Mathf.Max(8000, rate);
        }

        /// <summary>
        /// Giao thông số cho lần phát kế tiếp (luồng chính, trước Play) và bật bộ lọc. Không khoá, không cấp phát (trừ vòng đệm dội
        /// lần đầu).
        /// </summary>
        public void Configure(GunLayerSpec spec)
        {
            if (spec.TapCount > 0 && _ring == null) _ring = new float[RingSize];
            _staged.CopyFrom(spec);
            // Yêu cầu mờ dần của voice cũ không được dính sang phát mới.
            Volatile.Write(ref _fadeRequest, 0);
            _bufs[_writer].CopyFrom(spec);
            int old = Interlocked.Exchange(ref _mail, _writer | NewFlag);
            _writer = old & IndexMask;
            Interlocked.Increment(ref _configCount);
            if (!enabled) enabled = true;
        }

        /// <summary>
        /// Mờ dần voice về 0 trong `seconds` (≥ 1 khối nhỏ) NGAY TRÊN luồng âm thanh, để dừng voice cũ nhất của kênh riêng mà không
        /// "tách". Gọi từ luồng chính; có hiệu lực ở khối đệm kế tiếp. Lần Configure sau huỷ mờ dần.
        /// </summary>
        public void BeginFadeOut(float seconds)
        {
            int n = Mathf.Max(8, Mathf.RoundToInt(Mathf.Max(0f, seconds) * _sampleRate));
            Volatile.Write(ref _fadeRequest, n);
        }

        private void Apply()
        {
            int old = Interlocked.Exchange(ref _mail, _reader);
            _reader = old & IndexMask;
            _active.CopyFrom(_bufs[_reader]);
            Interlocked.Increment(ref _appliedCount);

            float sr = _sampleRate;
            int taps = _ring != null ? _active.TapCount : 0;
            _active.TapCount = taps;
            for (int t = 0; t < taps; t++)
            {
                float delay = Mathf.Min(_active.TapDelay[t], MaxTapDelaySeconds);
                _tapSamples[t] = Mathf.Clamp(Mathf.RoundToInt(delay * sr), 1, RingSize - 1);
                _tapA[t] = OnePole(_active.TapCut[t], sr);
                _tapState[t] = 0f;
                float pan = _active.TapPan[t];
                _tapGl[t] = _active.TapGain[t] * Mathf.Min(1f, 1f - pan);
                _tapGr[t] = _active.TapGain[t] * Mathf.Min(1f, 1f + pan);
            }
            for (int o = 0; o < _active.OverlayCount; o++)
            {
                _ovStep[o] = (double)_active.OverlayFreq[o] / sr * _active.OverlayRate[o];
                _ovStart[o] = (long)Math.Round(_active.OverlayStart[o] * sr);
            }
            _postA = _active.PostCut > 0f ? OnePole(_active.PostCut, sr) : 1f;
            _postL = 0f;
            _postR = 0f;
            if (_ring != null) Array.Clear(_ring, 0, RingSize);
            _write = 0;
            _armed = false;
            _since = 0;
            _fading = false;
        }

        private static float OnePole(float cut, float sr)
        {
            if (cut <= 0f || cut >= sr * 0.45f) return 1f;
            return 1f - Mathf.Exp(-2f * Mathf.PI * cut / sr);
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            Process(data, channels);
        }

        /// <summary>Xử lý một khối (luồng âm thanh; test gọi thẳng). `data` xen kẽ kênh. Không khoá, không bỏ khối nào.</summary>
        public void Process(float[] data, int channels)
        {
            if (data == null || channels <= 0) return;
            if ((Volatile.Read(ref _mail) & NewFlag) != 0) Apply();
            Interlocked.Increment(ref _blocksProcessed);

            int req = Volatile.Read(ref _fadeRequest);
            if (req > 0)
            {
                Interlocked.Exchange(ref _fadeRequest, 0);
                if (!_fading)
                {
                    _fading = true;
                    _fadeTotal = req;
                    _fadeLeft = req;
                }
            }

            GunLayerSpec s = _active;
            int taps = s.TapCount;
            int ovs = s.OverlayCount;
            bool post = _postA < 1f;
            float hostGain = s.HostGain;
            bool scale = hostGain != 1f;
            if (taps == 0 && ovs == 0 && !post && !scale && !_fading)
            {
                // Không có việc: chỉ ghi nhận tiếng thân đã tới (cho probe), không đổi dữ liệu.
                if (!_armed)
                {
                    for (int i = 0; i < data.Length; i++)
                    {
                        if (data[i] > 1e-6f || data[i] < -1e-6f)
                        {
                            _armed = true;
                            Interlocked.Increment(ref _onsetCount);
                            break;
                        }
                    }
                }
                return;
            }

            float[] ring = _ring;
            int frames = data.Length / channels;
            float invCh = 1f / channels;
            for (int f = 0; f < frames; f++)
            {
                int i = f * channels;
                if (scale)
                {
                    for (int c = 0; c < channels; c++) data[i + c] *= hostGain;
                }
                float inMono = 0f;
                for (int c = 0; c < channels; c++) inMono += data[i + c];
                inMono *= invCh;
                if (!_armed && (inMono > 1e-6f || inMono < -1e-6f))
                {
                    _armed = true;
                    Interlocked.Increment(ref _onsetCount);
                }

                float addL = 0f, addR = 0f;
                if (taps > 0 && ring != null)
                {
                    ring[_write] = inMono;
                    for (int t = 0; t < taps; t++)
                    {
                        float x = ring[(_write - _tapSamples[t]) & RingMask];
                        float st = _tapState[t] + _tapA[t] * (x - _tapState[t]);
                        _tapState[t] = st;
                        addL += st * _tapGl[t];
                        addR += st * _tapGr[t];
                    }
                    _write = (_write + 1) & RingMask;
                }

                if (_armed && ovs > 0)
                {
                    for (int o = 0; o < ovs; o++)
                    {
                        long rel = _since - _ovStart[o];
                        if (rel < 0) continue;
                        float[] pcm = s.OverlayPcm[o];
                        double pos = rel * _ovStep[o];
                        int i0 = (int)pos;
                        if (pcm == null || i0 + 1 >= pcm.Length) continue;
                        float fr = (float)(pos - i0);
                        float v = (pcm[i0] + (pcm[i0 + 1] - pcm[i0]) * fr) * s.OverlayGain[o];
                        addL += v;
                        addR += v;
                    }
                }
                if (_armed) _since++;

                float fade = 1f;
                if (_fading)
                {
                    fade = _fadeLeft > 0 ? (float)_fadeLeft / _fadeTotal : 0f;
                    if (_fadeLeft > 0) _fadeLeft--;
                }

                if (channels == 1)
                {
                    float y = data[i] + (addL + addR) * 0.5f;
                    if (post) { _postL += _postA * (y - _postL); y = _postL; }
                    data[i] = y * fade;
                }
                else
                {
                    float l = data[i] + addL;
                    float r = data[i + 1] + addR;
                    if (post)
                    {
                        _postL += _postA * (l - _postL);
                        _postR += _postA * (r - _postR);
                        l = _postL;
                        r = _postR;
                    }
                    data[i] = l * fade;
                    data[i + 1] = r * fade;
                    for (int c = 2; c < channels; c++) data[i + c] *= fade;
                }
            }
        }
    }
}
