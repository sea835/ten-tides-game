using System.Text;
using TenTides.DestructionView;
using TenTides.WreckSmoke;
using UnityEngine;

namespace TenTides.Game
{
    /// <summary>
    /// -tt-smokewall n: n cụm khói bom khói + n vụ nổ đạn pháo lặp đều trước camera, để đo GPU của khói che kín màn hình
    /// bằng cùng một cảnh ở mọi bản build. Camera đứng trong cụm khói đầu tiên.
    /// </summary>
    public sealed class SmokeWall
    {
        private readonly int _n;
        private readonly Vector3 _pos, _fwd, _right;
        private readonly Terrain _ground;
        private float _nextPuff, _nextBoom, _nextLog;
        private int _boom;
        private ParticleSystem.Particle[] _buf = new ParticleSystem.Particle[1024];

        public SmokeWall(int n, Vector3 pos, Vector3 look, Terrain ground)
        {
            _n = n;
            _pos = pos;
            _fwd = Vector3.ProjectOnPlane(look - pos, Vector3.up).normalized;
            _right = Vector3.Cross(Vector3.up, _fwd);
            _ground = ground;
            Random.InitState(31);
        }

        private Vector3 At(float ahead, float side)
        {
            Vector3 p = _pos + _fwd * ahead + _right * side;
            p.y = _ground.SampleHeight(p) + _ground.GetPosition().y;
            return p;
        }

        public string Tick(float t)
        {
            var smoke = Object.FindFirstObjectByType<SmokeFx>();
            if (smoke != null && t >= _nextPuff)
            {
                _nextPuff = t + 0.12f;
                for (int i = 0; i < _n; i++) smoke.EmitGrenadePuff(At(i * 4f, (i % 3 - 1) * 3f * (i > 0 ? 1 : 0)), 7.0);
            }
            if (t >= _nextBoom)
            {
                _nextBoom = t + 0.5f;
                int i = _boom++ % _n;
                CombatFx.Instance.Explode(ExplosionKind.Shell, At(6f + i % 4 * 4f, (i % 3 - 1) * 4f), 1.2f);
            }
            if (t < _nextLog) return null;
            _nextLog = t + 3f;
            return Census(Camera.main);
        }

        /// <summary>Đếm: mỗi hệ hạt đang vẽ có bao nhiêu hạt và phủ màn hình bao nhiêu lớp (diện tích billboard chiếu / diện tích màn).</summary>
        private string Census(Camera cam)
        {
            var sb = new StringBuilder("smokewall:");
            float total = 0f;
            int parts = 0, systems = 0;
            float tan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            foreach (ParticleSystem ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                var r = ps.GetComponent<ParticleSystemRenderer>();
                if (!r.enabled || ps.particleCount == 0 || r.sharedMaterial == null || r.renderMode != ParticleSystemRenderMode.Billboard) continue;
                if (ps.main.maxParticles > _buf.Length) _buf = new ParticleSystem.Particle[ps.main.maxParticles];
                int n = ps.GetParticles(_buf);
                float layers = 0f;
                for (int i = 0; i < n; i++)
                {
                    Vector3 w = ps.main.simulationSpace == ParticleSystemSimulationSpace.World ? _buf[i].position : ps.transform.TransformPoint(_buf[i].position);
                    Vector3 v = cam.transform.InverseTransformPoint(w);
                    if (v.z <= cam.nearClipPlane) continue;
                    float h = Mathf.Min(_buf[i].GetCurrentSize(ps) / (2f * v.z * tan), r.maxParticleSize); // theo chiều cao màn
                    float cx = 0.5f + v.x / (2f * v.z * tan * cam.aspect), cy = 0.5f + v.y / (2f * v.z * tan);
                    float hw = h / cam.aspect * 0.5f, hh = h * 0.5f;
                    layers += Mathf.Max(0f, Mathf.Min(1f, cx + hw) - Mathf.Max(0f, cx - hw)) * Mathf.Max(0f, Mathf.Min(1f, cy + hh) - Mathf.Max(0f, cy - hh));
                }
                total += layers;
                parts += n;
                systems++;
                if (layers > 0.5f) sb.Append($" {ps.name}[{r.sharedMaterial.name}] n={n}/{ps.main.maxParticles} layers={layers:F1};");
            }
            sb.Append($" TOTAL systems={systems} particles={parts} layers={total:F1}");
            return sb.ToString();
        }
    }
}
