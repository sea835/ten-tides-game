using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>
    /// Trạng thái thuần dữ liệu truyền vào <see cref="JetView.Apply"/> mỗi khung hình.
    /// Dấu của cần lái (−1..1): Roll &gt; 0 nghiêng TRÁI, Pitch &gt; 0 mũi LÊN, Yaw &gt; 0 rẽ PHẢI.
    /// </summary>
    public struct JetPose
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public float Speed;
        public float Throttle;
        public bool Afterburner;
        public float Gear;
        public float Roll;
        public float Pitch;
        public float Yaw;
        public int Bombs;
        public int Missiles;
        public float Health;
        /// <summary>Đỗ không người / xác: không có tiếng động cơ.</summary>
        public bool EngineOff;
    }
}
