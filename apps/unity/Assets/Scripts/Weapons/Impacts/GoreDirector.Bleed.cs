using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Weapons.Impacts
{
    /// <summary>
    /// Theo dõi lính qua <see cref="GoreBus"/>: chết → vũng máu; đang chảy máu (bit 10–11 của wounds) → nhỏ giọt thành vệt lần theo được;
    /// nổ gần → phun máu theo hướng nổ.
    /// </summary>
    public sealed partial class GoreDirector
    {
        private const float TorsoHeight = 1.1f;
        private const float BlastMinStrength = 0.25f;

        private sealed class Track
        {
            public Vector3 Pos;
            public bool Alive;
            public bool Self;
            public float Hp;
            public float NextDrip;
            public Vector3 LastDrip;
            public float LastSeen;
        }

        private readonly Dictionary<string, Track> _tracks = new Dictionary<string, Track>(64);
        private readonly List<string> _stale = new List<string>(16);
        private WeaponFxPool _fx;
        private float _prune;

        private void BleedEnable()
        {
            GoreBus.Soldier += OnSoldier;
            GoreBus.Body += OnBody;
            GoreBus.Blast += OnBlast;
        }

        private void BleedDisable()
        {
            GoreBus.Soldier -= OnSoldier;
            GoreBus.Body -= OnBody;
            GoreBus.Blast -= OnBlast;
        }

        private void BleedClear() => _tracks.Clear();

        private WeaponFxPool Fx
        {
            get
            {
                if (_fx == null) _fx = FindFirstObjectByType<WeaponFxPool>();
                return _fx;
            }
        }

        private void OnSoldier(string id, float x, float y, float z, bool alive, float hp, float maxHp, bool isSelf)
        {
            if (string.IsNullOrEmpty(id)) return;
            float now = Time.time;
            var pos = new Vector3(x, y, z);
            if (!_tracks.TryGetValue(id, out Track t))
            {
                _tracks[id] = new Track { Pos = pos, Alive = alive, Self = isSelf, Hp = hp, LastSeen = now };
                return; // thấy lần đầu (vừa vào phòng): không suy ra chết / bị thương
            }

            if (t.Alive && !alive) Puddle(pos);

            t.Pos = pos;
            t.Alive = alive;
            t.Self = isSelf;
            t.Hp = hp;
            t.LastSeen = now;
        }

        private void OnBody(string id, object soldier, int bits, bool alive, bool isSelf)
        {
            int level = GoreMath.DripLevel(bits);
            if (level <= 0 || !alive || GoreBus.Reduced || !_tracks.TryGetValue(id, out Track t)) return;
            float now = Time.time;
            if (now < t.NextDrip) return;
            Vector3 moved = t.Pos - t.LastDrip;
            if (moved.sqrMagnitude < GoreMath.TrailStep * GoreMath.TrailStep && now < t.NextDrip + GoreMath.TrailStillSeconds) return;
            t.NextDrip = now + GoreMath.TrailInterval(level);
            t.LastDrip = t.Pos;
            // Giọt rơi của chính mình không nhìn thấy (góc nhìn thứ nhất); vệt trên đất thì có.
            if (!isSelf && Fx != null) Fx.SpawnBloodDrip(t.Pos + Vector3.up * Random.Range(0.8f, 1.2f));
            TrailSpot(t.Pos + Vector3.up * 0.3f, GoreMath.TrailSize(Random.value, level));
        }

        private void OnBlast(double webX, double webY, double webZ, string kind)
        {
            float radius = GoreMath.BlastRadius(kind);
            if (GoreBus.Reduced || radius <= 0f) return;
            Vector3 center = NetClient.WebToUnityPosition(webX, webY, webZ);
            float now = Time.time;
            foreach (KeyValuePair<string, Track> kv in _tracks)
            {
                Track t = kv.Value;
                if (!t.Alive || t.Self || now - t.LastSeen > 0.5f) continue;
                Vector3 torso = t.Pos + Vector3.up * TorsoHeight;
                Vector3 away = torso - center;
                float strength = GoreMath.BlastStrength(away.magnitude, radius);
                if (strength < BlastMinStrength) continue;
                // Vướng tường giữa tâm nổ và thân thì coi như được che (bỏ layer 0 để collider nhân vật không tự chặn).
                if (Physics.Linecast(center + Vector3.up * 0.3f, torso, WorldMask & ~1, QueryTriggerInteraction.Ignore)) continue;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.up;
                if (Fx != null) Fx.SpawnBloodBurst(torso, away, strength);
                Splatter(torso, (away + Vector3.down * 0.35f).normalized, false, Mathf.RoundToInt(strength * 100f));
            }
        }

        private void BleedUpdate()
        {
            _prune -= Time.unscaledDeltaTime;
            if (_prune > 0f) return;
            _prune = 10f;
            float now = Time.time;
            _stale.Clear();
            foreach (KeyValuePair<string, Track> kv in _tracks)
                if (now - kv.Value.LastSeen > 30f) _stale.Add(kv.Key);
            for (int i = 0; i < _stale.Count; i++) _tracks.Remove(_stale[i]);
        }
    }
}
