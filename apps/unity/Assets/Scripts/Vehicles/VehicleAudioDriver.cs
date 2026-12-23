using System.Collections.Generic;
using TenTides.Audio;
using TenTides.Core.Protocol;
using TenTides.Net;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Âm thanh của xe mặt đất (B-AUD-4, B-AUD-5): máy xe tăng/jeep/thuyền/rhib theo vòng tua + tải + số, xích, tiếng đâm,
    /// pháo xe tăng, cối + tiếng rít đạn tới, đạn nảy giáp, xích đứt, lớp nổ nặng cho đạn pháo/mìn.
    /// Tự gắn vào VehicleWorld (VehicleWorld.EnsureBuilderAndFx) và nghe NetClient trực tiếp: không sửa luồng fx hiện có.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class VehicleAudioDriver : MonoBehaviour
    {
        private sealed class EntryAudio
        {
            public readonly ImpactDetector Impact = new ImpactDetector();
            public readonly AccelLoad Load = new AccelLoad();
            public float PrevYaw, Turn;
            public bool HasYaw;
            public int Stamp;
        }

        [SerializeField] private NetClient netClient;
        [SerializeField] private VehicleWorld world;

        private static VehicleAudioDriver s_instance;

        private VehicleEngineVoices _voices;
        private AudioEngine _voicesEngine;
        private readonly Dictionary<string, EntryAudio> _per = new Dictionary<string, EntryAudio>(16);
        private readonly List<string> _stale = new List<string>(4);
        private int _frame;
        private bool _subscribed;

        public VehicleEngineVoices Voices => _voices;

        private void Awake()
        {
            if (world == null) world = GetComponent<VehicleWorld>();
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
        }

        private void OnEnable()
        {
            s_instance = this;
            Subscribe();
        }

        private void OnDisable()
        {
            if (s_instance == this) s_instance = null;
            Unsubscribe();
            _voices?.StopAll();
        }

        private void Subscribe()
        {
            if (_subscribed || netClient == null)
            {
                return;
            }

            netClient.OnVehicleFxReceived += HandleVehicleFx;
            netClient.OnMortarFxReceived += HandleMortarFx;
            netClient.OnShotReceived += HandleShot;
            netClient.OnBoomReceived += HandleBoom;
            netClient.OnRoomLeft += HandleRoomLeft;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || netClient == null)
            {
                return;
            }

            netClient.OnVehicleFxReceived -= HandleVehicleFx;
            netClient.OnMortarFxReceived -= HandleMortarFx;
            netClient.OnShotReceived -= HandleShot;
            netClient.OnBoomReceived -= HandleBoom;
            netClient.OnRoomLeft -= HandleRoomLeft;
            _subscribed = false;
        }

        /// <summary>
        /// Hook từ VehicleController: xe tăng của mình vừa bắn (đầu nòng, toạ độ Unity). Server không gửi lại tin `shot`
        /// cho chính mình nên tiếng pháo của mình phải phát tại chỗ (TS: Vehicles.tsx dòng 443).
        /// </summary>
        public static void NotifyLocalCannon(Vector3 muzzleUnity)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (engine != null && Application.isPlaying)
            {
                engine.PlayCannon(null, true);
            }
        }

        private void LateUpdate()
        {
            if (world == null || !Application.isPlaying)
            {
                return;
            }

            AudioEngine engine = AudioEngine.Instance;
            if (engine == null)
            {
                return;
            }

            if (_voices == null || _voicesEngine != engine)
            {
                _voices = new VehicleEngineVoices(engine);
                _voicesEngine = engine;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _frame++;
            foreach (KeyValuePair<string, VehicleWorld.VehicleEntry> kv in world.Entries)
            {
                VehicleWorld.VehicleEntry e = kv.Value;
                if (e == null || e.State == null || e.Visuals == null || e.Visuals.Root == null)
                {
                    continue;
                }

                if (!VehicleEngineProfile.TryFromVehicleKind(e.Kind, out EngineKind kind) || kind == EngineKind.Heli)
                {
                    continue;
                }

                bool local = e.HasLocalOverride;
                bool occupied = local || !string.IsNullOrEmpty(e.State.driver);
                if (e.State.hp <= 0 || !occupied)
                {
                    continue;
                }

                if (!_per.TryGetValue(kv.Key, out EntryAudio per))
                {
                    per = new EntryAudio();
                    _per[kv.Key] = per;
                }

                per.Stamp = _frame;
                float speed = local ? e.LocalSpeed : e.Speed;
                Vector3 pos = e.Visuals.Root.transform.position + Vector3.up;
                VehicleEngineProfile profile = VehicleEngineProfile.For(kind);
                float load = per.Load.Step(Mathf.Abs(speed), dt, profile.TopSpeed * 0.35f);

                // W23: tốc độ quay thân xe (xích rít, máy gồng) và độ dốc (leo dốc = máy chịu tải dù tốc độ không tăng).
                Transform root = e.Visuals.Root.transform;
                float yaw = root.eulerAngles.y;
                if (per.HasYaw && dt > 1e-4f)
                {
                    float rate = Mathf.Abs(Mathf.DeltaAngle(per.PrevYaw, yaw)) / dt;
                    per.Turn = Mathf.Lerp(per.Turn, Mathf.Clamp01(rate / 70f), 1f - Mathf.Exp(-dt / 0.15f));
                }

                per.PrevYaw = yaw;
                per.HasYaw = true;
                load = Mathf.Max(load, VehicleAudioMath.GradeLoad(root.forward.y, Mathf.Abs(speed)));

                if (per.Impact.Step(speed, dt, out float intensity))
                {
                    engine.PlayVehicleCrash(pos, intensity, kind == EngineKind.Tank, local);
                }

                var frame = new EngineFrame { Speed = speed, Load = load, Local = local, Turn = per.Turn };
                _voices.Submit(kv.Key, kind, pos, in frame);
            }

            _voices.EndFrame(dt);

            // Dọn trạng thái của xe đã biến mất.
            _stale.Clear();
            foreach (KeyValuePair<string, EntryAudio> kv in _per)
            {
                if (kv.Value.Stamp != _frame) _stale.Add(kv.Key);
            }

            for (int i = 0; i < _stale.Count; i++) _per.Remove(_stale[i]);
        }

        private void HandleRoomLeft(int code)
        {
            _voices?.StopAll();
            _per.Clear();
        }

        private void HandleVehicleFx(VehicleFxMessage msg)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (msg == null || engine == null || !Application.isPlaying) return;
            Vector3 pos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            if (msg.kind == VehicleFxMessage.KindValues.Ricochet) engine.PlayArmorRicochet(pos);
            else engine.PlayTrackSnap(pos);
        }

        private void HandleMortarFx(MortarFxMessage msg)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (msg == null || engine == null || !Application.isPlaying) return;
            Vector3 pos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            if (msg.kind == MortarFxMessage.KindValues.Whistle)
            {
                engine.PlayMortarWhistle(pos, (float)msg.t);
                return;
            }

            bool local = world != null && world.TryGetEntry(msg.vid, out VehicleWorld.VehicleEntry e) && e.HasLocalOverride;
            engine.PlayMortarFire(pos, local);
        }

        /// <summary>Pháo xe tăng của người khác (tin `shot` w = "tank"). TS: Effects.tsx dòng 852.</summary>
        private void HandleShot(ShotMessage m)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (m == null || engine == null || !Application.isPlaying || m.w != "tank" || m.o == null || m.o.Length < 3) return;
            if (netClient != null && m.id == netClient.MyPlayerId) return;
            engine.PlayCannon(NetClient.WebToUnityPosition(m.o[0], m.o[1], m.o[2]), false);
        }

        /// <summary>Đạn pháo / mìn: cộng lớp nổ nặng lên tiếng nổ chung của AudioDirector.</summary>
        private void HandleBoom(BoomMessage msg)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (msg == null || engine == null || !Application.isPlaying) return;
            float size = AudioEngine.HeavyBlastSize(msg.kind);
            if (size > 0f) engine.PlayHeavyBlastLayers(NetClient.WebToUnityPosition(msg.x, msg.y, msg.z), size);
        }
    }
}
