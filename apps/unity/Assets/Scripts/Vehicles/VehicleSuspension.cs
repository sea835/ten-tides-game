using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Lò xo-giảm chấn một chiều (Euler nửa ẩn, tự chia bước con để ổn định khi dt lớn).
    /// Chỉ dùng cho hình ảnh: không bao giờ đổi pose gửi server.
    /// </summary>
    public struct SpringDamper
    {
        /// <summary>Độ lệch hiện tại so với vị trí cân bằng gốc (m hoặc rad).</summary>
        public float Pos;
        /// <summary>Vận tốc của độ lệch (đơn vị/giây).</summary>
        public float Vel;

        private const float MaxSubStep = 1f / 120f;

        /// <summary>Đuổi <see cref="Pos"/> về <paramref name="target"/> bằng lò xo (độ cứng k) và giảm chấn (hệ số c).</summary>
        public void Step(float target, float stiffness, float damping, float dt)
        {
            if (dt <= 0f) return;
            int n = Mathf.Clamp(Mathf.CeilToInt(dt / MaxSubStep), 1, 12);
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                float acc = stiffness * (target - Pos) - damping * Vel;
                Vel += acc * h;
                Pos += Vel * h;
            }
        }

        /// <summary>Đã về cân bằng (cả vị trí lẫn vận tốc đều dưới ngưỡng).</summary>
        public bool IsAtRest(float target, float posEps, float velEps)
        {
            return Mathf.Abs(Pos - target) <= posEps && Mathf.Abs(Vel) <= velEps;
        }
    }

    /// <summary>
    /// Thông số treo hình ảnh theo loại xe: lò xo từng bánh và lò xo thân (chúi/nghiêng/nảy).
    /// </summary>
    public sealed class VehicleSuspensionTuning
    {
        /// <summary>Độ cứng / giảm chấn của lò xo từng bánh.</summary>
        public float WheelStiffness, WheelDamping;
        /// <summary>Hành trình nén tối đa (lên) và duỗi tối đa (xuống) của bánh, mét.</summary>
        public float TravelUp, TravelDown;
        /// <summary>Độ cứng / giảm chấn của lò xo thân (dùng chung cho chúi, nghiêng, nảy).</summary>
        public float BodyStiffness, BodyDamping;
        /// <summary>Rad thân chúi trên mỗi m/s² gia tốc dọc, và rad nghiêng trên mỗi m/s² gia tốc ngang.</summary>
        public float PitchPerAccel, RollPerAccel;
        public float MaxPitch, MaxRoll;
        /// <summary>Tỉ lệ độ nâng trung bình của các bánh truyền sang thân (nảy).</summary>
        public float HeaveFromWheels;
        /// <summary>Tối đa thân nảy lên/xuống (m).</summary>
        public float MaxHeave;

        public static readonly VehicleSuspensionTuning Jeep = new VehicleSuspensionTuning
        {
            WheelStiffness = 220f, WheelDamping = 13f, TravelUp = 0.16f, TravelDown = 0.20f,
            BodyStiffness = 90f, BodyDamping = 10.4f,
            PitchPerAccel = 0.0075f, RollPerAccel = 0.0105f, MaxPitch = 0.12f, MaxRoll = 0.10f,
            HeaveFromWheels = 0.55f, MaxHeave = 0.12f,
        };

        public static readonly VehicleSuspensionTuning Tank = new VehicleSuspensionTuning
        {
            WheelStiffness = 160f, WheelDamping = 15f, TravelUp = 0.14f, TravelDown = 0.16f,
            BodyStiffness = 60f, BodyDamping = 9.3f,
            PitchPerAccel = 0.0065f, RollPerAccel = 0.0060f, MaxPitch = 0.07f, MaxRoll = 0.05f,
            HeaveFromWheels = 0.45f, MaxHeave = 0.10f,
        };

        /// <summary>Thông số treo của loại xe; null nếu loại này không có treo (thuyền, ụ súng).</summary>
        public static VehicleSuspensionTuning For(string kind)
        {
            switch (kind)
            {
                case "jeep": return Jeep;
                case "tank": return Tank;
                default: return null;
            }
        }
    }

    /// <summary>Phép tính thuần cho treo: gia tốc từ chuyển động, độ nén bánh theo địa hình.</summary>
    public static class VehicleSuspensionMath
    {
        /// <summary>Gia tốc dọc (m/s²), dương khi tăng tốc về phía trước.</summary>
        public static float LongitudinalAccel(float prevSpeed, float speed, float dt)
        {
            return dt > 1e-5f ? (speed - prevSpeed) / dt : 0f;
        }

        /// <summary>
        /// Gia tốc hướng tâm (m/s²) dương khi tâm cua nằm bên phải xe.
        /// yawRateRight dương khi xe đang quay sang phải (chiều Unity: yaw tăng).
        /// </summary>
        public static float LateralAccel(float speed, float yawRateRight)
        {
            return speed * yawRateRight;
        }

        /// <summary>
        /// Góc chúi mục tiêu theo quy ước Euler X của Unity (dương là mũi chúi xuống): tăng tốc thì ngửa mũi (âm), phanh thì chúi (dương).
        /// </summary>
        public static float PitchTarget(float longAccel, VehicleSuspensionTuning t)
        {
            return Mathf.Clamp(-longAccel * t.PitchPerAccel, -t.MaxPitch, t.MaxPitch);
        }

        /// <summary>
        /// Góc nghiêng mục tiêu theo Euler Z của Unity (dương là nghiêng sang trái, bên phải nhô lên).
        /// Cua phải (gia tốc hướng tâm dương) thì thân văng ra ngoài tức nghiêng trái nên giá trị dương.
        /// </summary>
        public static float RollTarget(float latAccelRight, VehicleSuspensionTuning t)
        {
            return Mathf.Clamp(latAccelRight * t.RollPerAccel, -t.MaxRoll, t.MaxRoll);
        }

        /// <summary>
        /// Độ dịch bánh theo trục dọc xe (m, dương là lên): đất cao hơn vị trí chạm lúc nghỉ thì đẩy bánh lên,
        /// đất thấp hơn thì bánh duỗi xuống. Giới hạn theo hành trình lò xo.
        /// </summary>
        public static float WheelTargetOffset(float groundY, float restHubY, float wheelRadius, VehicleSuspensionTuning t)
        {
            float restContact = restHubY - wheelRadius;
            return Mathf.Clamp(groundY - restContact, -t.TravelDown, t.TravelUp);
        }

        /// <summary>Bộ lọc mũ bậc một (hằng thời gian tau giây) để làm mượt gia tốc suy từ vận tốc nội suy.</summary>
        public static float Smooth(float current, float target, float dt, float tau)
        {
            if (tau <= 1e-4f) return target;
            float k = 1f - Mathf.Exp(-dt / tau);
            return current + (target - current) * k;
        }
    }

    /// <summary>
    /// Chuyển động thân xe do treo: chúi theo gia tốc dọc, nghiêng theo gia tốc ngang, nảy theo độ nâng của các bánh.
    /// Kết quả áp lên Transform HullRoot (chỉ phần hình ảnh).
    /// </summary>
    public sealed class VehicleBodyMotion
    {
        public SpringDamper Pitch;
        public SpringDamper Roll;
        public SpringDamper Heave;

        /// <summary>Gia tốc đã lọc, dùng cho chúi/nghiêng.</summary>
        public float SmoothLong;
        public float SmoothLat;

        public void Step(float longAccel, float latAccelRight, float wheelLiftMean, VehicleSuspensionTuning t, float dt)
        {
            SmoothLong = VehicleSuspensionMath.Smooth(SmoothLong, longAccel, dt, 0.10f);
            SmoothLat = VehicleSuspensionMath.Smooth(SmoothLat, latAccelRight, dt, 0.12f);

            Pitch.Step(VehicleSuspensionMath.PitchTarget(SmoothLong, t), t.BodyStiffness, t.BodyDamping, dt);
            Roll.Step(VehicleSuspensionMath.RollTarget(SmoothLat, t), t.BodyStiffness, t.BodyDamping, dt);
            float heaveTarget = Mathf.Clamp(wheelLiftMean * t.HeaveFromWheels, -t.MaxHeave, t.MaxHeave);
            Heave.Step(heaveTarget, t.BodyStiffness, t.BodyDamping, dt);
        }

        /// <summary>Đẩy xung vận tốc chúi (rad/s), dương = mũi chúi xuống. Dùng cho giật nòng và va chạm.</summary>
        public void KickPitch(float radPerSec)
        {
            Pitch.Vel += radPerSec;
        }

        /// <summary>Đẩy xung vận tốc nghiêng (rad/s), dương = nghiêng trái.</summary>
        public void KickRoll(float radPerSec)
        {
            Roll.Vel += radPerSec;
        }

        /// <summary>Đẩy xung vận tốc nảy (m/s), dương = bật lên.</summary>
        public void KickHeave(float metersPerSec)
        {
            Heave.Vel += metersPerSec;
        }

        public bool IsSettled(float posEps = 0.002f, float velEps = 0.01f)
        {
            return Pitch.IsAtRest(0f, posEps, velEps) && Roll.IsAtRest(0f, posEps, velEps) && Heave.IsAtRest(0f, posEps * 10f, velEps * 10f);
        }

        /// <summary>Quay thân (độ): x = chúi, z = nghiêng, theo quy ước Euler Unity.</summary>
        public Quaternion LocalRotation()
        {
            return Quaternion.Euler(Pitch.Pos * Mathf.Rad2Deg, 0f, Roll.Pos * Mathf.Rad2Deg);
        }
    }
}
