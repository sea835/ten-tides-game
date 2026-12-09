using TenTides.Settings;
using UnityEngine;

namespace TenTides.Weapons.Impacts
{
    /// <summary>Loại sự kiện va chạm đạn đợi tới lúc phát (B-GUN-1, B-GUN-2).</summary>
    public enum ImpactKind : byte
    {
        /// <summary>Đạn găm vào bề mặt: lỗ đạn + bụi / mảnh theo vật liệu.</summary>
        Surface,
        /// <summary>Lỗ vào khi đạn xuyên vách: lỗ đạn + bụi mặt trước (nhỏ hơn găm thường).</summary>
        Entry,
        /// <summary>Lỗ ra khi đạn xuyên vách: lỗ to hơn + bụi, mảnh phụt ra phía sau vách.</summary>
        Exit,
        /// <summary>Trúng người: máu.</summary>
        Blood,
        /// <summary>Trúng mặt nước: tia nước.</summary>
        Water,
        /// <summary>Đạn nảy: chùm tia lửa và tia phụ theo hướng nảy.</summary>
        Ricochet,
        /// <summary>Tiếng va chạm (đã trễ thêm quãng tới người nghe / 343 m/s).</summary>
        Sound,
    }

    /// <summary>
    /// Một sự kiện va chạm có thời điểm phát At (giây, cùng đồng hồ Time.realtimeSinceStartup). Toạ độ Unity.
    /// Struct cố định cỡ, chỉ chứa chuỗi hằng (tên nhóm âm) nên xếp hàng không cấp phát.
    /// </summary>
    public struct ImpactEvent
    {
        public double At;
        public ImpactKind Kind;
        public Vector3 Point;
        /// <summary>Pháp tuyến mặt (Surface/Entry/Exit), hướng nảy (Ricochet).</summary>
        public Vector3 Normal;
        /// <summary>Hướng bay của đạn lúc tới.</summary>
        public Vector3 Dir;
        public float Size;
        /// <summary>Độ dài tia phụ khi nảy (m).</summary>
        public float Length;
        /// <summary>Tốc độ tia phụ khi nảy (m/s).</summary>
        public float Speed;
        public DecalKind Decal;
        public WeaponImpactSurface Surface;
        public bool Head;
        /// <summary>Nhóm mẫu âm (impact_wood, ricochet…) cho Kind = Sound.</summary>
        public string SoundGroup;
    }

    /// <summary>Nơi phát sự kiện khi tới giờ (hiệu ứng thật hoặc bộ đếm trong test).</summary>
    public interface IImpactSink
    {
        void Play(in ImpactEvent e);
    }
}
