using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Audio;
using TenTides.Core.Air;
using TenTides.Core.Destruction;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>
    /// Âm thanh trên không (B-AUD-4, B-AUD-5): cánh quạt trực thăng (nhịp cánh theo độ quay + tua-bin, Doppler, lọc thấp khi ngồi
    /// trong), bíp khoá IGLA, còi cảnh báo buồng lái, pháo sáng, tên lửa rời ống, còi báo động + tiếng rít của mưa pháo.
    /// Tự gắn vào AirWorld (AirWorld.EnsureBuilderAndFx); nghe NetClient/Room trực tiếp.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class AirAudioDriver : MonoBehaviour
    {
        private sealed class HeliAudio
        {
            public readonly MotionTracker Motion = new MotionTracker();
            public int Stamp;
        }

        [SerializeField] private NetClient netClient;
        [SerializeField] private AirWorld world;
        [SerializeField] private AirDefenseController defense;

        private VehicleEngineVoices _voices;
        private SirenPlayer _sirens;
        private AudioEngine _engine;
        private readonly Dictionary<string, HeliAudio> _heli = new Dictionary<string, HeliAudio>(8);
        private readonly List<string> _stale = new List<string>(4);
        private readonly BeepTimer _lockTimer = new BeepTimer();
        private readonly BeepTimer _warnTimer = new BeepTimer();
        private Room<IslandState> _room;
        private Action _offAirFx;
        private Action _offStreakFx;
        private int _frame;
        private float _nextFindDefense;
        private bool _subscribed;

        public VehicleEngineVoices Voices => _voices;
        public SirenPlayer Sirens => _sirens;

        private void Awake()
        {
            if (world == null) world = GetComponent<AirWorld>();
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
        }

        private void OnEnable()
        {
            if (netClient != null && !_subscribed)
            {
                netClient.OnRoomReady += BindRoom;
                netClient.OnRoomLeft += HandleRoomLeft;
                _subscribed = true;
                if (netClient.Room != null) BindRoom(netClient.Room);
            }
        }

        private void OnDisable()
        {
            if (netClient != null && _subscribed)
            {
                netClient.OnRoomReady -= BindRoom;
                netClient.OnRoomLeft -= HandleRoomLeft;
                _subscribed = false;
            }

            UnbindRoom();
            _voices?.StopAll();
            _sirens?.StopAll();
        }

        private void BindRoom(Room<IslandState> room)
        {
            if (room == null || room == _room) return;
            UnbindRoom();
            _room = room;
            _offAirFx = room.OnMessage<AirFxMessage>(ServerMessageNames.AirFx, HandleAirFx);
            _offStreakFx = room.OnMessage<StreakFxMessage>(ServerMessageNames.StreakFx, HandleStreakFx);
        }

        private void UnbindRoom()
        {
            _offAirFx?.Invoke();
            _offAirFx = null;
            _offStreakFx?.Invoke();
            _offStreakFx = null;
            _room = null;
        }

        private void HandleRoomLeft(int code)
        {
            UnbindRoom();
            _voices?.StopAll();
            _sirens?.StopAll();
            _heli.Clear();
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            AudioEngine engine = AudioEngine.Instance;
            if (engine == null)
            {
                return;
            }

            if (_engine != engine)
            {
                _engine = engine;
                _voices = new VehicleEngineVoices(engine);
                _sirens = new SirenPlayer(engine);
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            _frame++;

            StepHelis(engine, dt, nowMs);
            StepLockBeeps(engine, nowMs);
            _voices.EndFrame(dt);
            _sirens.Tick(dt);
        }

        private void StepHelis(AudioEngine engine, float dt, double nowMs)
        {
            if (world == null)
            {
                return;
            }

            foreach (KeyValuePair<string, AirWorld.AirEntry> kv in world.Entries)
            {
                AirWorld.AirEntry e = kv.Value;
                if (e == null || !e.IsHeli || e.State == null || e.Visuals == null || e.Visuals.Root == null)
                {
                    continue;
                }

                bool local = e.HasLocalOverride;
                bool wreck = e.State.hp <= 0;

                // Còi cảnh báo trong buồng lái: cả tổ lái nghe (TS: Heli.tsx dòng 643–646).
                if (local && !wreck && e.State.alert > 0 && _warnTimer.Due(nowMs, BeepCadence.WarnIntervalMs(e.State.alert)))
                {
                    engine.PlayCockpitWarning(e.State.alert);
                }

                if (wreck || e.Spin <= 0.02f)
                {
                    continue;
                }

                if (!_heli.TryGetValue(kv.Key, out HeliAudio h))
                {
                    h = new HeliAudio();
                    _heli[kv.Key] = h;
                }

                h.Stamp = _frame;
                Vector3 pos = e.Visuals.Root.transform.position + Vector3.up * 2f;
                h.Motion.Step(pos, dt);
                float speed = new Vector2(h.Motion.Velocity.x, h.Motion.Velocity.z).magnitude;
                // TS: Heli.tsx dòng 346: tải = kéo cần + chúc mũi; xe khác: tốc độ / maxSpeed.
                float load = Mathf.Clamp01(Mathf.Max(speed / (float)HeliSpec.MaxSpeed, (float)Math.Abs(e.AnimTilt) * 1.5f));
                var frame = new EngineFrame { Speed = speed, Load = load, Spin = e.Spin, Local = local };
                _voices.Submit(kv.Key, EngineKind.Heli, pos, in frame);
            }

            _stale.Clear();
            foreach (KeyValuePair<string, HeliAudio> kv in _heli)
            {
                if (kv.Value.Stamp != _frame) _stale.Add(kv.Key);
            }

            for (int i = 0; i < _stale.Count; i++) _heli.Remove(_stale[i]);
        }

        /// <summary>Bíp khoá IGLA: đang khoá bíp chậm, khoá chín bíp nhanh (TS: AirDefense.tsx dòng 80–83).</summary>
        private void StepLockBeeps(AudioEngine engine, double nowMs)
        {
            if (defense == null && Time.unscaledTime >= _nextFindDefense)
            {
                defense = FindFirstObjectByType<AirDefenseController>();
                _nextFindDefense = Time.unscaledTime + 1f;
            }

            LockState lk = defense != null ? defense.CurrentLock : null;
            if (lk == null)
            {
                _lockTimer.Reset();
                return;
            }

            bool locked = AirClient.LockedNow(lk, nowMs);
            if (_lockTimer.Due(nowMs, BeepCadence.LockIntervalMs(locked)))
            {
                engine.PlayLockBeep(locked);
            }
        }

        private void HandleAirFx(AirFxMessage msg)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (msg == null || engine == null || !Application.isPlaying) return;
            Vector3 pos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
            if (msg.kind == AirFxMessage.KindValues.Flare)
            {
                engine.PlayFlares(pos);
                return;
            }

            // Đoạn đầu tiên (vị trí trước = vị trí hiện tại) là lúc tên lửa rời ống.
            bool first = msg.px == msg.x && msg.py == msg.y && msg.pz == msg.z;
            if (first && msg.kind == AirFxMessage.KindValues.Missile)
            {
                engine.PlayMissileLaunch(pos);
            }
        }

        /// <summary>Mưa pháo: tiếng rít từng loạt, còi báo động nếu ở gần (TS: StreakHud.tsx dòng 78–91).</summary>
        private void HandleStreakFx(StreakFxMessage msg)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (msg == null || engine == null || !Application.isPlaying) return;
            if (msg.kind == StreakFxMessage.KindValues.Salvo)
            {
                if (msg.pts == null) return;
                for (int i = 0; i < msg.pts.Length; i++)
                {
                    double[] p = msg.pts[i];
                    if (p == null || p.Length < 3) continue;
                    engine.PlayMortarWhistle(NetClient.WebToUnityPosition(p[0], p[1], p[2]), (float)msg.t);
                }

                return;
            }

            if (msg.kind == StreakFxMessage.KindValues.Artillery && _sirens != null)
            {
                Vector3 pos = NetClient.WebToUnityPosition(msg.x, msg.y, msg.z);
                Vector3 l = engine.ListenerPosition;
                float d = Mathf.Sqrt((pos.x - l.x) * (pos.x - l.x) + (pos.z - l.z) * (pos.z - l.z));
                if (d <= (float)ArtilleryFire.Siren)
                {
                    _sirens.Start(pos, (float)(ArtilleryFire.Warn + ArtilleryFire.Every * (ArtilleryFire.Salvos - 1)), (float)ArtilleryFire.Siren + 60f);
                }
            }
        }
    }
}
