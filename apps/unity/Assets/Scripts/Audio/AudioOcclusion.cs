using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Abstraction for world geometry occlusion &amp; environment probing (allows mocking in EditMode tests
    /// as well as real Physics.RaycastNonAlloc in gameplay).
    /// </summary>
    public interface IAudioWorldProbe
    {
        int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos);
        AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance);
    }

    /// <summary>
    /// Zero-allocation Unity Physics implementation matching UnityShotWorld.IsShotBlocker:
    /// blocks on TerrainCollider (layer 0) and World layer (boxes, buildings, tree trunks).
    /// </summary>
    public sealed class PhysicsAudioWorldProbe : IAudioWorldProbe
    {
        private const int HitBufferSize = 16;
        private const float EndpointPaddingMeters = 0.20f;

        private static readonly Vector3[] CardinalDirs =
        {
            Vector3.forward,
            Vector3.back,
            Vector3.right,
            Vector3.left
        };

        private readonly RaycastHit[] _hits = new RaycastHit[HitBufferSize];
        private readonly int _worldLayer;
        private readonly int _worldMask;
        private Transform _ignoredRoot;

        public int WorldMask => _worldMask;
        public int WorldLayer => _worldLayer;

        public PhysicsAudioWorldProbe(Transform ignoredRoot = null)
        {
            _ignoredRoot = ignoredRoot;
            _worldLayer = LayerMask.NameToLayer("World");
            _worldMask = (1 << 0) | (_worldLayer >= 0 ? (1 << _worldLayer) : 0);
        }

        public void SetIgnoredRoot(Transform ignoredRoot)
        {
            _ignoredRoot = ignoredRoot;
        }

        public bool IsWorldBlocker(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            if (_ignoredRoot != null)
            {
                Transform t = col.transform;
                if (t == _ignoredRoot || t.IsChildOf(_ignoredRoot))
                {
                    return false;
                }
            }

            return col is TerrainCollider || (_worldLayer >= 0 && col.gameObject.layer == _worldLayer);
        }

        public int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos)
        {
            float dx = sourcePos.x - listenerPos.x;
            float dy = sourcePos.y - listenerPos.y;
            float dz = sourcePos.z - listenerPos.z;
            float dist = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dist <= EndpointPaddingMeters * 2f)
            {
                return 0;
            }

            Vector3 dir = new Vector3(dx / dist, dy / dist, dz / dist);
            int count = Physics.RaycastNonAlloc(listenerPos, dir, _hits, dist, _worldMask, QueryTriggerInteraction.Ignore);
            if (count <= 0)
            {
                return 0;
            }

            int walls = 0;
            float maxDist = dist - EndpointPaddingMeters;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance < EndpointPaddingMeters || hit.distance > maxDist)
                {
                    continue;
                }

                if (!IsWorldBlocker(hit.collider))
                {
                    continue;
                }

                walls += hit.collider is TerrainCollider ? 2 : 1;
                if (walls >= AudioMath.MaxOcclusionWalls)
                {
                    return AudioMath.MaxOcclusionWalls;
                }
            }

            return walls;
        }

        public AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance)
        {
            bool hasRoof = TryFindClosestBlocker(listenerPos, Vector3.up, roofProbeDistance, out float roofDist);
            if (!hasRoof)
            {
                return AcousticEnvironment.Outdoor;
            }

            int wallHits = 0;
            float wallSum = 0f;
            bool hitFwd = TryFindClosestBlocker(listenerPos, CardinalDirs[0], wallProbeDistance, out float dFwd);
            bool hitBack = TryFindClosestBlocker(listenerPos, CardinalDirs[1], wallProbeDistance, out float dBack);
            bool hitRight = TryFindClosestBlocker(listenerPos, CardinalDirs[2], wallProbeDistance, out float dRight);
            bool hitLeft = TryFindClosestBlocker(listenerPos, CardinalDirs[3], wallProbeDistance, out float dLeft);

            if (hitFwd) { wallHits++; wallSum += dFwd; }
            if (hitBack) { wallHits++; wallSum += dBack; }
            if (hitRight) { wallHits++; wallSum += dRight; }
            if (hitLeft) { wallHits++; wallSum += dLeft; }

            bool hasOpposite = (hitFwd && hitBack) || (hitRight && hitLeft);
            float avgWall = wallHits > 0 ? wallSum / wallHits : float.PositiveInfinity;

            return AudioMath.ClassifyListenerEnvironment(hasRoof, roofDist, wallHits, hasOpposite, avgWall);
        }

        private bool TryFindClosestBlocker(Vector3 origin, Vector3 dir, float maxDistance, out float closestDist)
        {
            closestDist = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(origin, dir, _hits, maxDistance, _worldMask, QueryTriggerInteraction.Ignore);
            if (count <= 0)
            {
                return false;
            }

            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance < 0.1f || !IsWorldBlocker(hit.collider))
                {
                    continue;
                }

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    found = true;
                }
            }

            return found;
        }
    }
}
