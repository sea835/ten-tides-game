using System;
using TenTides.Audio;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>
    /// Hàm toán thuần tính trễ truyền âm (d / 340 m/s) và độ to bay ngang (chỉ to sau khi máy bay đi qua).
    /// </summary>
    public static class JetAcoustics
    {
        public const float SpeedOfSound = 340f;
        public const float HearingRange = 1600f;
        public const float RefDistance = 75f;

        /// <summary>Thời gian trễ truyền âm từ máy bay tới tai người nghe (giây): khoảng cách / 340 m/s.</summary>
        public static float PropagationDelay(float distance)
        {
            return distance <= 0f ? 0f : distance / SpeedOfSound;
        }

        /// <summary>
        /// Hệ số hướng bay ngang [0,15..1,0]: phía trước mũi máy bay đang lao tới nhỏ (~0,15), vọt lên mạnh ngay khi ngang qua
        /// và đạt đỉnh (1,0) ở vùng nón khí xả phía sau. Khi bay chậm/đỗ dưới 20 m/s chuyển dần sang đẳng hướng.
        /// </summary>
        public static float FlybyDirectionalFactor(Vector3 jetPos, Vector3 jetForward, Vector3 listenerPos, float speed)
        {
            Vector3 toListener = listenerPos - jetPos;
            float d = toListener.magnitude;
            if (d < 1e-3f) return 1f;

            Vector3 fwd = jetForward.sqrMagnitude > 1e-6f ? jetForward.normalized : Vector3.forward;
            float aftDot = Vector3.Dot(toListener / d, -fwd); // -1: trước mũi, 0: ngang, +1: sau đuôi

            float passBlend = SmoothStep(-0.15f, 0.30f, aftDot);
            float flightDir = Mathf.Lerp(0.15f, 1.0f, passBlend);
            float speedBlend = Mathf.Clamp01((Mathf.Abs(speed) - 10f) / 15f);
            return Mathf.Lerp(0.75f + 0.25f * passBlend, flightDir, speedBlend);
        }

        /// <summary>
        /// Độ to tổng hợp theo khoảng cách và hướng bay ngang: yếu khi đang bay tới, to hẳn sau khi đi qua.
        /// </summary>
        public static float FlybyGain(Vector3 jetPos, Vector3 jetForward, Vector3 listenerPos, float speed)
        {
            float d = Vector3.Distance(jetPos, listenerPos);
            if (d >= HearingRange) return 0f;
            float t = Mathf.Clamp01(d / HearingRange);
            float distGain = (1f / (1f + Mathf.Max(0f, d) / RefDistance)) * (1f - t * t * t);
            return Mathf.Clamp01(distGain * FlybyDirectionalFactor(jetPos, jetForward, listenerPos, speed));
        }

        /// <summary>
        /// Độ to tại người nghe sau <paramref name="elapsedSinceEmit"/> giây kể từ lúc phát âm: bằng 0 khi chưa đủ trễ d/340 s.
        /// </summary>
        public static float DelayedFlybyGain(Vector3 emitPos, Vector3 emitForward, float emitSpeed, Vector3 listenerPos, float elapsedSinceEmit)
        {
            float d = Vector3.Distance(emitPos, listenerPos);
            if (elapsedSinceEmit < PropagationDelay(d)) return 0f;
            return FlybyGain(emitPos, emitForward, listenerPos, emitSpeed);
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>
    /// Bộ đệm vòng lưu lịch sử vị trí/ga để phát âm thanh phản lực trễ đúng khoảng cách / 340 m/s (0 cấp phát).
    /// </summary>
    public sealed class JetDelayBuffer
    {
        public const int Capacity = 320;

        private struct Sample
        {
            public float Time;
            public Vector3 Pos;
            public Vector3 Forward;
            public float Speed;
            public float Throttle;
            public bool Afterburner;
        }

        private readonly Sample[] _buf = new Sample[Capacity];
        private int _head;
        private int _count;

        public void Clear()
        {
            _head = 0;
            _count = 0;
        }

        public void Record(float timeSec, Vector3 pos, Vector3 forward, float speed, float throttle, bool afterburner)
        {
            _buf[_head] = new Sample
            {
                Time = timeSec,
                Pos = pos,
                Forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward,
                Speed = speed,
                Throttle = throttle,
                Afterburner = afterburner,
            };
            _head = (_head + 1) % Capacity;
            if (_count < Capacity) _count++;
        }

        public bool SampleAt(float queryTime, out Vector3 pos, out Vector3 forward, out float speed, out float throttle, out bool afterburner)
        {
            if (_count == 0)
            {
                pos = Vector3.zero;
                forward = Vector3.forward;
                speed = 0f;
                throttle = 0f;
                afterburner = false;
                return false;
            }

            int oldest = (_head - _count + Capacity) % Capacity;
            Sample first = _buf[oldest];
            if (queryTime <= first.Time || _count == 1)
            {
                pos = first.Pos;
                forward = first.Forward;
                speed = first.Speed;
                throttle = first.Throttle;
                afterburner = first.Afterburner;
                return true;
            }

            int newest = (_head - 1 + Capacity) % Capacity;
            Sample last = _buf[newest];
            if (queryTime >= last.Time)
            {
                pos = last.Pos;
                forward = last.Forward;
                speed = last.Speed;
                throttle = last.Throttle;
                afterburner = last.Afterburner;
                return true;
            }

            Sample prev = first;
            for (int i = 1; i < _count; i++)
            {
                Sample cur = _buf[(oldest + i) % Capacity];
                if (cur.Time >= queryTime)
                {
                    float span = Mathf.Max(1e-5f, cur.Time - prev.Time);
                    float u = Mathf.Clamp01((queryTime - prev.Time) / span);
                    pos = Vector3.Lerp(prev.Pos, cur.Pos, u);
                    forward = Vector3.Slerp(prev.Forward, cur.Forward, u);
                    speed = Mathf.Lerp(prev.Speed, cur.Speed, u);
                    throttle = Mathf.Lerp(prev.Throttle, cur.Throttle, u);
                    afterburner = u < 0.5f ? prev.Afterburner : cur.Afterburner;
                    return true;
                }
                prev = cur;
            }

            pos = last.Pos;
            forward = last.Forward;
            speed = last.Speed;
            throttle = last.Throttle;
            afterburner = last.Afterburner;
            return true;
        }
    }

    internal struct JetBiquad
    {
        private double _b0, _b1, _b2, _a1, _a2, _z1, _z2;

        public void Lowpass(double fc, double q, double sr)
        {
            double w = 2 * Math.PI * Clamp(fc, 5, sr * 0.45) / sr;
            double cs = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            _b0 = (1 - cs) / 2 / a0;
            _b1 = (1 - cs) / a0;
            _b2 = _b0;
            _a1 = -2 * cs / a0;
            _a2 = (1 - al) / a0;
        }

        public void Highpass(double fc, double q, double sr)
        {
            double w = 2 * Math.PI * Clamp(fc, 5, sr * 0.45) / sr;
            double cs = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            _b0 = (1 + cs) / 2 / a0;
            _b1 = -(1 + cs) / a0;
            _b2 = _b0;
            _a1 = -2 * cs / a0;
            _a2 = (1 - al) / a0;
        }

        public void Bandpass(double f, double q, double sr)
        {
            double w = 2 * Math.PI * Clamp(f, 5, sr * 0.45) / sr;
            double cs = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            _b0 = al / a0;
            _b1 = 0;
            _b2 = -al / a0;
            _a1 = -2 * cs / a0;
            _a2 = (1 - al) / a0;
        }

        public double Process(double x)
        {
            double y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return y;
        }

        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);
    }

    /// <summary>
    /// Bộ tổng hợp tiếng phản lực thuần C# (theo mẫu HeliRotorSynth):
    /// gầm động cơ + rền đốt tăng lực theo ga, tiếng rít tua-bin + tiếng rít khí động bay ngang; 0 cấp phát khi chạy.
    /// </summary>
    public sealed class JetEngineSynth
    {
        public const double PeakCeiling = 0.891;
        public const double CockpitCutoff = 760.0;
        public const double OutGain = 1.65;
        private const int CoefEvery = 16;

        private readonly int _sr;
        private readonly double _dt;
        private uint _rng;

        private volatile float _tThrottle, _tSpeed, _tDist = 30f, _tFlyby = 1f, _tDop = 1f;
        private volatile bool _tAfterburner, _tCockpit;
        private volatile bool _stopping, _snapPending;

        private double _throttle, _afterburner, _speed, _dist = 30, _flyby = 1, _dop = 1, _cockpit, _fade;
        private double _turbPhase, _pk0, _pk1, _pk2, _crackleEnv;
        private int _n;

        private JetBiquad _roarLow, _roarMid, _crackleBp, _whooshBp, _lp1, _lp2, _hp;
        private float _peak;

        public JetEngineSynth(int sampleRate, uint seed = 0x51A7F309u)
        {
            _sr = Math.Max(8000, sampleRate);
            _dt = 1.0 / _sr;
            _rng = seed == 0 ? 1u : seed;
            UpdateCoefs();
        }

        public int SampleRate => _sr;
        public float Peak => _peak;
        public bool Silent => _stopping && _fade < 1e-4;

        public static double CutoffFor(double distance, bool cockpit)
        {
            double fc = 6400.0 * Math.Exp(-Math.Max(0.0, distance) / 220.0);
            if (fc < 320.0) fc = 320.0;
            if (cockpit && fc > CockpitCutoff) fc = CockpitCutoff;
            return fc;
        }

        public void Set(float throttle, bool afterburner, float speed, float distance, float flybyGain, float doppler, bool cockpit)
        {
            _tThrottle = throttle < 0f ? 0f : (throttle > 1f ? 1f : throttle);
            _tAfterburner = afterburner;
            _tSpeed = Math.Max(0f, speed);
            _tDist = Math.Max(0f, distance);
            _tFlyby = flybyGain < 0f ? 0f : (flybyGain > 1f ? 1f : flybyGain);
            _tDop = doppler < 0.7f ? 0.7f : (doppler > 1.3f ? 1.3f : doppler);
            _tCockpit = cockpit;
            _stopping = false;
        }

        public void Snap() => _snapPending = true;

        public void Stop() => _stopping = true;

        public void Render(float[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i++) buffer[offset + i] = Next();
        }

        public float Next()
        {
            if (_snapPending) ApplySnap();

            double a = _dt / 0.05;
            double ad = _dt / 0.03;
            _throttle += (_tThrottle - _throttle) * a;
            _afterburner += ((_tAfterburner ? 1.0 : 0.0) - _afterburner) * a;
            _speed += (_tSpeed - _speed) * a;
            _dist += (_tDist - _dist) * a;
            _flyby += (_tFlyby - _flyby) * ad;
            _dop += (_tDop - _dop) * ad;
            _cockpit += ((_tCockpit ? 1.0 : 0.0) - _cockpit) * a;
            _fade += ((_stopping ? 0.0 : 1.0) - _fade) * (_dt / 0.014);
            if (_fade > 0.9999) _fade = 1.0;

            if (_stopping && _fade < 1e-4)
            {
                _peak *= 0.999f;
                return 0f;
            }

            if ((_n++ & (CoefEvery - 1)) == 0) UpdateCoefs();

            // 1. Ồn hồng làm nền cho luồng khí xả và tiếng rít bay ngang.
            double w = Rand01() * 2.0 - 1.0;
            _pk0 = 0.99765 * _pk0 + w * 0.0990460;
            _pk1 = 0.96300 * _pk1 + w * 0.2965164;
            _pk2 = 0.57000 * _pk2 + w * 1.0526913;
            double pink = (_pk0 + _pk1 + _pk2 + w * 0.1848) * 0.25;

            double thr = _throttle;
            double ab = _afterburner;
            double jetPower = (0.18 + 0.82 * thr * thr) * (1.0 + 0.75 * ab);
            double fly = 0.12 + 0.88 * _flyby;

            // Gầm động cơ trầm + trung (tăng mạnh khi lên ga và đốt tăng lực).
            double roar = (_roarLow.Process(pink) * 0.85 + _roarMid.Process(pink) * 0.55) * jetPower * fly;

            // Tiếng nổ lép bép (afterburner crackle) khi đốt tăng lực.
            if (ab > 0.05 && Rand01() < 0.018 * ab) _crackleEnv = 0.7 + 0.3 * Rand01();
            _crackleEnv *= Math.Exp(-_dt / 0.008);
            double crackle = _crackleBp.Process(w) * _crackleEnv * ab * fly * 0.42;

            // 2. Tiếng rít tua-bin phản lực theo ga & Doppler.
            double fTurb = (920.0 + 1320.0 * thr) * _dop;
            _turbPhase += fTurb * _dt;
            if (_turbPhase >= 1.0) _turbPhase -= Math.Floor(_turbPhase);
            double tp = 2.0 * Math.PI * _turbPhase;
            double turbine = (Math.Sin(tp) + 0.28 * Math.Sin(2.0 * tp + 0.4)) * (0.04 + 0.09 * thr) * (1.0 - 0.72 * _cockpit) * Math.Exp(-_dist / 260.0);

            // 3. Tiếng rít bay ngang (khí động tốc độ cao khi lướt qua).
            double spdNorm = Math.Min(1.5, _speed / 80.0);
            double whoosh = _whooshBp.Process(w) * spdNorm * fly * 0.32 * (1.0 - 0.55 * _cockpit);

            double x = roar + crackle + turbine + whoosh + (_n & 1) * 2e-15 - 1e-15;
            double y = _hp.Process(_lp2.Process(_lp1.Process(x))) * OutGain;
            y = SoftLimit(y) * _fade;

            float o = (float)y;
            float ao = o < 0f ? -o : o;
            _peak = ao > _peak ? ao : _peak * 0.99995f;
            return o;
        }

        public static double SoftLimit(double y)
        {
            const double knee = 0.6, room = PeakCeiling - knee;
            double a = y < 0 ? -y : y;
            if (a <= knee) return y;
            double r = knee + room * Math.Tanh((a - knee) / room);
            return y < 0 ? -r : r;
        }

        private void ApplySnap()
        {
            _snapPending = false;
            _throttle = _tThrottle;
            _afterburner = _tAfterburner ? 1.0 : 0.0;
            _speed = _tSpeed;
            _dist = _tDist;
            _flyby = _tFlyby;
            _dop = _tDop;
            _cockpit = _tCockpit ? 1.0 : 0.0;
            _fade = 0.0;
            _stopping = false;
            UpdateCoefs();
        }

        private void UpdateCoefs()
        {
            double sr = _sr;
            double k = (0.85 + 0.25 * _throttle) * _dop;
            _roarLow.Lowpass(160.0 * k, 0.85, sr);
            _roarMid.Bandpass(320.0 * k, 0.95, sr);
            _crackleBp.Bandpass(1350.0, 1.4, sr);
            _whooshBp.Bandpass(Math.Min(2400.0, (580.0 + 4.5 * _speed) * _dop), 1.6, sr);

            double fc = CutoffFor(_dist, false);
            double fcCk = Math.Min(fc, CockpitCutoff);
            fc = fc + (fcCk - fc) * _cockpit;
            _lp1.Lowpass(fc, 0.5412, sr);
            _lp2.Lowpass(fc, 1.3066, sr);
            _hp.Highpass(38.0, 0.7071, sr);
        }

        private double Rand01()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216.0;
        }
    }

    /// <summary>Bộ lọc DSP gắn lên nguồn vòng AudioEngine để phát tiếng phản lực tổng hợp (không lọt DC).</summary>
    [DisallowMultipleComponent]
    public sealed class JetEngineFx : MonoBehaviour
    {
        private JetEngineSynth _synth;
        private volatile bool _active;

        public JetEngineSynth Synth => _synth;
        public bool Active => _active;

        public void Attach(int sampleRate)
        {
            if (_synth == null || _synth.SampleRate != Math.Max(8000, sampleRate))
            {
                _synth = new JetEngineSynth(sampleRate > 0 ? sampleRate : 48000);
            }
            _active = true;
            enabled = true;
        }

        public void Detach()
        {
            _active = false;
            enabled = false;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            JetEngineSynth s = _synth;
            if (!_active || s == null || channels <= 0)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }

            int frames = data.Length / channels;
            for (int f = 0; f < frames; f++)
            {
                float v = s.Next();
                if (!(v > -2f && v < 2f)) v = 0f;
                int b = f * channels;
                for (int c = 0; c < channels; c++) data[b + c] *= v;
            }
        }
    }

    /// <summary>
    /// Điều phối vòng lặp tiếng phản lực theo <see cref="AudioEngine.CreateProceduralLoop"/>, có trễ d / 340 m/s và hướng bay ngang.
    /// </summary>
    public sealed class JetAudioDriver
    {
        private readonly JetDelayBuffer _history = new JetDelayBuffer();
        private SampleLoop _loop;
        private JetEngineFx _fx;
        private Vector3 _lastDelayedPos;
        private bool _hasLastDelayed;
        private float _elapsed;
        private bool _fresh;

        public void Step(in JetPose p, float dt, bool cockpit, AudioEngine engine)
        {
            if (engine == null || !Application.isPlaying) return;

            float safeDt = Mathf.Max(0f, dt);
            _elapsed += safeDt;

            Vector3 fwd = p.Rotation * Vector3.forward;
            _history.Record(_elapsed, p.Position, fwd, p.Speed, p.Throttle, p.Afterburner);

            if (_loop == null || _loop.IsDisposed || _loop.IsStopped)
            {
                _loop = engine.CreateProceduralLoop(AudioEngine.DcClip, Bus.Sfx);
                if (_loop == null || _loop.Source == null) return;
                GameObject go = _loop.Source.gameObject;
                if (!go.TryGetComponent(out _fx)) _fx = go.AddComponent<JetEngineFx>();
                _fx.Attach(AudioSettings.outputSampleRate);
                if (_loop.LowPass != null) _loop.LowPass.enabled = false;
                _fresh = true;
            }

            Vector3 listener = engine.ListenerPosition;
            float currDist = cockpit ? 0f : Vector3.Distance(p.Position, listener);
            float delay = cockpit ? 0f : JetAcoustics.PropagationDelay(currDist);

            _history.SampleAt(_elapsed - delay, out Vector3 dPos, out Vector3 dFwd, out float dSpeed, out float dThr, out bool dAb);

            Vector3 vel = safeDt > 1e-4f && _hasLastDelayed ? (dPos - _lastDelayedPos) / safeDt : dFwd * dSpeed;
            _lastDelayedPos = dPos;
            _hasLastDelayed = true;

            float dist = cockpit ? 0f : Vector3.Distance(dPos, listener);
            float flyby = cockpit ? 1f : JetAcoustics.FlybyGain(dPos, dFwd, listener, dSpeed);
            float dop = cockpit ? 1f : DopplerMath.Factor(dPos, vel, listener, Vector3.zero, 0.85f);

            float distGain = cockpit ? 1f : AudioMath.DistanceGain(dist, JetAcoustics.HearingRange);
            float level = cockpit ? 0.55f : flyby / Mathf.Max(0.05f, distGain);
            _loop.Set(level, dop, cockpit ? (Vector3?)null : dPos, JetAcoustics.HearingRange);

            if (_fx != null && _fx.Synth != null)
            {
                _fx.Synth.Set(dThr, dAb, dSpeed, dist, flyby, dop, cockpit);
                if (_fresh) _fx.Synth.Snap();
            }
            _fresh = false;
        }

        public void Stop()
        {
            if (_fx != null) _fx.Detach(); // nguồn âm có thể đã bị huỷ trước khi thoát
            if (_loop != null)
            {
                if (_loop.LowPass != null) _loop.LowPass.enabled = true;
                _loop.Stop();
                _loop = null;
            }
            _history.Clear();
            _hasLastDelayed = false;
            _elapsed = 0f;
        }
    }
}
