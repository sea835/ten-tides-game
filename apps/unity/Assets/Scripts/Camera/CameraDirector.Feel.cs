using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Settings;
using Unity.Cinemachine;
using UnityEngine;

namespace TenTides.CameraSystem
{
    /// <summary>
    /// Phần "cảm giác" của CameraDirector (B-GUN-5, B-VIS-7): rung vai khi tự bắn bằng một Impulse riêng, và chuyển xung
    /// trúng đạn/nổ gần cùng chế độ camera sang <see cref="FeelBus"/> cho hậu kỳ phản hồi (FeelPostFx). Chỉ là cảm giác:
    /// không đổi độ giật thật (Core Recoil). Móc trong CameraDirector.cs: <c>FeelStep()</c> (StepCameraDirector) và
    /// <c>FeelDisable()</c> (OnDisable). Không có TS tương ứng (Unity thuần).
    /// </summary>
    public sealed partial class CameraDirector
    {
        private CinemachineImpulseSource _fireImpulseSource;
        private NetClient _feelNet;
        private bool _feelShakeSubscribed;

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
