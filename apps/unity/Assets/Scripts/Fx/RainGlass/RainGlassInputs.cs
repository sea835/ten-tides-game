namespace TenTides.RainGlass
{
    /// <summary>
    /// Đầu vào của giọt mưa trên kính (A17), do các hệ khác ghi mỗi khung:
    /// Rain (AtmosphereController), Indoor + Underwater (AudioDirector.World), Scoped (HudBinder).
    /// </summary>
    public static class RainGlassInputs
    {
        /// <summary>Cường độ mưa 0–1 của thời tiết hiện tại.</summary>
        public static float Rain;

        /// <summary>Mức "trong nhà" đã làm mượt 0–1.</summary>
        public static float Indoor;

        /// <summary>Tai/camera đang dưới nước.</summary>
        public static bool Underwater;

        /// <summary>Đang nhìn qua ống ngắm.</summary>
        public static bool Scoped;

        /// <summary>Độ đục giọt/vệt 0–1 theo ánh sáng môi trường (AtmosphereController).</summary>
        public static float Opacity = 0.67f;

        /// <summary>Lượng giọt mới theo đầu vào hiện tại.</summary>
        public static float Amount => RainGlassSim.Amount(Rain, Indoor, Underwater, Scoped);

        /// <summary>Trả mọi đầu vào về mặc định (test, đổi cảnh).</summary>
        public static void Reset()
        {
            Rain = 0f;
            Indoor = 0f;
            Underwater = false;
            Scoped = false;
            Opacity = 0.67f;
        }
    }
}
