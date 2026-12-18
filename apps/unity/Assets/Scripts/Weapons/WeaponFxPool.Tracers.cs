using TenTides.FxGuards;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Tracer (VIS-FX-COMBAT): vệt sáng mảnh — texture mặt cắt lõi trắng + quầng màu, mờ dần về đuôi; bề rộng tính theo pixel màn hình
    /// (≈ 2,6 px vệt của mình, 3,4 px của người khác, kẹp 5 mm – 0,3 m) nên xa không phình to, gần không thành que; dài theo vận tốc.
    /// Đạn vạch theo lớp súng (Core không quy định nên đặt ở đây): AR 1/4 viên, LMG 1/3, SMG/súng ngắn 1/5, shotgun 1/3 viên chì,
    /// bắn tỉa/DMR/đạn có động cơ mỗi phát. Đếm riêng đạn của mình và của người khác.
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        /// <summary>Bề rộng mục tiêu (pixel ở 1080p) của vệt mình / người khác.</summary>
        public const float TracerPxMine = 2.6f;
        public const float TracerPxOther = 3.4f;
        public const float TracerMinWidth = 0.005f;
        public const float TracerMaxWidth = 0.3f;

        private bool _tracerGateArmed;
        private string _tracerGateClass = "";
        private int _tracerCountMine;
        private int _tracerCountOther;
        private int _tracerPelletIndex;
        private float _tracerPxPerMeterAt1m = 1f / 0.0013f;

        /// <summary>Số vệt bị bỏ vì không phải viên vạch (test).</summary>
        public int TracersSkipped { get; private set; }

        /// <summary>Mỗi bao nhiêu viên có một viên vạch theo lớp súng (1 = mọi viên).</summary>
        public static int TracerEvery(string weaponClass)
        {
            switch (weaponClass)
            {
                case "ar": return 4;
                case "lmg": return 3;
                case "smg":
                case "pistol": return 5;
                case "shotgun": return 3;
                default: return 1;
            }
        }

        private void TracerSetup()
        {
            Material m = Resources.Load<Material>(CfxFolder + "Mat_Cfx_Tracer");
            for (int i = 0; i < MaxTracers; i++)
            {
                LineRenderer lr = _tracers[i].Line;
                if (m != null) lr.sharedMaterial = m;
                lr.textureMode = LineTextureMode.Stretch;
                lr.alignment = LineAlignment.View;
                // Đuôi (điểm 0) mờ, đầu (điểm 1) sáng.
                lr.startColor = new Color(1f, 0.55f, 0.22f, 0.0f);
                lr.endColor = new Color(1f, 0.9f, 0.72f, 1f);
            }
        }

        /// <summary>Gọi trong SpawnMuzzleFx: các SpawnTracer ngay sau đó thuộc phát bắn này.</summary>
        private void ArmTracerGate(string weaponClass)
        {
            _tracerGateArmed = true;
            _tracerGateClass = weaponClass ?? "";
            _tracerPelletIndex = 0;
        }

        /// <summary>true nếu vệt này được vẽ (viên vạch). Rocket/đạn có động cơ luôn vẽ.</summary>
        private bool PassTracerGate(bool mine, bool hasBoost)
        {
            if (!_tracerGateArmed || hasBoost) return true;
            int every = TracerEvery(_tracerGateClass);
            if (every <= 1) return true;
            if (_tracerGateClass == "shotgun")
            {
                return (_tracerPelletIndex++ % every) == 0;
            }

            if (_tracerPelletIndex++ > 0) return false;
            int n = mine ? _tracerCountMine++ : _tracerCountOther++;
            return n % every == 0;
        }

        /// <summary>Bề rộng vệt (m) ở khoảng cách <paramref name="dist"/> để ra <paramref name="px"/> pixel.</summary>
        public static float TracerWidthAt(float dist, float px, float pxPerMeterAt1m)
        {
            return Mathf.Clamp(dist * px / Mathf.Max(1f, pxPerMeterAt1m), TracerMinWidth, TracerMaxWidth);
        }

        private void UpdateTracerPixelScale()
        {
            Camera cam = Camera.main;
            float fov = cam != null ? cam.fieldOfView : 70f;
            // Pixel quy về màn 1080 dòng (độ phân giải khác thì vệt giữ cùng tỉ lệ so với chiều cao màn).
            _tracerPxPerMeterAt1m = 1080f / (2f * Mathf.Tan(Mathf.Clamp(fov, 10f, 120f) * 0.5f * Mathf.Deg2Rad));
        }

        private bool StepTracerWidth(ref TracerSlot t, Vector3 camPos, Vector3 tail, Vector3 head)
        {
            float px = t.Width < 0.03f ? TracerPxMine : TracerPxOther;
            float startWidth = TracerWidthAt(Vector3.Distance(camPos, tail), px, _tracerPxPerMeterAt1m);
            float endWidth = TracerWidthAt(Vector3.Distance(camPos, head), px, _tracerPxPerMeterAt1m);
            if (!FxRenderGuard.IsValidTracerWidths(startWidth, endWidth, FxGuardSource.WeaponTracer)) return false;
            t.Line.startWidth = startWidth;
            t.Line.endWidth = endWidth;
            return true;
        }
    }
}
