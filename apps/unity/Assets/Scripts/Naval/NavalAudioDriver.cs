using System;
using System.Collections.Generic;
using Colyseus;
using TenTides.Audio;
using TenTides.Core.Naval;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.NavalView
{
    /// <summary>
    /// Âm thanh hải chiến (B-AUD-4, B-AUD-5): máy tàu theo cỡ + tải, động cơ máy bay (Doppler), pháo tàu, rocket/tên lửa rời ống,
    /// pháo sáng đánh lừa, cột nước, nổ (đạn, mìn, bom chìm, tàu chìm), pháo phòng không.
    /// Tự gắn vào NavalWorld (NavalWorld.EnsureDeps); nghe Room trực tiếp.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class NavalAudioDriver : MonoBehaviour
    {
        /// <summary>Hai tiếng pháo cùng một ụ cách nhau dưới chừng này giây coi là một loạt (TS: NavalFx.tsx dòng 386).</summary>
        public const double SalvoGapSeconds = 0.4;
        public const double RocketGapSeconds = 0.25;
        /// <summary>Đứng trong chừng này mét thì tiếng pháo là "của mình" (không lọc khoảng cách).</summary>
        public const float NearCannon = 25f;

        [SerializeField] private NetClient netClient;
        [SerializeField] private NavalWorld world;

        private VehicleEngineVoices _voices;
        private AudioEngine _engine;
        private Room<IslandState> _room;
        private Action _offFx;
        private bool _subscribed;
        private readonly Dictionary<string, double> _lastBang = new Dictionary<string, double>(16);
        private readonly Dictionary<string, ushort> _aaShots = new Dictionary<string, ushort>(8);

        public VehicleEngineVoices Voices => _voices;

        private void Awake()
        {
            if (world == null) world = GetComponent<NavalWorld>();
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

            Unbind();
            _voices?.StopAll();
        }

        private void BindRoom(Room<IslandState> room)
        {
            if (room == null || room == _room) return;
            Unbind();
            _room = room;
            _offFx = room.OnMessage<NavalFxMessage>(ServerMessageNames.NavalFx, HandleFx);
        }

        private void Unbind()
        {
            _offFx?.Invoke();
            _offFx = null;
            _room = null;
        }

        private void HandleRoomLeft(int code)
        {
            Unbind();
            _voices?.StopAll();
            _lastBang.Clear();
            _aaShots.Clear();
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

            if (_engine != engine)
            {
                _engine = engine;
                _voices = new VehicleEngineVoices(engine);
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Vector3 listener = engine.ListenerPosition;

            // Đang lái máy bay thì không "ở trong tàu".
            bool flying = false;
            foreach (KeyValuePair<string, NavalWorld.UnitEntry> kv in world.Units)
            {
                if (kv.Value != null && kv.Value.HasLocalOverride && kv.Value.Kind == "plane") flying = true;
            }

            foreach (KeyValuePair<string, NavalWorld.ShipEntry> kv in world.Ships)
            {
                NavalWorld.ShipEntry e = kv.Value;
                ShipState s = e?.State;
                if (s == null || s.sunk || e.ClassSpec == null)
                {
                    continue;
                }

                Vector3 pos = NetClient.WebToUnityPosition(e.AnimX, e.AnimY + 2.0, e.AnimZ);
                double len = e.ClassSpec.Length;
                float dx = pos.x - listener.x;
                float dz = pos.z - listener.z;
                // TS: NavalSounds.tsx dòng 53: đứng trong 0,55 chiều dài tàu, lệch cao dưới 40 m.
                bool aboard = !flying && Mathf.Sqrt(dx * dx + dz * dz) < len * 0.55 && Mathf.Abs(pos.y - listener.y) < 40f;
                float load = (float)Math.Max(Math.Abs(s.speed) / Math.Max(1.0, e.ClassSpec.Speed), Math.Abs(s.throttle) * 0.4);
                var frame = new EngineFrame { Speed = (float)s.speed, Load = load, Size = (float)(len / 140.0), Local = aboard };
                _voices.Submit("s:" + kv.Key, EngineKind.Ship, pos, in frame);
                StepAaVolley(engine, kv.Key, s, pos);
            }

            foreach (KeyValuePair<string, NavalWorld.UnitEntry> kv in world.Units)
            {
                NavalWorld.UnitEntry ue = kv.Value;
                if (ue == null || ue.State == null || ue.Kind != "plane")
                {
                    continue;
                }

                Vector3 pos = NetClient.WebToUnityPosition(ue.X, ue.Y, ue.Z);
                float load = (float)(ue.State.speed / NavalConst.JetMax);
                var frame = new EngineFrame { Speed = (float)ue.State.speed, Load = load, Local = ue.HasLocalOverride };
                _voices.Submit("p:" + kv.Key, EngineKind.Plane, pos, in frame);
            }

            _voices.EndFrame(dt);
        }

        /// <summary>Bộ đếm loạt phòng không của tàu tăng → một tiếng DP-28 (TS: NavalFx.tsx dòng 666, xác suất 0,6).</summary>
        private void StepAaVolley(AudioEngine engine, string shipId, ShipState s, Vector3 pos)
        {
            if (!_aaShots.TryGetValue(shipId, out ushort last))
            {
                _aaShots[shipId] = s.aaShots;
                return;
            }

            if (s.aaShots != last)
            {
                _aaShots[shipId] = s.aaShots;
                if (UnityEngine.Random.value < 0.6f)
                {
                    float d = Vector3.Distance(pos, engine.ListenerPosition);
                    engine.PlayGunshot("dp28", pos + Vector3.up * 6f, isLocal: d < 8f);
                }
            }
        }

        private static float SplashSize(string weapon)
        {
            switch (weapon)
            {
                case "bbGun": return 2.2f;
                case "ddGun": return 1.2f;
                case "plane": return 1.8f;
                case "bomb": return 2f;
                case "missile": return 1.6f;
                case "rocket": return 0.9f;
                default: return 1.4f;
            }
        }

        /// <summary>Pháo ụ lớn: hệ số to theo loại súng (pháo chính to nhất).</summary>
        public static float CannonVolume(string weapon)
        {
            switch (weapon)
            {
                case "bbGun": return 1f;
                case "ddGun": return 0.8f;
                default: return 0.6f;
            }
        }

        private void Boom(AudioEngine engine, Vector3 pos, bool big)
        {
            engine.PlayExplosion(pos, big ? "mine" : "frag");
            if (big) engine.PlayHeavyBlastLayers(pos, AudioEngine.HeavyBlastSize("mine"));
        }

        /// <summary>Tin navalFx → tiếng. Cùng bảng với NavalFx.tsx (shell/launch/decoy/splash/blast/wreck/depth/down/sink/jet).</summary>
        private void HandleFx(NavalFxMessage m)
        {
            AudioEngine engine = AudioEngine.Instance;
            if (m == null || engine == null || !Application.isPlaying) return;
            Vector3 pos = NetClient.WebToUnityPosition(m.x, m.y, m.z);
            double now = Time.realtimeSinceStartupAsDouble;
            switch (m.k)
            {
                case "shell":
                {
                    if (m.weapon == "rocket")
                    {
                        if (now - LastBang("rocket") > RocketGapSeconds)
                        {
                            _lastBang["rocket"] = now;
                            engine.PlayMissileLaunch(pos);
                        }

                        break;
                    }

                    string key = (m.ship ?? "") + ":" + (m.part ?? "");
                    if (now - LastBang(key) > SalvoGapSeconds)
                    {
                        _lastBang[key] = now;
                        float d = Vector3.Distance(pos, engine.ListenerPosition);
                        engine.PlayCannon(pos, d < NearCannon, CannonVolume(m.weapon ?? "bbGun"));
                    }

                    break;
                }
                case "splash":
                {
                    engine.PlayWaterSplash(new Vector3(pos.x, 0f, pos.z), SplashSize(m.weapon));
                    if (m.weapon == "missile" || m.weapon == "bomb") Boom(engine, new Vector3(pos.x, 0.5f, pos.z), true);
                    break;
                }
                case "blast":
                {
                    if (m.y < 0.6)
                    {
                        engine.PlayWaterSplash(new Vector3(pos.x, 0f, pos.z), m.weapon == "torpedo" || m.weapon == "gtorpedo" ? 2.6f : 1.4f);
                    }

                    Boom(engine, new Vector3(pos.x, Mathf.Max(0.5f, pos.y), pos.z), true);
                    break;
                }
                case "wreck":
                    Boom(engine, pos, false);
                    break;
                case "depth":
                    engine.PlayWaterSplash(new Vector3(pos.x, 0f, pos.z), 2.4f);
                    Boom(engine, new Vector3(pos.x, 0f, pos.z), true);
                    break;
                case "down":
                    Boom(engine, pos, true);
                    break;
                case "sink":
                    Boom(engine, pos, true);
                    break;
                case "launch":
                    if (m.weapon == "missile") engine.PlayMissileLaunch(pos);
                    break;
                case "decoy":
                    engine.PlayFlares(pos);
                    break;
                case "jet":
                    if (UnityEngine.Random.value < 0.5f)
                    {
                        engine.PlayGunshot("m249", pos, isLocal: Vector3.Distance(pos, engine.ListenerPosition) < 6f);
                    }

                    break;
            }
        }

        private double LastBang(string key)
        {
            return _lastBang.TryGetValue(key, out double t) ? t : -1e9;
        }
    }
}
