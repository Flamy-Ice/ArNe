using System;
using UnityEngine;

namespace ArNe.Player
{
    internal sealed class PlanarCapsuleQueries
    {
        private const float NormalEpsilon = 0.001f;
        private const float CeilingNormalY = -0.15f;
        private const float AirLedgeReach = 0.10f;
        private const float MinimumAirLedgeRise = 0.09f;
        private const int Iterations = 5;

        private readonly PhysicsScene _scene;
        private readonly CapsuleCollider _capsule;
        private readonly int _mask;
        private readonly int _actorMask;
        private readonly float _skin;
        private readonly float _groundNormalY;
        private readonly RaycastHit[] _hits = new RaycastHit[24];
        private readonly Collider[] _overlaps = new Collider[24];

        public int IgnoredLayers { get; set; }
        private int ActiveMask => _mask & ~IgnoredLayers;
        private int TraversalMask => ActiveMask & ~_actorMask;

        public PlanarCapsuleQueries(PhysicsScene scene, CapsuleCollider capsule, int mask, int actorMask, float skin, float maximumSlope)
        {
            _scene = scene;
            _capsule = capsule;
            _mask = mask;
            _actorMask = actorMask;
            _skin = skin;
            _groundNormalY = Mathf.Cos(maximumSlope * Mathf.Deg2Rad);
        }

        public bool IsGround(Vector2 normal) => normal.y >= _groundNormalY;

        public bool IsActor(Collider surface) => surface != null && (_actorMask & (1 << surface.gameObject.layer)) != 0;

        public bool TryGround(Vector3 position, float snap, out float correction, out Vector2 normal, out Collider collider)
        {
            var origin = position + Vector3.up * _skin;
            var hit = Cast(origin, Vector2.down, snap + _skin, true, out var distance, out normal, out collider);
            correction = hit ? Mathf.Clamp(distance - 2f * _skin, -_skin, snap) : 0f;
            return hit;
        }

        public bool HasLanding(Vector3 position, float distance) =>
            TryGround(position, distance, out _, out _, out _);

        public bool HasWall(Vector3 position, float side)
        {
            return Cast(position, new Vector2(side, 0f), 0.08f, false, out _, out var normal, out _, onlyTraversalSurfaces: true)
                && Mathf.Abs(normal.x) >= 0.8f && normal.y >= CeilingNormalY && normal.y < 0.55f;
        }

        public bool HasCeiling(Vector3 position) =>
            Cast(position, Vector2.up, 0.075f, false, out _, out var normal, out _, onlyTraversalSurfaces: true)
            && normal.y < -0.75f;

        public bool OverlapsLayers(Vector3 position, int layers)
        {
            Endpoints(position, _capsule.height, out var bottom, out var top);
            return _scene.OverlapCapsule(bottom, top, _capsule.radius + _skin, _overlaps, layers,
                QueryTriggerInteraction.Ignore) > 0;
        }

        public LadderVolume FindLadder(Vector3 feet, float padding, bool descending)
        {
            var count = _scene.OverlapSphere(feet, _capsule.radius + padding, _overlaps, _mask, QueryTriggerInteraction.Collide);
            if (count == _overlaps.Length)
                return null;

            var nearest = float.PositiveInfinity;
            LadderVolume result = null;
            for (var index = 0; index < count; index++)
            {
                var collider = _overlaps[index];
                if (!collider.isTrigger || !collider.TryGetComponent<LadderVolume>(out var ladder) || !ladder.isActiveAndEnabled)
                    continue;

                var bounds = ladder.Bounds;
                var distance = Mathf.Abs(feet.x - bounds.center.x);
                var inside = distance <= bounds.extents.x && feet.y >= bounds.min.y - padding && feet.y <= bounds.max.y + padding;
                var onLanding = descending && ladder.IsAtLanding(feet, _capsule.radius, _skin, padding);
                if ((!inside && !onLanding) || distance >= nearest)
                {
                    continue;
                }

                nearest = distance;
                result = ladder;
            }
            return result;
        }

        public bool TryFindLedge(Vector3 feet, float side, float maximumRise, bool vault, out Vector3 landing, out Collider support)
        {
            if (!vault)
                return TryFindAirLedge(feet, side, maximumRise, out landing, out support);

            landing = default;
            support = null;
            var forward = new Vector3(side, 0f, 0f);
            var origin = feet + Vector3.up * 0.12f;
            if (!_scene.Raycast(origin, forward, out var wall, _capsule.radius + 0.16f, TraversalMask, QueryTriggerInteraction.Ignore)
                || Mathf.Abs(wall.normal.x) < 0.8f)
            {
                return false;
            }

            var top = new Vector3(wall.point.x + side * (_capsule.radius + 0.08f), feet.y + maximumRise + 0.055f, 0f);
            if (!_scene.Raycast(top, Vector3.down, out var surface, maximumRise, TraversalMask, QueryTriggerInteraction.Ignore)
                || !IsGround((Vector2)surface.normal))
            {
                return false;
            }

            var rise = surface.point.y - feet.y;
            if (rise < 0.13f || rise > maximumRise)
                return false;

            support = surface.collider;
            return TryLedgeLanding(feet, top.x, surface.point.y, out landing);
        }

        private bool TryFindAirLedge(Vector3 feet, float side, float maximumRise, out Vector3 landing, out Collider support)
        {
            landing = default;
            support = null;
            if (maximumRise < MinimumAirLedgeRise
                || !Cast(feet, new Vector2(side, 0f), AirLedgeReach, false, out var distance, out var normal, out var wall,
                    onlyTraversalSurfaces: true)
                || Mathf.Abs(normal.x) < 0.75f || normal.y < CeilingNormalY || IsGround(normal))
            {
                return false;
            }

            var ahead = feet + Vector3.up * (maximumRise + _skin)
                + Vector3.right * (side * (_capsule.radius + distance + 2f * _skin));
            var range = maximumRise + _skin - MinimumAirLedgeRise;
            if (!_scene.Raycast(ahead, Vector3.down, out var surface, range, TraversalMask, QueryTriggerInteraction.Ignore)
                || surface.collider != wall || !IsGround((Vector2)surface.normal))
            {
                return false;
            }

            support = surface.collider;
            return TryLedgeLanding(feet, ahead.x, surface.point.y, out landing);
        }

        private bool TryLedgeLanding(Vector3 feet, float x, float y, out Vector3 landing)
        {
            landing = new Vector3(x, y + 2f * _skin, 0f);
            var lift = new Vector2(0f, landing.y - feet.y);
            var raised = feet + (Vector3)lift;
            return CanSweep(feet, lift) && CanSweep(raised, (Vector2)(landing - raised)) && Fits(landing, _capsule.height, 0f);
        }

        public bool CanStand(Vector3 position, float standingHeight)
        {
            var radius = _capsule.radius;
            var top = position + Vector3.up * (_capsule.height - radius);
            var growth = standingHeight - _capsule.height;
            if (growth <= 0f)
                return true;

            var count = _scene.SphereCast(top, radius - 0.5f * _skin, Vector3.up, _hits,
                growth + _skin, _mask, QueryTriggerInteraction.Ignore);
            if (count == _hits.Length)
                return false;
            for (var index = 0; index < count; index++)
            {
                if (_hits[index].collider != _capsule && _hits[index].normal.y < -NormalEpsilon)
                    return false;
            }

            var standingTop = top + Vector3.up * growth;
            var overlaps = _scene.OverlapCapsule(standingTop, standingTop, radius - 0.5f * _skin, _overlaps,
                _mask, QueryTriggerInteraction.Ignore);
            return HasClearOverlaps(overlaps);
        }

        public bool Fits(Vector3 position, float height, float clearance, int ignoredLayers = 0)
        {
            Endpoints(position, height, out var bottom, out var top);
            var count = _scene.OverlapCapsule(bottom, top, _capsule.radius + clearance, _overlaps,
                _mask & ~ignoredLayers, QueryTriggerInteraction.Ignore);
            return HasClearOverlaps(count);
        }

        public bool Overlaps(Vector3 position, Collider other) =>
            other != null && Physics.ComputePenetration(_capsule, position, Quaternion.identity,
                other, other.transform.position, other.transform.rotation, out _, out _);

        public bool TryRecover(ref Vector3 position, Collider ignoredSupport = null)
        {
            for (var iteration = 0; iteration <= Iterations; iteration++)
            {
                Endpoints(position, _capsule.height, out var bottom, out var top);
                var count = _scene.OverlapCapsule(bottom, top, _capsule.radius, _overlaps,
                    ActiveMask, QueryTriggerInteraction.Ignore);
                if (count == _overlaps.Length)
                    return false;

                var correction = Vector2.zero;
                for (var index = 0; index < count; index++)
                {
                    var other = _overlaps[index];
                    if (other == _capsule || other == ignoredSupport || !Physics.ComputePenetration(_capsule, position, Quaternion.identity,
                            other, other.transform.position, other.transform.rotation, out var separation, out var depth))
                    {
                        continue;
                    }
                    var planar = (Vector2)separation;
                    var length = planar.magnitude;
                    if (length <= NormalEpsilon)
                        return false;
                    var candidate = planar * ((depth + _skin) / (length * length));
                    if (candidate.sqrMagnitude > correction.sqrMagnitude)
                        correction = candidate;
                }

                if (correction == Vector2.zero)
                    return true;
                if (iteration == Iterations)
                    return false;
                position += (Vector3)Vector2.ClampMagnitude(correction, 0.5f);
            }
            return false;
        }

        public float Move(ref Vector3 position, Vector2 remaining, ref Vector2 velocity, bool dash, out bool dashBlocked,
            float cornerCorrection = 0f, Collider ignoredSupport = null, bool dashStopsOnGround = false,
            Func<Collider, Vector2, bool> reactToDash = null, bool skipBlinkPassages = false)
        {
            dashBlocked = false;
            var correctionSpent = 0f;
            for (var iteration = 0; iteration < Iterations; iteration++)
            {
                var length = remaining.magnitude;
                if (length < 0.00005f)
                    break;

                var direction = remaining / length;
                if (!Cast(position, direction, length + _skin, false, out var distance, out var normal, out var collider,
                    ignoredSupport, skipBlinkPassages))
                {
                    position += (Vector3)remaining;
                    break;
                }

                var travel = Mathf.Clamp(distance - _skin, 0f, length);
                position += (Vector3)(direction * travel);
                remaining -= direction * travel;
                var floor = IsGround(normal);
                if (reactToDash != null && !floor && Mathf.Abs(normal.x) > 0.75f
                    && Vector2.Dot(direction, normal) < -0.5f && reactToDash(collider, remaining))
                    continue;
                var previousX = position.x;
                if (!dash && cornerCorrection > 0f && remaining.y > 0f && normal.y < CeilingNormalY
                    && TryCorrectCeiling(ref position, remaining, cornerCorrection))
                {
                    correctionSpent = Mathf.Abs(position.x - previousX);
                    cornerCorrection = 0f;
                    continue;
                }
                if (dash && (!floor || dashStopsOnGround))
                {
                    velocity = floor ? new Vector2(velocity.x, 0f) : Vector2.zero;
                    dashBlocked = true;
                    break;
                }

                var ceiling = normal.y < -NormalEpsilon;
                if (ceiling)
                {
                    remaining.y = Mathf.Min(0f, remaining.y);
                    velocity.y = Mathf.Min(0f, velocity.y);
                }

                // Steep faces can shed falling motion downhill but cannot lift a walking player.
                if (!floor && normal.y > 0f && remaining.y >= 0f)
                    normal = new Vector2(Mathf.Sign(normal.x), 0f);

                var intoSurface = Vector2.Dot(remaining, normal);
                if (intoSurface < 0f)
                    remaining -= normal * intoSurface;

                var intoVelocity = Vector2.Dot(velocity, normal);
                if (floor)
                    velocity.y = Mathf.Max(0f, velocity.y);
                else if (intoVelocity < 0f)
                {
                    // Clearing the underside can move the capsule down, but gravity sets its fall speed.
                    var velocityNormal = ceiling ? new Vector2(normal.x, 0f) : normal;
                    velocity -= velocityNormal * intoVelocity;
                }
            }
            return correctionSpent;
        }

        private bool Cast(Vector3 position, Vector2 direction, float maximum, bool groundOnly,
            out float distance, out Vector2 normal, out Collider collider, Collider ignoredSupport = null,
            bool skipBlinkPassages = false, bool onlyTraversalSurfaces = false)
        {
            Endpoints(position, _capsule.height, out var bottom, out var top);
            var count = _scene.CapsuleCast(bottom, top, _capsule.radius, direction, _hits, maximum,
                onlyTraversalSurfaces ? TraversalMask : ActiveMask, QueryTriggerInteraction.Ignore);
            distance = float.PositiveInfinity;
            normal = Vector2.zero;
            collider = null;
            // A full result buffer has no nearest-hit guarantee.
            if (count == _hits.Length)
            {
                distance = 0f;
                normal = -direction;
                return !groundOnly;
            }

            for (var index = 0; index < count; index++)
            {
                var hit = _hits[index];
                var planar = (Vector2)hit.normal;
                if (hit.collider == _capsule || hit.collider == ignoredSupport || hit.distance >= distance
                    || planar.sqrMagnitude < NormalEpsilon * NormalEpsilon)
                    continue;

                var candidate = planar.normalized;
                // An initial overlap can report the opposite of the sweep as its normal, even against a ceiling.
                if (Vector2.Dot(direction, candidate) >= -NormalEpsilon
                    || (groundOnly && (hit.distance <= 0f || !IsGround(candidate))))
                    continue;
                if (skipBlinkPassages && hit.collider.TryGetComponent<BlinkPassage>(out var passage) && passage.isActiveAndEnabled)
                    continue;
                distance = hit.distance;
                normal = candidate;
                collider = hit.collider;
            }
            return !float.IsPositiveInfinity(distance);
        }

        private bool TryCorrectCeiling(ref Vector3 position, Vector2 remaining, float maximum)
        {
            var side = remaining.x < 0f ? -1f : 1f;
            var rise = Vector2.up * Mathf.Max(remaining.y, 0.045f);
            for (var step = 1; step <= 3; step++)
            {
                var offset = new Vector2(side * (maximum * step / 3f), 0f);
                if (TryCornerSide(ref position, offset, rise) || TryCornerSide(ref position, -offset, rise))
                    return true;
            }
            return false;
        }

        private bool TryCornerSide(ref Vector3 position, Vector2 offset, Vector2 rise)
        {
            var shifted = position + (Vector3)offset;
            if (!CanSweep(position, offset) || !CanSweep(shifted, rise))
                return false;
            position = shifted;
            return true;
        }

        private bool CanSweep(Vector3 position, Vector2 motion)
        {
            var length = motion.magnitude;
            return length < 0.00005f
                || !Cast(position, motion / length, length, false, out _, out _, out _);
        }

        private bool HasClearOverlaps(int count)
        {
            if (count == _overlaps.Length)
                return false;
            for (var index = 0; index < count; index++)
            {
                if (_overlaps[index] != _capsule)
                    return false;
            }
            return true;
        }

        private void Endpoints(Vector3 position, float height, out Vector3 bottom, out Vector3 top)
        {
            bottom = position + Vector3.up * _capsule.radius;
            top = position + Vector3.up * (height - _capsule.radius);
        }
    }
}
