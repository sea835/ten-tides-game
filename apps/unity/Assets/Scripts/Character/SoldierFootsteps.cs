using TenTides.Audio;
using TenTides.Audio.Footsteps;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Tiếng bước chân và đáp đất của lính người khác (đồng đội, địch, bot), khớp nhịp chân đang vẽ: SoldierAnimator đưa pha
    /// bước (<c>_phase</c>, π mỗi bước theo Core/Character/Gait) vào <see cref="Feed"/>, mỗi lần pha vượt một bội của π là
    /// một tiếng. Người xa quá tầm nghe hay ngoài 8 người gần nhất bị loại trước khi dò bề mặt (AudioEngine.AdmitFootstep).
    /// TS: RemotePlayers.tsx dòng 380–400 (đáp đất, bước), sound/guns.ts dòng 1495–1546.
    /// Tự được SoldierAnimator thêm vào lính (hook <see cref="For"/>), không cần sửa prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoldierFootsteps : MonoBehaviour
    {
        private readonly FootstepPhase _foot = new FootstepPhase();
        private AudioEngine _engine;

        /// <summary>Lấy (hoặc thêm) bộ phát bước chân của lính <paramref name="go"/>.</summary>
        public static SoldierFootsteps For(GameObject go)
        {
            return go.TryGetComponent(out SoldierFootsteps existing) ? existing : go.AddComponent<SoldierFootsteps>();
        }

        /// <summary>Test: gắn thẳng engine (Instance có thể là engine của cảnh đang mở trong Editor).</summary>
        public void UseEngine(AudioEngine engine) => _engine = engine;

        private AudioEngine Engine
        {
            get
            {
                if (_engine == null) _engine = AudioEngine.Instance;
                return _engine;
            }
        }

        /// <summary>
        /// Gọi mỗi khung từ SoldierAnimator.Step. <paramref name="stepping"/>: đang đi trên đất (không bơi, leo, ngồi, trượt, lao,
        /// ở trên không). <paramref name="speed"/> là tốc độ ngang (m/s) đã làm mượt.
        /// </summary>
        public void Feed(double phase, float speed, bool crouching, bool prone, bool stepping, string team, int lostLeg = 0)
        {
            bool fired = _foot.Advance(phase);
            if (!fired || !stepping || speed < FootstepPlanner.MinSpeed)
            {
                return;
            }
            // Chân đã mất (+1 trái, -1 phải) không có tiếng bước; bước chẵn là chân trái.
            if (lostLeg != 0 && ((int)_foot.Index & 1) == (lostLeg > 0 ? 0 : 1)) return;

            AudioEngine engine = Engine;
            if (engine == null) return;

            Vector3 feet = transform.position;
            FootstepKind kind = FootstepPlanner.KindFor(speed, crouching, prone);
            FootstepRelation relation = FootstepTeams.RelationOf(team);
            int id = GetInstanceID();
            if (!engine.AdmitFootstep(id, feet, kind, relation))
            {
                return;
            }

            FootstepSurface surface = FootstepSurfaceProbe.Shared.Sample(feet);
            engine.EmitFootstep(feet, kind, surface, relation, (int)_foot.Index);
        }

        /// <summary>Gọi khi SoldierAnimator thấy lính chạm đất sau cú nhảy/rơi; <paramref name="fallSpeed"/> là tốc độ rơi (m/s, dương).</summary>
        public void Land(float fallSpeed, string team)
        {
            float hard = FootstepPlanner.LandHardness(fallSpeed);
            if (hard <= 0f) return;

            AudioEngine engine = Engine;
            if (engine == null) return;

            Vector3 feet = transform.position;
            FootstepRelation relation = FootstepTeams.RelationOf(team);
            if (!engine.AdmitFootstep(GetInstanceID(), feet, FootstepKind.Land, relation, hard))
            {
                return;
            }

            engine.EmitFootstep(feet, FootstepKind.Land, FootstepSurfaceProbe.Shared.Sample(feet), relation, 0, hard);
        }

        /// <summary>Đặt lại nhịp (lính hồi sinh, đổi chỗ): lần <see cref="Feed"/> sau chỉ đồng bộ, không phát tiếng.</summary>
        public void ResetPhase() => _foot.Reset();
    }
}
