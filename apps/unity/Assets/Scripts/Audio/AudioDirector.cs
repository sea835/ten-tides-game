using TenTides.AtmosphereView;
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
    public sealed class AudioDirector : MonoBehaviour
    {
        [SerializeField] private AudioEngine audioEngine;
        [SerializeField] private NetClient netClient;
        [SerializeField] private PlayerMotor playerMotor;
        [SerializeField] private RoomMapLoader roomMapLoader;
        [SerializeField] private Camera listenerCamera;
        [SerializeField] private AtmosphereController atmosphereController;

        private PhysicsAudioWorldProbe _probe;
        private double _lastServerStun;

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
                audioEngine.SetListener(t.position, t.forward, t.right, t.up);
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

            audioEngine.PlaySample("impact_flesh", bus: Bus.Sfx, volume: 0.65f, priority: VoicePriority.Self);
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
