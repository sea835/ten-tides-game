using TenTides.Settings;
using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Trạng thái vũng nước của trận (B-VIS-4): mức đầy theo thời gian mưa (PuddleMath.Step) và hai biến toàn cục cho
    /// shader địa hình, Surfaces, nước sông: _TT_Puddle (mức đầy, 0 ở mức "Rất thấp") và _TT_RippleRain (gợn: 0 khi
    /// không mưa, trong nhà, chất lượng Thấp). AtmosphereController gọi Step/Push mỗi khung; không cấp phát.
    /// </summary>
    public sealed class PuddleState
    {
        public static readonly int PuddleId = Shader.PropertyToID("_TT_Puddle");
        public static readonly int RippleId = Shader.PropertyToID("_TT_RippleRain");

        private float _fill;

        /// <summary>Mức đầy vũng 0–1 (chưa tính chất lượng).</summary>
        public float Fill => _fill;
        /// <summary>Mức chất lượng lần Push gần nhất.</summary>
        public PuddleTier Tier { get; private set; } = PuddleTier.Full;
        /// <summary>Giá trị _TT_Puddle đã đẩy lần gần nhất.</summary>
        public float PuddleValue { get; private set; }
        /// <summary>Giá trị _TT_RippleRain đã đẩy lần gần nhất.</summary>
        public float RippleValue { get; private set; }

        /// <summary>Tiến mức đầy dt giây với lượng mưa này.</summary>
        public void Step(float rain, float dt) => _fill = PuddleMath.Step(_fill, rain, dt);

        /// <summary>Đặt thẳng mức đầy (Snap thủ công, dựng ảnh).</summary>
        public void Set(float fill) => _fill = Mathf.Clamp01(fill);

        /// <summary>Tính và đẩy biến toàn cục theo mưa, mức trong nhà 0–1 và chất lượng đồ hoạ.</summary>
        public void Push(float rain, float indoor, GraphicsQuality quality)
        {
            PuddleTier tier = PuddleMath.TierFor(quality);
            Tier = tier;
            PuddleValue = PuddleMath.PuddleGlobal(_fill, tier);
            RippleValue = PuddleMath.RippleStrength(Mathf.Clamp01(rain), indoor, tier);
            Shader.SetGlobalFloat(PuddleId, PuddleValue);
            Shader.SetGlobalFloat(RippleId, RippleValue);
        }
    }
}
