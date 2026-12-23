using TenTides.Audio;
using TenTides.CameraSystem;
using TenTides.Core;
using TenTides.Core.Vehicles;
using TenTides.Input;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Cảm giác bắn của đại liên gắn trên xe trinh sát / thuyền / ụ súng khi MÌNH ngồi ghế súng: giật tâm ngắm + hồi tâm, tản đạn,
    /// nhiệt nòng (kẹt ~3 s), tiếng súng riêng (AudioEngine.Mounts.cs), rung camera nhẹ, vỏ đạn rơi, thanh nhiệt ở HUD (MountHudBus).
    /// Logic thuần ở Core (<see cref="MountGunState"/>); lớp này chỉ nối vào Unity. Trực thăng (AirView không thấy lớp này) có
    /// bản gọn trong HeliController dùng cùng MountGunState / AudioEngine / CameraDirector.
    /// </summary>
    internal sealed class MountGunFeel
    {
        private const int CasingCount = 10;
        private const float CasingLife = 1.2f;

        private sealed class Casing
        {
            public Transform T;
            public Vector3 Vel;
            public Vector3 Spin;
            public float Born = -10f;
        }

        public readonly MountGunState State = new MountGunState();
        private readonly System.Random _rng = new System.Random();
        private readonly Casing[] _casings = new Casing[CasingCount];
        private GameObject _casingRoot;
        private Material _brass;
        private int _nextCasing;
        private bool _dryClicked;

        public void Reset()
        {
            State.Reset();
            _dryClicked = false;
            MountHudBus.Clear();
            if (_casingRoot != null) _casingRoot.SetActive(false);
        }

        /// <summary>Nhiệt/kẹt nòng từ VehicleState (heat 0–100, jam): server quyết định; thanh nhiệt HUD vẽ đúng số này. Gọi trước <see cref="Tick"/>.</summary>
        public void SyncServer(double nowSec, double heat100, bool jam)
        {
            if (State.SyncServer(nowSec, heat100 / 100.0, jam)) AudioEngine.Instance?.PlayMountOverheat(null);
            MountHudBus.ServerHeat = (float)State.Heat;
        }

        /// <summary>Mỗi khung hình khi ngồi ghế súng: nguội / hết kẹt, hồi tâm (trả lại góc nhìn), thả vỏ đạn, báo HUD.</summary>
        public void Tick(double nowSec, float dt, LookController look, bool aimOn, float aimX, float aimY)
        {
            bool wasLocked = State.Locked;
            State.Tick(nowSec, dt, out double downDeg, out double yawDeg);
            if (look != null && (downDeg != 0 || yawDeg != 0))
            {
                look.SetAngles(look.RawYawDeg + (float)yawDeg, look.RawPitchDeg + (float)downDeg, snap: false);
            }
            if (wasLocked && !State.Locked) _dryClicked = false;
            TickCasings(dt);
            MountHudBus.Set(Time.realtimeSinceStartupAsDouble, (float)State.Heat, State.Locked, aimOn, aimX, aimY);
        }

        /// <summary>Bóp cò mà nòng đang kẹt: một tiếng cạch mỗi lần bấm (không lặp theo nhịp giữ cò).</summary>
        public void OnTriggerWhileLocked(bool firePressed)
        {
            if (!firePressed && _dryClicked) return;
            _dryClicked = true;
            AudioEngine.Instance?.PlayMountDryClick();
        }

        /// <summary>Đăng ký một viên sắp bắn: giật + nhiệt + tản đạn. Trả hướng bắn đã tản và kết quả viên.</summary>
        public MountShotResult BeginShot(double nowSec, double speed, V3 dir, out V3 spreadDir)
        {
            MountShotResult r = State.Fire(nowSec, _rng.NextDouble(), _rng.NextDouble(), speed);
            spreadDir = MountGunState.Spread(dir, r.SpreadRad, _rng.NextDouble(), _rng.NextDouble());
            return r;
        }

        /// <summary>Gói đã gửi: đẩy tâm, tiếng, rung, vỏ đạn, tiếng xì khi quá nhiệt.</summary>
        public void OnShotSent(in MountShotResult r, double speed, Vector3 muzzleUnity, Vector3 dirUnity, LookController look, CameraDirector cam)
        {
            if (look != null)
            {
                // Pitch dương là nhìn xuống: giật lên = trừ.
                look.SetAngles(look.RawYawDeg + (float)r.KickYawDeg, look.RawPitchDeg - (float)r.KickPitchDeg, snap: false);
            }
            AudioEngine engine = AudioEngine.Instance;
            engine?.PlayMountGunshot(null, true);
            float moving = Mathf.Clamp01((float)(System.Math.Abs(speed) / MountSpec.SpreadFullSpeed));
            cam?.EmitMountFire(muzzleUnity, moving, r.Overheated);
            if (r.Casing) SpawnCasing(muzzleUnity, dirUnity);
            if (r.Overheated) engine?.PlayMountOverheat(null);
        }

        private void SpawnCasing(Vector3 muzzle, Vector3 dir)
        {
            if (_casingRoot == null) BuildCasings();
            if (_casingRoot == null) return;
            _casingRoot.SetActive(true);
            Casing c = _casings[_nextCasing];
            _nextCasing = (_nextCasing + 1) % CasingCount;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            right = right.sqrMagnitude < 1e-4f ? Vector3.right : right.normalized;
            c.T.position = muzzle - dir * 0.55f + right * 0.12f;
            c.Vel = right * Rand(2.2f, 3.6f) + Vector3.up * Rand(1.6f, 2.8f) - dir * Rand(0f, 0.8f);
            c.Spin = new Vector3(Rand(-900f, 900f), Rand(-900f, 900f), Rand(-900f, 900f));
            c.Born = Time.time;
            c.T.localScale = new Vector3(0.012f, 0.012f, 0.05f);
            c.T.gameObject.SetActive(true);
        }

        private void TickCasings(float dt)
        {
            if (_casingRoot == null) return;
            float now = Time.time;
            for (int i = 0; i < CasingCount; i++)
            {
                Casing c = _casings[i];
                if (c == null || !c.T.gameObject.activeSelf) continue;
                float age = now - c.Born;
                if (age >= CasingLife) { c.T.gameObject.SetActive(false); continue; }
                c.Vel += Vector3.down * 9.8f * dt;
                c.T.position += c.Vel * dt;
                c.T.Rotate(c.Spin * dt, Space.Self);
                // Thu nhỏ ở 0,25 s cuối để biến mất êm.
                float s = Mathf.Clamp01((CasingLife - age) / 0.25f);
                c.T.localScale = new Vector3(0.012f, 0.012f, 0.05f) * s;
            }
        }

        private void BuildCasings()
        {
            Shader sh = ShaderLibrary.ResolveLit();
            if (sh == null) return;
            _brass = new Material(sh) { name = "MountCasing_Brass", hideFlags = HideFlags.DontSave };
            Color brass = new Color(0.78f, 0.58f, 0.22f, 1f);
            if (_brass.HasProperty("_BaseColor")) _brass.SetColor("_BaseColor", brass);
            if (_brass.HasProperty("_Metallic")) _brass.SetFloat("_Metallic", 0.9f);
            if (_brass.HasProperty("_Smoothness")) _brass.SetFloat("_Smoothness", 0.7f);
            _casingRoot = new GameObject("MountCasings") { hideFlags = HideFlags.DontSave };
            for (int i = 0; i < CasingCount; i++)
            {
                GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = "casing";
                Kill(g.GetComponent<Collider>());
                g.GetComponent<MeshRenderer>().sharedMaterial = _brass;
                g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.transform.SetParent(_casingRoot.transform, false);
                g.SetActive(false);
                _casings[i] = new Casing { T = g.transform };
            }
        }

        public void Dispose()
        {
            MountHudBus.Clear();
            if (_casingRoot != null) Kill(_casingRoot);
            if (_brass != null) Kill(_brass);
            _casingRoot = null;
            _brass = null;
        }

        // Edit mode (test) cấm Destroy.
        private static void Kill(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        private float Rand(float lo, float hi) => lo + (hi - lo) * (float)_rng.NextDouble();
    }
}
