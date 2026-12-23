using System;
using UnityEngine;

namespace ArNe.Player
{
    public sealed partial class PlayerMotor
    {
        private const float JumpBoostSeconds = 0.20f;
        private const float JumpBoostGravity = 0.48f;
        private const float BlinkDistanceMeters = 2.4f;
        private const int BlinkCount = 3;
        private const float BlinkRecoverySeconds = 1.30f;
        private const float BlinkRepeatSeconds = 0.10f;
        private const float SadnessDashGraceSeconds = 0.10f;
        private const float AngerDropDelaySeconds = 0.09f;
        private const float AngerDropRecoverySeconds = 1.10f;

        private int _actorMask;
        private bool _passingActors;
        private float _jumpBoostRemaining;
        private double _dashProtectionUntil = double.NegativeInfinity;
        private double _angerDropReadyAt = double.PositiveInfinity;
        private double _angerDropCooldownUntil;
        private bool _angerDropRequested;
        private double _queuedBlinkUntil = double.NegativeInfinity;
        private bool _angerDropping;
        private readonly double[] _blinkReadyTimes = new double[BlinkCount];
        private Func<Collider, Vector2, bool> _reactToAngerDash;

        public ResonanceMode Resonance { get; private set; }
        public bool IsCeilingAttached { get; private set; }
        public double LastResonantDashAt { get; private set; } = double.NegativeInfinity;
        public Vector3 LastDashOrigin { get; private set; }
        public Vector3 LastDashEnd { get; private set; }
        public double LastAngerLandingAt { get; private set; } = double.NegativeInfinity;
        public Vector3 LastAngerLandingPosition { get; private set; }
        public bool IsResonanceInvulnerable => Time.fixedTimeAsDouble < _dashProtectionUntil;
        public bool IsAngerDropping => _angerDropping;
        public bool IsAngerDropRecovering => Resonance == ResonanceMode.Anger && Time.fixedTimeAsDouble < _angerDropCooldownUntil;
        public bool IsDashRecovering => _cooldown > 0f;
        public int BlinkCharges
        {
            get
            {
                if (Resonance != ResonanceMode.Frustration)
                    return 0;

                var now = Time.fixedTimeAsDouble;
                var available = 0;
                foreach (var readyAt in _blinkReadyTimes)
                {
                    if (now >= readyAt)
                        available++;
                }
                return available;
            }
        }
        public float JumpCharge => !_activeJumpReleased && _jumpBoostRemaining > 0f
            ? 1f - _jumpBoostRemaining / JumpBoostSeconds : 0f;

        public void SetResonance(ResonanceMode mode)
        {
            if (mode == Resonance)
                return;
            if (IsDashing)
                EndDash(true);
            ClearResonanceJump();
            _queuedBlinkUntil = double.NegativeInfinity;
            _jumpPressedAt = double.NegativeInfinity;
            IsCeilingAttached = false;
            LastResonantDashAt = double.NegativeInfinity;
            _dashProtectionUntil = double.NegativeInfinity;
            Resonance = mode;
        }

        private void UpdateActorPassage(Vector3 position)
        {
            if (_passingActors && !IsDashing && !_queries.OverlapsLayers(position, _actorMask))
                _passingActors = false;
            _queries.IgnoredLayers = _passingActors ? _actorMask : 0;
        }

        private void ClearResonanceJump()
        {
            _jumpBoostRemaining = 0f;
            _angerDropReadyAt = double.PositiveInfinity;
            _angerDropRequested = false;
            _angerDropping = false;
        }

        private bool StepCeiling(ref Vector3 position, float move, double now, float dt)
        {
            if (!IsCeilingAttached)
                return false;
            if (!_queries.HasCeiling(position) || !IsDashing && (HasQueuedJump(now) || _crouchHeld))
            {
                IsCeilingAttached = false;
                _jumpPressedAt = double.NegativeInfinity;
                _velocity.y = -1f;
                return false;
            }

            if (!IsDashing)
            {
                if (_dashPressed)
                {
                    var side = Mathf.Abs(_requestedDashDirection.x) > 0.01f
                        ? Mathf.Sign(_requestedDashDirection.x) : Facing;
                    _requestedDashDirection = new Vector2(side, 0f);
                    _airDashUsed = false;
                    TryStartDash(position, now);
                }
            }
            _dashPressed = false;
            if (IsDashing)
                StepDash(ref position, dt);
            else
            {
                var rate = Mathf.Abs(move) > 0.001f ? _tuning.Acceleration : _tuning.Braking;
                _velocity.x = Mathf.MoveTowards(_velocity.x, move * _tuning.WalkSpeed, rate * dt);
                _velocity.y = 0f;
                _queries.Move(ref position, Vector2.right * (_velocity.x * dt), ref _velocity, false, out _);
            }
            IsCeilingAttached = _queries.HasCeiling(position);
            return true;
        }

        private void StepBlink(ref Vector3 position, double now)
        {
            _queuedBlinkUntil = double.NegativeInfinity;
            for (var index = 0; index < _blinkReadyTimes.Length; index++)
            {
                if (now < _blinkReadyTimes[index])
                    continue;

                _blinkReadyTimes[index] = now + BlinkRecoverySeconds;
                break;
            }
            _dashProtectionUntil = now + Time.fixedDeltaTime * 0.5d;
            var origin = position;
            var motion = _dashDirection * BlinkDistanceMeters;
            _queries.Move(ref position, motion, ref _velocity, true, out _, dashStopsOnGround: true, skipBlinkPassages: true);
            if (!_queries.Fits(position, _capsule.height, 0f, _actorMask))
            {
                position = origin;
                _queries.Move(ref position, motion, ref _velocity, true, out _, dashStopsOnGround: true);
            }
            LastDashEnd = position;
            EndDash(true);
            _cooldown = BlinkRepeatSeconds;
            _velocity = Vector2.zero;
            if ((position - LastDashOrigin).sqrMagnitude <= 0.0001f)
                return;

            var displacement = position - transform.position;
            _body.interpolation = RigidbodyInterpolation.None;
            _body.position = position;
            _restoreInterpolation = true;
            Warped?.Invoke(displacement);
        }

        private bool TryReactToAngerDash(Collider obstacle, Vector2 remaining) =>
            obstacle != null && obstacle.TryGetComponent<ResonanceObstacle>(out var resonanceObstacle)
            && resonanceObstacle.TryReact(remaining);

        private void ClearResonanceMotion()
        {
            _passingActors = false;
            if (_queries != null)
                _queries.IgnoredLayers = 0;
            IsCeilingAttached = false;
            LastResonantDashAt = double.NegativeInfinity;
            LastAngerLandingAt = double.NegativeInfinity;
            _dashProtectionUntil = double.NegativeInfinity;
            Array.Clear(_blinkReadyTimes, 0, _blinkReadyTimes.Length);
            _angerDropCooldownUntil = 0d;
            ClearResonanceJump();
        }
    }
}
