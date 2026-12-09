using System.Collections.Generic;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Audio.Detail
{
    /// <summary>
    /// Âm thanh chi tiết suy ra từ state của server (không có sự kiện riêng): lựu đạn nảy, đếm ngược pha chuẩn bị, tíc ngoài
    /// vùng an toàn, xác xe kêu cọt kẹt và cháy. Gắn tự động bởi AudioDirector (<c>AttachDetailDriver</c>); các sự kiện có điểm
    /// gọi riêng (khí tài, vỏ đạn, sập nhà) đi qua <see cref="DetailSfxHooks"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DetailSfxDriver : MonoBehaviour
    {
        /// <summary>Quét xác xe mỗi chừng này giây (state đổi nhanh hơn nhiều nhưng xác xe thì đứng yên).</summary>
        public const float WreckScanInterval = 1f;

        private AudioEngine _engine;
        private NetClient _net;
        private IslandState _state;
        private readonly GrenadeBounceTracker _bounce = new GrenadeBounceTracker();
        private readonly CountdownGate _countdown = new CountdownGate();
        private readonly ZoneTickGate _zone = new ZoneTickGate();
        private readonly WreckAudioPlanner _wreckPlanner = new WreckAudioPlanner();
        private readonly List<Vector3> _wrecks = new List<Vector3>(8);
        private SampleLoop _burn;
        private float _nextWreckScan;

        public void Bind(AudioEngine engine, NetClient net)
        {
            if (_net != null) _net.OnStateUpdated -= HandleState;
            _engine = engine;
            _net = net;
            if (isActiveAndEnabled && _net != null) _net.OnStateUpdated += HandleState;
        }

        private void OnEnable()
        {
            if (_net != null) _net.OnStateUpdated += HandleState;
        }

        private void OnDisable()
        {
            if (_net != null) _net.OnStateUpdated -= HandleState;
            StopBurn();
            _bounce.Clear();
            _countdown.Reset();
        }

        private void HandleState(IslandState state, bool first)
        {
            _state = state;
            if (state == null || _engine == null) return;
            PollGrenades(state);
            DetailEvent? tick = _countdown.Next(state.phase, state.timeLeft);
            if (tick.HasValue) _engine.PlayDetail(tick.Value);
        }

        private void PollGrenades(IslandState state)
        {
            if (state.projectiles == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            _bounce.BeginPass();
            foreach (KeyValuePair<string, ProjectileState> kv in state.projectiles)
            {
                ProjectileState p = kv.Value;
                if (p == null || !DetailRules.IsGrenadeProjectile(p.itemId)) continue;
                if (_bounce.Observe(kv.Key, (float)p.y, now, out float speed))
                {
                    float strength = DetailSurfaces.BounceStrength(speed);
                    if (strength <= 0f) continue;
                    Vector3 pos = NetClient.WebToUnityPosition(p.x, p.y, p.z);
                    _engine.PlayGrenadeBounce(pos, DetailSurfaceProbe.Classify(pos), strength);
                }
            }

            _bounce.EndPass();
        }

        private void Update()
        {
            if (_engine == null || _state == null || _net == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            PollZone(now);
            PollWrecks(now);
        }

        private void PollZone(double now)
        {
            ZoneState z = _state.zone;
            if (z == null) return;
            bool outside = false;
            bool alive = _net.TryGetMyServerPlayer(out PlayerState me) && me != null && me.alive;
            if (alive)
            {
                Vector3 c = NetClient.WebToUnityPosition(z.x, 0.0, z.z);
                Vector3 l = _engine.ListenerPosition;
                float dx = l.x - c.x;
                float dz = l.z - c.z;
                outside = dx * dx + dz * dz > z.r * z.r;
            }

            if (_zone.Tick(_state.phase == "battle", _state.battleMode == "war", alive, z.dps, outside, now))
            {
                _engine.PlayDetail(DetailEvent.ZoneTick);
            }
        }

        private void PollWrecks(double now)
        {
            if (Time.unscaledTime >= _nextWreckScan)
            {
                _nextWreckScan = Time.unscaledTime + WreckScanInterval;
                _wrecks.Clear();
                if (_state.vehicles != null)
                {
                    foreach (KeyValuePair<string, VehicleState> kv in _state.vehicles)
                    {
                        VehicleState v = kv.Value;
                        if (v != null && v.hp <= 0) _wrecks.Add(NetClient.WebToUnityPosition(v.x, v.y + 0.8, v.z));
                    }
                }
            }

            Vector3 listener = _engine.ListenerPosition;
            if (_wreckPlanner.TryCreak(now, listener, _wrecks, DetailSfxTable.WreckCreakRange, out Vector3 pos, out int variant))
            {
                _engine.PlayWreckCreak(pos, variant);
            }

            int nearest = WreckAudioPlanner.Nearest(listener, _wrecks, DetailSfxTable.WreckBurnRange, out _);
            if (nearest < 0)
            {
                StopBurn();
                return;
            }

            if (_burn == null || _burn.IsStopped || _burn.IsDisposed) _burn = _engine.CreateWreckBurnLoop();
            _burn?.Set(DetailSfxTable.Get(DetailEvent.WreckBurn).Volume, null, _wrecks[nearest], DetailSfxTable.WreckBurnRange);
        }

        private void StopBurn()
        {
            if (_burn != null && !_burn.IsStopped && !_burn.IsDisposed) _burn.Stop();
            _burn = null;
        }
    }
}
