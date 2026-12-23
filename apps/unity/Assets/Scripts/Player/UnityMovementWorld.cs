using System;
using TenTides.Core;
using TenTides.Core.Movement;
using UnityEngine;

namespace TenTides.Player
{
    /// <summary>
    /// Thực thi IMovementWorld bằng Unity Physics (Terrain.SampleHeight / Raycast cho mặt đất,
    /// CapsuleCast + OverlapCapsule/ComputePenetration cho va chạm với hộp/nhà/địa hình).
    /// Mọi tham số và kết quả giao tiếp với MovementStep dùng toạ độ web (Ux = -x).
    /// </summary>
    public sealed class UnityMovementWorld : IMovementWorld, IDisposable
    {
        public const float CapsuleRadius = (float)LocalKinematics.CAPSULE_RADIUS;
        public const float CapsuleHalfHeight = (float)LocalKinematics.CAPSULE_HALF_HEIGHT;
        public const float FeetOffset = (float)LocalKinematics.FEET_OFFSET;

        private const float SkinWidth = 0.02f;
        private const float MaxSlopeClimbDeg = 55f;
        private const float SnapGroundDistance = 0.4f;
        private const float AutostepMaxHeight = 0.5f;
        private const float AutostepMinWidth = 0.2f;
        private const int MaxSlideIterations = 4;

        private static readonly float MinWalkableNormalY = Mathf.Cos(MaxSlopeClimbDeg * Mathf.Deg2Rad);

        // Bờ sông/bờ biển xuất từ địa hình web dốc 47–70° (có mặt tam giác quá 55°): vừa lên khỏi nước thì cho leo đất dốc
        // tới 80° trong ShoreClimbDistance mét đầu tiên, không thì kẹt dưới sông. Hào, hố bom xa nước vẫn giữ 55°.
        public const float ShoreClimbDeg = 80f;
        public const float ShoreClimbDistance = 8f;
        private static readonly float ShoreMinNormalY = Mathf.Cos(ShoreClimbDeg * Mathf.Deg2Rad);

        private readonly Transform _ignoredRoot;
        private readonly int _collisionMask;
        private readonly RaycastHit[] _rayHits = new RaycastHit[32];
        private readonly RaycastHit[] _castHits = new RaycastHit[32];
        private readonly Collider[] _overlapCols = new Collider[32];

        private Terrain _terrain;
        private GameObject _probeGo;
        private CapsuleCollider _probeCollider;
        private Vector3 _unityPos;
        private bool _snapToGround = true;
        private float _dryTravel = float.PositiveInfinity;
        private bool _wasGrounded;
        private bool _disposed;

        public Vector3 UnityCenterPosition => _unityPos;
        public bool IsSnapToGroundEnabled => _snapToGround;

        /// <summary>Mặt nước (Unity y) của bản đồ; −∞ là không có nước.</summary>
        public float WaterLevel = float.NegativeInfinity;

        /// <summary>Đang trong khoảng leo bờ (chân vừa ở dưới nước chưa quá ShoreClimbDistance mét ngang).</summary>
        public bool ShoreClimb => _dryTravel < ShoreClimbDistance;

        public UnityMovementWorld(Transform ignoredRoot = null, Terrain terrain = null, int collisionMask = Physics.DefaultRaycastLayers)
        {
            _ignoredRoot = ignoredRoot;
            _terrain = terrain;
            _collisionMask = collisionMask;
            CreateProbeCollider();
        }

        public void SetTerrain(Terrain terrain)
        {
            _terrain = terrain;
        }

        public void SetPosition(V3 webCenterPos)
        {
            _unityPos = WebToUnity(webCenterPos);
        }

        public void SetGroundedHint(bool grounded)
        {
            _wasGrounded = grounded;
        }

        public void SetSnapToGround(bool enabled)
        {
            _snapToGround = enabled;
        }

        public double GroundHeight(double x, double z)
        {
            float ux = (float)-x;
            float uz = (float)z;

            Terrain terrain = ResolveTerrain();
            if (terrain != null && terrain.terrainData != null)
            {
                Vector3 tPos = terrain.transform.position;
                Vector3 tSize = terrain.terrainData.size;
                if (ux >= tPos.x && ux <= tPos.x + tSize.x && uz >= tPos.z && uz <= tPos.z + tSize.z)
                {
                    return terrain.SampleHeight(new Vector3(ux, 0f, uz)) + tPos.y;
                }
            }

            if (TryRaycastFiltered(new Vector3(ux, 500f, uz), Vector3.down, 1000f, out RaycastHit hit))
            {
                return hit.point.y;
            }

            return 0.0;
        }

        public CollisionResult SweepCapsule(V3 desired)
        {
            Vector3 d = WebToUnity(desired);
            Vector3 startPos = _unityPos;
            if (_unityPos.y - FeetOffset < WaterLevel) _dryTravel = 0f;

            ResolvePenetration(ref _unityPos, 2);

            // 1. Quét ngang theo mặt phẳng (collide-and-slide + autostep bậc thấp <= 0.5m).
            Vector3 desiredHoriz = new Vector3(d.x, 0f, d.z);
            if (desiredHoriz.sqrMagnitude > 1e-12f)
            {
                SweepHorizontal(desiredHoriz);
            }

            // 2. Quét dọc + bám đất / kiểm tra đứng trên mặt phẳng hoặc dốc.
            bool grounded = SweepVertical(d.y);

            // 3. Chốt an toàn trên TerrainCollider (heightfield một mặt không có bề dày bên dưới).
            Terrain terrain = ResolveTerrain();
            if (terrain != null && terrain.terrainData != null && d.y <= 0.0005f)
            {
                Vector3 tPos = terrain.transform.position;
                Vector3 tSize = terrain.terrainData.size;
                if (_unityPos.x >= tPos.x && _unityPos.x <= tPos.x + tSize.x &&
                    _unityPos.z >= tPos.z && _unityPos.z <= tPos.z + tSize.z)
                {
                    float ty = terrain.SampleHeight(new Vector3(_unityPos.x, 0f, _unityPos.z)) + tPos.y;
                    float feetY = _unityPos.y - FeetOffset;
                    if (feetY < ty + SkinWidth && ty - feetY < 2.0f)
                    {
                        _unityPos.y = ty + FeetOffset + SkinWidth;
                        grounded = true;
                    }
                }
            }

            ResolvePenetration(ref _unityPos, 1);
            _wasGrounded = grounded;

            Vector3 delta = _unityPos - startPos;
            _dryTravel += new Vector2(delta.x, delta.z).magnitude;
            return new CollisionResult(UnityToWeb(delta), grounded);
        }

        public double RayDistance(V3 origin, V3 dir, double len)
        {
            if (len <= 0.0)
            {
                return -1.0;
            }

            Vector3 uDir = WebToUnity(dir);
            if (uDir.sqrMagnitude < 1e-12f)
            {
                return -1.0;
            }

            Vector3 uOrigin = WebToUnity(origin);
            if (TryRaycastFiltered(uOrigin, uDir.normalized, (float)len, out RaycastHit hit))
            {
                return hit.distance;
            }

            return -1.0;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            if (_probeGo != null)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(_probeGo);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(_probeGo);
                }
                _probeGo = null;
                _probeCollider = null;
            }
        }

        private bool Walkable(in RaycastHit hit) =>
            hit.normal.y >= (ShoreClimb && hit.collider is TerrainCollider ? ShoreMinNormalY : MinWalkableNormalY);

        public static Vector3 WebToUnity(V3 v) => new Vector3((float)-v.X, (float)v.Y, (float)v.Z);

        public static V3 UnityToWeb(Vector3 v) => new V3(-v.x, v.y, v.z);

        private void SweepHorizontal(Vector3 desiredHoriz)
        {
            Vector3 posBefore = _unityPos;
            Vector3 remaining = desiredHoriz;
            bool hitSteepWall = false;

            for (int iter = 0; iter < MaxSlideIterations; iter++)
            {
                float dist = remaining.magnitude;
                if (dist < 1e-6f)
                {
                    break;
                }

                Vector3 dir = remaining / dist;
                if (!TryCapsuleCastFiltered(_unityPos, dir, dist + SkinWidth, out RaycastHit hit))
                {
                    _unityPos += remaining;
                    break;
                }

                float travel = Mathf.Max(0f, hit.distance - SkinWidth);
                _unityPos += dir * travel;

                Vector3 leftover = dir * Mathf.Max(0f, dist - travel);
                if (Walkable(hit))
                {
                    // Chạm sàn phẳng ngay sát chân ở khoảng cách gần 0: giữ nguyên phương ngang để không khựng.
                    if (hit.normal.y > 0.96f && hit.distance < SkinWidth)
                    {
                        _unityPos.y += (SkinWidth - hit.distance) + 0.002f;
                        remaining = new Vector3(leftover.x, 0f, leftover.z);
                    }
                    else
                    {
                        remaining = Vector3.ProjectOnPlane(leftover, hit.normal);
                        // Leo dốc giữ nguyên quãng ngang như Rapier của web (chỉ chiếu lên mặt dốc thì mất 1−cos²θ: dốc 50° còn 41%,
                        // MovementStep coi là đâm tường rồi hãm vận tốc, nhân vật bò 0,5 m/s ở bờ sông).
                        float wantH = new Vector2(leftover.x, leftover.z).magnitude;
                        float gotH = new Vector2(remaining.x, remaining.z).magnitude;
                        if (remaining.y > 0f && gotH > 1e-6f) remaining *= wantH / gotH;
                    }
                }
                else
                {
                    hitSteepWall = true;
                    Vector3 wallNormal = new Vector3(hit.normal.x, 0f, hit.normal.z);
                    if (wallNormal.sqrMagnitude > 1e-6f)
                    {
                        wallNormal.Normalize();
                        leftover.y = 0f;
                        remaining = Vector3.ProjectOnPlane(leftover, wallNormal);
                    }
                    else
                    {
                        remaining = Vector3.zero;
                    }
                }

                if (Vector3.Dot(remaining, desiredHoriz) <= 0f)
                {
                    break;
                }
            }

            if (hitSteepWall && _wasGrounded)
            {
                TryAutostep(posBefore, desiredHoriz);
            }
        }

        private void TryAutostep(Vector3 posBefore, Vector3 desiredHoriz)
        {
            float wantDist = desiredHoriz.magnitude;
            float movedHoriz = new Vector2(_unityPos.x - posBefore.x, _unityPos.z - posBefore.z).magnitude;
            if (wantDist - movedHoriz <= 1e-3f)
            {
                return;
            }

            Vector3 dir = desiredHoriz / wantDist;
            float upDist = TryCapsuleCastFiltered(posBefore, Vector3.up, AutostepMaxHeight + SkinWidth, out RaycastHit upHit)
                ? Mathf.Max(0f, upHit.distance - SkinWidth)
                : AutostepMaxHeight;

            if (upDist < 0.05f)
            {
                return;
            }

            Vector3 liftedPos = posBefore + Vector3.up * upDist;
            float fwdClear = TryCapsuleCastFiltered(liftedPos, dir, wantDist + SkinWidth, out RaycastHit fwdHit)
                ? Mathf.Max(0f, fwdHit.distance - SkinWidth)
                : wantDist;

            // Cần tiến xa hơn đường trượt thường và đủ bề rộng bước (AutostepMinWidth khi đi đủ xa).
            float minRequired = Mathf.Min(wantDist, AutostepMinWidth);
            if (fwdClear <= movedHoriz + 0.01f || (wantDist >= AutostepMinWidth && fwdClear < minRequired * 0.5f))
            {
                return;
            }

            Vector3 steppedTop = liftedPos + dir * fwdClear;
            float downProbe = upDist + SkinWidth + 0.05f;
            if (!TryCapsuleCastFiltered(steppedTop, Vector3.down, downProbe, out RaycastHit downHit))
            {
                return;
            }

            if (!Walkable(downHit))
            {
                return;
            }

            float downTravel = Mathf.Max(0f, downHit.distance - SkinWidth);
            Vector3 landedPos = steppedTop + Vector3.down * downTravel;
            if (landedPos.y > posBefore.y + 0.02f && landedPos.y <= posBefore.y + AutostepMaxHeight + 0.02f)
            {
                _unityPos = landedPos;
            }
        }

        private bool SweepVertical(float dy)
        {
            if (dy > 0.0005f)
            {
                if (TryCapsuleCastFiltered(_unityPos, Vector3.up, dy + SkinWidth, out RaycastHit upHit))
                {
                    _unityPos.y += Mathf.Max(0f, upHit.distance - SkinWidth);
                }
                else
                {
                    _unityPos.y += dy;
                }
                return false;
            }

            float wantDown = Mathf.Max(0f, -dy);
            float extraProbe = (_snapToGround && _wasGrounded) ? SnapGroundDistance : 0.04f;
            float castLen = wantDown + SkinWidth + extraProbe;

            if (TryCapsuleCastFiltered(_unityPos, Vector3.down, castLen, out RaycastHit downHit))
            {
                float distToSurface = downHit.distance - SkinWidth;
                if (distToSurface <= wantDown + 0.005f)
                {
                    _unityPos.y -= distToSurface;
                    if (Walkable(downHit))
                    {
                        return true;
                    }

                    // Dốc quá đứng (> 55°): trượt ngang xuống dọc theo dốc thay vì đứng dính.
                    float remDown = Mathf.Max(0f, wantDown - Mathf.Max(0f, distToSurface));
                    if (remDown > 1e-4f)
                    {
                        Vector3 slide = Vector3.ProjectOnPlane(Vector3.down * remDown, downHit.normal);
                        Vector3 pushHoriz = new Vector3(slide.x, 0f, slide.z);
                        float pushDist = pushHoriz.magnitude;
                        if (pushDist > 1e-4f)
                        {
                            Vector3 pushDir = pushHoriz / pushDist;
                            if (!TryCapsuleCastFiltered(_unityPos, pushDir, pushDist + SkinWidth, out RaycastHit slideHit))
                            {
                                _unityPos += pushHoriz;
                            }
                            else
                            {
                                _unityPos += pushDir * Mathf.Max(0f, slideHit.distance - SkinWidth);
                            }
                        }
                    }
                    return false;
                }

                if (_snapToGround && _wasGrounded && distToSurface <= wantDown + SnapGroundDistance && Walkable(downHit))
                {
                    _unityPos.y -= distToSurface;
                    return true;
                }
            }

            _unityPos.y -= wantDown;
            return false;
        }

        private void ResolvePenetration(ref Vector3 center, int iterations)
        {
            if (_probeCollider == null)
            {
                return;
            }

            for (int pass = 0; pass < iterations; pass++)
            {
                CapsulePoints(center, out Vector3 p1, out Vector3 p2);
                int count = Physics.OverlapCapsuleNonAlloc(p1, p2, CapsuleRadius, _overlapCols, _collisionMask, QueryTriggerInteraction.Ignore);
                bool moved = false;

                for (int i = 0; i < count; i++)
                {
                    Collider other = _overlapCols[i];
                    if (IsIgnored(other))
                    {
                        continue;
                    }

                    if (Physics.ComputePenetration(
                        _probeCollider, center, Quaternion.identity,
                        other, other.transform.position, other.transform.rotation,
                        out Vector3 dir, out float dist) && dist > 1e-5f)
                    {
                        center += dir * (dist + 0.001f);
                        moved = true;
                    }
                }

                if (!moved)
                {
                    break;
                }
            }
        }

        private bool TryCapsuleCastFiltered(Vector3 center, Vector3 dir, float maxDist, out RaycastHit closest)
        {
            CapsulePoints(center, out Vector3 p1, out Vector3 p2);
            int count = Physics.CapsuleCastNonAlloc(p1, p2, CapsuleRadius, dir, _castHits, maxDist, _collisionMask, QueryTriggerInteraction.Ignore);
            return TryPickClosest(_castHits, count, out closest);
        }

        private bool TryRaycastFiltered(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit closest)
        {
            int count = Physics.RaycastNonAlloc(origin, dir, _rayHits, maxDist, _collisionMask, QueryTriggerInteraction.Ignore);
            return TryPickClosest(_rayHits, count, out closest);
        }

        private bool TryPickClosest(RaycastHit[] hits, int count, out RaycastHit closest)
        {
            closest = default;
            float bestDist = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (IsIgnored(hit.collider))
                {
                    continue;
                }

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    closest = hit;
                    found = true;
                }
            }

            return found;
        }

        private bool IsIgnored(Collider col)
        {
            if (col == null || !col.enabled || col == _probeCollider)
            {
                return true;
            }

            return _ignoredRoot != null && col.transform.IsChildOf(_ignoredRoot);
        }

        private Terrain ResolveTerrain()
        {
            if (_terrain != null && _terrain.isActiveAndEnabled && _terrain.terrainData != null)
            {
                return _terrain;
            }

            _terrain = Terrain.activeTerrain;
            if (_terrain == null)
            {
                _terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
            }
            return _terrain;
        }

        private void CreateProbeCollider()
        {
            _probeGo = new GameObject("UnityMovementWorld_Probe")
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            _probeGo.transform.position = new Vector3(0f, -10000f, 0f);
            _probeCollider = _probeGo.AddComponent<CapsuleCollider>();
            _probeCollider.direction = 1;
            _probeCollider.radius = CapsuleRadius;
            _probeCollider.height = CapsuleHalfHeight * 2f + CapsuleRadius * 2f;
            _probeCollider.isTrigger = false;
        }

        private static void CapsulePoints(Vector3 center, out Vector3 p1, out Vector3 p2)
        {
            Vector3 half = Vector3.up * CapsuleHalfHeight;
            p1 = center - half;
            p2 = center + half;
        }
    }
}
