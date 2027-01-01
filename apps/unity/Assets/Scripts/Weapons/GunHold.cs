using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Tư thế cầm súng ở góc nhìn thứ nhất theo lớp súng (hông, nước rút, nhịp thở nhẹ) và FOV riêng của viewmodel.
    /// Toạ độ trong khung camera: +X phải, −Y là xuống, +Z là phía trước. Súng nằm thấp bên phải, nòng nghiêng nhẹ vào giữa;
    /// súng ngắn / tiểu liên cầm gần và cao hơn (hai tay), súng máy thấp và nặng, súng bắn tỉa và shotgun cầm chắc ở hông.
    /// </summary>
    public readonly struct GunHoldPose
    {
        /// <summary>Gốc súng khi bắn từ hông: sang phải, xuống dưới (m, dương = xuống), ra trước.</summary>
        public readonly float X, Down, Z;
        /// <summary>Nòng nghiêng vào giữa (yaw), ngóc lên (pitch), nghiêng thân (roll) khi bắn từ hông (rad).</summary>
        public readonly float CantYaw, CantPitch, CantRoll;
        /// <summary>Nước rút: hạ súng (m), chúi nòng (rad), xoay vào trong (rad), nghiêng thân (rad), lùi về thân (m).</summary>
        public readonly float SprintDrop, SprintPitch, SprintYaw, SprintRoll, SprintBack;

        public GunHoldPose(float x, float down, float z, float cantYaw, float cantPitch, float cantRoll,
            float sprintDrop, float sprintPitch, float sprintYaw, float sprintRoll, float sprintBack)
        {
            X = x;
            Down = down;
            Z = z;
            CantYaw = cantYaw;
            CantPitch = cantPitch;
            CantRoll = cantRoll;
            SprintDrop = sprintDrop;
            SprintPitch = sprintPitch;
            SprintYaw = sprintYaw;
            SprintRoll = sprintRoll;
            SprintBack = sprintBack;
        }
    }

    public static class GunHold
    {
        // lớp:                         x      xuống  ra trước | cant: yaw   pitch  roll  | nước rút: hạ   chúi   xoay  nghiêng lùi
        private static readonly GunHoldPose Pistol = new GunHoldPose(0.15f, 0.17f, 0.42f, 0.040f, 0.020f, 0.00f, 0.030f, 0.22f, 0.20f, 0.10f, 0.02f);
        private static readonly GunHoldPose Smg = new GunHoldPose(0.20f, 0.21f, 0.46f, 0.050f, 0.020f, 0.01f, 0.060f, 0.28f, 0.45f, 0.24f, 0.05f);
        private static readonly GunHoldPose Ar = new GunHoldPose(0.23f, 0.23f, 0.50f, 0.055f, 0.022f, 0.01f, 0.070f, 0.30f, 0.55f, 0.28f, 0.06f);
        private static readonly GunHoldPose Lmg = new GunHoldPose(0.21f, 0.26f, 0.50f, 0.040f, 0.015f, 0.02f, 0.080f, 0.26f, 0.50f, 0.30f, 0.06f);
        private static readonly GunHoldPose Long = new GunHoldPose(0.21f, 0.23f, 0.50f, 0.045f, 0.018f, 0.01f, 0.075f, 0.30f, 0.55f, 0.26f, 0.06f);
        private static readonly GunHoldPose Launcher = new GunHoldPose(0.18f, 0.20f, 0.46f, 0.035f, 0.025f, 0.02f, 0.080f, 0.26f, 0.45f, 0.24f, 0.05f);

        // TOW ống to: theo thế "launcher" thì che ~17% màn hình và lấn tới tâm; hạ, đẩy phải và ra xa còn ~8%.
        private static readonly GunHoldPose Tow = new GunHoldPose(0.30f, 0.36f, 0.58f, 0.025f, 0.025f, 0.02f, 0.080f, 0.26f, 0.45f, 0.24f, 0.05f);

        public static GunHoldPose For(string weaponClass, string weaponId) => weaponId == "tow" ? Tow : For(weaponClass);

        public static GunHoldPose For(string weaponClass)
        {
            switch (weaponClass)
            {
                case "pistol": return Pistol;
                case "smg": return Smg;
                case "lmg": return Lmg;
                case "sniper":
                case "dmr":
                case "shotgun": return Long;
                case "launcher": return Launcher;
                default: return Ar;
            }
        }

        /// <summary>
        /// FOV riêng của viewmodel: dưới 75° giữ nguyên; trên đó chỉ nhận một phần tư độ vượt (FOV rộng làm súng méo như nhìn qua mắt cá),
        /// nên ở 90° viewmodel là ~79°.
        /// </summary>
        public static float ViewmodelFov(float worldFov)
        {
            return worldFov <= 75f ? worldFov : 75f + (worldFov - 75f) * 0.25f;
        }

        /// <summary>Nhịp thở nhẹ của người cầm súng (không phải hơi thở ống ngắm): nhấp nhô chậm, tắt dần khi ngắm. Trả (xuống m, ngóc rad).</summary>
        public static void Idle(float t, float aim, float moving01, out float dy, out float dPitch)
        {
            float k = (1f - Mathf.Clamp01(aim) * 0.85f) * (1f - Mathf.Clamp01(moving01) * 0.6f);
            float s = Mathf.Sin(t * 1.7f);
            dy = s * 0.0016f * k;
            dPitch = Mathf.Sin(t * 1.7f - 0.5f) * 0.0035f * k;
        }
    }
}
