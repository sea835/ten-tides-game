using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.WreckSmoke
{
    /// <summary>
    /// Hệ hạt khói xác dùng chung cho xe và máy bay: một billboard flipbook 4×4 (Mat_Fx_SmokeLit, mép mềm), mô phỏng local
    /// theo thân phương tiện. Builder giữ phần riêng (tham chiếu, vị trí GameObject, số hạt, hằng số) và gọi lớp này để
    /// dựng hệ hạt và, mỗi khung, ghi lại vị trí/màu/kích cỡ của từng hạt.
    /// </summary>
    public static class WreckSmokeParticles
    {
        /// <summary>
        /// Dựng hệ hạt billboard lên <paramref name="go"/>. Trả về null (không gắn gì) khi <paramref name="mat"/> là null.
        /// Cấu hình: vòng lặp, không phát khi thức dậy, không phát xạ, không hình khối, flipbook 4×4 theo randomSeed của hạt,
        /// billboard căn theo view, bóng tắt, kích cỡ hạt tối đa 1 (bằng màn hình), bộ luồng đỉnh gồm Tangent và AnimBlend.
        /// </summary>
        public static ParticleSystem Build(GameObject go, Material mat, int count)
        {
            if (mat == null) return null;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = count;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSpeed = 0f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            // Khung flipbook cố định theo randomSeed của hạt (frameOverTime = 0): mỗi cụm một hình.
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
            tsa.cycleCount = 1;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.sortMode = ParticleSystemSortMode.Distance;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = true;
            psr.maxParticleSize = 1f; // tối đa bằng màn hình (trước 4 = gấp 4 lần màn hình, phủ trắng khi sát camera); phần sát camera mờ dần bằng _CameraFading
            psr.minParticleSize = 0f;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
            });
            return ps;
        }

        /// <summary>
        /// Dựng lại từng hạt khói xác cho khung hiện tại rồi đẩy mảng hạt vào <paramref name="ps"/>. Không cấp phát mới:
        /// <paramref name="arr"/> và <paramref name="seeds"/> do builder giữ sẵn. Bỏ qua khi <paramref name="ps"/> hoặc
        /// <paramref name="arr"/> là null, hoặc khi renderer của hệ hạt đã bị pool hiệu ứng tắt (VehicleFxPool tắt mọi Renderer
        /// dưới WreckFireRoot và tự phát khói Shuriken). Đầu và cuối vòng đời mỗi cụm mờ dần nên không "nhảy" khi quay về đáy.
        /// </summary>
        /// <param name="lightPhase">Hạt có <c>i % 3 == lightPhase</c> dùng màu xám sáng hơn (xe: 2, máy bay: 0).</param>
        /// <param name="rotationScale">Hệ số góc xoay theo seed của hạt, đơn vị độ (xe: 360, máy bay: 36).</param>
        public static void Step(ParticleSystem ps, ParticleSystem.Particle[] arr, float[] seeds, float size, float top, float burn,
            float t, float quadScale, int lightPhase = 2, float rotationScale = 360f)
        {
            if (ps == null || arr == null) return;
            if (!ps.GetComponent<ParticleSystemRenderer>().enabled) return;
            if (!ps.isPlaying) ps.Play(true);

            for (int i = 0; i < arr.Length; i++)
            {
                float seed = seeds[i];
                float u = (t * 0.18f + (float)i / arr.Length + seed * 0.05f) % 1f;
                float drift = u * u * 4f;
                float s = (0.7f + u * 3.2f) * size * (0.6f + 0.4f * burn);
                Color c = (i % 3 == lightPhase) ? new Color(0.30f, 0.29f, 0.27f, 0.55f) : new Color(0.10f, 0.10f, 0.10f, 0.75f);
                c.a *= Mathf.Clamp01(u / 0.1f) * Mathf.Clamp01((1f - u) / 0.3f);
                ref ParticleSystem.Particle p = ref arr[i];
                p.position = new Vector3(
                    Mathf.Sin(i * 2.1f + t * 0.3f) * (0.3f + u) * size + drift * 0.6f,
                    top + u * 14f * size,
                    Mathf.Cos(i * 1.7f + t * 0.2f) * (0.3f + u) * size + drift * 0.3f);
                p.velocity = Vector3.zero;
                p.startSize = s * quadScale;
                p.startColor = c;
                p.rotation = seed * rotationScale + t * (i % 2 == 0 ? 5f : -5f);
                p.randomSeed = (uint)(i * 7919 + 17);
                p.startLifetime = 1000f;
                p.remainingLifetime = 1000f;
            }
            ps.SetParticles(arr, arr.Length);
        }
    }
}
