using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Tính SphericalHarmonicsL2 từ màu trời/chân trời/đất/mặt trời (rẻ hơn DynamicGI.UpdateEnvironment: không chụp
    /// cubemap hay cấp phát bộ nhớ, tách riêng GroundColor để tán cây/mái hiên có phản xạ đất ấm) và cổng giới hạn
    /// tần suất cập nhật probe theo thời gian + độ lệch giờ/thời tiết.
    /// </summary>
    public static class AtmosphereProbe
    {
        // Trọng số các hướng để tổng phân bố đều ~1:1:1 khi màu trời và đất bằng nhau (đã kiểm bằng SH.Evaluate).
        private const float TopWeight = 0.275f;
        private const float HorizonWeight = 0.36f;
        private const float GroundWeight = 0.405f;
        private const float SunScatterWeight = 0.16f;
        /// <summary>Nắng hắt từ đất lên mặt đứng (mặt khuất nắng ngoài trời ấm nhẹ, không đen).</summary>
        public const float BounceWeight = 0.09f;
        /// <summary>Mức trung hoà màu chân trời hoàng hôn trong ánh trời môi trường (0 = giữ nguyên màu web).</summary>
        public const float DuskAmbientNeutral = 0.5f;

        private static readonly Vector3[] HorizonDirs =
        {
            new Vector3(1f, 0.1f, 0f).normalized,
            new Vector3(-1f, 0.1f, 0f).normalized,
            new Vector3(0f, 0.1f, 1f).normalized,
            new Vector3(0f, 0.1f, -1f).normalized,
        };

        /// <summary>Dựng SH L2 cho RenderSettings.ambientProbe từ snapshot hiện tại và hệ số AmbientGain.</summary>
        public static SphericalHarmonicsL2 BuildAmbientProbe(in AtmosphereSnapshot s, float ambientGain, float bounceWeight = BounceWeight)
        {
            var sh = new SphericalHarmonicsL2();
            sh.Clear();

            float hemi = s.HemiIntensity * ambientGain;
            if (hemi <= 0f) return sh;

            Color skyTop = AtmosphereMath.Scale(AtmosphereMath.Mix(AtmosphereFog.NeutralizeDusk(s.HemiColor, in s, DuskAmbientNeutral), s.Top, 0.45f), hemi);
            // Ban đêm trời tối + ánh trăng xanh dễ làm tường gỗ/đất khuất nắng mất hết kênh đỏ và đen kịt;
            // nâng nhẹ ánh sáng nền cân bằng màu ở chân trời và mặt đất để vẫn nhìn rõ khi chiến đấu.
            // Hoàng hôn: chân trời web cam đậm làm mặt khuất nắng cùng màu với mặt có nắng (ảnh "đục nâu-hồng"); pha xám cùng
            // độ sáng để ánh trời lấp bóng trung tính hơn, phần ấm còn lại do đèn mặt trời (wave-l perf-gfx).
            Color duskHorizon = AtmosphereFog.NeutralizeDusk(s.Horizon, in s, DuskAmbientNeutral);
            Color nightHorizon = AtmosphereMath.Mix(duskHorizon, s.HemiColor, 0.4f * s.Night);
            Color horizonFill = AtmosphereMath.Scale(nightHorizon, hemi * 0.85f);
            Color groundFill = AtmosphereMath.Scale(s.GroundColor, hemi * 0.72f);
            if (s.Night > 0.001f)
            {
                Color nightFloor = AtmosphereMath.Scale(new Color(0.055f, 0.068f, 0.095f, 1f), s.Night * hemi);
                horizonFill += nightFloor;
                groundFill += nightFloor * 0.85f;
            }

            // Wave M vis-wet-terrain: đêm/bão trung hoà màu xanh lam của ánh trời (NightTone), giữ độ sáng.
            float neutral = NightTone.Amount(in s);
            skyTop = NightTone.Neutralize(skyTop, neutral);
            horizonFill = NightTone.Neutralize(horizonFill, neutral);
            groundFill = NightTone.Neutralize(groundFill, neutral);

            sh.AddDirectionalLight(Vector3.up, skyTop, TopWeight);
            for (int i = 0; i < HorizonDirs.Length; i++)
            {
                sh.AddDirectionalLight(HorizonDirs[i], horizonFill, HorizonWeight);
            }
            sh.AddDirectionalLight(Vector3.down, groundFill, GroundWeight);

            // Đèn chếch từ dưới lên theo bốn hướng ngang: tường nhận, mặt ngửa gần như không.
            float bounce = bounceWeight * s.Day * (1f - s.Overcast * 0.7f);
            if (bounce > 0.001f)
            {
                Color bounced = AtmosphereMath.Scale(s.GroundColor * s.SunColor, hemi);
                for (int i = 0; i < HorizonDirs.Length; i++)
                {
                    sh.AddDirectionalLight(new Vector3(HorizonDirs[i].x, -0.6f, HorizonDirs[i].z).normalized, bounced, bounce);
                }
            }

            // Tán xạ bầu trời phía mặt trời (ban ngày, giảm khi mây dày): mặt khuất nắng nhìn về phía trời sáng đỡ xỉn.
            float scatter = hemi * SunScatterWeight * s.Day * (1f - s.Overcast * 0.7f);
            if (scatter > 0.001f)
            {
                Vector3 toSun = new Vector3(-s.SunDir.x, Mathf.Max(0.05f, s.SunDir.y), s.SunDir.z).normalized;
                sh.AddDirectionalLight(toSun, s.SunColor, scatter);
            }

            return sh;
        }
    }

    /// <summary>Cổng giới hạn tần suất cập nhật probe: cập nhật ngay lần đầu hoặc khi đủ chu kỳ và giờ/thời tiết đổi đủ nhiều.</summary>
    public struct ProbeUpdateGate
    {
        private bool _initialized;
        private float _lastTime;
        private double _lastClock;
        private WeatherLevels _lastWeather;

        public bool IsInitialized => _initialized;

        public void Reset()
        {
            _initialized = false;
        }

        public bool ShouldUpdate(float now, double clock, in WeatherLevels w, float minInterval, double clockThreshold, float weatherThreshold, bool force = false)
        {
            if (force || !_initialized)
            {
                Record(now, clock, in w);
                return true;
            }

            if (now - _lastTime < minInterval) return false;

            double clockDelta = System.Math.Abs(clock - _lastClock);
            // Xử lý vòng qua 1.0 -> 0.0 của đồng hồ ngày.
            if (clockDelta > 0.5) clockDelta = 1.0 - clockDelta;

            float weatherDelta = Mathf.Max(
                Mathf.Abs(w.Cloud - _lastWeather.Cloud),
                Mathf.Max(
                    Mathf.Abs(w.Rain - _lastWeather.Rain),
                    Mathf.Max(Mathf.Abs(w.Storm - _lastWeather.Storm), Mathf.Abs(w.Fog - _lastWeather.Fog))
                )
            );

            if (clockDelta < clockThreshold && weatherDelta < weatherThreshold) return false;

            Record(now, clock, in w);
            return true;
        }

        private void Record(float now, double clock, in WeatherLevels w)
        {
            _initialized = true;
            _lastTime = now;
            _lastClock = clock;
            _lastWeather = w;
        }
    }
}
