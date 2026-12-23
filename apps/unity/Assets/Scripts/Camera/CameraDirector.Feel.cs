using TenTides.Core.Combat;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Settings;
using Unity.Cinemachine;
using UnityEngine;

namespace TenTides.CameraSystem
{
    /// <summary>
    /// Phần "cảm giác" của CameraDirector (B-GUN-5, B-GUN-7, B-VIS-7): rung vai khi tự bắn bằng một Impulse riêng cộng cú ngóc lên
    /// ngắn và rung tần số cao (<see cref="FireJolt"/>), rung màn hình khi đạn sượt (<see cref="FeelBus.NotifyWhizShake"/>), và chuyển xung
    /// trúng đạn/nổ gần cùng chế độ camera sang <see cref="FeelBus"/> cho hậu kỳ phản hồi (FeelPostFx). Chỉ là cảm giác:
    /// không đổi độ giật thật (Core Recoil). Móc trong CameraDirector.cs: <c>FeelStep()</c> (StepCameraDirector) và
    /// <c>FeelDisable()</c> (OnDisable). Không có TS tương ứng (Unity thuần).
    /// </summary>
    public sealed partial class CameraDirector
    {
        private CinemachineImpulseSource _fireImpulseSource;
        private NetClient _feelNet;
        private bool _feelShakeSubscribed;
        private readonly FireJolt _fireJolt = new FireJolt();
        private readonly ShakeBank _whizBank = new ShakeBank();
        private readonly HurtJolt _hurtJolt = new HurtJolt();
        private readonly HurtShockGate _hurtShockGate = new HurtShockGate();

        /// <summary>Cú giật đầu khi bị bắn trúng (W23; cho test/chẩn đoán).</summary>
        public HurtJolt HurtJoltState => _hurtJolt;

        /// <summary>Số cú rung do đạn sượt đã phát (cho test/chẩn đoán).</summary>
        public int WhizImpulseCount { get; private set; }

        /// <summary>Lượng rung do đạn sượt đang cộng dồn (tan theo e^(−7t), như web).</summary>
        public float WhizShakeAmount => _whizBank.Amount;

        /// <summary>Cú ngóc lên + rung tần số cao của phát bắn gần nhất (cho test/chẩn đoán).</summary>
        public FireJolt FireJoltState => _fireJolt;

        /// <summary>Số lần rung vai đã phát (cho test/chẩn đoán).</summary>
        public int FireImpulseCount { get; private set; }

        /// <summary>Source Impulse của rung vai (null tới khi bắn phát đầu).</summary>
        public CinemachineImpulseSource FireImpulseSource => _fireImpulseSource;

        /// <summary>Gọi mỗi khung trước brain.ManualUpdate: đồng bộ chế độ camera vào FeelBus và đăng ký xung trúng/nổ.</summary>
        private void FeelStep()
        {
            if (netClient != _feelNet)
            {
                FeelDisable();
                _feelNet = netClient;
                if (_feelNet != null)
                {
                    _feelNet.OnHurtReceived += FeelHurt;
                    _feelNet.OnBoomReceived += FeelBoom;
                }
            }

            if (!_feelShakeSubscribed)
            {
                _feelShakeSubscribed = true;
                FeelBus.FireShake += EmitFire;
            }

            FeelBus.OnFoot = _currentMode == CameraMode.Soldier;
            FeelBus.ViewCamera = mainCamera;

            FeelStepShakes(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// Mỗi khung: trừ độ trễ và phát các cú rung đạn-sượt đến hạn, tan lượng rung cộng dồn, rồi áp cú ngóc lên/rung tần số cao của
        /// phát bắn lên camera lính (trước brain.ManualUpdate; camera lính được đồng bộ lại từ Main Camera mỗi khung nên không cộng dồn).
        /// </summary>
        private void FeelStepShakes(float dt)
        {
            FeelBus.AdvanceWhiz(dt);
            while (FeelBus.TryPopDueWhiz(out float amount, out float cap))
            {
                EmitWhizShake(amount, cap);
            }

            _whizBank.Step(dt);
            _fireJolt.Step(dt);
            _hurtJolt.Step(dt);
            if (soldierCamera != null && _currentMode == CameraMode.Soldier && brain != null && !brain.IsBlending
                && (_fireJolt.PitchDeg != 0f || _fireJolt.RollDeg != 0f || !_hurtJolt.IsResting))
            {
                // Góc X âm = nhìn lên trong Unity. Cú giật khi bị trúng cộng thêm xoay ngang + nghiêng theo hướng đạn.
                soldierCamera.transform.Rotate(-_fireJolt.PitchDeg - _hurtJolt.PitchDeg, _hurtJolt.YawDeg, _fireJolt.RollDeg + _hurtJolt.RollDeg, Space.Self);
            }
        }

        /// <summary>
        /// Rung màn hình khi đạn người khác sượt qua mình (B-GUN-7), gọi khi tiếng nứt tới. Cộng dồn có trần như <c>shake.amount</c> của web
        /// rồi phát phần đã cộng thành Impulse (cùng nguồn với trúng đạn). Không làm gì khi "tắt rung màn hình".
        /// // TS: apps/client/src/game/battle/Effects.tsx dòng 929–939
        /// </summary>
        public void EmitWhizShake(float amount, float cap)
        {
            if (!this)
            {
                FeelDisable();
                return;
            }

            if (!GameSettings.IsScreenShakeEnabled(GameSettings.Current))
            {
                return;
            }

            float applied = _whizBank.Add(amount, cap);
            if (applied <= 0f)
            {
                return;
            }

            EnsureImpulseSources();
            if (hurtImpulseSource != null)
            {
                Vector3 camPos = mainCamera != null ? mainCamera.transform.position : transform.position;
                hurtImpulseSource.GenerateImpulseAtPositionWithVelocity(camPos, Vector3.down * applied);
                ImpulseCount++;
                WhizImpulseCount++;
            }
        }

        private void FeelDisable()
        {
            if (_feelShakeSubscribed)
            {
                _feelShakeSubscribed = false;
                FeelBus.FireShake -= EmitFire;
            }

            if (_feelNet != null)
            {
                _feelNet.OnHurtReceived -= FeelHurt;
                _feelNet.OnBoomReceived -= FeelBoom;
                _feelNet = null;
            }
        }

        private void FeelHurt(HurtMessage msg)
        {
            if (msg == null) return;
            FeelBus.NotifyPulse(FeelMath.PulseFromDamage(msg.amount));
            HurtBus.Raise((float)msg.amount, msg.armor, msg.head == 1); // âm giật mình (AudioEngine.HurtFeel.cs)
            HurtKick(msg);
        }

        /// <summary>
        /// W23: đầu giật 3–5° hồi 0,25 s hướng theo đạn tới, thân nhẹ hơn; <see cref="HurtShockGate"/> giới hạn tần suất.
        /// Tắt khi "tắt rung màn hình".
        /// </summary>
        private void HurtKick(HurtMessage msg)
        {
            float kick = HurtJolt.KickDeg(msg.amount, msg.armor, msg.head == 1, GameSettings.Current, out bool head);
            if (kick <= 0f) return;
            HurtShockGate.Shock shock = _hurtShockGate.Allow(Time.unscaledTimeAsDouble * 1000.0, head, out float scale);
            if (shock == HurtShockGate.Shock.None) return;

            float side = 0f;
            if (mainCamera != null)
            {
                Transform cam = mainCamera.transform;
                Vector3 src = NetClient.WebToUnityPosition(msg.x, cam.position.y, msg.z);
                Vector3 local = cam.InverseTransformDirection(src - cam.position);
                local.y = 0f;
                float m = local.magnitude;
                if (m > 0.05f) side = local.x / m;
            }

            _hurtJolt.Hit(kick * scale, shock == HurtShockGate.Shock.Head, side);
        }

        private void FeelBoom(BoomMessage msg)
        {
            if (msg == null) return;
            // Khói và choáng không có xung (choáng đã có mức riêng từ trạng thái người chơi).
            if (msg.kind == BoomMessage.KindValues.Smoke || msg.kind == BoomMessage.KindValues.Flash) return;
            Vector3 pos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            FeelBus.NotifyPulse(FeelMath.PulseFromExplosion(GetDistanceToCamera(pos)));
        }

        /// <summary>
        /// Rung vai khi người chơi cục bộ tự bắn. <paramref name="strength"/> tính bằng
        /// <see cref="FeelMath.ComputeFireStrength"/> (0 khi "tắt rung" hoặc tắt hiệu ứng thì không phát gì).
        /// Impulse đặt tại camera nên không suy giảm theo khoảng cách.
        /// </summary>
        public void EmitFire(float strength)
        {
            // Đối tượng đã bị huỷ mà còn nằm trong FeelBus.FireShake (OnDisable không chạy): tự gỡ.
            if (!this)
            {
                FeelDisable();
                return;
            }

            if (strength <= 0f)
            {
                return;
            }

            // Cú ngóc lên ngắn + rung tần số cao: thêm vào Impulse, theo lớp súng qua cường độ. Qua ống phóng đại giảm mạnh (cùng góc to hơn trên màn hình).
            GameSettingsData settings = GameSettings.Current;
            float scopeDamp = FeelBus.Scoped && FeelBus.AdsT > 0.5f ? 0.3f : 1f;
            _fireJolt.Kick(
                CameraImpulseLogic.ComputeFirePitchUpDeg(strength, in settings) * scopeDamp,
                CameraImpulseLogic.ComputeFireBuzzDeg(strength, in settings) * scopeDamp,
                UnityEngine.Random.value < 0.5f ? -1f : 1f);

            EnsureImpulseSources();
            if (_fireImpulseSource == null)
            {
                Transform impRoot = transform.Find("ImpulseSources");
                if (impRoot == null) return;
                // Phát ngắn và gắt hơn nổ: 4 ms lên, 12 ms giữ, 100 ms tan.
                EnsureImpulseSource(ref _fireImpulseSource, impRoot, "Impulse_Fire", 0.004f, 0.012f, 0.10f);
            }

            if (_fireImpulseSource != null)
            {
                Vector3 camPos = mainCamera != null ? mainCamera.transform.position : transform.position;
                _fireImpulseSource.GenerateImpulseAtPositionWithVelocity(camPos, Vector3.down * strength);
                ImpulseCount++;
                FireImpulseCount++;
            }
        }
    }
}
