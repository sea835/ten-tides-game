using UnityEngine;

namespace TenTides.FxGuards
{
    public enum FxGuardSource
    {
        WeaponTracer,
        AirTracer,
        VehicleTracer,
        NavalTracer,
        StretchParticle,
        VegetationInstance,
    }

    public struct FxGuardRejection
    {
        public FxGuardSource Source;
        public float RealtimeSeconds;
        public int Frame;
    }

    public static class FxRenderGuard
    {
        public const float MaxWorldCoordinateMeters = 10000f;
        public const float MaxTracerLengthMeters = 10000f;
        public const float MaxTracerSpeedMetersPerSecond = 10000f;
        public const float MaxTracerWidthMeters = 20f;
        public const float MaxStretchParticleMeters = 20f;
        public const float MaxStretchParticleLifetimeSeconds = 60f;
        public const float MaxVegetationAxisMeters = 250f;
        private const int RejectionHistoryCapacity = 32;

        private static readonly FxGuardRejection[] RejectionHistory = new FxGuardRejection[RejectionHistoryCapacity];
        private static int _weaponTracerRejected;
        private static int _airTracerRejected;
        private static int _vehicleTracerRejected;
        private static int _navalTracerRejected;
        private static int _stretchParticleRejected;
        private static int _vegetationInstanceRejected;
        private static int _rejectionHistoryCount;
        private static int _nextRejectionHistoryIndex;
        private static float _rejectionStartTime;

        public static bool IsValidTracer(
            Vector3 origin,
            Vector3 end,
            float speed,
            float width,
            float nowSec,
            FxGuardSource source,
            out float length)
        {
            length = 0f;
            if (!IsValidWorldPoint(origin) ||
                !IsValidWorldPoint(end) ||
                !IsFinite(speed) ||
                speed <= 0f ||
                speed > MaxTracerSpeedMetersPerSecond ||
                !IsFinite(width) ||
                width <= 0f ||
                width > MaxTracerWidthMeters ||
                !IsFinite(nowSec))
            {
                Reject(source);
                return false;
            }

            length = Vector3.Distance(origin, end);
            if (!IsFinite(length) || length > MaxTracerLengthMeters)
            {
                Reject(source);
                return false;
            }

            return true;
        }

        public static bool IsValidTracerEndpoints(Vector3 tail, Vector3 head, FxGuardSource source)
        {
            if (IsValidWorldPoint(tail) && IsValidWorldPoint(head))
            {
                float length = Vector3.Distance(tail, head);
                if (IsFinite(length) && length <= MaxTracerLengthMeters) return true;
            }

            Reject(source);
            return false;
        }

        public static bool IsValidTracerWidths(float startWidth, float endWidth, FxGuardSource source)
        {
            if (IsFinite(startWidth) &&
                startWidth > 0f &&
                startWidth <= MaxTracerWidthMeters &&
                IsFinite(endWidth) &&
                endWidth > 0f &&
                endWidth <= MaxTracerWidthMeters)
            {
                return true;
            }

            Reject(source);
            return false;
        }

        public static bool IsValidNavalTracer(
            Vector3 origin,
            Vector3 direction,
            float speed,
            float range,
            float nowSec,
            out float effectiveSpeed,
            out float effectiveRange)
        {
            effectiveSpeed = 0f;
            effectiveRange = 0f;
            float directionLength = direction.magnitude;
            if (!IsValidWorldPoint(origin) ||
                !IsFinite(direction) ||
                !IsFinite(directionLength) ||
                directionLength < 0.9f ||
                directionLength > 1.1f ||
                !IsFinite(speed) ||
                speed <= 0f ||
                speed > MaxTracerSpeedMetersPerSecond ||
                !IsFinite(range) ||
                range <= 0f ||
                range > MaxTracerLengthMeters ||
                !IsFinite(nowSec))
            {
                Reject(FxGuardSource.NavalTracer);
                return false;
            }

            effectiveSpeed = Mathf.Max(50f, speed);
            effectiveRange = Mathf.Max(50f, range);
            Vector3 end = origin + direction * effectiveRange;
            float length = Vector3.Distance(origin, end);
            if (!IsValidWorldPoint(end) || !IsFinite(length) || length > MaxTracerLengthMeters)
            {
                Reject(FxGuardSource.NavalTracer);
                return false;
            }

            return true;
        }

        public static bool IsValidStretchEmission(
            ParticleSystem ps,
            ParticleSystemRenderer renderer,
            ParticleSystem.EmitParams emitParams)
        {
            if (ps == null) return false;

            return IsValidStretchValues(
                renderer,
                emitParams.position,
                emitParams.velocity,
                emitParams.startSize,
                emitParams.startLifetime,
                emitParams.rotation,
                emitParams.rotation3D,
                emitParams.startColor);
        }

        public static bool IsValidStretchParticle(
            ParticleSystem ps,
            ParticleSystemRenderer renderer,
            ParticleSystem.Particle particle)
        {
            if (ps == null) return false;

            return IsValidStretchValues(
                renderer,
                particle.position,
                particle.velocity,
                particle.startSize,
                particle.remainingLifetime,
                particle.rotation,
                particle.rotation3D,
                particle.startColor);
        }

        public static bool IsValidVegetationMatrix(Matrix4x4 matrix, Vector3 localBoundsExtents)
        {
            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    if (!IsFinite(matrix[row, column]))
                    {
                        Reject(FxGuardSource.VegetationInstance);
                        return false;
                    }
                }
            }

            Vector3 position = matrix.GetColumn(3);
            Vector3 xAxis = matrix.GetColumn(0);
            Vector3 yAxis = matrix.GetColumn(1);
            Vector3 zAxis = matrix.GetColumn(2);
            Vector3 worldExtents = new Vector3(
                Mathf.Abs(matrix.m00) * localBoundsExtents.x + Mathf.Abs(matrix.m01) * localBoundsExtents.y + Mathf.Abs(matrix.m02) * localBoundsExtents.z,
                Mathf.Abs(matrix.m10) * localBoundsExtents.x + Mathf.Abs(matrix.m11) * localBoundsExtents.y + Mathf.Abs(matrix.m12) * localBoundsExtents.z,
                Mathf.Abs(matrix.m20) * localBoundsExtents.x + Mathf.Abs(matrix.m21) * localBoundsExtents.y + Mathf.Abs(matrix.m22) * localBoundsExtents.z);
            if (!IsValidWorldPoint(position) ||
                !IsValidVegetationAxis(xAxis) ||
                !IsValidVegetationAxis(yAxis) ||
                !IsValidVegetationAxis(zAxis) ||
                !IsFinite(localBoundsExtents) ||
                localBoundsExtents.x < 0f ||
                localBoundsExtents.y < 0f ||
                localBoundsExtents.z < 0f ||
                !IsFinite(worldExtents) ||
                worldExtents.x > MaxVegetationAxisMeters ||
                worldExtents.y > MaxVegetationAxisMeters ||
                worldExtents.z > MaxVegetationAxisMeters ||
                Mathf.Abs(matrix.m30) > 1e-4f ||
                Mathf.Abs(matrix.m31) > 1e-4f ||
                Mathf.Abs(matrix.m32) > 1e-4f ||
                Mathf.Abs(matrix.m33 - 1f) > 1e-4f)
            {
                Reject(FxGuardSource.VegetationInstance);
                return false;
            }

            return true;
        }

        public static int RejectedCount(FxGuardSource source)
        {
            switch (source)
            {
                case FxGuardSource.WeaponTracer: return _weaponTracerRejected;
                case FxGuardSource.AirTracer: return _airTracerRejected;
                case FxGuardSource.VehicleTracer: return _vehicleTracerRejected;
                case FxGuardSource.NavalTracer: return _navalTracerRejected;
                case FxGuardSource.StretchParticle: return _stretchParticleRejected;
                case FxGuardSource.VegetationInstance: return _vegetationInstanceRejected;
                default: return 0;
            }
        }

        public static int RejectionHistoryCount => _rejectionHistoryCount;

        public static bool TryGetRejectionHistory(int chronologicalIndex, out FxGuardRejection rejection)
        {
            if (chronologicalIndex < 0 || chronologicalIndex >= _rejectionHistoryCount)
            {
                rejection = default;
                return false;
            }

            int first = (_nextRejectionHistoryIndex - _rejectionHistoryCount + RejectionHistoryCapacity) % RejectionHistoryCapacity;
            rejection = RejectionHistory[(first + chronologicalIndex) % RejectionHistoryCapacity];
            return true;
        }

        public static void ResetCounters()
        {
            _weaponTracerRejected = 0;
            _airTracerRejected = 0;
            _vehicleTracerRejected = 0;
            _navalTracerRejected = 0;
            _stretchParticleRejected = 0;
            _vegetationInstanceRejected = 0;
            _rejectionHistoryCount = 0;
            _nextRejectionHistoryIndex = 0;
            _rejectionStartTime = Time.realtimeSinceStartup;
        }

        private static bool IsValidWorldPoint(Vector3 point)
        {
            return IsFinite(point) &&
                   Mathf.Abs(point.x) <= MaxWorldCoordinateMeters &&
                   Mathf.Abs(point.y) <= MaxWorldCoordinateMeters &&
                   Mathf.Abs(point.z) <= MaxWorldCoordinateMeters;
        }

        private static bool IsValidVegetationAxis(Vector3 axis)
        {
            float length = axis.magnitude;
            return IsFinite(length) && length > 0f && length <= MaxVegetationAxisMeters;
        }

        /// <summary>
        /// Kiểm tra trực tiếp Color hữu hạn cho Stretch particle (EmitParams.startColor là Color32 nên nén mất NaN trước khi vào guard).
        /// </summary>
        public static bool IsValidStretchColor(Color color)
        {
            if (IsFinite(color))
            {
                return true;
            }

            Reject(FxGuardSource.StretchParticle);
            return false;
        }

        private static bool IsValidStretchValues(
            ParticleSystemRenderer renderer,
            Vector3 position,
            Vector3 velocity,
            float size,
            float lifetime,
            float rotation,
            Vector3 rotation3D,
            Color color)
        {
            if (renderer == null ||
                renderer.renderMode != ParticleSystemRenderMode.Stretch ||
                !IsValidWorldPoint(position) ||
                !IsFinite(velocity) ||
                !IsFinite(rotation) ||
                !IsFinite(rotation3D) ||
                !IsFinite(color) ||
                !IsFinite(size) ||
                size <= 0f ||
                !IsFinite(lifetime) ||
                lifetime <= 0f ||
                lifetime > MaxStretchParticleLifetimeSeconds ||
                !IsFinite(renderer.lengthScale) ||
                renderer.lengthScale < 0f ||
                !IsFinite(renderer.velocityScale) ||
                renderer.velocityScale < 0f)
            {
                Reject(FxGuardSource.StretchParticle);
                return false;
            }

            float geometryLength = Mathf.Max(
                size,
                Mathf.Max(size * renderer.lengthScale, velocity.magnitude * renderer.velocityScale));
            if (!IsFinite(geometryLength) || geometryLength > MaxStretchParticleMeters)
            {
                Reject(FxGuardSource.StretchParticle);
                return false;
            }

            return true;
        }

        private static bool IsFinite(Vector3 value) =>
            IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);

        private static bool IsFinite(Color value) =>
            IsFinite(value.r) && IsFinite(value.g) && IsFinite(value.b) && IsFinite(value.a);

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        private static void Reject(FxGuardSource source)
        {
            switch (source)
            {
                case FxGuardSource.WeaponTracer: _weaponTracerRejected++; break;
                case FxGuardSource.AirTracer: _airTracerRejected++; break;
                case FxGuardSource.VehicleTracer: _vehicleTracerRejected++; break;
                case FxGuardSource.NavalTracer: _navalTracerRejected++; break;
                case FxGuardSource.StretchParticle: _stretchParticleRejected++; break;
                case FxGuardSource.VegetationInstance: _vegetationInstanceRejected++; break;
            }

            RejectionHistory[_nextRejectionHistoryIndex] = new FxGuardRejection
            {
                Source = source,
                RealtimeSeconds = Time.realtimeSinceStartup - _rejectionStartTime,
                Frame = Time.frameCount,
            };
            _nextRejectionHistoryIndex = (_nextRejectionHistoryIndex + 1) % RejectionHistoryCapacity;
            if (_rejectionHistoryCount < RejectionHistoryCapacity) _rejectionHistoryCount++;
        }
    }
}
