using UnityEngine;

namespace ArNe.Player
{
    public sealed partial class PlayerMotor
    {
        private enum TraversalStage { None, Rise, Cross }

        private Collider _groundCollider;
        private Vector2 _lastPlatformVelocity;
        private Collider _traversalSurface;
        private Vector3 _traversalOffset;
        private TraversalStage _traversal;
        private bool _traversalIsVault;
        private float _traversalEntrySpeed;
        private float _slideCoastBrake;
        private float _dashRecoveryRemaining;
        private float _wallSide;
        private float _wallKickRemaining;
        private float _airCarry;
        private float _cornerRemaining;
        private double _wallContactAt = double.NegativeInfinity;
        private double _slidePressedAt = double.NegativeInfinity;
        private bool _isSliding;
        private bool _slideComboConsumed;
        private bool _dashBufferedJump;
        private bool _ignoreCrouchUntilReleased;

        public bool IsSliding => _isSliding;
        public bool IsTraversingLedge => _traversal != TraversalStage.None;
        public bool IsVaulting => IsTraversingLedge && _traversalIsVault;
        public bool IsWallSliding { get; private set; }
        public bool IsFastFalling { get; private set; }
        private bool IsSlideComboHeld => _slideComboConsumed && _sprintHeld && _crouchHeld;

        private bool HasQueuedJump(double now) =>
            now - _jumpPressedAt <= (_dashBufferedJump ? _tuning.DashJumpBuffer : _tuning.JumpBuffer);

        private void TryStartSlide(float move, double now, float landingSpeed = 0f)
        {
            if ((!_crouchHeld && now - _slidePressedAt > _tuning.JumpBuffer) || _ignoreCrouchUntilReleased
                || _slideComboConsumed || !IsGrounded || IsSliding || IsDashing || IsTraversingLedge
                || IsClimbingLadder || !Has(MovementAbilities.Slide))
            {
                return;
            }

            var speed = Mathf.Abs(_velocity.x);
            var direction = speed > 0.15f ? Mathf.Sign(_velocity.x) : Mathf.Sign(move);
            if (IsUphill(direction) || move * direction <= -0.15f || (speed <= 0.15f && Mathf.Abs(move) < 0.15f))
                return;

            var downhill = direction * _groundNormal.x > 0f && IsSlideRamp();
            var hasMomentum = speed >= Mathf.Min(_tuning.SlideMinimumEntrySpeed, _tuning.WalkSpeed * 0.85f);
            if (!_sprintHeld && !downhill && !hasMomentum && landingSpeed < _tuning.SlideMinimumEntrySpeed)
                return;

            if (downhill && landingSpeed > 0f)
                speed = Mathf.Max(speed, (speed * _groundNormal.y + landingSpeed * Mathf.Abs(_groundNormal.x)) * _groundNormal.y);

            _slideComboConsumed = _crouchHeld;
            _slidePressedAt = double.NegativeInfinity;
            _dashRecoveryRemaining = 0f;
            _isSliding = true;
            IsSprinting = false;
            Facing = direction;
            _velocity.x = direction * Mathf.Max(speed, _tuning.SlideMinimumEntrySpeed);
            IsCrouched = true;
            SetCapsuleHeight(_crouchHeight);
        }

        private bool IsSlideRamp() =>
            Mathf.Abs(_groundNormal.x) >= _downhillSlideNormalX
            && (_groundCollider == null || !_groundCollider.TryGetComponent<StairSurface>(out var stairs) || !stairs.isActiveAndEnabled);

        private bool IsUphill(float direction) => direction * _groundNormal.x < -0.001f;

        private void StepSlide(ref Vector3 position, float input, float dt)
        {
            var direction = Mathf.Sign(_velocity.x);
            var counterSteering = input * direction <= -0.15f;
            var downhill = direction * _groundNormal.x > 0f && IsSlideRamp();
            var brake = counterSteering ? _tuning.Reversal * Mathf.Abs(input)
                : downhill ? 0f : _slideCoastBrake;
            _velocity.x = Mathf.MoveTowards(_velocity.x, 0f, brake * dt);
            var x = _velocity.x * dt;
            var motion = new Vector2(x, -x * _groundNormal.x / _groundNormal.y);
            _queries.Move(ref position, motion, ref _velocity, false, out _);
            if (Mathf.Abs(_velocity.x) <= (counterSteering ? 0.1f : Mathf.Max(0.1f, _tuning.CrouchSpeed)))
                _isSliding = false;
        }

        private bool TryStartTraversal(Vector3 position, float input)
        {
            if (!Has(MovementAbilities.Ledges) || IsSliding || IsCrouched || Mathf.Abs(input) < 0.15f)
                return false;

            // Rising players can still clear the lip with their own jump.
            if (!IsGrounded && (_velocity.y > 0f || _crouchHeld || input * _velocity.x < -0.15f))
                return false;
            var vault = IsGrounded;
            var height = vault ? _tuning.VaultHeight : _tuning.MantleHeight;
            if (height <= 0f || !_queries.TryFindLedge(position, Mathf.Sign(input), height, vault, out var target, out var surface))
                return false;

            _traversalSurface = surface;
            _traversalOffset = target - SurfacePosition(surface);
            _traversalEntrySpeed = _velocity.x;
            _traversal = TraversalStage.Rise;
            _traversalIsVault = vault;
            ActiveJump = JumpKind.None;
            _velocity = Vector2.zero;
            _jumpPressedAt = double.NegativeInfinity;
            _lastGroundedAt = double.NegativeInfinity;
            IsGrounded = false;
            IsWallSliding = false;
            _groundCollider = null;
            return true;
        }

        private void StepTraversal(ref Vector3 position, float dt)
        {
            if (_traversalSurface == null || !_traversalSurface.enabled || !_traversalSurface.gameObject.activeInHierarchy)
            {
                _traversal = TraversalStage.None;
                _velocity = Vector2.zero;
                return;
            }
            var before = position;
            var target = SurfacePosition(_traversalSurface) + _traversalOffset;
            var destination = _traversal == TraversalStage.Rise
                ? new Vector3(position.x, target.y, 0f) : target;
            var motion = (Vector2)Vector3.MoveTowards(position, destination, _tuning.TraversalSpeed * dt) - (Vector2)position;
            _velocity = motion / dt;
            _queries.Move(ref position, motion, ref _velocity, false, out _);

            if (((Vector2)(position - before) - motion).sqrMagnitude > 0.0001f)
            {
                _traversal = TraversalStage.None;
                _velocity = Vector2.zero;
                return;
            }
            if ((destination - position).sqrMagnitude > 0.000025f)
                return;

            if (_traversal == TraversalStage.Rise)
            {
                _traversal = TraversalStage.Cross;
                return;
            }
            _traversal = TraversalStage.None;
            _velocity = new Vector2(_traversalEntrySpeed, 0f);
        }

        private void UpdateWallContact(Vector3 position, float input, double now)
        {
            IsWallSliding = false;
            if (IsGrounded || !Has(MovementAbilities.Wall) || _wallKickRemaining > 0f)
                return;

            var firstSide = Mathf.Abs(input) >= 0.15f ? Mathf.Sign(input) : Facing;
            var side = _queries.HasWall(position, firstSide) ? firstSide
                : _queries.HasWall(position, -firstSide) ? -firstSide : 0f;
            if (side == 0f)
                return;

            _wallSide = side;
            _wallContactAt = now;
            IsWallSliding = _velocity.y < 0f && !_crouchHeld && input * side >= -0.15f;
        }

        private void LaunchWallJump()
        {
            Facing = -_wallSide;
            _velocity = new Vector2(Facing * _tuning.WallJumpSpeedX, _tuning.WallJumpSpeedY);
            _airCarry = 0f;
            _wallKickRemaining = _tuning.WallJumpSteerDelay;
            _wallSide = 0f;
            IsWallSliding = false;
        }

        private static Vector3 SurfacePosition(Collider surface)
        {
            var body = surface.attachedRigidbody;
            return body != null ? body.position : surface.transform.position;
        }

        private void LaunchGroundJump(bool fromSlide)
        {
            var inherited = _lastPlatformVelocity * _tuning.PlatformMomentum;
            _velocity.y = _jumpSpeed + inherited.y;
            if (fromSlide)
            {
                _velocity.x += inherited.x;
                _airCarry = 0f;
                return;
            }

            var runRange = Mathf.Max(0f, _tuning.SprintSpeed - _tuning.WalkSpeed);
            var runningSpeed = Mathf.Clamp(Mathf.Abs(_velocity.x) - _tuning.WalkSpeed, 0f, runRange);
            var runCarry = _dashRecoveryRemaining > 0f ? 0f : Mathf.Sign(_velocity.x) * runningSpeed * _tuning.RunJumpCarry;
            _airCarry = runCarry + inherited.x;
            _velocity.x += _airCarry;
        }

        private void ApplyFallControl(ref float gravityScale, ref float maximumFallSpeed)
        {
            if (IsWallSliding)
            {
                maximumFallSpeed = _tuning.WallSlideSpeed;
                return;
            }
            if (_crouchHeld && Has(MovementAbilities.FastFall))
            {
                IsFastFalling = true;
                gravityScale *= _tuning.FastFallGravityMultiplier;
                maximumFallSpeed = _tuning.FastFallMaximumSpeed;
            }
        }

        private void CarryFromPlatform(ref Vector3 position)
        {
            if (!TryReadMovingSupport(out var platform))
                return;

            var carryVelocity = platform.Velocity;
            _queries.Move(ref position, (Vector2)platform.Displacement, ref carryVelocity, false, out _,
                ignoredSupport: _groundCollider);
        }

        private bool TryReadMovingSupport(out MovingTraversalPlatform platform)
        {
            platform = null;
            var body = _groundCollider == null ? null : _groundCollider.attachedRigidbody;
            return body != null && body.TryGetComponent(out platform) && platform.isActiveAndEnabled;
        }

        private void RecordPlatformVelocity()
        {
            _lastPlatformVelocity = TryReadMovingSupport(out var platform) ? platform.Velocity : Vector2.zero;
        }

        private void ClearTraversal()
        {
            ClearLadder();
            _groundCollider = null;
            _lastPlatformVelocity = Vector2.zero;
            _isSliding = false;
            _slideComboConsumed = false;
            _dashRecoveryRemaining = 0f;
            _wallKickRemaining = 0f;
            _wallSide = 0f;
            _wallContactAt = double.NegativeInfinity;
            _airCarry = 0f;
            _traversal = TraversalStage.None;
            _traversalSurface = null;
            _cornerRemaining = 0f;
            IsWallSliding = false;
            IsFastFalling = false;
        }
    }
}
