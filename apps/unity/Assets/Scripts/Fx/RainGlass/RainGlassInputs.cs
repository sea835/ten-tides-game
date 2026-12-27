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

        /// <summary>Vừa ngoi lên khỏi mặt nước: 1 rồi giảm về 0 trong ~1 s (WaterView ghi).</summary>
        public static float Splash;

        /// <summary>Lượng giọt mới theo đầu vào hiện tại.</summary>
        public static float Amount => System.Math.Max(RainGlassSim.Amount(Rain, Indoor, Underwater, Scoped), Scoped ? 0f : Splash * 3f);

        /// <summary>Trả mọi đầu vào về mặc định (test, đổi cảnh).</summary>
        public static void Reset()
        {
            Rain = 0f;
            Indoor = 0f;
            Underwater = false;
            Scoped = false;
            Splash = 0f;
            Opacity = 0.67f;
        }
    }
}
