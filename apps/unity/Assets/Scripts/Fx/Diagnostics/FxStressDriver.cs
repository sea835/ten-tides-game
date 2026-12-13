using TenTides.DestructionView;
using TenTides.VehiclesView;
using TenTides.WreckSmoke;
using UnityEngine;

namespace TenTides.FxDiagnostics
{
    /// <summary>
    /// Tải xấu nhất cho phép đo bộ đệm vòng (FX-BLACK-FIX): trong N giây quanh người chơi phát 10 vụ nổ (pháo/mìn/lựu đạn), 3 bom khói
    /// (14 cụm/s mỗi bom) và 4 xác cháy (11 nhịp/s), thêm vết xích nếu có TrackMarkRenderer. Chỉ dùng cho snippet đo/Editor, không có trong luồng trận.
    /// </summary>
    public sealed class FxStressDriver : MonoBehaviour
    {
        private Transform _around;
        private float _left;
        private float _total;
        private float _nextBoom;
        private int _booms;
        private float _smokeAcc;
        private float _wreckAcc;
        private float _markAcc;
        private SmokeFx _smoke;
        private TrackMarkRenderer _marks;

        public int Explosions => _booms;

        public void Begin(Transform around, float seconds)
        {
            _around = around;
            _left = seconds;
            _total = seconds;
            _nextBoom = 0f;
            _booms = 0;
            _smoke = FindFirstObjectByType<SmokeFx>();
            _marks = FindFirstObjectByType<TrackMarkRenderer>();
        }

        private Vector3 Spot(int i, float dist)
        {
            Vector3 fwd = _around.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 p = _around.position + fwd * dist + right * ((i % 5) * 6f - 12f);
            p.y = _around.position.y - 1.7f;
            return p;
        }

        private void Update()
        {
            if (_around == null) { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            _left -= dt;
            if (_left <= 0f) { Destroy(gameObject); return; }
            float elapsed = _total - _left;
            CombatFx cfx = CombatFx.Instance;
            if (elapsed >= _nextBoom && _booms < 10)
            {
                ExplosionKind kind = _booms % 3 == 0 ? ExplosionKind.Shell : (_booms % 3 == 1 ? ExplosionKind.Grenade : ExplosionKind.Mine);
                cfx.Explode(kind, Spot(_booms, 14f + _booms), 1.2f);
                _booms++;
                _nextBoom += _total / 11f;
            }

            _smokeAcc += dt * 14f;
            while (_smokeAcc >= 1f)
            {
                _smokeAcc -= 1f;
                if (_smoke != null)
                {
                    for (int g = 0; g < 3; g++) _smoke.EmitGrenadePuff(Spot(g * 2, 12f), Mathf.Max(3f, _left));
                }
            }

            _wreckAcc += dt * 11f;
            while (_wreckAcc >= 1f)
            {
                _wreckAcc -= 1f;
                for (int w = 0; w < 4; w++) cfx.EmitWreckBurn(Spot(w, 24f), 1.15f, 1f, new Vector2(1f, 0.5f), 1f);
            }

            _markAcc += dt * 8f;
            while (_markAcc >= 1f)
            {
                _markAcc -= 1f;
                if (_marks != null)
                {
                    Vector3 a = Spot(2, 8f) + new Vector3(elapsed, 0f, 0f);
                    _marks.Add(a, a + new Vector3(1.2f, 0f, 0.3f), 0.45f, Time.realtimeSinceStartup, null);
                }
            }
        }
    }
}
