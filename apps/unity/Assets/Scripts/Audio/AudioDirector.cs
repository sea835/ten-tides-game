using TenTides.AtmosphereView;
using TenTides.Core.Movement;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Scene bridge connecting AudioEngine to Camera/AudioListener, PlayerMotor (ADS, underwater),
    /// RoomMapLoader (seaLevel), and NetClient (server explosions, hurt, stun).
    /// Runs after PlayerMotor.LateUpdate so listener position/rotation are up to date.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed partial class AudioDirector : MonoBehaviour
    {
        [SerializeField] private AudioEngine audioEngine;
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private Camera listenerCamera;
        [SerializeField] private AtmosphereController atmosphereController;

        private PhysicsAudioWorldProbe _probe;
        private double _lastServerStun;
        private AudioListener _cameraListener;
        private AudioListener _headListener;

        private void Awake()
        {
            if (audioEngine == null) audioEngine = GetComponent<AudioEngine>() ?? AudioEngine.Instance;
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (playerMotor == null) playerMotor = FindFirstObjectByType<PlayerMotor>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (listenerCamera == null) listenerCamera = Camera.main;
            if (atmosphereController == null) atmosphereController = FindFirstObjectByType<AtmosphereController>();

            if (audioEngine != null)
            {
                _probe = new PhysicsAudioWorldProbe(playerMotor != null ? playerMotor.transform : null);
                audioEngine.SetWorldProbe(_probe);
            }

            AttachFootsteps();
            WorldAwake();
            AttachDetailDriver();
        }

        private void OnEnable()
        {
            if (netClient != null)
            {
                netClient.OnBoomReceived += HandleBoom;
                netClient.OnHurtReceived += HandleHurt;
            }
            if (atmosphereController != null)
            {
                atmosphereController.OnLightningStrike += HandleLightningStrike;
            }

            WorldOnEnable();
        }

        private void OnDisable()
        {
            if (netClient != null)
            {
                netClient.OnBoomReceived -= HandleBoom;
                netClient.OnHurtReceived -= HandleHurt;
            }
            if (atmosphereController != null)
            {
                atmosphereController.OnLightningStrike -= HandleLightningStrike;
            }

            WorldOnDisable();
        }

        private void LateUpdate()
        {
            if (audioEngine == null)
            {
                return;
            }

            Camera cam = listenerCamera != null ? listenerCamera : Camera.main;
            if (cam != null)
            {
                Transform t = cam.transform;
                Vector3 listenerPos = ComputeListenerPosition(t.position);
                audioEngine.SetListener(listenerPos, t.forward, t.right, t.up);
                SyncNativeListener(cam, listenerPos, t.rotation);
            }

            bool aiming = playerMotor != null && playerMotor.IsAiming;
            audioEngine.SetAiming(aiming);

            float seaLevel = roomMapLoader != null && roomMapLoader.CurrentMap != null && roomMapLoader.CurrentMap.Meta != null
                ? roomMapLoader.CurrentMap.Meta.seaLevel
                : -1000f;
            float listenerY = cam != null ? cam.transform.position.y : audioEngine.ListenerPosition.y;
            audioEngine.SetUnderwater(listenerY < seaLevel - 0.05f);

            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null)
            {
                if (me.stun > 0.05 && _lastServerStun <= 0.05)
                {
                    audioEngine.TriggerStun((float)me.stun, 1f);
                }

                _lastServerStun = me.stun;
            }
            else
            {
                _lastServerStun = 0.0;
            }

            WorldLateUpdate();
            MusicLateUpdate(); // A10: nhạc nền trận (AudioDirector.Music.cs)
        }

        /// <summary>
        /// Góc nhìn thứ nhất: người nghe ở camera. Góc nhìn thứ ba: ở đầu lính (camera đứng sau lưng 1,9–3,4 m nên
        /// nghe hướng tiếng sai nếu đặt ở camera); hướng vẫn theo camera.
        /// </summary>
        private Vector3 ComputeListenerPosition(Vector3 cameraPos)
        {
            if (playerMotor == null || playerMotor.FollowCamera == null)
            {
                return cameraPos;
            }

            KinematicState st = playerMotor.State;
            bool hasBody = st != null;
            float head = hasBody
                ? ListenerPlacement.HeadHeight(
                    st.Sitting || st.Slide != null,
                    st.Swimming,
                    st.Prone,
                    st.Crouching,
                    PlayerMotor.EyeHeightSit,
                    PlayerMotor.EyeHeightSwim,
                    PlayerMotor.EyeHeightProne,
                    (float)LocalKinematics.EYE_HEIGHT_CROUCH,
                    (float)LocalKinematics.EYE_HEIGHT)
                : 0f;
            return ListenerPlacement.Position(
                playerMotor.EffectiveFirstPerson,
                playerMotor.InVehicle,
                hasBody,
                cameraPos,
                hasBody ? playerMotor.FeetPosition : cameraPos,
                head);
        }

        /// <summary>
        /// AudioListener gốc của Unity (dùng cho pan 3D của AudioSource) phải theo cùng vị trí: ở góc 3 tắt listener
        /// của camera và bật một listener riêng đặt ở đầu lính; ở góc 1 trả lại listener của camera.
        /// </summary>
        private void SyncNativeListener(Camera cam, Vector3 pos, Quaternion rot)
        {
            if (_cameraListener == null)
            {
                _cameraListener = cam.GetComponent<AudioListener>();
            }

            bool atCamera = (pos - cam.transform.position).sqrMagnitude < 1e-6f;
            if (atCamera)
            {
                if (_headListener != null && _headListener.enabled) _headListener.enabled = false;
                if (_cameraListener != null && !_cameraListener.enabled) _cameraListener.enabled = true;
                return;
            }

            if (_headListener == null)
            {
                var go = new GameObject("HeadAudioListener");
                go.transform.SetParent(transform, false);
                _headListener = go.AddComponent<AudioListener>();
                _headListener.enabled = false;
            }

            if (_cameraListener != null && _cameraListener.enabled) _cameraListener.enabled = false;
            _headListener.transform.SetPositionAndRotation(pos, rot);
            if (!_headListener.enabled) _headListener.enabled = true;
        }

        private void OnDestroy()
        {
            // Trả listener cho camera nếu thoát khi đang dùng listener ở đầu.
            if (_cameraListener != null) _cameraListener.enabled = true;
        }

        private void HandleBoom(BoomMessage msg)
        {
            if (msg == null || audioEngine == null || !Application.isPlaying)
            {
                return;
            }

            Vector3 unityPos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            audioEngine.PlayExplosion(unityPos, msg.kind);
        }

        private void HandleHurt(HurtMessage msg)
        {
            if (msg == null || audioEngine == null || !Application.isPlaying)
            {
                return;
            }

            // Có hướng từ gốc đòn (msg.x, msg.z là toạ độ web của người bắn); tiếng giáp thêm vào nếu giáp đỡ đạn.
            float y = audioEngine.ListenerPosition.y;
            Vector3 src = NetClient.WebToUnityPosition(msg.x, y, msg.z);
            audioEngine.PlayHurt(src, msg.armor);
        }

        private void HandleLightningStrike(Vector3 worldPos, float distanceMeters, float strength)
        {
            if (audioEngine == null || !Application.isPlaying)
            {
                return;
            }

            float vol = Mathf.Clamp(0.95f + 0.35f * strength, 0.6f, 1.35f);
            audioEngine.PlayThunder(worldPos, distanceMeters, vol);
        }
    }
}
