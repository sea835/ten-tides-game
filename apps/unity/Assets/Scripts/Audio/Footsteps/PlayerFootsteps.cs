using TenTides.Core.Character;
using TenTides.Core.Movement;
using TenTides.Player;
using UnityEngine;

namespace TenTides.Audio.Footsteps
{
    /// <summary>
    /// Bước chân và đáp đất của chính mình. Nhịp lấy từ cùng công thức với nhún camera (PlayerMotor.StepHeadBob):
    /// pha += dt · Gait.PhaseRate(tốc độ, tư thế), mỗi bội của π là một bước. Nhỏ (xem <see cref="FootstepPlanner.RelationGain"/>)
    /// và không định vị, để tiếng địch luôn rõ hơn tiếng mình. Người chơi không có SoldierAnimator (mô hình chỉ để vẽ góc ba)
    /// nên không trùng với <c>SoldierFootsteps</c> của người khác.
    /// Tự gắn vào AudioDirector lúc chạy (AudioDirector.Footsteps.cs), không cần sửa cảnh.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class PlayerFootsteps : MonoBehaviour
    {
        /// <summary>Id người phát của bản thân trong <see cref="FootstepBudget"/> (không dùng vì Self không tính hạn mức).</summary>
        public const int SelfEmitterId = -1;

        private const float RebindInterval = 1f;
        /// <summary>Độ trễ (s) từ lúc bắt đầu đi tới bước đầu tiên.</summary>
        private const double StartDelay = 0.08;

        private readonly FootstepPhase _foot = new FootstepPhase();
        private PlayerMotor _motor;
        private AudioEngine _engine;
        private double _phase;
        private bool _wasAir;
        private bool _wasWalking;
        private float _minVy;
        private float _nextBind;
        private float _nextDragSample;
        /// <summary>Chu kỳ (s) lấy mẫu mặt đất để đặt độ lầy cho PlayerMotor (~10 Hz).</summary>
        private const float DragSampleInterval = 0.1f;

        private void LateUpdate()
        {
            if (_motor == null || _engine == null)
            {
                if (Time.unscaledTime < _nextBind) return;
                _nextBind = Time.unscaledTime + RebindInterval;
                if (_motor == null) _motor = FindFirstObjectByType<PlayerMotor>();
                if (_engine == null) _engine = AudioEngine.Instance;
                if (_motor == null || _engine == null) return;
            }

            KinematicState st = _motor.State;
            if (st == null || _motor.InVehicle)
            {
                _motor.GroundDragTarget = 0f;
                _foot.Reset();
                _wasAir = false;
                _wasWalking = false;
                return;
            }

            if (Time.unscaledTime >= _nextDragSample)
            {
                _nextDragSample = Time.unscaledTime + DragSampleInterval;
                FootstepSurfaceProbe probe = FootstepSurfaceProbe.Shared;
                FootstepSurface under = st.Grounded && !st.Swimming ? probe.Sample(_motor.FeetPosition) : FootstepSurface.Concrete;
                _motor.GroundDragTarget = probe.LastHitBox ? 0f : FootstepSurfaces.DragOf(under); // đứng trên hộp/nhà thì cứng
            }

            Tick(st, Time.deltaTime, _motor.FeetPosition);
        }

        /// <summary>Một khung: đo đáp đất và nhịp chân từ trạng thái động học của mình (tách ra để test).</summary>
        internal void Tick(KinematicState st, float dt, Vector3 feet)
        {
            bool air = !st.Grounded && !st.Swimming;
            if (air)
            {
                _minVy = _wasAir ? Mathf.Min(_minVy, (float)st.Vy) : (float)st.Vy;
            }
            else if (_wasAir)
            {
                float hard = FootstepPlanner.LandHardness(-_minVy);
                if (hard > 0f) PlayLanding(feet, hard);
            }

            _wasAir = air;

            float hSpeed = Mathf.Sqrt((float)(st.Vx * st.Vx + st.Vz * st.Vz));
            bool walking = st.Grounded && !st.Swimming && !st.Sitting && st.Slide == null && hSpeed >= FootstepPlanner.MinSpeed;
            if (!walking)
            {
                _wasWalking = false;
                return;
            }

            GaitMode mode = st.Prone ? GaitMode.Prone : st.Crouching ? GaitMode.Crouch : GaitMode.Stand;
            double rate = Gait.PhaseRate(hSpeed, mode);
            if (!_wasWalking)
            {
                // Vừa bắt đầu đi: bước đầu chạm đất sau ~80 ms, không đợi nửa nhịp như khi pha đứng yên rơi giữa hai chân.
                _phase = (System.Math.Floor(_phase / System.Math.PI) + 1.0) * System.Math.PI - rate * StartDelay;
                _wasWalking = true;
            }

            _phase += dt * rate;
            if (_foot.Advance(_phase))
            {
                int lost = WoundActRules.LostLegSide(_motor.Wounds); // chân đã mất không có tiếng bước
                if (lost != 0 && ((int)_foot.Index & 1) == (lost > 0 ? 0 : 1)) return;
                FootstepKind kind = FootstepPlanner.KindFor(hSpeed, st.Crouching, st.Prone);
                FootstepSurface surface = FootstepSurfaceProbe.Shared.Sample(feet);
                _engine.PlayFootstep(SelfEmitterId, feet, kind, surface, FootstepRelation.Self, (int)_foot.Index);
            }
        }

        private void PlayLanding(Vector3 feet, float hardness)
        {
            FootstepSurface surface = FootstepSurfaceProbe.Shared.Sample(feet);
            _engine.PlayFootstep(SelfEmitterId, feet, FootstepKind.Land, surface, FootstepRelation.Self, 0, hardness);
        }

        /// <summary>Gán sẵn động cơ và người chơi (test); bỏ qua bước tự tìm.</summary>
        internal void Bind(PlayerMotor motor, AudioEngine engine)
        {
            _motor = motor;
            _engine = engine;
        }
    }
}
