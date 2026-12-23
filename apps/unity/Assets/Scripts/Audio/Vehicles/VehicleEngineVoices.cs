using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Quản lý vòng lặp tiếng máy của mọi phương tiện (xe, thuyền, trực thăng, tàu, máy bay) trên kho vòng của AudioEngine.
    /// Mỗi khung: các Driver gọi Submit cho từng phương tiện, rồi EndFrame một lần. EndFrame chia ngân sách
    /// (VehicleEngineBudget), tạo/dừng vòng, cập nhật mức + cao độ theo vòng tua, Doppler, lọc thấp khi ngồi trong.
    /// </summary>
    public sealed class VehicleEngineVoices
    {
        /// <summary>AUD-OVERHAUL: Doppler trực thăng chỉ bật trên tốc độ này (m/s) và với mức này (0–1).</summary>
        public const float HeliDopplerMinSpeed = 20f;
        public const float HeliDopplerAmount = 0.7f;
        /// <summary>Tầm nghe trực thăng (m).</summary>
        public const float HeliHearing = 1200f;

        /// <summary>Mức trực thăng theo khoảng cách: (1 + d/40)^−1 · (1 − (d/R)³) — 30 m: −4,9 dB, 300 m: −18,6 dB, 800 m: −28 dB.</summary>
        public static float HeliDistanceGain(float d)
        {
            if (d <= 0f) return 1f;
            if (d >= HeliHearing) return 0f;
            float t = d / HeliHearing;
            return (1f / (1f + d / 40f)) * (1f - t * t * t);
        }
        /// <summary>Bù mức. AUD-HELI: bản tổng hợp mới dồn năng lượng vào 60–400 Hz (nghe được trên loa nhỏ); đo ở 30 m: −23,5 LUFS, ngang bản wave L (−23,3) nhưng bản cũ 86 % năng lượng dưới 60 Hz.</summary>
        public const float HeliSynthGain = 2.2f;

        private sealed class Voice
        {
            public string Key;
            public VehicleEngineModel Model;
            public readonly MotionTracker Motion = new MotionTracker();
            public readonly EngineCandidate Cand = new EngineCandidate();
            public EngineDetail Detail;
            public SampleLoop Basic, Idle, Mid, Rev, Track, Aux;
            /// <summary>AUD-OVERHAUL: trực thăng dùng một vòng tổng hợp (HeliRotorSynth) thay cả bản ghi lẫn hai lớp mẫu.</summary>
            public SampleLoop Synth;
            public HeliRotorFx SynthFx;
            public bool SynthFresh;
            public int Stamp;
            public Vector3 Position;
            public EngineFrame Frame;
        }

        private readonly AudioEngine _engine;
        private readonly Dictionary<string, Voice> _voices = new Dictionary<string, Voice>(32);
        private readonly List<EngineCandidate> _cands = new List<EngineCandidate>(32);
        private readonly List<Voice> _submitted = new List<Voice>(32);
        private readonly List<string> _drop = new List<string>(8);
        private readonly HashSet<string> _missingGroups = new HashSet<string>();
        private readonly MotionTracker _listenerMotion = new MotionTracker();
        private int _stamp;

        /// <summary>Số vòng lặp đang chiếm kho vòng.</summary>
        public int ActiveLoops { get; private set; }
        public int VoiceCount => _voices.Count;
        /// <summary>Số xe được Submit ở khung gần nhất.</summary>
        public int SubmittedCount => _submitted.Count;

        public VehicleEngineVoices(AudioEngine engine)
        {
            _engine = engine;
        }

        public EngineDetail DetailOf(string key)
        {
            return _voices.TryGetValue(key, out Voice v) ? v.Detail : EngineDetail.None;
        }

        /// <summary>Chép các vòng đang sống của một phương tiện vào `into` (cho test và chẩn đoán). Trả về số vòng.</summary>
        public int CopyLoops(string key, List<SampleLoop> into)
        {
            if (into == null || !_voices.TryGetValue(key, out Voice v))
            {
                return 0;
            }

            int n = 0;
            if (Alive(v.Basic)) { into.Add(v.Basic); n++; }
            if (Alive(v.Idle)) { into.Add(v.Idle); n++; }
            if (Alive(v.Mid)) { into.Add(v.Mid); n++; }
            if (Alive(v.Rev)) { into.Add(v.Rev); n++; }
            if (Alive(v.Aux)) { into.Add(v.Aux); n++; }
            if (Alive(v.Track)) { into.Add(v.Track); n++; }
            if (Alive(v.Synth)) { into.Add(v.Synth); n++; }
            return n;
        }

        public bool TryGetModel(string key, out VehicleEngineModel model)
        {
            if (_voices.TryGetValue(key, out Voice v))
            {
                model = v.Model;
                return true;
            }

            model = null;
            return false;
        }

        /// <summary>Báo một phương tiện còn máy chạy ở khung này (vị trí thế giới Unity).</summary>
        public void Submit(string key, EngineKind kind, Vector3 position, in EngineFrame frame)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            if (!_voices.TryGetValue(key, out Voice v) || v.Model.Profile.Kind != kind)
            {
                if (v != null)
                {
                    StopAllLoops(v);
                }

                v = new Voice { Key = key, Model = new VehicleEngineModel(VehicleEngineProfile.For(kind)) };
                _voices[key] = v;
            }

            if (v.Stamp == _stamp + 1)
            {
                return; // đã Submit trong khung này
            }

            v.Stamp = _stamp + 1;
            v.Position = position;
            v.Frame = frame;
            _submitted.Add(v);
        }

        public void EndFrame(float dt)
        {
            _stamp++;
            if (_engine == null)
            {
                _submitted.Clear();
                return;
            }

            Vector3 listener = _engine.ListenerPosition;
            _listenerMotion.Step(listener, dt);

            _cands.Clear();
            for (int i = 0; i < _submitted.Count; i++)
            {
                Voice v = _submitted[i];
                VehicleEngineProfile p = v.Model.Profile;
                EngineCandidate c = v.Cand;
                c.Key = v.Key;
                c.Kind = p.Kind;
                c.Local = v.Frame.Local;
                c.Distance = c.Local ? 0f : Vector3.Distance(v.Position, listener);
                c.Hearing = p.Hearing;
                c.Previous = v.Detail;
                _cands.Add(c);
            }

            VehicleEngineBudget.Plan(_cands);

            int loops = 0;
            for (int i = 0; i < _submitted.Count; i++)
            {
                Voice v = _submitted[i];
                v.Motion.Step(v.Position, dt);
                EngineMix mix = v.Model.Step(dt, v.Frame);
                EngineDetail want = v.Cand.Detail;
                ApplyDetail(v, want, v.Cand.Loops, in mix);
                UpdateLoops(v, in mix, listener);
                if (mix.Pop > 0f && want != EngineDetail.None)
                {
                    _engine.PlayEnginePop(v.Frame.Local ? (Vector3?)null : v.Position, mix.Pop, v.Model.Profile.Kind == EngineKind.Tank);
                }

                loops += CountLoops(v);
            }

            // Phương tiện không còn Submit (đã xoá/nổ/ra khỏi tầm quan tâm): dừng vòng và quên.
            foreach (KeyValuePair<string, Voice> kv in _voices)
            {
                if (kv.Value.Stamp != _stamp)
                {
                    _drop.Add(kv.Key);
                }
            }

            for (int i = 0; i < _drop.Count; i++)
            {
                StopAllLoops(_voices[_drop[i]]);
                _voices.Remove(_drop[i]);
            }

            _drop.Clear();
            _submitted.Clear();
            ActiveLoops = loops;
        }

        /// <summary>Dừng mọi vòng và quên mọi phương tiện (rời phòng, đổi trận).</summary>
        public void StopAll()
        {
            foreach (KeyValuePair<string, Voice> kv in _voices)
            {
                StopAllLoops(kv.Value);
            }

            _voices.Clear();
            _submitted.Clear();
            ActiveLoops = 0;
        }

        private static int CountLoops(Voice v)
        {
            return (Alive(v.Basic) ? 1 : 0) + (Alive(v.Idle) ? 1 : 0) + (Alive(v.Mid) ? 1 : 0) + (Alive(v.Rev) ? 1 : 0) + (Alive(v.Track) ? 1 : 0)
                + (Alive(v.Aux) ? 1 : 0) + (Alive(v.Synth) ? 1 : 0);
        }

        private static bool Alive(SampleLoop l) => l != null && !l.IsDisposed && !l.IsStopped;

        /// <summary>Trực thăng tổng hợp: có thì true (đồng thời tắt các vòng mẫu cũ).</summary>
        public static bool UseHeliSynth = true;

        /// <summary>HeliRotorFx của trực thăng `key` (test, chẩn đoán).</summary>
        public HeliRotorFx HeliFxOf(string key) => _voices.TryGetValue(key, out Voice v) && Alive(v.Synth) ? v.SynthFx : null;

        private void ApplyDetail(Voice v, EngineDetail want, int budgetLoops, in EngineMix mix)
        {
            VehicleEngineProfile p = v.Model.Profile;
            if (p.Kind == EngineKind.Heli && UseHeliSynth)
            {
                StopLoop(ref v.Basic);
                StopLoop(ref v.Idle);
                StopLoop(ref v.Mid);
                StopLoop(ref v.Rev);
                StopLoop(ref v.Track);
                StopLoop(ref v.Aux);
                if (want == EngineDetail.None)
                {
                    StopLoop(ref v.Synth);
                }
                else if (!Alive(v.Synth))
                {
                    v.Synth = _engine.CreateHeliRotorLoop(out v.SynthFx);
                    v.SynthFresh = true;
                    if (v.Synth == null) want = EngineDetail.None;
                }
                v.Detail = want;
                return;
            }

            if (want == EngineDetail.Full)
            {
                bool ok = EnsureLoop(ref v.Idle, p.IdleGroup, null);
                if (ok && p.RevGroup != null) ok = EnsureLoop(ref v.Rev, p.RevGroup, null);
                // Lớp giữa là tuỳ chọn: thiếu mẫu thì UpdateLoops lùi về trượt hai lớp.
                if (ok && p.MidGroup != null) EnsureLoop(ref v.Mid, p.MidGroup, null);
                // W23: xích luôn bật khi xe ở Full (ngân sách đã tính xích đến 70 m, Full chỉ tới 60 m).
                if (ok && p.TrackGroup != null) EnsureLoop(ref v.Track, p.TrackGroup, null);
                else StopLoop(ref v.Track);
                // Lớp phụ chỉ giữ vòng khi mức đủ nghe (trễ 0,04 / 0,01) để khỏi chiếm chỗ lúc xe chạy thẳng, không quay.
                bool auxOn = ok && VehicleEngineBudget.WantsAux(p, v.Cand) && mix.AuxLevel > (Alive(v.Aux) ? 0.01f : 0.04f);
                if (auxOn) EnsureLoop(ref v.Aux, p.AuxGroup, null);
                else StopLoop(ref v.Aux);
                if (!ok)
                {
                    // Thiếu mẫu tổng hợp (thư viện chưa nạp): lùi về vòng đơn.
                    StopLoop(ref v.Idle);
                    StopLoop(ref v.Mid);
                    StopLoop(ref v.Rev);
                    StopLoop(ref v.Track);
                    StopLoop(ref v.Aux);
                    want = EngineDetail.Basic;
                }
                else
                {
                    StopLoop(ref v.Basic);
                }
            }

            if (want == EngineDetail.Basic)
            {
                if (EnsureLoop(ref v.Basic, p.BasicGroup, p.BasicIds))
                {
                    StopLoop(ref v.Idle);
                    StopLoop(ref v.Mid);
                    StopLoop(ref v.Rev);
                    StopLoop(ref v.Aux);
                    // Xe tăng trong tầm xích vẫn lách cạch dù chỉ có vòng ghi âm (Plan cấp 2 vòng).
                    if (p.TrackGroup != null && budgetLoops >= 2) EnsureLoop(ref v.Track, p.TrackGroup, null);
                    else StopLoop(ref v.Track);
                }
                else if (p.IdleGroup != null)
                {
                    // Không có mẫu thật: dùng lớp tổng hợp làm vòng đơn.
                    EnsureLoop(ref v.Idle, p.IdleGroup, null);
                }
            }

            if (want == EngineDetail.None)
            {
                StopAllLoops(v);
            }

            v.Detail = want;
        }

        private bool EnsureLoop(ref SampleLoop slot, string group, int[] ids)
        {
            if (Alive(slot))
            {
                return true;
            }

            slot = null;
            if (string.IsNullOrEmpty(group) || _missingGroups.Contains(group))
            {
                return false;
            }

            if (!_engine.Bank.HasGroup(group))
            {
                _missingGroups.Add(group);
                return false;
            }

            SampleLoop loop = _engine.CreateLoop(group, Bus.Sfx, ids);
            if (loop == null)
            {
                // Kho vòng đầy hoặc mẫu chưa nạp: thử lại khung sau (không đánh dấu thiếu).
                return false;
            }

            slot = loop;
            return true;
        }

        private static void StopLoop(ref SampleLoop slot)
        {
            if (slot != null)
            {
                slot.Stop();
                slot = null;
            }
        }

        private static void StopAllLoops(Voice v)
        {
            StopLoop(ref v.Basic);
            StopLoop(ref v.Idle);
            StopLoop(ref v.Mid);
            StopLoop(ref v.Rev);
            StopLoop(ref v.Track);
            StopLoop(ref v.Aux);
            StopLoop(ref v.Synth);
            v.Detail = EngineDetail.None;
        }

        private void UpdateLoops(Voice v, in EngineMix mix, Vector3 listener)
        {
            VehicleEngineProfile p = v.Model.Profile;
            bool local = v.Frame.Local;
            Vector3? at = local ? (Vector3?)null : v.Position;
            float dop = local ? 1f : DopplerMath.Factor(v.Position, v.Motion.Velocity, listener, _listenerMotion.Velocity, p.Doppler);
            float hearing = p.Hearing;

            if (Alive(v.Synth))
            {
                // AUD-OVERHAUL (C): Doppler nhẹ (70 %) chỉ khi trực thăng bay > 20 m/s; lọc khoảng cách / buồng lái trong bộ tổng hợp.
                float speed = v.Motion.Velocity.magnitude;
                float hdop = local || speed <= HeliDopplerMinSpeed ? 1f
                    : DopplerMath.Factor(v.Position, v.Motion.Velocity, listener, _listenerMotion.Velocity, HeliDopplerAmount);
                float dist = local ? 0f : Vector3.Distance(v.Position, listener);
                // SampleLoop nhân (1 − d/R)^1,7; bù để mức thật là HeliDistanceGain (như AmbienceController bù suy giảm).
                float lvl = mix.BasicLevel * HeliSynthGain;
                if (!local) lvl *= HeliDistanceGain(dist) / Mathf.Max(0.05f, AudioMath.DistanceGain(dist, hearing));
                v.Synth.Set(lvl, hdop, at, hearing);
                // AUD-HELI: lọc che khuất tường (SampleLoop tự lọc DC của vòng nên không còn tác dụng lên bộ tổng hợp) áp vào tần số cắt của bộ tổng hợp.
                float occCut = local ? 1f : AudioMath.OcclusionCutoffFactor(v.Synth.OcclusionLoss);
                if (v.SynthFx != null) v.SynthFx.Set(v.Frame.Spin, v.Frame.Load, dist, local, hdop, v.SynthFresh, occCut);
                v.SynthFresh = false;
                return;
            }

            float wob = mix.Wobble;
            float engDist = local ? 0f : Vector3.Distance(v.Position, listener);
            // Xe lướt qua gần: tầng trầm (idle, mid) đẩy lên → rung sàn. Ngồi trong thì trầm dày hơn (thân xe/buồng lái).
            float lowK = local ? CabinBassBoost : 1f + VehicleAudioMath.PassByBass(engDist, v.Motion.Velocity.magnitude, p.TopSpeed, p.Kind == EngineKind.Tank ? 1f : 0.65f);

            if (Alive(v.Basic))
            {
                v.Basic.Set(mix.BasicLevel, mix.BasicRate * dop * wob, at, hearing);
                Muffle(v.Basic, local, p, mix.Rpm);
            }

            bool hasMid = Alive(v.Mid);
            float idleLvl = mix.IdleLevel, midLvl = mix.MidLevel, revLvl = mix.RevLevel;
            if (!hasMid && p.MidGroup != null)
            {
                // Thiếu mẫu lớp giữa: trượt hai lớp equal-power như trước (mix.Master đã gồm hệ số mức).
                VehicleEngineModel.CrossFade(mix.Blend, out float wi, out float wr);
                idleLvl = mix.Master * wi;
                revLvl = mix.Master * wr;
            }

            if (Alive(v.Idle))
            {
                // Lớp tổng hợp làm vòng đơn (khi thiếu mẫu thật) dùng mức/rate của vòng đơn.
                bool solo = !Alive(v.Rev) && v.Detail == EngineDetail.Basic;
                v.Idle.Set(solo ? mix.BasicLevel : idleLvl * lowK, (solo ? mix.BasicRate : mix.IdleRate) * dop * wob, at, hearing);
                Muffle(v.Idle, local, p, mix.Rpm);
            }

            if (hasMid)
            {
                v.Mid.Set(midLvl * lowK, mix.MidRate * dop * wob, at, hearing);
                Muffle(v.Mid, local, p, mix.Rpm);
            }

            if (Alive(v.Rev))
            {
                v.Rev.Set(revLvl, mix.RevRate * dop * wob, at, hearing);
                Muffle(v.Rev, local, p, mix.Rpm);
            }

            if (Alive(v.Track))
            {
                v.Track.Set(mix.TrackLevel, mix.TrackRate, at, Mathf.Min(hearing, VehicleEngineBudget.TrackRange * 1.5f));
                Muffle(v.Track, local, p, mix.Rpm);
            }

            if (Alive(v.Aux))
            {
                v.Aux.Set(mix.AuxLevel, mix.AuxRate * dop, at, Mathf.Min(hearing, VehicleEngineBudget.AuxRange * 3f));
                Muffle(v.Aux, local, p, mix.Rpm);
            }
        }

        /// <summary>Ngồi trong xe: tầng trầm (idle/mid) to thêm để "rõ tiếng động cơ thấp".</summary>
        public const float CabinBassBoost = 1.25f;

        /// <summary>Tần số cắt lọc thấp trong buồng lái: máy gầm lên (vòng tua cao) thì lọt nhiều cao tần hơn — 75 %…125 % mức của loại xe.</summary>
        public static float CabinCutoffFor(VehicleEngineProfile p, float rpm)
        {
            return p.CabinCutoff * (0.75f + 0.5f * Mathf.Clamp01(rpm));
        }

        /// <summary>
        /// Ngồi trong phương tiện thì lọc thấp. SampleLoop.Tick kéo cutoff về 20 kHz với vòng không có vị trí,
        /// nên đặt lại ngay sau Tick (Driver chạy ở LateUpdate, sau AudioEngine.Update).
        /// </summary>
        private static void Muffle(SampleLoop loop, bool local, VehicleEngineProfile p, float rpm)
        {
            if (local && loop.LowPass != null)
            {
                loop.LowPass.cutoffFrequency = CabinCutoffFor(p, rpm);
                loop.LowPass.lowpassResonanceQ = 1.3f; // buồng kín: hơi "ù" ở tần số cắt
            }
        }
    }
}
