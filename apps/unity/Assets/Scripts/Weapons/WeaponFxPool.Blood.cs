using TenTides.FxGuards;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Máu phụ khi bắn trúng người (W23 hitfx): phun thêm phía sau (đạn xuyên ra) và đám sương hồng khi trúng đầu, tỉ lệ theo sát thương,
    /// để cú trúng "có lực". Cộng thêm lên <see cref="SpawnBlood"/>; không phun gì khi trúng đồng đội. Dùng lại hai hệ hạt máu có sẵn.
    /// Hook: gọi sau <c>SpawnBlood</c> ở ImpactPlayer.cs (ImpactKind.Blood).
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        /// <summary>Số giọt phun ra sau lưng mục tiêu: đầu nhiều hơn, thêm theo sát thương (tối đa <see cref="BloodSprayMax"/>).</summary>
        public const int BloodSprayMax = 22;

        public static int BloodSprayCount(bool headshot, int damage, bool friendly)
        {
            if (friendly) return 0;
            int n = (headshot ? 10 : 3) + Mathf.Clamp(damage, 0, 120) / 10;
            return Mathf.Min(BloodSprayMax, n);
        }

        public void SpawnBloodFeel(Vector3 point, Vector3 bulletDir, bool headshot, int damage, bool friendly)
        {
            int count = BloodSprayCount(headshot, damage, friendly);
            if (count <= 0) return;
            if (TenTides.Core.Combat.GoreBus.Reduced) count = (count + 1) / 2;
            if (!_prewarmed) Prewarm();
            EnsureCrispDrops();
            Vector3 dir = bulletDir.sqrMagnitude > 1e-6f ? bulletDir.normalized : Vector3.forward;

            if (_bloodDropsPs != null)
            {
                ParticleSystemRenderer drops = _bloodDropsPs.GetComponent<ParticleSystemRenderer>();
                for (int i = 0; i < count; i++)
                {
                    // Tia hẹp xuyên ra sau (đạn thoát ra), rơi theo trọng lực của hệ hạt.
                    _emitParams.position = point + dir * 0.12f;
                    _emitParams.velocity = dir * Random.Range(3.5f, headshot ? 9f : 6.5f) + Random.insideUnitSphere * 1.1f + Vector3.up * Random.Range(0f, 1.2f);
                    _emitParams.startSize = Random.Range(0.025f, headshot ? 0.065f : 0.05f);
                    _emitParams.startLifetime = Random.Range(0.3f, 0.7f);
                    _emitParams.startColor = Lit(BloodDark);
                    if (FxRenderGuard.IsValidStretchEmission(_bloodDropsPs, drops, _emitParams)) _bloodDropsPs.Emit(_emitParams, 1);
                }
            }

            if (!TenTides.Core.Combat.GoreBus.Reduced)
            {
                // Giọt nặng rơi lộp độp xuống dưới vết thương.
                for (int i = 0; i < count / 3; i++)
                    EmitHeavyDrop(point, dir * Random.Range(0.3f, 1.6f) + Random.insideUnitSphere * 0.7f, Random.Range(0.045f, 0.085f), Random.Range(0.7f, 1.2f));
                // Điểm trúng nằm trên da: sương phía sau thân (đạn thoát ra) và phụt ngược nhỏ về phía người bắn, nếu không thì
                // 100 ms đầu hạt nằm trong người, không thấy.
                EmitDarkMist(point + dir * 0.35f, dir, headshot ? 9 : 6, headshot ? 0.55f : 0.45f, headshot ? 0.95f : 0.75f);
                EmitDarkMist(point - dir * 0.18f, -dir, headshot ? 5 : 4, 0.32f, 0.55f);
            }
        }
    }
}
