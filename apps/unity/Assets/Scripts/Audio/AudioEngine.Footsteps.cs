using TenTides.Audio.Footsteps;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Bước chân và đáp đất (NEXT-PLAN B-AUD-2). Định vị, ITD, che chắn, lọc xa do <see cref="PlaySample"/> lo như mọi tiếng khác;
    /// phần này chỉ chọn lớp âm (<see cref="FootstepPlanner"/>), giới hạn 8 người gần nhất (<see cref="FootstepBudget"/>)
    /// và thêm biến thiên cao độ. Không có hook nào trong AudioEngine.cs.
    /// </summary>
    public sealed partial class AudioEngine
    {
        private readonly FootstepLayer[] _stepLayers = new FootstepLayer[FootstepPlanner.MaxLayers];
        private readonly FootstepBudget _stepBudget = new FootstepBudget();
        private FootprintPool _footprints;

        /// <summary>Pool dấu chân cát/bùn gắn kèm AudioEngine (có thể null nếu chưa có bước trên cát/bùn).</summary>
        public FootprintPool Footprints => _footprints;

        /// <summary>Danh sách người đang phát bước (chỉ đọc, để test và đo).</summary>
        public FootstepBudget StepBudget => _stepBudget;

        /// <summary>AUD-OVERHAUL: hệ số giãn tầm cong suy giảm cho bước chân địch / đồng đội (không đổi tầm cắt).</summary>
        public const float EnemyStepCurve = 2f;
        public const float AllyStepCurve = 1.25f;

        /// <summary>
        /// Có nên phát bước chân của người <paramref name="emitterId"/> không: trong tầm nghe của kiểu bước (25–40 m) và nằm trong
        /// 8 người gần nhất. Bản thân luôn được. Gọi trước khi dò bề mặt để người ở xa không tốn tia.
        /// </summary>
        public bool AdmitFootstep(int emitterId, Vector3 feet, FootstepKind kind, FootstepRelation relation, float hardness = 0f)
        {
            if (relation == FootstepRelation.Self)
            {
                return true;
            }

            float d = Vector3.Distance(feet, ListenerPosition);
            if (d > FootstepPlanner.HearingOf(kind, hardness))
            {
                return false;
            }

            // Đáp đất hiếm và đáng nghe nên không tính vào hạn mức; bước thì chỉ 8 người gần nhất.
            return kind == FootstepKind.Land || _stepBudget.Allow(emitterId, d, Clock());
        }

        /// <summary>
        /// Phát một bước chân (hoặc cú đáp đất khi <paramref name="kind"/> là Land) của người <paramref name="emitterId"/> ở chân
        /// <paramref name="feet"/>: <see cref="AdmitFootstep"/> rồi <see cref="EmitFootstep"/>. Trả về số lớp âm có mẫu (0 nếu
        /// ngoài tầm nghe, ngoài 8 người gần nhất, hay thiếu mẫu).
        /// </summary>
        public int PlayFootstep(
            int emitterId,
            Vector3 feet,
            FootstepKind kind,
            FootstepSurface surface,
            FootstepRelation relation,
            int footIndex = 0,
            float hardness = 0f)
        {
            if (FootprintPool.SupportsSurface(surface))
            {
                Vector3 listener = relation == FootstepRelation.Self ? feet : ListenerPosition;
                EnsureFootprints().TryRecordStep(emitterId, feet, kind, surface, listener, footIndex, Clock());
            }
            return AdmitFootstep(emitterId, feet, kind, relation, hardness)
                ? EmitFootstep(feet, kind, surface, relation, footIndex, hardness)
                : 0;
        }

        private FootprintPool EnsureFootprints()
        {
            if (_footprints != null) return _footprints;
            var go = new GameObject("Footprints");
            go.transform.SetParent(transform, false);
            _footprints = go.AddComponent<FootprintPool>();
            _footprints.BindClock(Clock);
            return _footprints;
        }

        /// <summary>
        /// Phát các lớp âm của bước chân, không kiểm tầm nghe và hạn mức. Bản thân (<see cref="FootstepRelation.Self"/>) phát không
        /// định vị và nhỏ; người khác định vị theo chân (ITD, che chắn, lọc xa do <see cref="PlaySample"/> lo).
        /// </summary>
        /// <param name="hardness">Độ nặng 0–1, chỉ dùng cho Land (<see cref="FootstepPlanner.LandHardness"/>).</param>
        /// <param name="footIndex">Số thứ tự bước (đồ nghề chỉ lách cách ở bước lẻ).</param>
        public int EmitFootstep(Vector3 feet, FootstepKind kind, FootstepSurface surface, FootstepRelation relation, int footIndex = 0, float hardness = 0f)
        {
            EnsureInitialized();
            if (muted)
            {
                return 0;
            }

            int n = FootstepPlanner.Plan(kind, surface, relation, hardness, footIndex, _stepLayers);
            Vector3? at = relation != FootstepRelation.Self ? feet + Vector3.up * 0.1f : (Vector3?)null;
            if (relation != FootstepRelation.Self && Vector3.Distance(feet, ListenerPosition) > FootstepPlanner.HearingOf(kind, hardness)) return 0;
            int played = 0;
            bool enemy = relation == FootstepRelation.Enemy;
            float d = at.HasValue ? AudioMath.Distance(at.Value, ListenerPosition) : 0f;
            // AUD-OVERHAUL (D): đường suy giảm của bước chân người khác giãn ra (tầm nghe / cắt vẫn theo HearingOf): trước đây bước
            // đi của địch ở 25 m chỉ còn 0,26·(1 − 25/28)^1,7 ≈ −45 dB, gần như không nghe; nay ×2 tầm cong → ≈ −20 dB (mức âm lượng nguồn, trước RMS mẫu).
            float curve = relation == FootstepRelation.Enemy ? EnemyStepCurve : (relation == FootstepRelation.Self ? 1f : AllyStepCurve);
            _ovFootstepPending = relation != FootstepRelation.Self;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    FootstepLayer layer = _stepLayers[i];
                    float jitter = (float)(_rng.NextDouble() * 2.0 - 1.0) * layer.RateJitter;
                    float rate = layer.Rate * (1f + jitter);
                    float volume = layer.Volume;
                    if (enemy)
                    {
                        // Thay đường suy giảm của PlaySample bằng đường của bước địch (chia ra rồi nhân lại).
                        float engineGain = AudioMath.DistanceGain(d, layer.Hearing * curve);
                        if (engineGain > 0f) volume *= FootstepSpatial.DistanceGain(kind, d) / engineGain;
                    }
                    if (at.HasValue) volume *= FootstepSpatial.LevelGain(FootstepSpatial.Rise(at.Value, ListenerPosition), FootstepSpatial.Horizontal(at.Value, ListenerPosition));
                    if (PlaySample(layer.Group, at, volume, Bus.Sfx, rate, null, layer.Priority, layer.Hearing * curve))
                    {
                        played++;
                    }
                }
            }
            finally
            {
                _ovFootstepPending = false;
            }

            if (enemy && played > 0 && d <= StepDuckRange) DuckAmbienceForStep();
            return played;
        }

        /// <summary>Bước địch trong tầm này thì nền âm (gió, rừng, côn trùng) nhường chỗ. Không đụng tiếng súng.</summary>
        public const float StepDuckRange = 15f;
        public const float StepDuckGain = 0.55f;
        private const double StepDuckAttack = 0.08, StepDuckHold = 0.6, StepDuckRelease = 0.4;
        private double _stepDuckStart = double.NegativeInfinity, _stepDuckUntil = double.NegativeInfinity;

        /// <summary>Hệ số âm lượng nền âm lúc này (1 khi không có bước địch gần). AmbienceController nhân vào các lớp nền.</summary>
        public float StepAmbienceGain
        {
            get
            {
                double now = Clock();
                if (now >= _stepDuckUntil + StepDuckRelease) return 1f;
                float attack = Mathf.Clamp01((float)((now - _stepDuckStart) / StepDuckAttack));
                float release = Mathf.Clamp01((float)((now - _stepDuckUntil) / StepDuckRelease));
                return 1f - (1f - StepDuckGain) * attack * (1f - release);
            }
        }

        private void DuckAmbienceForStep()
        {
            double now = Clock();
            if (now >= _stepDuckUntil + StepDuckRelease) _stepDuckStart = now;
            _stepDuckUntil = now + StepDuckHold;
        }

        /// <summary>Lọc thấp theo hướng, tầng và tường cho voice bước chân (hook OvBeforePlay và UpdateVoiceSpatial).</summary>
        private void FootstepShape(PooledVoice v, float occlusionLoss)
        {
            Vector3 listener = ListenerPosition;
            AudioMath.ComputeDirectionalDots(v.WorldPosition, listener, ListenerForward, ListenerRight, ListenerUp, out float front, out _, out _);
            float rise = FootstepSpatial.Rise(v.WorldPosition, listener);
            float horizontal = FootstepSpatial.Horizontal(v.WorldPosition, listener);
            v.TargetCutoff = FootstepSpatial.CutoffHz(v.TargetCutoff, front, rise, horizontal, occlusionLoss);
            if (FootstepSpatial.Level(rise, horizontal) > 0) v.TargetResonanceQ = FootstepSpatial.AboveResonanceQ;
        }
    }
}
