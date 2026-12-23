namespace TenTides.Audio.Footsteps
{
    /// <summary>Bề mặt dưới chân. Mỗi giá trị ứng với đúng một nhóm mẫu <c>step_*</c> (xem <see cref="FootstepSurfaces.GroupOf"/>).</summary>
    public enum FootstepSurface
    {
        Grass = 0,
        Dirt = 1,
        Sand = 2,
        Concrete = 3,
        Wood = 4,
        Metal = 5,
        Water = 6,
        Snow = 7,
        Mud = 8,
    }

    /// <summary>Kiểu bước. Quyết định độ to, tầm nghe, lớp quần áo/đồ nghề và nhóm mẫu chính.</summary>
    public enum FootstepKind
    {
        /// <summary>Đi bộ (dưới ~3 m/s).</summary>
        Walk = 0,
        /// <summary>Chạy thường (3–6 m/s).</summary>
        Run = 1,
        /// <summary>Nước rút (trên 6 m/s, web: <c>run</c> ở RemotePlayers.tsx dòng 392).</summary>
        Sprint = 2,
        /// <summary>Đi khi ngồi xổm.</summary>
        Crouch = 3,
        /// <summary>Trườn khi nằm sấp.</summary>
        Prone = 4,
        /// <summary>Đáp đất sau nhảy hay rơi.</summary>
        Land = 5,
    }

    /// <summary>Người phát tiếng so với người nghe: quyết định độ to và cách đặt âm (bản thân thì không định vị).</summary>
    public enum FootstepRelation
    {
        Self = 0,
        Ally = 1,
        Enemy = 2,
    }

    /// <summary>Một lớp âm của một bước: mẫu, độ to, tầm nghe, tốc độ phát (cao độ).</summary>
    public struct FootstepLayer
    {
        public string Group;
        public float Volume;
        public float Hearing;
        /// <summary>Tốc độ phát cơ bản (1 = nguyên bản).</summary>
        public float Rate;
        /// <summary>Độ lệch ngẫu nhiên tối đa quanh <see cref="Rate"/> (±, tỉ lệ).</summary>
        public float RateJitter;
        public VoicePriority Priority;
    }
}
