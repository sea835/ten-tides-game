using System.Collections.Generic;
using UnityEngine;
using TenTides.WreckSmoke;
using UnityEngine.Rendering;

namespace TenTides.DestructionView
{
    /// <summary>
    /// Logic thuần của khói: gió đọc từ biến shader toàn cục <c>_GrassWind</c> (AtmosphereController đặt mỗi khung;
    /// xy là hướng, z = 0.22 × windStrength), nhịp phát bom khói và số cụm theo chất lượng.
    /// </summary>
    public static class SmokeMath
    {
        public const string GrassWindProperty = "_GrassWind";
        /// <summary>Gió mặc định khi chưa có Atmosphere: cùng hướng (0.8, 0.5) và windStrength 1 như AtmosphereController.</summary>
        public static readonly Vector2 DefaultDir = new Vector2(0.8f, 0.5f).normalized;

        /// <summary>
        /// Vận tốc gió (m/s, mặt phẳng xz của Unity) cho khói trôi: 0.9 × windStrength theo hướng gió.
        /// // TS: apps/client/src/game/battle/Effects.tsx dòng 204–207 (drift = 0.9 * windStrength)
        /// </summary>
        public static Vector2 WindFromGlobal(Vector4 grassWind)
        {
            float strength = grassWind.z > 1e-4f ? grassWind.z / 0.22f : 1f;
            var dir = new Vector2(grassWind.x, grassWind.y);
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : DefaultDir;
            return dir * (0.9f * Mathf.Min(strength, 6f));
        }

        /// <summary>
        /// Số cụm khói mỗi giây của một quả bom khói: 14 khi còn hơn 3 s, 3 lúc sắp tan; bị nổ thổi thủng thì một phần tư.
        /// // TS: apps/client/src/game/battle/Effects.tsx dòng 226
        /// </summary>
        public static float GrenadeRate(double timeLeft, double clear)
        {
            return (timeLeft > 3.0 ? 14f : 3f) * (clear > 0.0 ? 0.25f : 1f);
        }

        public static float QualityScale(string quality) => quality == "low" ? 0.5f : (quality == "high" ? 1.25f : 1f);

        /// <summary>Số cụm khói đen của một vụ nổ (đạn pháo/mìn to hơn lựu đạn).</summary>
        public static int BlastPuffs(bool big, string quality) => Mathf.Max(3, Mathf.RoundToInt((big ? 14 : 8) * QualityScale(quality)));

        /// <summary>Số cụm bụi cuộn khi sập nhà: vòng lăn ra theo bán kính nhà + cột bụi giữa.</summary>
        public static int CollapsePuffs(double radius, string quality)
        {
            float n = Mathf.Clamp(14f + (float)radius * 2.2f, 16f, 40f);
            return Mathf.RoundToInt(n * QualityScale(quality));
        }
    }

    /// <summary>
    /// Khói nổ, bom khói, bụi cuộn sập nhà và khói hiệu thùng dù bằng ba ParticleSystem dựng sẵn trong code: vật liệu
    /// URP Particles/Lit (nhận nắng, bóng, ánh môi trường, normal map flipbook), soft particles, trôi theo gió.
    /// Số hạt cố định (<see cref="MaxBlast"/> + <see cref="MaxDense"/> + <see cref="MaxBillow"/>), phát bằng EmitParams nên
    /// không cấp phát lúc chạy. Không có vật liệu (chưa sinh asset) thì <see cref="IsReady"/> = false và DestructionWorld
    /// quay về bụi cầu cũ của DebrisPool.
    /// </summary>
    public sealed class SmokeFx : MonoBehaviour
    {
        public const int MaxBlast = 200;
        public const int MaxDense = 300;
        public const int MaxBillow = 160;
        /// <summary>Khói bom khói dày che tầm nhìn (server thử tầm nhìn theo vị trí bom) nên chỉ trôi rất ít theo gió.</summary>
        public const float DenseWindFactor = 0.15f;
        /// <summary>Số cụm phát ngay lúc bom khói nổ (sau đó theo nhịp state.smokes).</summary>
        public const int GrenadeOpeningPuffs = 10;

        [SerializeField] private DestructionFxLibrary library;

        private ParticleSystem _blast;
        private ParticleSystem _dense;
        private ParticleSystem _billow;
        private ParticleSystem.EmitParams _ep;
        private readonly System.Random _rng = new System.Random(4242);
        private bool _built;
        private Vector2 _wind;
        private Material _material;

        public bool IsReady => _built;
        /// <summary>Vật liệu khói đang dùng (Mat_Fx_SmokeLit từ DestructionFxLibrary); null trước khi dựng.</summary>
        public Material SharedMaterial => _material;
        public Vector2 Wind => _wind;
        public ParticleSystem Blast => _blast;
        public ParticleSystem Dense => _dense;
        public ParticleSystem Billow => _billow;
        public int ActiveParticleCount =>
            (_blast != null ? _blast.particleCount : 0) + (_dense != null ? _dense.particleCount : 0) + (_billow != null ? _billow.particleCount : 0);

        public void SetLibrary(DestructionFxLibrary lib)
        {
            library = lib;
        }

        /// <summary>Dựng hệ hạt một lần. Trả false nếu thiếu vật liệu khói lit.</summary>
        public bool EnsureBuilt()
        {
            if (_built) return true;
            DestructionFxLibrary lib = library != null ? library : DestructionFxLibrary.Load();
            _material = lib != null ? lib.SmokeLit : null;
            if (_material == null) return false;

            _blast = Build("Smoke_Blast", MaxBlast, drag: 0.6f, sizeEnd: 2.6f, fadeIn: 0.06f, hold: 0.55f);
            _dense = Build("Smoke_Grenade", MaxDense, drag: 0.55f, sizeEnd: 3.6f, fadeIn: 0.08f, hold: 0.8f);
            _billow = Build("Smoke_CollapseBillow", MaxBillow, drag: 0.9f, sizeEnd: 2.4f, fadeIn: 0.05f, hold: 0.5f);
            _built = true;
            ApplyWind(SmokeMath.WindFromGlobal(Shader.GetGlobalVector(SmokeMath.GrassWindProperty)));
            return true;
        }

        private void LateUpdate()
        {
            if (!_built) return;
            ApplyWind(SmokeMath.WindFromGlobal(Shader.GetGlobalVector(SmokeMath.GrassWindProperty)));
        }

        /// <summary>Đặt gió (m/s, xz Unity). Gió mạnh dần theo tuổi hạt (khói bốc cao gặp gió mạnh hơn).</summary>
        public void ApplyWind(Vector2 wind)
        {
            _wind = wind;
            if (!_built) return;
            SetWind(_blast, wind);
            SetWind(_billow, wind * 0.8f);
            SetWind(_dense, wind * DenseWindFactor);
        }

        private static void SetWind(ParticleSystem ps, Vector2 w)
        {
            var vol = ps.velocityOverLifetime;
            var x = vol.x; x.curveMultiplier = w.x; vol.x = x;
            var z = vol.z; z.curveMultiplier = w.y; vol.z = z;
        }

        /// <summary>Khói đen bốc lên sau vụ nổ (lựu đạn, đạn pháo, mìn) kèm vòng bụi thấp lăn ra.</summary>
        public void EmitBlast(Vector3 pos, bool big, string quality)
        {
            if (TenTides.Core.Combat.WaterImpact.TryBlast(pos.x, pos.y, pos.z, big ? 9f : 5f)) return;
            if (!EnsureBuilt()) return;
            int n = SmokeMath.BlastPuffs(big, quality);
            float spread = big ? 1.4f : 0.7f;
            for (int i = 0; i < n; i++)
            {
                float a = R() * Mathf.PI * 2f;
                float d = Mathf.Sqrt(R()) * spread;
                float sp = (big ? 1.6f : 1.0f) * (0.4f + R());
                _ep.position = pos + new Vector3(Mathf.Cos(a) * d, 0.3f + R() * (big ? 1.6f : 0.9f), Mathf.Sin(a) * d);
                _ep.velocity = new Vector3(Mathf.Cos(a) * sp, (big ? 2.2f : 1.5f) * (0.6f + R() * 0.8f), Mathf.Sin(a) * sp);
                _ep.startSize = (big ? 3.4f : 2.1f) * (0.75f + R() * 0.6f);
                _ep.startLifetime = (big ? 9f : 6.5f) * (0.8f + R() * 0.45f);
                _ep.rotation = R() * 360f;
                _ep.angularVelocity = (R() - 0.5f) * 30f;
                float g = 0.26f + R() * 0.14f;
                _ep.startColor = new Color(g, g * 0.95f, g * 0.9f, 0.78f);
                _blast.Emit(_ep, 1);
            }

            int ring = Mathf.Max(3, n / 2);
            for (int i = 0; i < ring; i++)
            {
                float a = (i + R() * 0.6f) / ring * Mathf.PI * 2f;
                float sp = (big ? 5.5f : 3.5f) * (0.7f + R() * 0.5f);
                _ep.position = pos + new Vector3(Mathf.Cos(a) * 0.5f, 0.35f, Mathf.Sin(a) * 0.5f);
                _ep.velocity = new Vector3(Mathf.Cos(a) * sp, 0.25f + R() * 0.4f, Mathf.Sin(a) * sp);
                _ep.startSize = (big ? 2.4f : 1.6f) * (0.8f + R() * 0.4f);
                _ep.startLifetime = 3.5f + R() * 2f;
                _ep.rotation = R() * 360f;
                _ep.angularVelocity = (R() - 0.5f) * 20f;
                _ep.startColor = new Color(0.58f, 0.52f, 0.44f, 0.55f);
                _billow.Emit(_ep, 1);
            }
        }

        /// <summary>
        /// Một cụm khói bom khói (gọi theo nhịp <see cref="SmokeMath.GrenadeRate"/>): lăn ra quanh tâm, chậm dần.
        /// // TS: apps/client/src/game/battle/Effects.tsx dòng 227–247
        /// </summary>
        public void EmitGrenadePuff(Vector3 pos, double timeLeft, float radius = 7f)
        {
            if (!EnsureBuilt()) return;
            float a = R() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(R()) * radius * 0.8f;
            float sp = 1.5f + R() * 2.5f;
            _ep.position = pos + new Vector3(Mathf.Cos(a) * r * 0.3f, 0.4f, Mathf.Sin(a) * r * 0.3f);
            _ep.velocity = new Vector3(Mathf.Cos(a) * sp, 0.25f + R() * 0.45f, Mathf.Sin(a) * sp);
            // VIS-FX-COMBAT: cụm to và đặc hơn (2,6–3,2 m, alpha 0,88) để màn khói che tầm nhìn thật (server cũng chặn tầm nhìn
            // theo vị trí bom); trắng xám sáng hơn vì khói lit (normal map) dễ thẫm khi ngược nắng.
            // Cỡ đa dạng theo hạt (E[cỡ²] 8,57 m² ≥ 8,44 m² của bản cũ) để các cụm chồng lên nhau; alpha giữ 0,88 cố định.
            _ep.startSize = 2.2f + R() * 1.4f;
            _ep.startLifetime = Mathf.Min(9f, (float)timeLeft + 2f);
            _ep.rotation = R() * 360f;
            _ep.angularVelocity = (R() - 0.5f) * 16f;
            float grey = 0.86f + R() * 0.12f;
            _ep.startColor = SmokeLightFollow.Scale(new Color(grey, grey, Mathf.Min(1f, grey * 1.02f), 0.88f));
            _dense.Emit(_ep, 1);
        }

        /// <summary>Bụi cuộn lớn khi nhà sập: vòng bụi lăn sát đất ra ngoài + cột bụi bốc giữa.</summary>
        public void EmitCollapse(Vector3 center, float radius, float height, string quality)
        {
            if (!EnsureBuilt()) return;
            int n = SmokeMath.CollapsePuffs(radius, quality);
            int ring = Mathf.RoundToInt(n * 0.65f);
            for (int i = 0; i < ring; i++)
            {
                float a = (i + R()) / ring * Mathf.PI * 2f;
                float d = radius * (0.5f + R() * 0.5f);
                float sp = (3f + R() * 4f) * Mathf.Clamp(radius / 5f, 0.7f, 1.6f);
                _ep.position = center + new Vector3(Mathf.Cos(a) * d, 0.6f + R() * 1.2f, Mathf.Sin(a) * d);
                _ep.velocity = new Vector3(Mathf.Cos(a) * sp, 0.3f + R() * 0.8f, Mathf.Sin(a) * sp);
                _ep.startSize = 3.6f + R() * 2.6f;
                _ep.startLifetime = 7f + R() * 4f;
                _ep.rotation = R() * 360f;
                _ep.angularVelocity = (R() - 0.5f) * 24f;
                float g = 0.62f + R() * 0.1f;
                _ep.startColor = new Color(g * 1.06f, g, g * 0.86f, 0.7f);
                _billow.Emit(_ep, 1);
            }
            int column = n - ring;
            for (int i = 0; i < column; i++)
            {
                float a = R() * Mathf.PI * 2f;
                float d = Mathf.Sqrt(R()) * radius * 0.6f;
                _ep.position = center + new Vector3(Mathf.Cos(a) * d, R() * Mathf.Max(1f, height), Mathf.Sin(a) * d);
                _ep.velocity = new Vector3(Mathf.Cos(a) * 0.6f, 1.2f + R() * 1.8f, Mathf.Sin(a) * 0.6f);
                _ep.startSize = 4.2f + R() * 3f;
                _ep.startLifetime = 8f + R() * 4f;
                _ep.rotation = R() * 360f;
                _ep.angularVelocity = (R() - 0.5f) * 14f;
                float g = 0.66f + R() * 0.1f;
                _ep.startColor = new Color(g * 1.05f, g, g * 0.88f, 0.62f);
                _blast.Emit(_ep, 1);
            }
        }

        /// <summary>Khói hiệu màu (thùng thả dù) bốc thẳng rồi trôi theo gió.</summary>
        public void EmitSignal(Vector3 pos, Color color)
        {
            if (!EnsureBuilt()) return;
            _ep.position = pos + new Vector3((R() - 0.5f) * 0.2f, 0f, (R() - 0.5f) * 0.2f);
            _ep.velocity = new Vector3((R() - 0.5f) * 0.4f, 2.2f + R() * 0.8f, (R() - 0.5f) * 0.4f);
            _ep.startSize = 0.9f + R() * 0.4f;
            _ep.startLifetime = 7f + R() * 2f;
            _ep.rotation = R() * 360f;
            _ep.angularVelocity = (R() - 0.5f) * 40f;
            _ep.startColor = color;
            _blast.Emit(_ep, 1);
        }

        /// <summary>Tua mô phỏng (dùng trong Edit mode: test, ảnh chụp).</summary>
        public void Simulate(float dt)
        {
            if (!_built) return;
            _blast.Simulate(dt, true, false, false);
            _dense.Simulate(dt, true, false, false);
            _billow.Simulate(dt, true, false, false);
        }

        public void ClearAll()
        {
            if (!_built) return;
            _blast.Clear(true);
            _dense.Clear(true);
            _billow.Clear(true);
        }

        private float R() => (float)_rng.NextDouble();

        private ParticleSystem Build(string name, int max, float drag, float sizeEnd, float fadeIn, float hold)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 1f;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.gravityModifier = -0.02f; // khói nóng nổi nhẹ
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.25f, 0.55f + (sizeEnd - 0.45f) * 0.45f), new Keyframe(1f, sizeEnd)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.96f, 0.96f, 0.96f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(0.85f, hold), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            // Gió: hệ số 0.5 lúc mới sinh, gấp 2 khi khói đã bốc cao (TS: gpuParticles.ts dòng 225–227).
            var vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.World;
            var ramp = new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.6f, 2f), new Keyframe(1f, 2f));
            vol.x = new ParticleSystem.MinMaxCurve(0f, ramp);
            vol.y = new ParticleSystem.MinMaxCurve(0f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, 0f)));
            vol.z = new ParticleSystem.MinMaxCurve(0f, ramp);

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.limit = 100f;
            lim.dampen = 0f;
            lim.drag = drag;
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.15f;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, 0.999f)));
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
            tsa.cycleCount = 1;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = _material;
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

            ps.Play(true);
            return ps;
        }
    }
}
